using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Aow.Game.Tests;

/// <summary>
/// Reads the IL of the product assemblies beside the test host (issue 457). The checked build is
/// the Debug product build. The reverse scan lists every method that draws or writes a game seed,
/// wrappers included. A compiler-generated body folds into the source method. The scan counts a
/// call, a callvirt and a newobj. It does not follow a calli, and it does not follow a delegate
/// Invoke. A property read or write is the accessor call. A call through a wrapper outside
/// this classifier, or through an already listed wrapper, adds no operation to the caller and
/// leaves every count unchanged. The scan lists that wrapper when the wrapper itself draws.
/// The forward walk starts at a Show, ShowDynamic, ShowShadow or ShowAnimation on a picture type,
/// at a public dialog method whose name starts with Show, and at the entry points wired into the
/// UI. A method whose delegate is constructed in presentation code is a root, whatever consumes
/// that delegate. Toolkit and map input dispatch overrides and every public MainForm method are
/// roots too, DisplayUpdateFrame included. FrameStarted subscribers stay roots. A compiler-generated
/// callback is a root in its own right, with its source method as its display name. A virtual call
/// visits every override of that method in the game assemblies, for every virtual or interface
/// method the walk reaches. A callvirt of Activate that follows get_StrategicMap is also an exact
/// call of StrategicMap.Activate, because the token names the GameMap slot and the picture fan-out
/// skips that override. The walk does not enter NewFrame on GameMap, StrategicMap, CombatMap or
/// PlayerControl, or Process on AIExecutor or TokenManager. A picture or dialog root that reaches a rule draw without
/// a PresentationSeedGuard method is a failure. A picture or dialog root that reaches a
/// StrategicMap.Random or PortRandom draw on any path, guarded or not, is a synchronized reach,
/// and each one needs an allow entry that names the Synchronized check that makes it safe.
/// </summary>
internal static class PresentationSeedScan
{
    private static readonly string[] s_assemblies = [.. SoundDrawScan.ProductAssemblies];

    private static readonly FrozenSet<string> s_showFamily = FrozenSet.Create(
        StringComparer.Ordinal,
        "Show",
        "ShowDynamic",
        "ShowShadow",
        "ShowAnimation");

    private static readonly FrozenSet<string> s_toolkitDispatch = FrozenSet.Create(
        StringComparer.Ordinal,
        "CheckMouseDown",
        "CheckMouseUp",
        "CheckMouseMove",
        "CheckMouseWheel",
        "CheckKeyDown",
        "CheckKeyPress",
        "Update",
        "Draw",
        "Blit",
        "SetSize",
        "Setup",
        "Validate");

    private static readonly FrozenSet<string> s_mapDispatch = FrozenSet.Create(
        StringComparer.Ordinal,
        "Down",
        "Up",
        "Move",
        "MouseDown",
        "MouseUp",
        "MouseMove",
        "MouseDoubleClick");

    private static readonly FrozenDictionary<short, OpCode> s_opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToFrozenDictionary(opCode => opCode.Value);

    /// <summary>The product assemblies the scan reads from <paramref name="directory"/>.</summary>
    public static Model Read(string directory)
    {
        List<AssemblyImage> images = [];
        foreach (string name in s_assemblies)
        {
            string path = Path.Combine(directory, name + ".dll");
            FileStream stream = File.OpenRead(path);
            PEReader peReader = new(stream);
            images.Add(new AssemblyImage(name, stream, reader: peReader, metadata: peReader.GetMetadataReader()));
        }

        try
        {
            return Build(images);
        }
        finally
        {
            foreach (AssemblyImage image in images)
            {
                image.Reader.Dispose();
                image.Stream.Dispose();
            }
        }
    }

    private static Model Build(List<AssemblyImage> images)
    {
        Dictionary<string, List<string>> bySignature = [];
        Dictionary<string, Node> nodes = [];
        Dictionary<string, TypeInfo> types = [];
        foreach (AssemblyImage image in images)
        {
            Index(image, bySignature, nodes, types);
        }

        foreach (AssemblyImage image in images)
        {
            ReadBodies(image, bySignature, nodes);
        }

        Disambiguate(nodes);

        Dictionary<string, bool> gameSeed = [];
        HashSet<string> sites = [];
        foreach (Node node in nodes.Values)
        {
            if (node.SeedOps.Count == 0 || IsContainer(node.Source))
            {
                continue;
            }

            _ = sites.Add(node.Source);
            bool game = node.SeedOps.Any(op => op != SeedOp.Sound);
            if (game)
            {
                gameSeed[node.Source] = true;
            }
        }

        return new Model(nodes, types, sites: [.. sites.Order(StringComparer.Ordinal)], gameSeed);
    }

