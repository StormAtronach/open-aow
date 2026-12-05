using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace Aow.Analyzers;

/// <summary>One kept identity hash: the member that takes it and the key whose hash it takes, as the allow list names them.</summary>
public readonly record struct IdentityHashSite(string Member, string Key);

/// <summary>An allow list entry with its reason and the line of the file that holds it.</summary>
public sealed record IdentityHashAllowEntry(IdentityHashSite Site, string Reason, Location Location);

/// <summary>A line of the allow list that names no kept hash, with its text and location.</summary>
public sealed record IdentityHashMalformedLine(string Line, Location Location);

/// <summary>What a reported operation does with the key.</summary>
public enum IdentityHashUse
{
    /// <summary>Creates a hashed collection (a dictionary, a set, a lookup, a weak table) keyed by the key.</summary>
    Table,

    /// <summary>Calls a LINQ operator that hashes the key (<c>Distinct</c>, <c>GroupBy</c>, <c>Join</c> and the like).</summary>
    Operator,

    /// <summary>Calls a hash function on the key (<c>GetHashCode</c>, <c>HashCode.Combine</c>, <c>RuntimeHelpers.GetHashCode</c>).</summary>
    Call,
}

/// <summary>
/// The rule of issue 417: the runtime takes an object's first identity hash from a sequence of
/// the thread that asks for it, so the value depends on the runtime, the thread and every hash
/// taken before. Game behavior reads the address stand-in (<c>ObjectAddress</c>), and product
/// code takes no identity hash. The rules below find the operations that can take one: a
/// hashed collection, a hashing LINQ operator or a hash call whose key's hash reaches
/// <c>RuntimeHelpers.GetHashCode</c>.
/// </summary>
public static class IdentityHashRules
{
    /// <summary>The name of the allow-list file the analyzer reads from the additional files.</summary>
    public const string AllowListFileName = "IdentityHashAllowList.csv";

    /// <summary>The header line of the allow list.</summary>
    public const string Header = "member,key,reason";

    // Hashed collections by metadata name, and the type argument that is the key. A key of -1
    // means the collection hashes object keys (the non-generic collections).
    private static readonly ImmutableDictionary<string, int> s_tables = ImmutableDictionary.CreateRange(
    [
        new KeyValuePair<string, int>("System.Collections.Generic.HashSet`1", 0),
        new KeyValuePair<string, int>("System.Collections.Generic.Dictionary`2", 0),
        new KeyValuePair<string, int>("System.Collections.Generic.OrderedDictionary`2", 0),
        new KeyValuePair<string, int>("System.Collections.Concurrent.ConcurrentDictionary`2", 0),
        new KeyValuePair<string, int>("System.Collections.Frozen.FrozenSet`1", 0),
        new KeyValuePair<string, int>("System.Collections.Frozen.FrozenDictionary`2", 0),
        new KeyValuePair<string, int>("System.Collections.Immutable.ImmutableHashSet`1", 0),
        new KeyValuePair<string, int>("System.Collections.Immutable.ImmutableDictionary`2", 0),
        new KeyValuePair<string, int>("System.Collections.Immutable.ImmutableHashSet`1+Builder", 0),
        new KeyValuePair<string, int>("System.Collections.Immutable.ImmutableDictionary`2+Builder", 0),
        new KeyValuePair<string, int>("System.Collections.ObjectModel.KeyedCollection`2", 0),
        new KeyValuePair<string, int>("System.Linq.ILookup`2", 0),
        new KeyValuePair<string, int>("System.Linq.Lookup`2", 0),
        new KeyValuePair<string, int>("System.Collections.Hashtable", -1),
        new KeyValuePair<string, int>("System.Collections.Specialized.HybridDictionary", -1),
        new KeyValuePair<string, int>("System.Collections.Specialized.OrderedDictionary", -1),
    ]);

    private const string WeakTable = "System.Runtime.CompilerServices.ConditionalWeakTable`2";

    // The LINQ operators that hash their elements or keys.
    private static readonly ImmutableHashSet<string> s_operators =
    [
        "Distinct", "DistinctBy", "Union", "UnionBy", "Intersect", "IntersectBy", "Except", "ExceptBy",
        "GroupBy", "GroupJoin", "Join", "LeftJoin", "RightJoin", "ToLookup", "ToDictionary", "ToHashSet",
        "CountBy", "AggregateBy", "ToFrozenSet", "ToFrozenDictionary", "ToImmutableHashSet", "ToImmutableDictionary",
    ];

