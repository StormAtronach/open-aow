using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Aow.Analyzers.Tests;

public sealed class IdentityHashTests
{
    private const string Types = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Runtime.CompilerServices;

        public class Troop;
        public sealed class Valued
        {
            public override int GetHashCode() => 1;
            public override bool Equals(object? other) => other is Valued;
        }
        public sealed record Order(int Id);
        public readonly record struct Pair(int Id, Troop Troop);
        public readonly record struct Point(int X, int Y);
        public readonly struct Holder(Troop troop)
        {
            public Troop Troop { get; } = troop;
        }
        public enum Kind { A, B }
        public readonly struct Thrower(int id)
        {
            public int Id { get; } = id;
            public override int GetHashCode() => throw new NotSupportedException("Thrower does not support identity hashing.");
            public override bool Equals(object? obj) => obj is Thrower other && other.Id == Id;
        }
        public sealed class BlockThrower
        {
            public override int GetHashCode()
            {
                throw new NotSupportedException("BlockThrower does not support identity hashing.");
            }
        }
        public sealed class ByIdComparer : IEqualityComparer<Troop>
        {
            public bool Equals(Troop? x, Troop? y) => ReferenceEquals(x, y);
            public int GetHashCode(Troop obj) => 0;
        }

        """;

    private static async Task<ImmutableArray<Diagnostic>> ReportedAsync(string body, string? allowList = null)
        => await Harness.DiagnosticsAsync(Types + body, analyzer: new IdentityHashAnalyzer(), allowList: allowList, allowListFile: IdentityHashRules.AllowListFileName);

    private static string[] Keys(ImmutableArray<Diagnostic> diagnostics)
        => [.. diagnostics.Where(diagnostic => diagnostic.Descriptor == IdentityHashAnalyzer.Rule).Select(diagnostic => diagnostic.Properties[IdentityHashAnalyzer.KeyProperty]!)];

    [Theory]
    [InlineData("new Dictionary<Troop, int>()", "Troop")]
    [InlineData("new HashSet<Type>()", "System.Type")]
    [InlineData("new Dictionary<(Type, string), int>()", "(System.Type, string)")]
    [InlineData("new HashSet<object>()", "object")]
    [InlineData("new HashSet<IDisposable>()", "System.IDisposable")]
    [InlineData("new HashSet<int[]>()", "int[]")]
    [InlineData("new HashSet<Action>()", "System.Action")]
    [InlineData("new HashSet<Order>()", "Order")]
    [InlineData("new HashSet<Pair>()", "Pair")]
    [InlineData("new HashSet<Holder>()", "Holder")]
    [InlineData("new HashSet<KeyValuePair<int, Troop>>()", "System.Collections.Generic.KeyValuePair<int, Troop>")]
    [InlineData("new ConditionalWeakTable<Troop, object>()", "Troop")]
    [InlineData("new ConditionalWeakTable<string, object>()", "string")]
    [InlineData("new System.Collections.Hashtable()", "object")]
    [InlineData("new System.Collections.Concurrent.ConcurrentDictionary<Troop, int>()", "Troop")]
    [InlineData("new HashSet<Troop>(ReferenceEqualityComparer.Instance)", "Troop")]
    [InlineData("new HashSet<string>(ReferenceEqualityComparer.Instance)", "string")]
    public async Task TableKeyedByIdentityIsReported(string creation, string key)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make() => {{creation}};
            }
            """);
        Assert.Equal([key], Keys(diagnostics));
        Assert.Equal("M:Sample.Make~System.Object", diagnostics[0].Properties[IdentityHashAnalyzer.MemberProperty]);
        Assert.Equal(nameof(IdentityHashUse.Table), diagnostics[0].Properties[IdentityHashAnalyzer.UseProperty]);
    }

    [Theory]
    [InlineData("new Dictionary<string, Troop>()")]
    [InlineData("new HashSet<int>()")]
    [InlineData("new HashSet<Kind>()")]
    [InlineData("new HashSet<Valued>()")]
    [InlineData("new HashSet<Point>()")]
    [InlineData("new HashSet<(int, string)>()")]
    [InlineData("new HashSet<Kind?>()")]
    [InlineData("new HashSet<Troop>(new ByIdComparer())")]
    [InlineData("new HashSet<Troop>(comparer: new ByIdComparer())")]
    [InlineData("new List<Troop>()")]
    [InlineData("new SortedDictionary<int, Troop>()")]
    public async Task TableKeyedByValueIsNotReported(string creation)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make() => {{creation}};
            }
            """);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task CollectionExpressionAndTargetTypedCreationAreReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Sample
            {
                private readonly Dictionary<Type, int> _byType = [];
                private readonly HashSet<Troop> _seen = new();
            }
            """);
        Assert.Equal(["System.Type", "Troop"], Keys(diagnostics));
        Assert.Equal("F:Sample._byType", diagnostics[0].Properties[IdentityHashAnalyzer.MemberProperty]);
    }

    [Fact]
    public async Task DerivedTableIsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Troops : Dictionary<Troop, int>;
            public static class Sample
            {
                public static Troops Make() => new();
            }
            """);
        Assert.Equal(["Troop"], Keys(diagnostics));
    }

    [Theory]
    [InlineData("troops.Distinct()")]
    [InlineData("troops.GroupBy(troop => troop)")]
    [InlineData("troops.ToHashSet()")]
    [InlineData("troops.ToDictionary(troop => troop)")]
    [InlineData("troops.ToLookup(troop => troop)")]
    [InlineData("troops.Union(troops)")]
    [InlineData("troops.Except(troops)")]
    [InlineData("troops.Join(troops, outerKeySelector: a => a, innerKeySelector: b => b, resultSelector: (a, b) => a)")]
    [InlineData("from a in troops join b in troops on a equals b select a")]
    [InlineData("from a in troops group a by a into g select g.Key")]
    [InlineData("troops.Select(troop => troop.GetType()).Distinct()")]
    [InlineData("troops.DistinctBy(troop => troop)")]
    [InlineData("troops.CountBy(troop => troop)")]
    public async Task HashingOperatorIsReported(string query)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make(IEnumerable<Troop> troops) => {{query}};
            }
            """);
        Diagnostic diagnostic = Assert.Single(diagnostics);
        Assert.Equal(nameof(IdentityHashUse.Operator), diagnostic.Properties[IdentityHashAnalyzer.UseProperty]);
    }

    [Theory]
    [InlineData("troops.Select(troop => 1).Distinct()")]
    [InlineData("troops.GroupBy(troop => troop.GetType().Name)")]
    [InlineData("troops.Distinct(new ByIdComparer())")]
    [InlineData("troops.OrderBy(troop => 1)")]
    [InlineData("troops.Contains(null)")]
    [InlineData("troops.ToList()")]
    public async Task ValueOperatorIsNotReported(string query)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make(IEnumerable<Troop> troops) => {{query}};
            }
            """);
        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("troop.GetHashCode()", "Troop")]
    [InlineData("RuntimeHelpers.GetHashCode(troop)", "Troop")]
    [InlineData("RuntimeHelpers.GetHashCode(1)", "int")]
    [InlineData("HashCode.Combine(1, troop)", "Troop")]
    [InlineData("HashCode.Combine(troop.GetType(), 1)", "System.Type")]
    [InlineData("EqualityComparer<Troop>.Default.GetHashCode(troop)", "Troop")]
    [InlineData("ReferenceEqualityComparer.Instance.GetHashCode(troop)", "Troop")]
    [InlineData("new Pair(1, troop).GetHashCode()", "Pair")]
    public async Task HashCallIsReported(string call, string key)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static int Make(Troop troop) => {{call}};
            }
            """);
        Assert.Equal([key], Keys(diagnostics));
        Assert.Equal(nameof(IdentityHashUse.Call), diagnostics[0].Properties[IdentityHashAnalyzer.UseProperty]);
    }

    [Theory]
    [InlineData("\"name\".GetHashCode()")]
    [InlineData("new Point(1, 2).GetHashCode()")]
    [InlineData("HashCode.Combine(1, \"name\")")]
    [InlineData("new Valued().GetHashCode()")]
    public async Task ValueHashCallIsNotReported(string call)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static int Make() => {{call}};
            }
            """);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task BaseHashOfObjectIsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Sample
            {
                public override int GetHashCode() => base.GetHashCode();
                public override bool Equals(object? other) => ReferenceEquals(this, other);
            }
            """);
        Assert.Equal(["object"], Keys(diagnostics));
    }

    [Fact]
    public async Task TypeParameterKeyIsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Table<TKey>
            {
                private readonly Dictionary<TKey, int> _entries = [];
            }
            """);
        Assert.Equal(["TKey"], Keys(diagnostics));
    }

    [Fact]
    public async Task EnumTypeParameterKeyIsNotReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Table<TKind> where TKind : struct, Enum
            {
                private readonly Dictionary<TKind, int> _entries = [];
            }
            """);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task HashKeyParameterMovesTheCheckToTheTypeArgument()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            [AttributeUsage(AttributeTargets.GenericParameter)]
            public sealed class HashKeyAttribute : Attribute;
            public sealed class Table<[HashKey] TKey>
            {
                private readonly Dictionary<TKey, int> _entries = [];
                public static Table<TKey> Copy(Table<TKey> table) => new();
            }
            public static class Tables
            {
                public static void Add<[HashKey] TKey>(Dictionary<TKey, int> table, TKey key) => table[key] = 1;
            }
            public static class Sample
            {
                public static object ByName() => new Table<string>();
                public static object ByTroop() => new Table<Troop>();
                public static void AddTroop(Troop troop) => Tables.Add(null!, key: troop);
                public static void AddName() => Tables.Add(null!, key: "name");
            }
            """);
        Assert.Equal(["Troop", "Troop"], Keys(diagnostics));
        Assert.Equal(["M:Sample.ByTroop~System.Object", "M:Sample.AddTroop(Troop)"], (string[])[.. diagnostics.Select(diagnostic => diagnostic.Properties[IdentityHashAnalyzer.MemberProperty]!)]);
    }

    [Theory]
    [InlineData("System.Collections.Immutable.ImmutableHashSet.CreateBuilder<Troop>()")]
    [InlineData("System.Collections.Immutable.ImmutableDictionary.CreateBuilder<Troop, int>()")]
    [InlineData("Activator.CreateInstance<Dictionary<Troop, int>>()")]
    [InlineData("Activator.CreateInstance(typeof(HashSet<Troop>))")]
    public async Task TableCreatedWithoutACreationIsReported(string creation)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object? Make() => {{creation}};
            }
            """);
        Assert.Equal(["Troop"], Keys(diagnostics));
    }

    [Fact]
    public async Task UseOfATableCreatedElsewhereIsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public static class Sample
            {
                public static void Add(Dictionary<Troop, int> table, Troop troop) => table.Add(troop, 1);
                public static int Read(Dictionary<Troop, int> table, Troop troop) => table[troop];
                public static int Lookup(Dictionary<Troop, int> table, Troop troop) => table.GetValueOrDefault(troop);
                public static int ByName(Dictionary<string, int> table) => table["name"];
            }
            """);
        Assert.Equal(["Troop", "Troop", "Troop"], Keys(diagnostics));
    }

    [Fact]
    public async Task DerivedHashKeyTypeIsCheckedAtItsCreationAndItsIndexer()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            [AttributeUsage(AttributeTargets.GenericParameter)]
            public sealed class HashKeyAttribute : Attribute;
            public class Table<[HashKey] TKey>
            {
                public int this[TKey key] => 0;
            }
            public sealed class TroopTable : Table<Troop>;
            public static class Sample
            {
                public static object Make() => new TroopTable();
                public static int Read(TroopTable table, Troop troop) => table[troop];
            }
            """);
        Assert.Equal(["Troop", "Troop"], Keys(diagnostics));
    }

    [Theory]
    [InlineData("IEqualityComparer<Troop> comparer")]
    [InlineData("EqualityComparer<Troop> comparer")]
    public async Task ComparerOfUnknownShapeIsReported(string parameter)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make({{parameter}}) => new HashSet<Troop>(comparer);
            }
            """);
        Assert.Equal(["Troop"], Keys(diagnostics));
    }

    [Theory]
    [InlineData("new HashSet<string>(StringComparer.OrdinalIgnoreCase)")]
    [InlineData("new HashSet<Troop>(new ByIdComparer())")]
    public async Task ComparerOfKnownShapeIsNotReported(string creation)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make() => {{creation}};
            }
            """);
        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task DefaultComparerLeavesTheKeysHash()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public static class Sample
            {
                public static object Make() => new HashSet<Troop>(EqualityComparer<Troop>.Default);
            }
            """);
        Assert.Equal(["Troop"], Keys(diagnostics));
    }

    [Theory]
    [InlineData("new HashSet<Thrower>()", "Thrower")]
    [InlineData("new Dictionary<BlockThrower, int>()", "BlockThrower")]
    [InlineData("new Dictionary<(int, Thrower), int>()", "(int, Thrower)")]
    [InlineData("new Thrower(1).GetHashCode()", "Thrower")]
    public async Task KeyWhoseHashThrowsIsReported(string expression, string key)
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync($$"""
            public static class Sample
            {
                public static object Make() => {{expression}};
            }
            """);
        Assert.Equal([key], Keys(diagnostics));
    }

    [Fact]
    public async Task AllowListedSiteIsNotReportedAndItsLineIsInTheMessage()
    {
        ImmutableArray<Diagnostic> reported = await ReportedAsync("""
            public sealed class Sample
            {
                private readonly Dictionary<Type, int> _byType = [];
            }
            """);
        Assert.Contains("'F:Sample._byType,System.Type,'", Assert.Single(reported).GetMessage(), comparisonType: StringComparison.Ordinal);
        ImmutableArray<Diagnostic> allowed = await ReportedAsync("""
            public sealed class Sample
            {
                private readonly Dictionary<Type, int> _byType = [];
            }
            """, allowList: "member,key,reason\nF:Sample._byType,System.Type,off the game thread\n");
        Assert.Empty(allowed);
    }

    [Fact]
    public async Task StaleAndMalformedLinesAreReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await ReportedAsync("""
            public sealed class Sample
            {
                private readonly Dictionary<string, int> _byName = [];
            }
            """, allowList: "member,key,reason\nF:Sample._byName,System.Type,gone\nF:Sample._byName,System.Type\nM:Other.Run,System.Type,not in this compilation\n");
        Assert.Equal(2, diagnostics.Length);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Descriptor == IdentityHashAnalyzer.StaleRule && diagnostic.GetMessage().Contains("F:Sample._byName,System.Type,gone", comparisonType: StringComparison.Ordinal));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Descriptor == IdentityHashAnalyzer.MalformedRule);
    }
}
