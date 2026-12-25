using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 417: the runtime takes an object's first identity hash from a sequence of the thread
/// that asks for it, a value no game rule reads. A struct or a record whose
/// default or synthesized hash reaches an identity hash (through a field that holds a class
/// without a hash of its own, an interface, an array, a delegate or a <see cref="Type"/>, or
/// through the <c>EqualityContract</c> of a record class) throws from <c>GetHashCode</c>. The
/// test derives the carriers from the field graph of every product assembly, so a new carrier
/// fails it whether or not anyone names it.
/// </summary>
public sealed class IdentityHashCarrierTests
{
    private const string BanMarker = "does not support identity hashing";

    // The carriers that keep their hash, by full name, each with the reason it stays.
    private static readonly Dictionary<string, string> s_keeps = new(StringComparer.Ordinal)
    {
        // The open inline arrays of the engine. Every instantiation is over byte, sbyte or int, and
        // the AOW0004 analyzer reports a hashed use of a closed instantiation that reaches an identity hash.
        ["Aow.Engine.Buffers.Array3`1"] = "open inline array",
        ["Aow.Engine.Buffers.Array4`1"] = "open inline array",
        ["Aow.Engine.Buffers.Array5`1"] = "open inline array",
        ["Aow.Engine.Buffers.Array10`1"] = "open inline array",
        ["Aow.Engine.Buffers.Array16`1"] = "open inline array",
        ["Aow.Engine.Buffers.Array41`1"] = "open inline array",
    };

    /// <summary>
    /// Every product assembly, loaded: one for each project under src that is not a test project,
    /// named by its AssemblyName or its file name. A new product project joins the walk by itself,
    /// and one the tests cannot load fails the walk. Aow.Game holds the engine files too. The
    /// application of a phone is left out, because a desktop cannot load it.
    /// </summary>
    internal static IEnumerable<Assembly> ProductAssemblies() => ProductAssemblyNames().Select(Assembly.Load);