    // Types whose GetHashCode override is an identity hash or reaches one: RuntimeType hashes
    // itself by identity, a reflection member does so for the common case, and a delegate hashes
    // its target and its type.
    private static readonly ImmutableHashSet<string> s_identityOverrides =
    [
        "System.Type", "System.Reflection.MemberInfo", "System.Reflection.MethodBase", "System.Reflection.MethodInfo",
        "System.Reflection.ConstructorInfo", "System.Reflection.FieldInfo", "System.Reflection.PropertyInfo",
        "System.Reflection.EventInfo", "System.Reflection.TypeInfo", "System.Delegate", "System.MulticastDelegate",
        "System.Reflection.Assembly", "System.Reflection.Module", "System.Reflection.ParameterInfo",
    ];

    /// <summary>
    /// The entries of every additional file named <see cref="AllowListFileName"/>, with the
    /// header and blank lines left out. A later line that repeats an entry is dropped.
    /// </summary>
    public static (ImmutableArray<IdentityHashAllowEntry> Entries, ImmutableArray<IdentityHashMalformedLine> Malformed) ParseAllowList(ImmutableArray<AdditionalText> files, CancellationToken cancellationToken)
    {
        ImmutableArray<IdentityHashAllowEntry>.Builder entries = ImmutableArray.CreateBuilder<IdentityHashAllowEntry>();
        ImmutableArray<IdentityHashMalformedLine>.Builder malformed = ImmutableArray.CreateBuilder<IdentityHashMalformedLine>();
        HashSet<IdentityHashSite> known = [];
        foreach (AdditionalText file in files)
        {
            if (!string.Equals(Path.GetFileName(file.Path), AllowListFileName, comparisonType: StringComparison.OrdinalIgnoreCase)
                || file.GetText(cancellationToken) is not SourceText text)
            {
                continue;
            }
            foreach (TextLine line in text.Lines)
            {
                string content = line.ToString().Trim();
                Location location = Location.Create(file.Path, textSpan: line.Span, lineSpan: text.Lines.GetLinePositionSpan(line.Span));
                if (content.Length == 0 || content == Header)
                {
                    continue;
                }
                if (EngineBoundaryRules.ParseLine(content) is not [string member, string key, string reason] || key.Length == 0 || reason.Trim().Length == 0)
                {
                    malformed.Add(new IdentityHashMalformedLine(content, location));
                    continue;
                }
                IdentityHashSite site = new(member, Key: key);
                if (known.Add(site))
                {
                    entries.Add(new IdentityHashAllowEntry(site, Reason: reason, Location: location));
                }
            }
        }
        return (entries.ToImmutable(), malformed.ToImmutable());
    }

    /// <summary>The start of an allow list line for a site, with a field quoted when it holds a comma or a quote.</summary>
    public static string FormatLine(IdentityHashSite site) => Quote(site.Member) + "," + Quote(site.Key) + ",";

    private static string Quote(string field)
        => field.Contains(',') || field.Contains('"') ? "\"" + field.Replace("\"", "\"\"", comparisonType: StringComparison.Ordinal) + "\"" : field;

