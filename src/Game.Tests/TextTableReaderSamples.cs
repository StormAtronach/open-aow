using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Aow.Game.Tests;

// Each supported reader accounts for its whole input with the full slot path, or the walk
// answers unknown. Each fact runs the guard over one holder and requires its exact failures.
public sealed partial class TextTableTests
{
    [Fact]
    public void EachReaderVisitsItsWholeInput()
        => AssertFailures(
            typeof(ReaderShapes.Cases),
            "Numbers is an unknown shape",
            "Words is an unknown shape",
            "Lookup is an unknown shape",
            "Wrapped is an unknown shape",
            "WrappedWords is an unknown shape",
            "Named[null].Key is empty",
            "Named[null][1] is empty",
            "Long.Rest is an unknown shape",
            "LongNumbers.Rest is an unknown shape",
            "Inline is an unknown shape",
            "InlineNumbers is an unknown shape");

    [Fact]
    public void OnlyRuntimeMetadataIsAClosedTypeValue()
        => AssertFailures(
            typeof(ReaderShapes.Metadata),
            "Captioned is an unknown shape",
            "Exact is an unknown shape",
            "Several[1] is an unknown shape",
            "Computed is an unknown shape");

    [Fact]
    public void DefaultStorageEndsNoScan()
        => AssertFailures(
            typeof(ReaderShapes.Defaults),
            "BadAfterNumbers is an unknown shape",
            "MissingTexts is default",
            "BadAfterTexts is an unknown shape",
            "Row.Texts is empty",
            "BadAfterRow is an unknown shape",
            "BoxedTexts is default",
            "BadAfterBoxedTexts is an unknown shape",
            "BadAfterBoxedNumbers is an unknown shape");

    [Fact]
    public void AFailingChildKeepsItsWholePath()
        => AssertFailures(
            typeof(ReaderShapes.Paths),
            "Nested[1] is an unknown shape",
            "Deep[1][0] is an unknown shape",
            "TextRow.Texts[1] is an unknown shape",
            "NumberRow.Numbers[1] is an unknown shape",
            "TextMap[\"key\"][1] is an unknown shape",
            "NumberMap[\"key\"][1] is an unknown shape",
            "Sets[encounter 0] is an unknown shape");

    // A getter runs only when the census has run it before. A property is read through its
    // backing field only when its getter is the generated load of that field.
    [Fact]
    public void AnUnprovedGetterIsUnknownAndNeverRuns()
    {
        AssertFailures(
            typeof(ReaderShapes.Accessors),
            "Transformed is an unknown shape",
            "Hidden is an unknown shape",
            "<Hidden>k__BackingField is an unknown shape",
            "Ordinary is an unknown shape",
            "LazyValue is an unknown shape",
            "<WriteOnly>k__BackingField is an unknown shape");
        Assert.Equal(0, ReaderShapes.Accessors.GetterCount);
    }

    [Fact]
    public void EachFixedReaderReadsBackItsStrings()
    {
        NameValueCollection named = new() { { "k", "v" }, { null, "hidden" }, { null, "" } };
        AssertReads(named, expected: ["", "hidden", "", "k", "v"]);
        Tuple<int, int, int, int, int, int, int, Tuple<string>> longTuple = new(1, 2, 3, 4, 5, 6, 7, rest: new Tuple<string>("last"));
        AssertReads(longTuple, expected: ["last"]);
        AssertReads((1, 2, 3, 4, 5, 6, 7, "eighth", "ninth"), expected: ["eighth", "ninth"]);
        AssertReads(new ReadOnlyCollection<string>(["shown"]), expected: ["shown"]);
        ReadOnlyDictionary<string, string> view = new(new Dictionary<string, string> { ["k"] = "v" });
        _ = view.Keys;
        _ = view.Values;
        AssertReads(view, expected: ["k", "v"]);

        // No reader visits these whole, so each answers unknown.
        Assert.Equal(TextVerdict.Unknown, Plan(ReaderShapes.Cases.Words.GetType(), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(ReaderShapes.Cases.Lookup.GetType(), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(ReaderShapes.Pair<string>), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(ReaderShapes.Pair<IEnumerable<int>>), asMember: true).Verdict);
        Assert.Equal(TextVerdict.None, Plan(typeof(ReaderShapes.Pair<int>), asMember: true).Verdict);
        Assert.True(IsClosed(typeof(ReaderShapes.Pair<int>)));
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(ReaderShapes.CaptionedType), asMember: true).Verdict);
        Assert.True(IsClosed(typeof(int).GetType()));
        Assert.False(IsClosed(typeof(Type)));
        Assert.False(IsClosed(typeof(Type[])));
    }

    private static void AssertFailures(Type holder, params string[] expected)
    {
        string prefix = holder.FullName + ".";
        string[] found = [.. Failures([holder], exemptions: s_emptyByDesign).Order(StringComparer.Ordinal)];
        string[] wanted = [.. expected.Select(failure => prefix + failure).Order(StringComparer.Ordinal)];
        Assert.Equal(wanted, found);
    }