    private static void Index(
        AssemblyImage image,
        Dictionary<string, List<string>> bySignature,
        Dictionary<string, Node> nodes,
        Dictionary<string, TypeInfo> types)
    {
        MetadataReader reader = image.Metadata;
        foreach (TypeDefinitionHandle typeHandle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            string typeId = TypeId(reader, handle: typeHandle);
            string simpleName = reader.GetString(type.Name);
            string typeNamespace = NamespaceOf(reader, handle: typeHandle);
            TypeInfo info = new(simpleName, Namespace: typeNamespace, BaseId: BaseId(reader, handle: type.BaseType), Interfaces: Interfaces(reader, type));
            types[typeId] = info;
            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(methodHandle);
                string methodName = reader.GetString(method.Name);
                BlobReader signatureBlob = reader.GetBlobReader(method.Signature);
                byte[] signatureBytes = signatureBlob.ReadBytes(signatureBlob.RemainingBytes);
                string signature = Convert.ToHexString(signatureBytes);
                int count = ParameterCount(reader.GetBlobReader(method.Signature));
                string key = image.Name + ":" + MetadataTokens.GetToken(methodHandle).ToString("X8", provider: System.Globalization.CultureInfo.InvariantCulture);
                string source = SourceName(reader, method);
                bool isPublic = (method.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public;
                Node node = new(key, source, typeName: simpleName, typeNamespace, methodName, parameterCount: count, typeId, hasBody: method.RelativeVirtualAddress != 0, isPublic, signature);
                nodes[key] = node;
                string callSignature = Signature(typeNamespace, typeName: simpleName, methodName, parameterCount: count);
                if (!bySignature.TryGetValue(callSignature, out List<string>? keys))
                {
                    bySignature[callSignature] = keys = [];
                }

                keys.Add(key);
            }
        }
    }

    private static void ReadBodies(AssemblyImage image, Dictionary<string, List<string>> bySignature, Dictionary<string, Node> nodes)
    {
        MetadataReader reader = image.Metadata;
        foreach (MethodDefinitionHandle methodHandle in reader.MethodDefinitions)
        {
            MethodDefinition method = reader.GetMethodDefinition(methodHandle);
            if (method.RelativeVirtualAddress == 0)
            {
                continue;
            }

            string key = image.Name + ":" + MetadataTokens.GetToken(methodHandle).ToString("X8", provider: System.Globalization.CultureInfo.InvariantCulture);
            Node node = nodes[key];
            MethodBodyBlock body = image.Reader.GetMethodBody(method.RelativeVirtualAddress);
            BlobReader il = body.GetILReader();
            string? lastFunction = null;
            string? delegateFunction = null;
            string? receiver = null;
            while (il.RemainingBytes > 0)
            {
                short value = il.ReadByte();
                if (value == 0xFE)
                {
                    value = unchecked((short)(0xFE_00 | il.ReadByte()));
                }

                OpCode opCode = s_opcodes[value];
                if (opCode.OperandType != OperandType.InlineMethod)
                {
                    int operandSize = OperandSize(opCode.OperandType, ref il);
                    il.Offset += operandSize;
                    receiver = null;
                    continue;
                }

                int token = il.ReadInt32();
                Callee callee = Resolve(reader, handle: MetadataTokens.EntityHandle(token));
                SeedOp seed = Classify(callee);
                if (seed != SeedOp.None)
                {
                    node.SeedOps.Add(seed);
                }

                if (callee is { TypeName: "StrategicMap", Name: "Random" or "PortRandom" })
                {
                    node.SynchronizedDraw = true;
                }

                if (callee.Name == "get_Synchronized")
                {
                    node.ChecksSynchronization = true;
                }

                if (opCode.Name is "ldftn" or "ldvirtftn")
                {
                    lastFunction = FirstKey(bySignature, callee);
                    if (lastFunction is not null && IsPresentationCode(node))
                    {
                        node.DelegateTargets.Add(lastFunction);
                    }

                    delegateFunction = null;
                    receiver = null;
                    continue;
                }

                if (opCode.Name is not ("call" or "callvirt" or "newobj"))
                {
                    delegateFunction = null;
                    receiver = null;
                    continue;
                }

                // The property read names StrategicMap. The callvirt token is the slot on GameMap, and the picture fan-out skips this override, so the edge is added here.
                if (opCode.Name == "callvirt" && callee.Name == "Activate" && callee.ParameterCount == 0 && receiver == "StrategicMap")
                {
                    Callee activate = new(Namespace: "Aow.Game.World.Map", TypeName: "StrategicMap", Name: "Activate", ParameterCount: 0, TypeId: "Aow.Game.World.Map.StrategicMap");
                    foreach (string target in Keys(bySignature, callee: activate))
                    {
                        node.Edges.Add(new Edge(target, Guarded: false, Virtual: false, Name: callee.Name, ParameterCount: callee.ParameterCount, TypeId: activate.TypeId));
                    }
                }

                if (callee is { TypeName: "PresentationSeedGuard", Name: "ProtectGameSeed" or "ProtectPreview" or "ProtectCombatReplay" })
                {
                    if (delegateFunction is not null)
                    {
                        node.Edges.Add(new Edge(delegateFunction, Guarded: true, Virtual: false, callee.Name, ParameterCount: 0, callee.TypeId));
                    }

                    delegateFunction = null;
                    receiver = null;
                    continue;
                }

                if (opCode.Name != "newobj" && delegateFunction is not null && callee.Name == "add_FrameStarted")
                {
                    node.FrameTargets.Add(delegateFunction);
                }

                foreach (string target in Keys(bySignature, callee))
                {
                    node.Edges.Add(new Edge(target, Guarded: false, Virtual: opCode.Name == "callvirt", callee.Name, callee.ParameterCount, callee.TypeId));
                }

                delegateFunction = opCode.Name == "newobj" ? lastFunction : null;
                receiver = callee.Name == "get_StrategicMap" ? "StrategicMap" : null;
            }
        }
    }