    /// <summary>The name of a key type as the allow list writes it.</summary>
    public static string KeyName(ITypeSymbol key) => key.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);

    /// <summary>
    /// The key whose identity hash an operation can take, with the use, or null when the
    /// operation takes none: a hashed collection it creates, a hashing LINQ operator it calls or
    /// a hash function it calls.
    /// </summary>
    public static (ITypeSymbol Key, IdentityHashUse Use)? Classify(IOperation operation) => operation switch
    {
        IObjectCreationOperation creation => ClassifyCreation(creation.Type, arguments: creation.Arguments) ?? HashKeyArgument(creation.Type),
        ICollectionExpressionOperation collection => ClassifyCreation(collection.Type, arguments: default) ?? HashKeyArgument(collection.Type),
        IInvocationOperation invocation => ClassifyInvocation(invocation) ?? HashKeyArgument(invocation.TargetMethod) ?? ClassifyUse(Receiver(invocation)),
        IPropertyReferenceOperation property => ClassifyUse(property.Instance) ?? HashKeyArgument(property.Property.ContainingType),
        _ => null,
    };

    // The table an invocation works on: its instance, or the first argument of an extension method.
    private static IOperation? Receiver(IInvocationOperation invocation)
        => invocation.Instance ?? (invocation.TargetMethod.IsExtensionMethod && invocation.Arguments.Length > 0 ? invocation.Arguments[0].Value : null);

    // A member call or an indexer on a table keyed by an identity-hash key, wherever the table was
    // created: a parameter, a field filled elsewhere, or a value another assembly returned.
    private static (ITypeSymbol Key, IdentityHashUse Use)? ClassifyUse(IOperation? receiver)
    {
        while (receiver is IConversionOperation { IsImplicit: true } conversion)
        {
            receiver = conversion.Operand;
        }
        return receiver?.Type is INamedTypeSymbol type && Table(type) is (ITypeSymbol key, bool isWeak)
            && (isWeak || ReachesIdentityHash(key))
            ? (key, IdentityHashUse.Table)
            : null;
    }

    /// <summary>The name of the attribute that marks a type parameter as a hash key (issue 417).</summary>
    public const string HashKeyAttributeName = "HashKeyAttribute";

    /// <summary>
    /// Whether a type parameter carries the hash key attribute. A hashed site keyed by such a
    /// parameter passes, and every use of its type or method checks the type argument instead.
    /// </summary>
    public static bool IsHashKey(ITypeParameterSymbol parameter)
        => parameter.GetAttributes().Any(attribute => attribute.AttributeClass?.Name == HashKeyAttributeName);

    // A type argument that reaches an identity hash, given for a hash key type parameter of the
    // created type, of the called method or of a type that contains either.
    private static (ITypeSymbol Key, IdentityHashUse Use)? HashKeyArgument(ISymbol? symbol)
    {
        switch (symbol)
        {
            case IMethodSymbol method:
                IMethodSymbol unreduced = method.GetConstructedReducedFrom() ?? method;
                return HashKeyArgument(unreduced.TypeParameters, arguments: unreduced.TypeArguments) ?? HashKeyArgument(unreduced.ContainingType);
            case INamedTypeSymbol type:
                for (INamedTypeSymbol? baseType = type; baseType is not null; baseType = baseType.BaseType)
                {
                    for (INamedTypeSymbol? current = baseType; current is not null; current = current.ContainingType)
                    {
                        if (HashKeyArgument(current.TypeParameters, arguments: current.TypeArguments) is { } found)
                        {
                            return found;
                        }
                    }
                }
                return null;
            default:
                return null;
        }
    }

    private static (ITypeSymbol Key, IdentityHashUse Use)? HashKeyArgument(ImmutableArray<ITypeParameterSymbol> parameters, ImmutableArray<ITypeSymbol> arguments)
    {
        for (int i = 0; i < parameters.Length && i < arguments.Length; i++)
        {
            if (IsHashKey(parameters[i]) && !SymbolEqualityComparer.Default.Equals(parameters[i], arguments[i]) && ReachesIdentityHash(arguments[i]))
            {
                return (arguments[i], IdentityHashUse.Table);
            }
        }
        return null;
    }

    private static (ITypeSymbol Key, IdentityHashUse Use)? ClassifyCreation(ITypeSymbol? type, ImmutableArray<IArgumentOperation> arguments)
    {
        if (type is not INamedTypeSymbol named || Table(named) is not (ITypeSymbol key, bool isWeak))
        {
            return null;
        }
        if (isWeak)
        {
            return (key, IdentityHashUse.Table);
        }
        return Reaches(key, comparer: Comparer(arguments)) ? (key, IdentityHashUse.Table) : null;
    }

    private static (ITypeSymbol Key, IdentityHashUse Use)? ClassifyInvocation(IInvocationOperation invocation)
    {
        IMethodSymbol method = invocation.TargetMethod;
        string container = method.ContainingType?.OriginalDefinition.ToDisplayString() ?? "";
        if (container == "System.Activator" && method.Name == "CreateInstance")
        {
            ITypeSymbol? created = method.TypeArguments.FirstOrDefault()
                ?? invocation.Arguments.Select(argument => argument.Value).OfType<ITypeOfOperation>().FirstOrDefault()?.TypeOperand;
            if (created is INamedTypeSymbol createdTable && Table(createdTable) is (ITypeSymbol createdKey, bool createdWeak)
                && (createdWeak || ReachesIdentityHash(createdKey)))
            {
                return (createdKey, IdentityHashUse.Table);
            }
        }
        if (container == "System.Runtime.CompilerServices.RuntimeHelpers" && method.Name == "GetHashCode")
        {
            return (ArgumentType(invocation, index: 0), IdentityHashUse.Call);
        }
        if (container == "System.Collections.Generic.ReferenceEqualityComparer" && method.Name == "GetHashCode")
        {
            return (ArgumentType(invocation, index: 0), IdentityHashUse.Call);
        }
        if (container == "System.Collections.Generic.EqualityComparer<T>" && method.Name == "GetHashCode")
        {
            ITypeSymbol compared = method.ContainingType!.TypeArguments[0];
            return Reaches(compared, comparer: ComparerKind.Default) ? (compared, IdentityHashUse.Call) : null;
        }
        if (container == "System.HashCode" && method.Name is "Combine" or "Add")
        {
            ITypeSymbol? hashed = method.TypeArguments.FirstOrDefault(argument => Reaches(argument, comparer: ComparerKind.Default));
            return hashed is null || (method.Name == "Add" && Comparer(invocation.Arguments) is ComparerKind.Custom) ? null : (hashed, IdentityHashUse.Call);
        }
        if (method.Name == "GetHashCode" && method.Parameters.IsEmpty && !method.IsStatic && invocation.Instance is IOperation instance
            && instance.Type is ITypeSymbol receiver && Reaches(receiver, comparer: ComparerKind.Default))
        {
            return (receiver, IdentityHashUse.Call);
        }
        if (method.ContainingType?.ContainingNamespace?.ToDisplayString() is "System.Linq" or "System.Collections.Frozen" or "System.Collections.Immutable"
            && s_operators.Contains(method.Name))
        {
            ITypeSymbol? key = OperatorKey(method.GetConstructedReducedFrom() ?? method);
            return key is not null && Reaches(key, comparer: Comparer(invocation.Arguments)) ? (key, IdentityHashUse.Operator) : null;
        }
        return !IsProduct(method) && invocation.Type is INamedTypeSymbol returned && Table(returned) is (ITypeSymbol tableKey, bool isWeak)
            && (isWeak || Reaches(tableKey, comparer: Comparer(invocation.Arguments)))
            ? (tableKey, IdentityHashUse.Table)
            : null;
    }

    private static ITypeSymbol ArgumentType(IInvocationOperation invocation, int index)
    {
        IOperation? value = invocation.Arguments.Length > index ? invocation.Arguments[index].Value : null;
        while (value is IConversionOperation { IsImplicit: true } conversion)
        {
            value = conversion.Operand;
        }
        return value?.Type ?? invocation.TargetMethod.Parameters[index].Type;
    }

    // The key of a hashing operator: TKey where the operator has one, the element type otherwise.
    private static ITypeSymbol? OperatorKey(IMethodSymbol method)
    {
        for (int i = 0; i < method.TypeParameters.Length; i++)
        {
            if (method.TypeParameters[i].Name == "TKey")
            {
                return method.TypeArguments[i];
            }
        }
        return method.TypeArguments.FirstOrDefault();
    }

    private static bool IsProduct(IMethodSymbol method)
    {
        string? name = method.ContainingAssembly?.Name;
        return method.DeclaringSyntaxReferences.Length > 0 || name == "Aow" || (name?.StartsWith("Aow.", comparisonType: StringComparison.Ordinal) ?? false);
    }

    /// <summary>
    /// The key of a hashed collection type, walking its base types, and whether it is a weak
    /// table (which always hashes by identity). Null when the type is no hashed collection.
    /// </summary>
    public static (ITypeSymbol Key, bool IsWeak)? Table(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            string name = MetadataName(current.OriginalDefinition);
            if (name == WeakTable)
            {
                return (current.TypeArguments[0], true);
            }
            if (s_tables.TryGetValue(name, out int index))
            {
                return (index < 0 ? ObjectType(current) : TypeArgumentsOf(current)[index], false);
            }
        }
        foreach (INamedTypeSymbol implemented in type.AllInterfaces)
        {
            if (s_tables.TryGetValue(MetadataName(implemented.OriginalDefinition), out int index) && index >= 0)
            {
                return (implemented.TypeArguments[index], false);
            }
        }
        return type.TypeKind == TypeKind.Interface && s_tables.TryGetValue(MetadataName(type.OriginalDefinition), out int ownIndex) && ownIndex >= 0
            ? (type.TypeArguments[ownIndex], false)
            : null;
    }

    // A nested type of a generic table (an immutable builder) takes the type arguments of the table.
    private static ImmutableArray<ITypeSymbol> TypeArgumentsOf(INamedTypeSymbol type)
        => type.TypeArguments.IsEmpty && type.ContainingType is INamedTypeSymbol containing ? containing.TypeArguments : type.TypeArguments;

    private static ITypeSymbol ObjectType(INamedTypeSymbol type)
    {
        INamedTypeSymbol current = type;
        while (current.BaseType is INamedTypeSymbol baseType)
        {
            current = baseType;
        }
        return current;
    }

    private static string MetadataName(INamedTypeSymbol type)
    {
        string name = type.MetadataName;
        for (INamedTypeSymbol? containing = type.ContainingType; containing is not null; containing = containing.ContainingType)
        {
            name = containing.MetadataName + "+" + name;
        }
        string space = type.ContainingNamespace is { IsGlobalNamespace: false } containingNamespace ? containingNamespace.ToDisplayString() + "." : "";
        return space + name;
    }

    /// <summary>The comparer a call passes, by what its hash does.</summary>
    public enum ComparerKind
    {
        /// <summary>No comparer, a null one or the default comparer: the key's own hash.</summary>
        Default,

        /// <summary><c>ReferenceEqualityComparer</c>: the identity hash of the key.</summary>
        Identity,

        /// <summary>Any other comparer: its own hash, which the rule checks where it is written.</summary>
        Custom,
    }

    /// <summary>The comparer among the arguments of a call or a creation.</summary>
    public static ComparerKind Comparer(ImmutableArray<IArgumentOperation> arguments)
    {
        if (arguments.IsDefault)
        {
            return ComparerKind.Default;
        }
        foreach (IArgumentOperation argument in arguments)
        {
            if (argument.Parameter?.Type is not INamedTypeSymbol parameterType || !IsEqualityComparer(parameterType))
            {
                continue;
            }
            IOperation value = argument.Value;
            while (value is IConversionOperation conversion)
            {
                value = conversion.Operand;
            }
            if (argument.ArgumentKind == ArgumentKind.DefaultValue || value.ConstantValue is { HasValue: true, Value: null } || value is IDefaultValueOperation)
            {
                continue;
            }
            if (value.Type?.ToDisplayString() == "System.Collections.Generic.ReferenceEqualityComparer")
            {
                return ComparerKind.Identity;
            }
            if (value.Type is not INamedTypeSymbol comparerType
                || ((comparerType.TypeKind == TypeKind.Interface || comparerType.IsAbstract) && !IsStringComparer(comparerType)
                    && !(value is IPropertyReferenceOperation { Property.Name: "Default" } defaultComparer
                        && defaultComparer.Property.ContainingType?.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.EqualityComparer<T>")))
            {
                return ComparerKind.Identity;
            }
            if (value is IPropertyReferenceOperation { Property.Name: "Default" } property
                && property.Property.ContainingType?.OriginalDefinition.ToDisplayString() == "System.Collections.Generic.EqualityComparer<T>")
            {
                continue;
            }
            return ComparerKind.Custom;
        }
        return ComparerKind.Default;
    }

    private static bool IsStringComparer(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "System.StringComparer")
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsEqualityComparer(INamedTypeSymbol type)
        => type.OriginalDefinition.ToDisplayString() is "System.Collections.Generic.IEqualityComparer<T>" or "System.Collections.IEqualityComparer";

    private static bool Reaches(ITypeSymbol key, ComparerKind comparer) => comparer switch
    {
        ComparerKind.Identity => true,
        ComparerKind.Custom => false,
        ComparerKind.Default => ReachesIdentityHash(key),
        _ => true,
    };

    /// <summary>
    /// Whether the default hash of a type can reach <c>RuntimeHelpers.GetHashCode</c>: a class
    /// without a hash of its own, an interface, <c>object</c>, an array, a delegate, a
    /// <c>Type</c> or another reflection object, a record class (whose hash takes the
    /// <c>Type</c> of its <c>EqualityContract</c>), a type parameter, and a struct, a tuple or a
    /// record struct that holds one of these. A hand-written <c>GetHashCode</c> counts as a hash
    /// of its own: the rule checks the calls it makes where it is written.
    /// </summary>
    public static bool ReachesIdentityHash(ITypeSymbol type) => ReachesType(type, visiting: ImmutableHashSet.Create<ITypeSymbol>(SymbolEqualityComparer.Default));

    private static bool ReachesType(ITypeSymbol type, ImmutableHashSet<ITypeSymbol> visiting)
    {
        if (visiting.Contains(type))
        {
            return false;
        }
        visiting = visiting.Add(type);
        return type switch
        {
            ITypeParameterSymbol parameter => !IsHashKey(parameter) && !parameter.ConstraintTypes.Any(constraint => constraint.SpecialType == SpecialType.System_Enum),
            IPointerTypeSymbol or IFunctionPointerTypeSymbol => false,
            INamedTypeSymbol named => ReachesNamed(named, visiting: visiting),
            _ => true,
        };
    }

    private static bool ReachesNamed(INamedTypeSymbol type, ImmutableHashSet<ITypeSymbol> visiting)
    {
        if (type.SpecialType is SpecialType.System_String or SpecialType.System_Boolean or SpecialType.System_Char
            or SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16 or SpecialType.System_UInt16
            or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            or SpecialType.System_Single or SpecialType.System_Double or SpecialType.System_Decimal
            or SpecialType.System_IntPtr or SpecialType.System_UIntPtr or SpecialType.System_DateTime)
        {
            return false;
        }
        if (type.TypeKind == TypeKind.Enum)
        {
            return false;
        }
        if (type.TypeKind is TypeKind.Delegate or TypeKind.Interface or TypeKind.Error or TypeKind.Dynamic)
        {
            return true;
        }
        string definition = MetadataName(type.OriginalDefinition);
        if (definition is "System.Nullable`1" or "System.Collections.Generic.KeyValuePair`2"
            || definition.StartsWith("System.ValueTuple", comparisonType: StringComparison.Ordinal)
            || definition.StartsWith("System.Tuple`", comparisonType: StringComparison.Ordinal))
        {
            return type.TypeArguments.Any(argument => ReachesType(argument, visiting: visiting));
        }
        if (type.TypeKind == TypeKind.Struct)
        {
            return ReachesStruct(type, visiting: visiting);
        }
        // A class: the first type up the chain that declares GetHashCode decides.
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.SpecialType == SpecialType.System_Object)
            {
                return true;
            }
            if (s_identityOverrides.Contains(MetadataName(current.OriginalDefinition)))
            {
                return true;
            }
            if (DeclaredHash(current) is IMethodSymbol hash)
            {
                return (current.IsRecord && hash.IsImplicitlyDeclared) || OnlyThrows(hash);
            }
        }
        return true;
    }

    private static bool ReachesStruct(INamedTypeSymbol type, ImmutableHashSet<ITypeSymbol> visiting)
    {
        if (DeclaredHash(type) is IMethodSymbol hash && !(type.IsRecord && hash.IsImplicitlyDeclared))
        {
            return OnlyThrows(hash);
        }
        // ValueType.GetHashCode or a record struct's synthesized hash: the hashes of the fields.
        return type.GetMembers().OfType<IFieldSymbol>()
            .Where(field => !field.IsStatic && !field.IsConst)
            .Any(field => ReachesType(field.Type, visiting: visiting));
    }

    /// <summary>
    /// Whether a hand-written GetHashCode does nothing but throw, as the carriers of issue 417 do.
    /// A table keyed by such a type throws at its first hash, so the analyzer reports it at build
    /// time. The body is read from source, so a type of another assembly counts as a hash of its own.
    /// </summary>
    public static bool OnlyThrows(IMethodSymbol hash)
        => hash.DeclaringSyntaxReferences.Length > 0 && hash.DeclaringSyntaxReferences.All(reference => reference.GetSyntax() switch
        {
            Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax { ExpressionBody.Expression: Microsoft.CodeAnalysis.CSharp.Syntax.ThrowExpressionSyntax } => true,
            Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax { Body.Statements: [Microsoft.CodeAnalysis.CSharp.Syntax.ThrowStatementSyntax] } => true,
            _ => false,
        });

    private static IMethodSymbol? DeclaredHash(INamedTypeSymbol type)
        => type.GetMembers("GetHashCode").OfType<IMethodSymbol>().FirstOrDefault(method => method.IsOverride && method.Parameters.IsEmpty && !method.IsStatic);
}