    internal static IReadOnlyList<string> ProductAssemblyNames()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !(File.Exists(Path.Combine(root.FullName, "Directory.Build.props")) && Directory.Exists(Path.Combine(root.FullName, "src"))))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        List<string> names = [];
        foreach (string project in Directory.EnumerateFiles(Path.Combine(root.FullName, "src"), searchPattern: "*.csproj", enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = true }).Where(path => Path.GetExtension(path) == ".csproj"))
        {
            string text = File.ReadAllText(project);
            if (Path.GetFileNameWithoutExtension(project).EndsWith(".Tests", comparisonType: StringComparison.Ordinal) || text.Contains("<IsTestProject>true</IsTestProject>", comparisonType: StringComparison.Ordinal)
                || Regex.IsMatch(text, pattern: "<TargetFramework>[^<]*-(ios|android)"))
            {
                continue;
            }

            Match assemblyName = Regex.Match(text, pattern: "<AssemblyName>([^<]+)</AssemblyName>");
            names.Add(assemblyName.Success ? assemblyName.Groups[1].Value : Path.GetFileNameWithoutExtension(project));
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    [Fact]
    public void TheWalkFindsEveryProductProject()
    {
        IReadOnlyList<string> names = ProductAssemblyNames();
        Assert.Equal(["Aow", "Aow.AppIcon", "Aow.Formats", "Aow.Game", "Aow.Graphics", "Aow.Headless", "Aow.IconTool", "Aow.Platform", "Aow.Rtl", "aowconv"], names);
        Assert.Equal(names.Count, ProductAssemblies().Count());
    }

    [Fact]
    public void EveryIdentityHashCarrierThrowsFromGetHashCode()
    {
        List<string> unbanned = [];
        HashSet<string> seen = [with(StringComparer.Ordinal)];
        foreach (Assembly assembly in ProductAssemblies())
        {
            foreach (Type type in LoadTypes(assembly))
            {
                if (!IsHashedValue(type) || IsBanned(type) || !OwnHashReachesIdentity(type))
                {
                    continue;
                }

                string name = type.FullName ?? type.Name;
                _ = seen.Add(name);
                if (!s_keeps.ContainsKey(name))
                {
                    unbanned.Add(name);
                }
            }
        }

        unbanned.Sort(StringComparer.Ordinal);
        Assert.True(unbanned.Count == 0, userMessage: "Carriers without the issue 417 throw: " + string.Join(separator: ", ", values: unbanned));
        string[] stale = [.. s_keeps.Keys.Where(name => !seen.Contains(name)).Order(StringComparer.Ordinal)];
        Assert.True(stale.Length == 0, userMessage: "Keeps that are no carrier: " + string.Join(separator: ", ", values: stale));
    }

    [Fact]
    public void TheFieldGraphFindsACarrierThatOverridesNothing()
    {
        Assert.True(OwnHashReachesIdentity(typeof(SampleCarrier)));
        Assert.True(OwnHashReachesIdentity(typeof(SampleRecord)));
        Assert.True(OwnHashReachesIdentity(typeof(SampleNested)));
        Assert.True(OwnHashReachesIdentity(typeof(SampleRecordClass)));
        Assert.False(OwnHashReachesIdentity(typeof(SampleValue)));
        Assert.False(OwnHashReachesIdentity(typeof(SampleRecordValue)));
        Assert.False(OwnHashReachesIdentity(typeof(SampleEnumCell<>)));
        Assert.False(IsBanned(typeof(SampleCarrier)));
        Assert.True(IsBanned(typeof(SampleBanned)));
        Assert.True(IsBanned(typeof(SampleDerivedRecord)));
    }

    // A struct (a ref struct too) or a record. Enums hash their value. The compiler's closure
    // structs are no values anyone hashes.
    private static bool IsHashedValue(Type type)
        => ((type.IsValueType && !type.IsEnum && !type.IsPrimitive) || IsRecordClass(type))
            && !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    private static bool IsRecordClass(Type type)
        => type.IsClass && type.GetProperty("EqualityContract", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic) is not null;

    // The type's own GetHashCode, or for a record class one up its record chain, carries the throw.
    private static bool IsBanned(Type type)
    {
        for (Type? current = type; current is not null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
        {
            MethodInfo? hashMethod = DeclaredHash(current);
            if (hashMethod is null)
            {
                continue;
            }

            if (BodyContains(current, method: hashMethod, marker: BanMarker))
            {
                return true;
            }

            // A synthesized record hash calls the hash of its base record, so the search goes on.
            if (!IsSynthesized(hashMethod))
            {
                return false;
            }
        }

        return false;
    }

    // Whether the type's own hash (declared, synthesized or ValueType's) reaches an identity hash.
    // A hand-written hash is its own: the AOW0004 analyzer checks the calls it makes.
    private static bool OwnHashReachesIdentity(Type type)
    {
        MethodInfo? hashMethod = DeclaredHash(type);
        return (hashMethod is null || IsSynthesized(hashMethod)) && (IsRecordClass(type) || FieldsReach(type, visiting: []));
    }

    private static bool FieldsReach(Type type, HashSet<Type> visiting)
    {
        if (!visiting.Add(type))
        {
            return false;
        }

        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (TypeReaches(field.FieldType, visiting: visiting))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the default hash of a field's type can reach an identity hash.
    private static bool TypeReaches(Type type, HashSet<Type> visiting)
    {
        if (type.IsByRef || type.IsPointer || type.IsFunctionPointer || type.IsPrimitive || type.IsEnum
            || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(Guid))
        {
            return false;
        }

        if (type.IsGenericParameter)
        {
            return !type.GetGenericParameterConstraints().Contains(typeof(Enum));
        }

        if (type.IsArray || type.IsInterface || type == typeof(object)
            || typeof(Delegate).IsAssignableFrom(type) || typeof(MemberInfo).IsAssignableFrom(type))
        {
            return true;
        }

        if (Nullable.GetUnderlyingType(type) is Type underlying)
        {
            return TypeReaches(underlying, visiting: visiting);
        }

        if (type.IsValueType)
        {
            MethodInfo? hashMethod = DeclaredHash(type);
            return (hashMethod is null || IsSynthesized(hashMethod) || IsValueTuple(type)) && FieldsReach(type, visiting: visiting);
        }

        for (Type? current = type; current is not null; current = current.BaseType)
        {
            if (current == typeof(object))
            {
                return true;
            }

            if (DeclaredHash(current) is MethodInfo hashMethod)
            {
                return IsSynthesized(hashMethod) && IsRecordClass(current);
            }
        }

        return true;
    }

    private static bool IsValueTuple(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition().FullName?.StartsWith("System.ValueTuple`", comparisonType: StringComparison.Ordinal) == true;

    private static MethodInfo? DeclaredHash(Type type)
        => type.GetMethod("GetHashCode", bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, types: Type.EmptyTypes);

    private static bool IsSynthesized(MethodInfo method) => method.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    private static IEnumerable<Type> LoadTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            Assert.Fail("Types of " + assembly.GetName().Name + " failed to load: " + string.Join(separator: "; ", values: exception.LoaderExceptions.Select(error => error?.Message)));
            return [];
        }
    }

    // Finds a string literal that contains the marker in the method's IL (ldstr).
    private static bool BodyContains(Type type, MethodInfo method, string marker)
    {
        byte[]? il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            return false;
        }

        for (int i = 0; i <= il.Length - 5; i++)
        {
            if (il[i] != 0x72)
            {
                continue;
            }

            int token = BitConverter.ToInt32(value: il, startIndex: i + 1);
            if ((token & 0xFF00_0000) != 0x7000_0000)
            {
                continue;
            }

            try
            {
                if (type.Module.ResolveString(token).Contains(value: marker, comparisonType: StringComparison.Ordinal))
                {
                    return true;
                }
            }
            catch (ArgumentException)
            {
            }
        }

        return false;
    }

    private readonly struct SampleCarrier(object held)
    {
        public object Held { get; } = held;
    }

    private readonly record struct SampleRecord(int Id, Action Run);

    private readonly struct SampleNested(SampleCarrier inner, int count)
    {
        public SampleCarrier Inner { get; } = inner;
        public int Count { get; } = count;
    }

    private sealed record SampleRecordClass(int Id);

    private readonly record struct SampleRecordValue(int Id, string Name, (int, long) Pair);

    private readonly record struct SampleEnumCell<T>(T Value, bool IsCovered) where T : struct, Enum;

    private readonly struct SampleValue(int id, DayOfWeek day)
    {
        public int Id { get; } = id;
        public DayOfWeek Day { get; } = day;
    }

    private readonly struct SampleBanned(object held)
    {
        public object Held { get; } = held;

        public override bool Equals(object? obj) => throw new NotSupportedException("SampleBanned does not support value equality on the game thread (issue 417).");

        public override int GetHashCode() => throw new NotSupportedException("SampleBanned does not support identity hashing on the game thread (issue 417).");
    }

    private abstract record SampleBaseRecord(int Id)
    {
        public override int GetHashCode() => throw new NotSupportedException("SampleBaseRecord does not support identity hashing on the game thread (issue 417).");
    }

    private sealed record SampleDerivedRecord(int Id, int Count) : SampleBaseRecord(Id);
}
