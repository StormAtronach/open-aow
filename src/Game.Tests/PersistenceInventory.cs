using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

namespace Aow.Game.Tests;

/// <summary>
/// One place that names a method allowed to reach the original image, and why.
/// </summary>
internal readonly record struct AllowedSite(string TypeName, string MethodName, string Reason);

/// <summary>A call to the original image from a method that is not an allowed site.</summary>
internal readonly record struct BackendReach(string Caller, string Target)
{
    public override string ToString() => $"{Caller} calls {Target}";
}

/// <summary>A public member that exposes a stored id, a storage width, a raw image or residue.</summary>
internal readonly record struct ExposedMember(string Owner, string Member, string Kind, string? UsedBy)
{
    public override string ToString()
        => UsedBy is null ? $"{Kind}: {Owner}.{Member}" : $"{Kind}: {Owner}.{Member} used by {UsedBy}";
}

/// <summary>
/// Reads the built assemblies. An own disk path fails when it calls <c>OriginalBackend</c>, or calls
/// <c>ImageTree</c> from outside the original codecs, unless the caller is an allowed site. The public
/// surface of <c>Aow.Formats.Tree</c> fails when it exposes a stored id, a storage width, raw image
/// bytes or residue. A grid width stays, because the type also has a height. The bit-list image keeps
/// its bit bytes, because the engine reads them.
/// </summary>
internal static class PersistenceInventory
{
    private const string OriginalBackendName = "Aow.Formats.Tree.OriginalBackend";
    private const string ImageTreeName = "Aow.Formats.Tree.ImageTree";
    private const string TreeNamespace = "Aow.Formats.Tree";

    internal static AllowedSite[] AllowedSites { get; } = [
        new("Aow.Formats.GameBoundary", MethodName: "ReadImageTree",
            Reason: "Import reads an original image the game already holds, such as a campaign map that is still an image, a preview or an imported file."),
        new("Aow.Formats.GameBoundary", MethodName: "WriteImage",
            Reason: "Export writes the original image of a map the image can carry. A map the image cannot carry is stored as the own document instead."),
        new("Aow.Formats.GameBoundary", MethodName: "WritePacket",
            Reason: "The packet adapter writes the legacy packet image. A value that image cannot carry is refused and the packet is not written."),
        new("Aow.Formats.GameBoundary", MethodName: "ProbeImage",
            Reason: "The campaign path probes the real original encoder and uses its bytes only when no refusal was recorded."),
        new("Aow.Formats.GameBoundary", MethodName: "ReadPacket",
            Reason: "The packet adapter reads the legacy packet image."),
        new("Aow.Formats.GameBoundary", MethodName: "WriteWrittenObject",
            Reason: "Original files stay original until milestone 10. This writes the game set files, the system hero and item libraries and the e-mail game index."),
        new("Aow.Formats.GameBoundary", MethodName: "ReadWrittenObject",
            Reason: "Original files stay original until milestone 10. This reads the game set files, the system hero and item libraries and the e-mail game index."),
        new("Aow.Engine.PersistSupport", MethodName: "BitListOverRead",
            Reason: "A bit-list load reads up to 3 bytes past the stored bits. This rebuilds those bytes from the members that follow and writes no file. Own documents still use the document backend."),
    ];

    private static readonly OperandType[] OneByte = new OperandType[256];
    private static readonly bool[] OneByteKnown = new bool[256];
    private static readonly OperandType[] TwoByte = new OperandType[256];
    private static readonly bool[] TwoByteKnown = new bool[256];