#pragma warning disable CS0169, CS0649, IDE0044, IDE0051, IDE0052
    private static class ReaderShapes
    {
        internal sealed class CaptionedNumbers : List<int>
        {
            internal string[] Titles { get; } = ["caption", ""];
        }

        internal sealed class CaptionedWords : List<string>
        {
            internal string[] Titles { get; } = ["caption", ""];
        }

        internal sealed class CaptionedType() : TypeDelegator(typeof(int))
        {
            internal string[] Titles { get; } = ["caption", ""];
        }

        internal sealed class CaptionedTuple() : Tuple<string>("last")
        {
            internal string[] Titles { get; } = ["caption", ""];
        }

        internal sealed class CaptionedNumberTuple() : Tuple<int>(8)
        {
            internal string[] Titles { get; } = ["caption", ""];
        }

        [InlineArray(2)]
        internal struct Pair<T>
        {
            private T _element;
        }

        internal sealed record DefaultRow(string Name, ImmutableArray<IEnumerable<int>> Numbers, ImmutableArray<string> Texts);

        internal sealed record PathRow(string Name, List<List<string>> Texts, List<IEnumerable<int>> Numbers);

        internal static class Cases
        {
            internal static readonly IGrouping<string, int> Numbers = new[] { 1 }.GroupBy(_ => "group-key").Single();
            internal static readonly IGrouping<string, string> Words = new[] { "word" }.GroupBy(_ => "word-key").Single();
            internal static readonly ILookup<string, int> Lookup = new[] { 1 }.ToLookup(_ => "lookup-key");
            internal static readonly ReadOnlyCollection<int> Wrapped = new(new CaptionedNumbers { 1 });
            internal static readonly ReadOnlyCollection<string> WrappedWords = new(new CaptionedWords { "shown" });
            internal static readonly NameValueCollection Named = new() { { "k", "v" }, { null, "hidden" }, { null, "" } };
            internal static readonly Tuple<int, int, int, int, int, int, int, Tuple<string>> Long = new(1, 2, 3, 4, 5, 6, 7, rest: new CaptionedTuple());
            internal static readonly Tuple<int, int, int, int, int, int, int, Tuple<int>> LongNumbers = new(1, 2, 3, 4, 5, 6, 7, rest: new CaptionedNumberTuple());
            internal static Pair<string> Inline;
            internal static Pair<IEnumerable<int>> InlineNumbers;
            internal static Pair<int> InlineInts;

            static Cases()
            {
                Inline[0] = "first";
                Inline[1] = " ";
                InlineNumbers[0] = new List<int>();
                InlineNumbers[1] = new CaptionedNumbers();
                InlineInts[0] = 1;
            }
        }

        internal static class Metadata
        {
            internal static readonly Type Plain = typeof(int);
            internal static readonly Type Captioned = new CaptionedType();
            internal static readonly CaptionedType Exact = new();
            internal static readonly Type[] Several = [typeof(int), new CaptionedType()];

            internal static Type Computed => typeof(int);
        }

        internal static class Defaults
        {
            internal static readonly ImmutableArray<IEnumerable<int>> MissingNumbers = default;
            internal static readonly IEnumerable<int> BadAfterNumbers = new CaptionedNumbers();
            internal static readonly ImmutableArray<string> MissingTexts = default;
            internal static readonly IEnumerable<int> BadAfterTexts = new CaptionedNumbers();
            internal static readonly DefaultRow Row = new(Name: "row", Numbers: default, Texts: default);
            internal static readonly IEnumerable<int> BadAfterRow = new CaptionedNumbers();
            internal static readonly IReadOnlyList<string> BoxedTexts = default(ImmutableArray<string>);
            internal static readonly IEnumerable<int> BadAfterBoxedTexts = new CaptionedNumbers();
            internal static readonly IEnumerable<IEnumerable<int>> BoxedNumbers = default(ImmutableArray<IEnumerable<int>>);
            internal static readonly IEnumerable<int> BadAfterBoxedNumbers = new CaptionedNumbers();
        }

        internal static class Paths
        {
            internal static readonly List<List<string>> Nested = [["a"], new CaptionedWords { "b" }];
            internal static readonly (string, List<IEnumerable<int>>) Deep = ("a", [new CaptionedNumbers()]);
            internal static readonly PathRow TextRow = new(Name: "row", Texts: [["a"], new CaptionedWords { "b" }], Numbers: []);
            internal static readonly PathRow NumberRow = new(Name: "row", Texts: [["a"]], Numbers: [[], new CaptionedNumbers()]);
            internal static readonly Dictionary<string, List<List<string>>> TextMap = new() { ["key"] = [["a"], new CaptionedWords { "b" }] };
            internal static readonly Dictionary<string, List<IEnumerable<int>>> NumberMap = new() { ["key"] = [[], new CaptionedNumbers()] };
            internal static readonly HashSet<List<string>> Sets = [new CaptionedWords { "b" }];
        }

        internal static class Accessors
        {
            static Accessors() => WriteOnly = new CaptionedNumbers();

            internal static int GetterCount { get; private set; }

            // Text only in the result of the getter.
            internal static IEnumerable<int> Transformed
            {
                get
                {
                    GetterCount++;
                    return field is List<int> ? new CaptionedNumbers() : field;
                }
            } = new List<int>();

            // Text only in the storage behind the getter.
            internal static IEnumerable<int> Hidden
            {
                get
                {
                    GetterCount++;
                    return field is null ? [] : [];
                }
            } = new CaptionedNumbers();

            internal static IEnumerable<int> Ordinary { get; } = new CaptionedNumbers();

            internal static IEnumerable<int> Plain { get; } = new List<int>();

            internal static IEnumerable<int> LazyValue
            {
                get
                {
                    GetterCount++;
                    return field ??= new CaptionedNumbers();
                }
            }

            internal static IEnumerable<int> WriteOnly
            {
                set => field = value ?? [];
            }
        }
    }
#pragma warning restore CS0169, CS0649, IDE0044, IDE0051, IDE0052
}