    /// <summary>Methods whose seed operations are the generators or the guarded save and restore.</summary>
    public static bool IsContainer(string source)
    {
        int dot = source.LastIndexOf('.');
        string type = dot < 0 ? source : source[..dot];
        return type is "DelphiRandomGenerator" or "SoundRandom" or "PresentationRandom" || source is "StrategicMap.Random" or "StrategicMap.PortRandom";
    }

    private static SeedOp Classify(Callee callee) => callee switch
    {
        { TypeName: "DelphiRandomGenerator", Name: "Next" or "NextDouble" or "Randomize" or "get_Seed" or "set_Seed" } => SeedOp.Game,
        { Namespace: "System", TypeName: "Random" } when callee.Name != ".ctor" => SeedOp.Game,
        { TypeName: "StrategicMap", Name: "PortRandom" } => SeedOp.Synchronized,
        { TypeName: "StrategicMap", Name: "Random" } => SeedOp.Game,
        { Name: "PickWeightedIndex" or "RandomChanceItem" or "GetRandomResource" or "FindDecorationResource" or "FindTerrainResource" or "FindCompatibleResource" } => SeedOp.Game,
        { TypeName: "SoundRandom", Name: "Pick" } => SeedOp.Sound,
        _ => SeedOp.None,
    };

    private static bool IsPresentationCode(Node node) => IsPresentationType(node) || node.TypeName == "ClassRegistry";

    private static bool IsPresentationType(Node node)
        => IsUiNamespace(node.TypeNamespace)
            || node.TypeNamespace.StartsWith("Aow.Game.Draw", comparisonType: StringComparison.Ordinal)
            || node.TypeNamespace == "Aow.Platform"
            || node.TypeNamespace.Contains(".Hexes", comparisonType: StringComparison.Ordinal)
            || node.TypeNamespace.Contains(".Animations", comparisonType: StringComparison.Ordinal)
            || node.TypeName is "HexSpriteMapViewer" or "HexSpriteMapMouse" or "GameMapMouse" or "AowHexSpriteMapMouse"
                or "HexSpriteSelection" or "MoveSelector" or "TargetSelectionControl";

    private static bool IsUiNamespace(string typeNamespace)
        => typeNamespace.StartsWith("Aow.Game.UI", comparisonType: StringComparison.Ordinal);

    private static string? FirstKey(Dictionary<string, List<string>> bySignature, Callee callee)
        => Keys(bySignature, callee).FirstOrDefault();

    private static IReadOnlyList<string> Keys(Dictionary<string, List<string>> bySignature, Callee callee)
    {
        string signature = Signature(callee.Namespace, callee.TypeName, methodName: callee.Name, parameterCount: callee.ParameterCount);
        return bySignature.TryGetValue(signature, out List<string>? keys) ? keys : [];
    }

    private static string Signature(string typeNamespace, string typeName, string methodName, int parameterCount)
        => typeNamespace + "\n" + typeName + "\n" + methodName + "\n" + parameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static int OperandSize(OperandType operandType, ref BlobReader il) => operandType == OperandType.InlineNone ? 0
        : operandType is OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar ? 1
        : operandType == OperandType.InlineVar ? 2
        : operandType is OperandType.InlineI8 or OperandType.InlineR ? 8
        : operandType == OperandType.InlineSwitch ? 4 * il.ReadInt32()
        : 4;

    private static Callee Resolve(MetadataReader reader, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodDefinition)
        {
            MethodDefinition definition = reader.GetMethodDefinition((MethodDefinitionHandle)handle);
            (string typeNamespace, string typeName, string typeId) = TypeName(reader, handle: definition.GetDeclaringType());
            int count = ParameterCount(reader.GetBlobReader(definition.Signature));
            return new Callee(typeNamespace, typeName, Name: reader.GetString(definition.Name), ParameterCount: count, typeId);
        }