    static PersistenceInventory()
    {
        foreach (FieldInfo field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is not OpCode op)
            {
                continue;
            }

            if (op.Size == 1)
            {
                OneByte[op.Value & 0xFF] = op.OperandType;
                OneByteKnown[op.Value & 0xFF] = true;
            }
            else if (op.Size == 2)
            {
                TwoByte[op.Value & 0xFF] = op.OperandType;
                TwoByteKnown[op.Value & 0xFF] = true;
            }
        }
    }

    internal static IReadOnlyList<BackendReach> BackendReaches(params Assembly[] assemblies)
        => Collect(assemblies, only: null).Reaches;

    internal static IReadOnlyList<BackendReach> BackendReaches(Type only)
        => Collect([only.Assembly], only).Reaches;

    internal static IReadOnlyList<ExposedMember> ExposedMembers(params Assembly[] assemblies)
    {
        List<ExposedMember> found = [];
        foreach (Assembly assembly in assemblies)
        {
            if (assembly.GetName().Name is "Aow.Formats")
            {
                foreach (Type type in Types(assembly))
                {
                    if (type.Namespace != TreeNamespace || !type.IsVisible)
                    {
                        continue;
                    }

                    found.AddRange(Declared(type));
                }
            }
        }
        found.AddRange(Collect(assemblies, only: null).Uses);
        found.Sort(CompareExposed);
        return found;
    }

    internal static IReadOnlyList<ExposedMember> ExposedMembers(Type type)
    {
        List<ExposedMember> found = Declared(type);
        found.Sort(CompareExposed);
        return found;
    }

    private readonly record struct Collected(IReadOnlyList<BackendReach> Reaches, IReadOnlyList<ExposedMember> Uses);

    private static Collected Collect(Assembly[] assemblies, Type? only)
    {
        List<BackendReach> reaches = [];
        List<ExposedMember> uses = [];
        foreach (Assembly assembly in assemblies)
        {
            bool usesCount = assembly.GetName().Name is "Aow.Game" or "Aow.Engine";
            foreach (Type type in Types(assembly))
            {
                foreach (MethodBase method in Methods(type))
                {
                    if (!InScope(method.DeclaringType, only))
                    {
                        continue;
                    }

                    (string? callerType, string? callerMethod) = Logical(method);
                    string caller = $"{callerType}.{callerMethod}";
                    Walk(method, (target, token) =>
                    {
                        if (target is null)
                        {
                            reaches.Add(new BackendReach(caller, Target: $"unresolved method token 0x{token:X8}"));
                            return;
                        }
                        Type? declaring = Definition(target.DeclaringType);
                        if (declaring is null)
                        {
                            return;
                        }

                        string declaringName = declaring.FullName ?? declaring.Name;
                        if (declaringName == OriginalBackendName)
                        {
                            if (callerType != OriginalBackendName && !Allowed(callerType, methodName: callerMethod))
                            {
                                reaches.Add(new BackendReach(caller, Target: $"{declaringName}.{target.Name}"));
                            }

                            return;
                        }
                        if (declaringName == ImageTreeName)
                        {
                            if (!IsImageImplementation(callerType) && !Allowed(callerType, methodName: callerMethod))
                            {
                                reaches.Add(new BackendReach(caller, Target: $"{declaringName}.{target.Name}"));
                            }

                            return;
                        }
                        if (!usesCount || declaring.Namespace != TreeNamespace)
                        {
                            return;
                        }

                        if (Exposure(target, declaring) is not { } hit)
                        {
                            return;
                        }

                        uses.Add(hit with { UsedBy = caller });
                    });
                }
            }
        }
        reaches.Sort(static (left, right) =>
        {
            int name = string.CompareOrdinal(left.Caller, right.Caller);
            return name != 0 ? name : string.CompareOrdinal(left.Target, right.Target);
        });
        uses.Sort(CompareExposed);
        return new Collected(reaches, uses);
    }

    private static List<ExposedMember> Declared(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        List<ExposedMember> found = [];
        string owner = type.FullName ?? type.Name;
        foreach (PropertyInfo property in type.GetProperties(flags))
        {
            if (Kind(property.Name, memberType: property.PropertyType, declaring: type) is { } kind)
            {
                found.Add(new ExposedMember(owner, Member: property.Name, kind, UsedBy: null));
            }
        }
        foreach (FieldInfo field in type.GetFields(flags))
        {
            if (field.IsSpecialName)
            {
                continue;
            }

            if (Kind(field.Name, memberType: field.FieldType, declaring: type) is { } kind)
            {
                found.Add(new ExposedMember(owner, Member: field.Name, kind, UsedBy: null));
            }
        }
        foreach (MethodInfo method in type.GetMethods(flags))
        {
            if (method.IsSpecialName)
            {
                continue;
            }

            if (IsStoredId(method.Name) && IsIntegral(method.ReturnType))
            {
                found.Add(new ExposedMember(owner, Member: method.Name, Kind: "stored id", UsedBy: null));
            }
        }
        return found;
    }

    private static ExposedMember? Exposure(MemberInfo member, Type declaring)
    {
        return member is MethodInfo method && TryProperty(method, out string name, out Type? type)
            ? Kind(name, memberType: type, declaring) is not { } propertyKind
                ? null
                : new ExposedMember(declaring.FullName ?? declaring.Name, Member: name, Kind: propertyKind, UsedBy: null)
            : member is FieldInfo field
            ? Kind(field.Name, memberType: field.FieldType, declaring) is not { } fieldKind
                ? null
                : new ExposedMember(declaring.FullName ?? declaring.Name, Member: field.Name, Kind: fieldKind, UsedBy: null)
            : member is not MethodBase plain || plain.IsSpecialName
            ? null
            : !IsStoredId(plain.Name)
            ? null
            : plain is not MethodInfo info || !IsIntegral(info.ReturnType)
            ? null
            : new ExposedMember(declaring.FullName ?? declaring.Name, Member: plain.Name, Kind: "stored id", UsedBy: null);
    }

    private static string? Kind(string name, Type memberType, Type declaring)
    {
        return IsStoredId(name) && IsIntegral(memberType)
            ? "stored id"
            : name == "Width" && IsIntegral(memberType) && !HasPublicHeight(declaring)
            ? "storage width"
            : name is "Image" or "Data" && IsRawBytes(memberType)
            ? "raw image"
            : name == "Mask" && IsIntegral(memberType) ? "raw image" : name is "Residue" or "Reserved" ? "residue" : null;
    }

    private static bool IsStoredId(string name) => name is "Id" or "PropertyId" or "ClassId" or "ReservedId";

    private static bool IsIntegral(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } under)
        {
            type = under;
        }

        return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
            || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);
    }

    private static bool IsRawBytes(Type type)
    {
        if (type == typeof(byte[]))
        {
            return true;
        }

        if (!type.IsGenericType)
        {
            return false;
        }

        Type definition = type.GetGenericTypeDefinition();
        return (definition == typeof(ReadOnlyMemory<>) || definition == typeof(Memory<>)) && type.GetGenericArguments()[0] == typeof(byte);
    }

    private static bool HasPublicHeight(Type type)
        => type.GetProperty("Height", bindingAttr: BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly) is not null
        || (type.BaseType is { } parent && parent != typeof(object) && parent != typeof(ValueType) && HasPublicHeight(parent));

    private static bool Allowed(string typeName, string methodName)
    {
        foreach (AllowedSite site in AllowedSites)
        {
            if (site.TypeName == typeName && site.MethodName == methodName)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsImageImplementation(string typeName)
        => typeName == ImageTreeName || typeName == OriginalBackendName
        || typeName.StartsWith("Aow.Formats.Original.", comparisonType: StringComparison.Ordinal);

    private static bool InScope(Type? declaring, Type? only)
    {
        if (only is null)
        {
            return true;
        }

        for (Type? type = declaring; type is not null; type = type.DeclaringType)
        {
            if (type == only)
            {
                return true;
            }
        }

        return false;
    }

    private static (string TypeName, string MethodName) Logical(MethodBase method)
    {
        Type type = method.DeclaringType ?? throw new InvalidOperationException("A method has no declaring type.");
        string name = method.Name;
        while (type.IsNested && type.Name.IndexOf('<') >= 0)
        {
            Match match = Regex.Match(type.Name, pattern: "<([^>]+)>");
            if (match.Success && match.Groups[1].Value.Length > 0)
            {
                name = match.Groups[1].Value;
            }

            if (type.DeclaringType is not { } outer)
            {
                break;
            }

            type = outer;
        }
        Match methodMatch = Regex.Match(name, pattern: "^<([^>]+)>");
        if (methodMatch.Success && methodMatch.Groups[1].Value.Length > 0)
        {
            name = methodMatch.Groups[1].Value;
        }

        return (type.FullName ?? type.Name, name);
    }

    private static Type? Definition(Type? type) => type is null ? null : type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    private static IEnumerable<MethodBase> Methods(Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (MethodInfo method in type.GetMethods(flags))
        {
            yield return method;
        }

        foreach (ConstructorInfo ctor in type.GetConstructors(flags))
        {
            yield return ctor;
        }

        if (type.TypeInitializer is { } initializer)
        {
            yield return initializer;
        }
    }

    private static Type[] Types(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException error)
        {
            string reason = string.Join("\n", values: error.LoaderExceptions.Select(item => item?.Message));
            throw new InvalidOperationException($"Loading types from {assembly.GetName().Name} failed.\n{reason}", innerException: error);
        }
    }

    private static void Walk(MethodBase method, Action<MemberInfo?, int> onMethod)
    {
        MethodBody? body;
        try
        {
            body = method.GetMethodBody();
        }
        catch (InvalidOperationException)
        {
            return;
        }
        if (body?.GetILAsByteArray() is not { Length: > 0 } il)
        {
            return;
        }

        Module module = method.Module;
        int index = 0;
        while (index < il.Length)
        {
            int code = il[index];
            bool wide = code == 0xFE;
            OperandType operand;
            int operandAt;
            if (wide)
            {
                if (index + 1 >= il.Length)
                {
                    Fail(method, offset: index);
                }

                code = il[index + 1];
                if (!TwoByteKnown[code])
                {
                    Fail(method, offset: index);
                }

                operand = TwoByte[code];
                operandAt = index + 2;
            }
            else
            {
                if (!OneByteKnown[code])
                {
                    Fail(method, offset: index);
                }

                operand = OneByte[code];
                operandAt = index + 1;
            }
            int size = OperandBytes(il, at: operandAt, operand, method);
            if (IsMethodOpcode(code, wide))
            {
                int token = ReadInt(il, at: operandAt, method);
                onMethod(ResolveMethod(module, token, caller: method), token);
            }
            else if (!wide && IsFieldOpcode(code))
            {
                int token = ReadInt(il, at: operandAt, method);
                onMethod(ResolveField(module, token, caller: method), token);
            }
            index = operandAt + size;
        }
    }

    private static bool IsMethodOpcode(int code, bool wide)
        => wide ? code is 0x06 or 0x07 : code is 0x28 or 0x6F or 0x27;

    private static bool IsFieldOpcode(int code) => code is 0x7B or 0x7C or 0x7D or 0x7E or 0x7F or 0x80;

    [SuppressMessage("Style", "IDE0072:Add missing cases", Justification = "OperandType.InlinePhi is obsolete and triggers CS0618 under warnings as errors.")]
    private static int OperandBytes(byte[] il, int at, OperandType operand, MethodBase method) => operand switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI or OperandType.InlineBrTarget or OperandType.InlineMethod or OperandType.InlineField
            or OperandType.InlineType or OperandType.InlineString or OperandType.InlineSig or OperandType.InlineTok
            or OperandType.ShortInlineR => 4,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => SwitchBytes(il, at, method),
        _ => throw new InvalidOperationException($"{Label(method)} has operand {operand}."),
    };

    private static int SwitchBytes(byte[] il, int at, MethodBase method)
    {
        int count = ReadInt(il, at, method);
        if (count < 0)
        {
            Fail(method, offset: at);
        }

        return checked(4 + (count * 4));
    }

    private static int ReadInt(byte[] il, int at, MethodBase method)
    {
        if (at < 0 || at + 4 > il.Length)
        {
            Fail(method, offset: at);
        }

        return BitConverter.ToInt32(il, startIndex: at);
    }

    private static MethodBase? ResolveMethod(Module module, int token, MethodBase caller)
    {
        Type[]? typeArgs = caller.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        Type[]? methodArgs = caller.IsGenericMethod ? caller.GetGenericArguments() : null;
        try
        {
            return module.ResolveMethod(token, genericTypeArguments: typeArgs, genericMethodArguments: methodArgs);
        }
        catch (Exception error) when (error is ArgumentException or TypeLoadException or FileNotFoundException or BadImageFormatException)
        {
            try
            {
                return module.ResolveMethod(token);
            }
            catch (Exception again) when (again is ArgumentException or TypeLoadException or FileNotFoundException or BadImageFormatException)
            {
                return null;
            }
        }
    }

    private static FieldInfo? ResolveField(Module module, int token, MethodBase caller)
    {
        Type[]? typeArgs = caller.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        Type[]? methodArgs = caller.IsGenericMethod ? caller.GetGenericArguments() : null;
        try
        {
            return module.ResolveField(token, genericTypeArguments: typeArgs, genericMethodArguments: methodArgs);
        }
        catch (Exception error) when (error is ArgumentException or TypeLoadException or FileNotFoundException or BadImageFormatException)
        {
            try
            {
                return module.ResolveField(token);
            }
            catch (Exception again) when (again is ArgumentException or TypeLoadException or FileNotFoundException or BadImageFormatException)
            {
                return null;
            }
        }
    }

    private static bool TryProperty(MethodInfo method, out string name, out Type type)
    {
        name = "";
        type = typeof(void);
        if (!method.IsSpecialName)
        {
            return false;
        }

        if (method.Name.StartsWith("get_", comparisonType: StringComparison.Ordinal) && method.Name.Length > 4)
        {
            name = method.Name[4..];
            type = method.ReturnType;
            return true;
        }
        if (method.Name.StartsWith("set_", comparisonType: StringComparison.Ordinal) && method.Name.Length > 4 && method.GetParameters() is { Length: > 0 } parameters)
        {
            name = method.Name[4..];
            type = parameters[^1].ParameterType;
            return true;
        }
        return false;
    }

    private static int CompareExposed(ExposedMember left, ExposedMember right)
    {
        int owner = string.CompareOrdinal(left.Owner, right.Owner);
        if (owner != 0)
        {
            return owner;
        }

        int member = string.CompareOrdinal(left.Member, right.Member);
        if (member != 0)
        {
            return member;
        }

        int kind = string.CompareOrdinal(left.Kind, right.Kind);
        return kind != 0 ? kind : string.CompareOrdinal(left.UsedBy, right.UsedBy);
    }

    private static void Fail(MethodBase method, int offset)
        => throw new InvalidOperationException($"{Label(method)} has an instruction the inventory cannot read at offset {offset}.");

    private static string Label(MethodBase method)
        => $"{method.DeclaringType?.FullName ?? method.Module.Name}.{method.Name}";
}