        if (handle.Kind == HandleKind.MemberReference)
        {
            MemberReference reference = reader.GetMemberReference((MemberReferenceHandle)handle);
            (string typeNamespace, string typeName, string typeId) = TypeName(reader, handle: reference.Parent);
            int count = ParameterCount(reader.GetBlobReader(reference.Signature));
            return new Callee(typeNamespace, typeName, Name: reader.GetString(reference.Name), ParameterCount: count, typeId);
        }

        return handle.Kind == HandleKind.MethodSpecification
            ? Resolve(reader, handle: reader.GetMethodSpecification((MethodSpecificationHandle)handle).Method)
            : new Callee("", TypeName: "", Name: "", ParameterCount: 0, TypeId: "");
    }

    private static (string Namespace, string Name, string TypeId) TypeName(MetadataReader reader, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            return (NamespaceOf(reader, handle: (TypeDefinitionHandle)handle), reader.GetString(reader.GetTypeDefinition((TypeDefinitionHandle)handle).Name), TypeId(reader, handle: (TypeDefinitionHandle)handle));
        }

        if (handle.Kind == HandleKind.TypeReference)
        {
            TypeReference reference = reader.GetTypeReference((TypeReferenceHandle)handle);
            if (reference.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                (string outerNamespace, _, string outerId) = TypeName(reader, handle: reference.ResolutionScope);
                string name = reader.GetString(reference.Name);
                return (outerNamespace, name, outerId + "/" + name);
            }

            string typeNamespace = reader.GetString(reference.Namespace);
            string typeName = reader.GetString(reference.Name);
            return (typeNamespace, typeName, typeNamespace + "." + typeName);
        }

        if (handle.Kind == HandleKind.TypeSpecification)
        {
            BlobReader blob = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
            if (blob.ReadSignatureTypeCode() == SignatureTypeCode.GenericTypeInstance)
            {
                _ = blob.ReadSignatureTypeCode();
                return TypeName(reader, handle: blob.ReadTypeHandle());
            }
        }

        return ("", "", "");
    }

    private static string TypeId(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        TypeDefinitionHandle outer = type.GetDeclaringType();
        string name = reader.GetString(type.Name);
        return outer.IsNil ? NamespaceOf(reader, handle) + "." + name : TypeId(reader, handle: outer) + "/" + name;
    }

    private static string NamespaceOf(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        TypeDefinitionHandle outer = type.GetDeclaringType();
        return outer.IsNil ? reader.GetString(type.Namespace) : NamespaceOf(reader, handle: outer);
    }

    private static string BaseId(MetadataReader reader, EntityHandle handle)
    {
        if (handle.IsNil)
        {
            return "";
        }

        (_, _, string typeId) = TypeName(reader, handle);
        return typeId;
    }

    private static List<string> Interfaces(MetadataReader reader, TypeDefinition type)
    {
        List<string> names = [];
        foreach (InterfaceImplementationHandle handle in type.GetInterfaceImplementations())
        {
            InterfaceImplementation implementation = reader.GetInterfaceImplementation(handle);
            names.Add(BaseId(reader, handle: implementation.Interface));
        }

        return names;
    }

    private static int ParameterCount(BlobReader blob)
    {
        if (blob.RemainingBytes == 0)
        {
            return 0;
        }

        byte calling = blob.ReadByte();
        if ((calling & 0x10) != 0)
        {
            _ = ReadCompressed(ref blob);
        }

        return ReadCompressed(ref blob);
    }

    private static int ReadCompressed(ref BlobReader blob)
    {
        int first = blob.ReadByte();
        return (first & 0x80) == 0
            ? first
            : (first & 0xC0) == 0x80
                ? ((first & 0x3F) << 8) | blob.ReadByte()
                : ((first & 0x1F) << 24) | (blob.ReadByte() << 16) | (blob.ReadByte() << 8) | blob.ReadByte();
    }

    // A compiler-generated method takes the name of the source method that holds it.
    private static string SourceName(MetadataReader reader, MethodDefinition method)
    {
        string methodName = reader.GetString(method.Name);
        TypeDefinitionHandle typeHandle = method.GetDeclaringType();
        string? generatedFrom = Generated(methodName);
        while (true)
        {
            TypeDefinition type = reader.GetTypeDefinition(typeHandle);
            string typeName = reader.GetString(type.Name);
            if (!typeName.StartsWith('<') || type.GetDeclaringType().IsNil)
            {
                return $"{typeName}.{generatedFrom ?? methodName}";
            }

            generatedFrom ??= Generated(typeName);
            typeHandle = type.GetDeclaringType();
        }
    }

    private static string? Generated(string generatedName)
    {
        if (!generatedName.StartsWith('<'))
        {
            return null;
        }

        int end = generatedName.IndexOf('>', comparisonType: StringComparison.Ordinal);
        return end > 1 ? generatedName[1..end] : null;
    }

    internal enum SeedOp
    {
        None,
        Game,
        Sound,
        Synchronized,
    }

    private readonly record struct Callee(string Namespace, string TypeName, string Name, int ParameterCount, string TypeId);

    internal readonly record struct Edge(string ToKey, bool Guarded, bool Virtual, string Name, int ParameterCount, string TypeId);

    internal sealed class Node(string key, string source, string typeName, string typeNamespace, string methodName, int parameterCount, string typeId, bool hasBody, bool isPublic, string signature)
    {
        public string Key { get; } = key;

        public string Source { get; private set; } = source;

        internal void Retarget(string foldedName) => Source = foldedName;

        public string TypeName { get; } = typeName;

        public string TypeNamespace { get; } = typeNamespace;

        public string MethodName { get; } = methodName;

        public int ParameterCount { get; } = parameterCount;

        public string Signature { get; } = signature;

        public string TypeId { get; } = typeId;

        public bool HasBody { get; } = hasBody;

        public bool IsPublic { get; } = isPublic;

        public List<SeedOp> SeedOps { get; } = [];

        // The body calls StrategicMap.Random or StrategicMap.PortRandom. A guarded path holds
        // no synchronization, so this draw reaches the invalid branch outside a synchronized step.
        public bool SynchronizedDraw { get; set; }

        // The body reads StrategicMap.Synchronized, the check an allow entry can name.
        public bool ChecksSynchronization { get; set; }

        public List<Edge> Edges { get; } = [];

        public List<string> DelegateTargets { get; } = [];

        public List<string> FrameTargets { get; } = [];
    }

    internal sealed record TypeInfo(string Name, string Namespace, string BaseId, List<string> Interfaces);

    private sealed class AssemblyImage(string name, FileStream stream, PEReader reader, MetadataReader metadata)
    {
        public string Name { get; } = name;

        public FileStream Stream { get; } = stream;

        public PEReader Reader { get; } = reader;

        public MetadataReader Metadata { get; } = metadata;
    }

    // Two methods that fold to one name hide a picture draw when one gains an operation and the other loses one. The parameter count splits only those names.
    private static void Disambiguate(Dictionary<string, Node> nodes)
    {
        HashSet<string> colliding = [];
        Dictionary<string, string> identity = [];
        foreach (Node node in nodes.Values)
        {
            if (!HasGameOp(node) || IsGenerated(node))
            {
                continue;
            }

            string id = node.TypeNamespace + "\n" + node.TypeName + "\n" + node.MethodName + "\n" + node.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + node.Signature;
            if (!identity.TryGetValue(node.Source, out string? seen))
            {
                identity[node.Source] = id;
                continue;
            }

            if (!string.Equals(seen, id, comparisonType: StringComparison.Ordinal))
            {
                _ = colliding.Add(node.Source);
            }
        }

        if (colliding.Count == 0)
        {
            return;
        }

        foreach (Node node in nodes.Values)
        {
            if (!colliding.Contains(node.Source) || IsGenerated(node))
            {
                continue;
            }

            node.Retarget(node.Source + "(" + node.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")");
        }

        bool moved = true;
        while (moved)
        {
            moved = false;
            foreach (Node node in nodes.Values)
            {
                if (colliding.Contains(node.Source))
                {
                    continue;
                }

                foreach (Edge edge in node.Edges)
                {
                    if (!nodes.TryGetValue(edge.ToKey, out Node? target) || !colliding.Contains(target.Source) || !IsGenerated(target))
                    {
                        continue;
                    }

                    target.Retarget(node.Source);
                    moved = true;
                }
            }
        }
    }

    private static bool IsGenerated(Node node)
        => node.MethodName.StartsWith('<', comparisonType: StringComparison.Ordinal) || node.TypeName.StartsWith('<', comparisonType: StringComparison.Ordinal);

    private static bool HasGameOp(Node node)
    {
        foreach (SeedOp op in node.SeedOps)
        {
            if (op == SeedOp.Game)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The seed sites and the picture-entry walk over one product build.</summary>
    internal sealed class Model
    {
        private readonly Dictionary<string, Node> _nodes;
        private readonly Dictionary<string, TypeInfo> _types;
        private readonly IReadOnlyList<string> _rootKeys;

        internal Model(Dictionary<string, Node> nodes, Dictionary<string, TypeInfo> types, IReadOnlyList<string> sites, IReadOnlyDictionary<string, bool> gameSeed)
        {
            _nodes = nodes;
            _types = types;
            Sites = sites;
            GameSeed = gameSeed;
            GameOpCounts = CountOps(nodes, kind: SeedOp.Game);
            SynchronizedOpCounts = CountOps(nodes, kind: SeedOp.Synchronized);
            FoldCollisions = FindCollisions(nodes);
            _rootKeys = FindRoots(nodes, types);
            Roots = [.. _rootKeys.Select(key => nodes[key].Source).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        }

        public IReadOnlyList<string> Sites { get; }

        /// <summary>Folded method names that hold a game-seed operation other than <c>SoundRandom.Pick</c>.</summary>
        public IReadOnlyDictionary<string, bool> GameSeed { get; }

        /// <summary>Game-seed operations in each folded method, compiler-generated bodies included.</summary>
        public IReadOnlyDictionary<string, int> GameOpCounts { get; }

        /// <summary>PortRandom calls in each folded method. The switch lives inside PortRandom.</summary>
        public IReadOnlyDictionary<string, int> SynchronizedOpCounts { get; }

        /// <summary>
        /// Folded names whose game-seed bodies are different methods. A compiler-generated body of
        /// the same method is not a collision.
        /// </summary>
        public IReadOnlyList<string> FoldCollisions { get; }

        public IReadOnlyList<string> Roots { get; }

        /// <summary>Rule methods a picture or dialog root reaches without the seed guard.</summary>
        public IReadOnlyList<string> UnguardedReaches(IReadOnlySet<string> rules) => Walk(rules).Reached;

        /// <summary>One path for each unguarded reach, from the picture root to the rule method.</summary>
        public IReadOnlyList<string> UnguardedPaths(IReadOnlySet<string> rules) => Walk(rules).Paths;

        /// <summary>
        /// Methods with a synchronized-stream draw that a picture or dialog root reaches on any
        /// path, guarded or not. The seed guard restores both seeds and holds no synchronization,
        /// so a guarded reach still draws outside a synchronized step.
        /// </summary>
        public IReadOnlyList<string> SynchronizedReaches() => SynchronizedWalk().Reached;

        /// <summary>One path for each synchronized reach, from the picture root to the method.</summary>
        public IReadOnlyList<string> SynchronizedPaths() => SynchronizedWalk().Paths;

        /// <summary>True when a body of the folded method reads StrategicMap.Synchronized.</summary>
        public bool ChecksSynchronization(string source) => _nodes.Values.Any(node => node.Source == source && node.ChecksSynchronization);

        /// <summary>The path from one root to a synchronized method, or null when that root reaches no such method.</summary>
        public string? SynchronizedPathFrom(string root, string site)
        {
            (_, IReadOnlyList<string> paths) = SynchronizedWalk(root);
            string prefix = site + " :: " + root;
            return paths.FirstOrDefault(path => path.StartsWith(prefix, comparisonType: StringComparison.Ordinal));
        }

        // An explicit interface implementation carries the interface name in its metadata name,
        // so the method also sits under its simple name and the interface call finds it.
        private static void AddToBucket(Dictionary<string, List<Node>> byTypeAndName, Node node)
        {
            AddToBucket(byTypeAndName, node, methodName: node.MethodName);
            int lastDot = node.MethodName.LastIndexOf('.');
            if (lastDot > 0)
            {
                AddToBucket(byTypeAndName, node, methodName: node.MethodName[(lastDot + 1)..]);
            }
        }

        private static void AddToBucket(Dictionary<string, List<Node>> byTypeAndName, Node node, string methodName)
        {
            string bucket = node.TypeId + "\n" + methodName + "\n" + node.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!byTypeAndName.TryGetValue(bucket, out List<Node>? list))
            {
                byTypeAndName[bucket] = list = [];
            }

            list.Add(node);
        }

        private (IReadOnlyList<string> Reached, IReadOnlyList<string> Paths) SynchronizedWalk(string? root = null)
        {
            Dictionary<string, List<Node>> byTypeAndName = [];
            foreach (Node node in _nodes.Values)
            {
                AddToBucket(byTypeAndName, node);
            }

            Dictionary<string, List<string>> children = Children(_types);
            HashSet<string> reached = [];
            Dictionary<string, string> paths = [];
            HashSet<string> seen = [];
            Queue<(Node Node, string Path)> queue = new();
            foreach (string rootKey in _rootKeys)
            {
                Node node = _nodes[rootKey];
                if ((root is not null && node.Source != root) || !node.HasBody)
                {
                    continue;
                }

                queue.Enqueue((node, node.Source));
            }

            while (queue.Count > 0)
            {
                (Node node, string path) = queue.Dequeue();
                if (!seen.Add(node.Key))
                {
                    continue;
                }

                if (Refused(node))
                {
                    continue;
                }

                if (node.SynchronizedDraw && reached.Add(node.Source))
                {
                    paths[node.Source] = path;
                }

                foreach (Edge edge in node.Edges)
                {
                    if (!_nodes.TryGetValue(edge.ToKey, out Node? target))
                    {
                        continue;
                    }

                    queue.Enqueue((target, path + " > " + target.Source));
                    if (!edge.Virtual)
                    {
                        continue;
                    }

                    foreach (string typeId in Descendants(edge.TypeId, children, types: _types))
                    {
                        string bucket = typeId + "\n" + edge.Name + "\n" + edge.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (!byTypeAndName.TryGetValue(bucket, out List<Node>? overrides))
                        {
                            continue;
                        }

                        foreach (Node overridden in overrides)
                        {
                            queue.Enqueue((overridden, path + " >virt " + overridden.Source));
                        }
                    }
                }
            }

            return ([.. reached.Order(StringComparer.Ordinal)], [.. paths.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal).Select(pair => pair.Key + " :: " + pair.Value)]);
        }

        private (IReadOnlyList<string> Reached, IReadOnlyList<string> Paths) Walk(IReadOnlySet<string> rules)
        {
            Dictionary<string, List<Node>> byTypeAndName = [];
            foreach (Node node in _nodes.Values)
            {
                AddToBucket(byTypeAndName, node);
            }

            Dictionary<string, List<string>> children = Children(_types);
            HashSet<string> reached = [];
            Dictionary<string, string> paths = [];
            HashSet<(string Key, bool Guarded)> seen = [];
            Queue<(Node Node, bool Guarded, string Path)> queue = new();
            foreach (string rootKey in _rootKeys)
            {
                Node node = _nodes[rootKey];
                if (node.HasBody)
                {
                    queue.Enqueue((node, false, node.Source));
                }
            }

            while (queue.Count > 0)
            {
                (Node node, bool guarded, string path) = queue.Dequeue();
                if (!seen.Add((node.Key, guarded)))
                {
                    continue;
                }

                if (Refused(node))
                {
                    continue;
                }

                if (rules.Contains(node.Source) && GameSeed.ContainsKey(node.Source))
                {
                    if (!guarded && reached.Add(node.Source))
                    {
                        paths[node.Source] = path;
                    }

                    continue;
                }

                foreach (Edge edge in node.Edges)
                {
                    if (!_nodes.TryGetValue(edge.ToKey, out Node? target))
                    {
                        continue;
                    }

                    string step = path + " > " + target.Source;
                    queue.Enqueue((target, edge.Guarded || guarded, step));
                    if (!edge.Virtual)
                    {
                        continue;
                    }

                    foreach (string typeId in Descendants(edge.TypeId, children, types: _types))
                    {
                        string bucket = typeId + "\n" + edge.Name + "\n" + edge.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (!byTypeAndName.TryGetValue(bucket, out List<Node>? overrides))
                        {
                            continue;
                        }

                        foreach (Node overridden in overrides)
                        {
                            queue.Enqueue((overridden, edge.Guarded || guarded, path + " >virt " + overridden.Source));
                        }
                    }
                }
            }

            return ([.. reached.Order(StringComparer.Ordinal)], [.. paths.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal).Select(pair => pair.Key + " :: " + pair.Value)]);
        }

        private static IReadOnlyList<string> FindRoots(Dictionary<string, Node> nodes, Dictionary<string, TypeInfo> types)
        {
            HashSet<string> roots = [];
            HashSet<string> guarded = [.. nodes.Values.SelectMany(node => node.Edges).Where(edge => edge.Guarded).Select(edge => edge.ToKey)];
            foreach (Node node in nodes.Values)
            {
                foreach (string target in node.DelegateTargets)
                {
                    if (!guarded.Contains(target))
                    {
                        _ = roots.Add(target);
                    }
                }

                foreach (string target in node.FrameTargets)
                {
                    _ = roots.Add(target);
                }

                if (IsShowRoot(node, types) || IsDialogRoot(node) || IsDispatchRoot(node, types))
                {
                    _ = roots.Add(node.Key);
                }
            }

            return [.. roots.OrderBy(key => nodes[key].Source, comparer: StringComparer.Ordinal).ThenBy(key => key, comparer: StringComparer.Ordinal)];
        }

        private static bool IsDispatchRoot(Node node, Dictionary<string, TypeInfo> types)
            => node.TypeName == "MainForm" && node.TypeNamespace == "Aow.Platform"
                ? node.IsPublic
                : (IsUiNamespace(node.TypeNamespace) && node.MethodName == "Loaded")
                    || (DerivesFrom(node.TypeId, baseId: "Aow.Game.UI.Controls.UIComponent", types: types)
                        ? s_toolkitDispatch.Contains(node.MethodName)
                        : DerivesFrom(node.TypeId, baseId: "Aow.Game.World.Map.HexSpriteMapMouse", types: types) && s_mapDispatch.Contains(node.MethodName));

        private static bool DerivesFrom(string typeId, string baseId, Dictionary<string, TypeInfo> types)
        {
            HashSet<string> seen = [];
            string current = typeId;
            while (seen.Add(current) && types.TryGetValue(current, out TypeInfo? info))
            {
                if (current == baseId)
                {
                    return true;
                }

                current = info.BaseId;
            }

            return false;
        }

        private static bool IsShowRoot(Node node, Dictionary<string, TypeInfo> types)
        {
            if (!s_showFamily.Contains(node.MethodName) || !types.TryGetValue(node.TypeId, out TypeInfo? info))
            {
                return false;
            }

            bool sprite = info.Name.Contains("Sprite", comparisonType: StringComparison.Ordinal)
                || info.Name.Contains("Hex", comparisonType: StringComparison.Ordinal)
                || info.Name.Contains("Animation", comparisonType: StringComparison.Ordinal)
                || info.Namespace.Contains(".Draw", comparisonType: StringComparison.Ordinal)
                || info.Namespace.Contains(".Hexes", comparisonType: StringComparison.Ordinal)
                || info.Namespace.Contains(".Animations", comparisonType: StringComparison.Ordinal);
            return sprite;
        }

        private static bool IsDialogRoot(Node node)
            => node.IsPublic
                && node.TypeNamespace == "Aow.Game.UI.Dialogs"
                && node.MethodName.StartsWith("Show", comparisonType: StringComparison.Ordinal)
                && !node.MethodName.StartsWith('<', comparisonType: StringComparison.Ordinal);

        private static bool Refused(Node node)
            => (node.MethodName == "NewFrame" && node.TypeName is "GameMap" or "StrategicMap" or "CombatMap" or "PlayerControl")
                || (node.MethodName == "Process" && node.TypeName is "AIExecutor" or "TokenManager");

        private static Dictionary<string, int> CountOps(Dictionary<string, Node> nodes, SeedOp kind)
        {
            Dictionary<string, int> counts = [];
            foreach (Node node in nodes.Values)
            {
                int matches = 0;
                foreach (SeedOp op in node.SeedOps)
                {
                    if (op == kind)
                    {
                        matches += 1;
                    }
                }

                if (matches == 0)
                {
                    continue;
                }

                counts[node.Source] = counts.GetValueOrDefault(node.Source) + matches;
            }

            return counts;
        }

        private static List<string> FindCollisions(Dictionary<string, Node> nodes)
        {
            Dictionary<string, string> identity = [];
            List<string> collisions = [];
            foreach (Node node in nodes.Values)
            {
                bool game = false;
                foreach (SeedOp op in node.SeedOps)
                {
                    if (op == SeedOp.Game)
                    {
                        game = true;
                        break;
                    }
                }

                if (!game || node.MethodName.StartsWith('<', comparisonType: StringComparison.Ordinal) || node.TypeName.StartsWith('<', comparisonType: StringComparison.Ordinal))
                {
                    continue;
                }

                string id = node.TypeNamespace + "\n" + node.TypeName + "\n" + node.MethodName + "\n" + node.ParameterCount.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n" + node.Signature;
                if (!identity.TryGetValue(node.Source, out string? seen))
                {
                    identity[node.Source] = id;
                    continue;
                }

                if (!string.Equals(seen, id, comparisonType: StringComparison.Ordinal))
                {
                    collisions.Add(node.Source);
                }
            }

            collisions.Sort(StringComparer.Ordinal);
            return collisions;
        }

        private static Dictionary<string, List<string>> Children(Dictionary<string, TypeInfo> types)
        {
            Dictionary<string, List<string>> children = [];
            foreach ((string typeId, TypeInfo info) in types)
            {
                if (info.BaseId.Length != 0)
                {
                    Add(children, parent: info.BaseId, child: typeId);
                }

                foreach (string interfaceId in info.Interfaces)
                {
                    Add(children, parent: interfaceId, child: typeId);
                }
            }

            return children;
        }

        private static void Add(Dictionary<string, List<string>> children, string parent, string child)
        {
            if (!children.TryGetValue(parent, out List<string>? list))
            {
                children[parent] = list = [];
            }

            list.Add(child);
        }

        private static IEnumerable<string> Descendants(string typeId, Dictionary<string, List<string>> children, Dictionary<string, TypeInfo> types)
        {
            if (typeId.Length == 0)
            {
                yield break;
            }

            HashSet<string> seen = [];
            Queue<string> queue = new();
            queue.Enqueue(typeId);
            while (queue.Count > 0)
            {
                string next = queue.Dequeue();
                if (!seen.Add(next))
                {
                    continue;
                }

                if (types.ContainsKey(next))
                {
                    yield return next;
                }

                if (!children.TryGetValue(next, out List<string>? list))
                {
                    continue;
                }

                foreach (string child in list)
                {
                    queue.Enqueue(child);
                }
            }
        }
    }
}
