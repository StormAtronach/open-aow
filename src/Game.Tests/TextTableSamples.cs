using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Engine;
using Aow.Formats;

namespace Aow.Game.Tests;

// The probe samples of the fold 2 and fold 3 rechecks of issue 553. Each sample answers text
// with its strings read back, no text with proof, or unknown. A sample that holds a string
// never answers no text.
public sealed partial class TextTableTests
{
    [Fact]
    public void EveryProbeSampleIsReadProvenOrUnknown()
    {
        // The fold 3 recheck probe.
        Dictionary<int, List<(string, int)>> byNumberOfTuples = new() { [1] = [("x", 1)], [2] = [("", 2)] };
        AssertSample("B1", declared: typeof(Dictionary<int, List<(string, int)>>), value: byNumberOfTuples, holds: ["x", ""]);
        Dictionary<(string, int), List<string>> byTupleKey = new() { [("k", 1)] = ["v"], [("", 2)] = ["w"] };
        AssertSample("B2", declared: typeof(Dictionary<(string, int), List<string>>), value: byTupleKey, holds: ["", "w", "k", "v"]);
        AssertSample("B3 strings", declared: typeof(ImmutableArray<string>), value: ImmutableArray.Create("a", ""), holds: ["a", ""]);
        AssertSample("B3 queues", declared: typeof(ImmutableArray<Queue<string>>), value: ImmutableArray.Create(new Queue<string>(["a"]), new Queue<string>([""])), holds: ["a", ""]);
        AssertSample("B4 queue", declared: typeof(Queue<string>), value: new Queue<string>(["a", ""]), holds: ["a", ""]);
        AssertSample("B4 stack", declared: typeof(Stack<string>), value: new Stack<string>(["a", ""]), holds: ["", "a"]);
        AssertSample("B5 generic", declared: typeof(SortedList<string, int>), value: new SortedList<string, int>(StringComparer.Ordinal) { ["b"] = 1, ["a"] = 2 }, holds: ["a", "b"]);
        AssertSample("B5 non-generic", declared: typeof(SortedList), value: new SortedList { ["b"] = "B", ["a"] = "" }, holds: ["a", "", "b", "B"]);
        AssertSample("B6", declared: typeof(ConcurrentDictionary<string, int>), value: new ConcurrentDictionary<string, int>(new Dictionary<string, int> { ["b"] = 1, ["a"] = 2 }), holds: ["a", "b"]);
        AssertSample("B7", declared: typeof(IReadOnlyDictionary<string, string>), value: new Dictionary<string, string> { ["b"] = "B", ["a"] = "" }, holds: ["a", "", "b", "B"]);
        AssertSample("B8", declared: typeof(Lazy<List<(string, int)>>), value: new Lazy<List<(string, int)>>(() => [("", 1)]), holds: [""]);
        AssertSample("B9 memory", declared: typeof(Memory<string>), value: new Memory<string>(["m", ""]), holds: ["m", ""]);
        AssertSample("B9 read-only memory", declared: typeof(ReadOnlyMemory<string>), value: new ReadOnlyMemory<string>(["r", ""]), holds: ["r", ""]);
        AssertCanHoldText("B9 span", declared: typeof(Span<string>));
        AssertCanHoldText("B9 read-only span", declared: typeof(ReadOnlySpan<string>));
        AssertSample("B10", declared: typeof(List<ProbeShapes.Outer>), value: new List<ProbeShapes.Outer> { new(new("")), new(new("kept")) }, holds: ["", "kept"]);
        AssertSample("B11 list", declared: typeof(List<ProbeShapes.RowStruct>), value: new List<ProbeShapes.RowStruct> { new("", pub: "pub"), new("priv", pub: "pub2") }, holds: ["", "pub", "priv", "pub2"]);
        AssertMemberSample("B11 bare struct", declared: typeof(ProbeShapes.RowStruct), value: new ProbeShapes.RowStruct("priv", pub: "pub"), holds: ["priv", "pub"]);
        AssertMemberSample("B11 bare record", declared: typeof(ProbeShapes.TextRecord), value: new ProbeShapes.TextRecord("text"), holds: ["text"]);
        AssertOpenMembers("B12", typeof(ProbeShapes.OpenStruct<>), typeof(ProbeShapes.OpenTwo<,>), typeof(ProbeShapes.OpenClass<>), typeof(ProbeShapes.OpenPlain<>));
        using (ThreadLocal<List<string>> local = new(() => ["t", ""]))
        {
            AssertSample("B13 thread local", declared: typeof(ThreadLocal<List<string>>), value: local, holds: ["t", ""]);
        }

        string[] weakTarget = ["w"];
        AssertSample("B13 weak reference", declared: typeof(WeakReference<string[]>), value: new WeakReference<string[]>(weakTarget), holds: ["w"]);
        GC.KeepAlive(weakTarget);
        string tableKey = new('k', count: 4);
        ConditionalWeakTable<string, object> weakTable = [];
        weakTable.Add(tableKey, value: new object());
        AssertSample("B13 weak table", declared: typeof(ConditionalWeakTable<string, object>), value: weakTable, holds: ["kkkk"]);
        GC.KeepAlive(tableKey);
        AssertSample("B13 task", declared: typeof(Task<string[]>), value: Task.FromResult<string[]>(["t"]), holds: ["t"]);
        AssertSample("B14 hashtable", declared: typeof(Hashtable), value: new Hashtable { ["k"] = "v", ["e"] = "" }, holds: ["e", "", "k", "v"]);
        AssertSample("B14 queue", declared: typeof(Queue), value: new Queue(new[] { "a", "" }), holds: ["a", ""]);
        AssertSample("B14 enumerable", declared: typeof(IEnumerable), value: new List<string> { "a", "" }, holds: ["a", ""]);
        AssertSample("B15 string holder", declared: typeof(ProbeShapes.Holder<string>), value: new ProbeShapes.Holder<string>(""), holds: [""]);
        AssertSample("B15 list holder", declared: typeof(ProbeShapes.Holder<List<string>>), value: new ProbeShapes.Holder<List<string>>([""]), holds: [""]);
        string[] shared = ["s", ""];
        AssertSample("B16 jagged", declared: typeof(string[][]), value: new[] { shared, shared }, holds: ["s", "", "s", ""]);
        ProbeShapes.TextRecord sharedRow = new("");
        AssertSample("B16 shared row", declared: typeof(List<ProbeShapes.TextRecord>), value: new List<ProbeShapes.TextRecord> { sharedRow, sharedRow }, holds: ["", ""]);
        AssertSample("B17 list", declared: typeof(List<string>), value: new List<string> { "a", null!, "" }, holds: ["a", "", ""]);
        AssertSample("B17 array", declared: typeof(string[]), value: new[] { "a", null!, "" }, holds: ["a", "", ""]);
        // A null table reads as one empty entry, so the guard rejects it by name.
        AssertSample("B17 null list", declared: typeof(List<string>), value: null, holds: [""]);
        PriorityQueue<string, int> queue = new();
        queue.Enqueue("c", priority: 3);
        queue.Enqueue("a", priority: 1);
        AssertSample("B18", declared: typeof(PriorityQueue<string, int>), value: queue, holds: ["a", "c"]);
        AssertSample("B19 read-only", declared: typeof(ReadOnlyCollection<string>), value: new ReadOnlyCollection<string>(["b", "a", ""]), holds: ["b", "a", ""]);
        AssertSample("B19 linked", declared: typeof(LinkedList<string>), value: new LinkedList<string>(["a", ""]), holds: ["a", ""]);
        AssertSample("B19 sorted set", declared: typeof(SortedSet<string>), value: new SortedSet<string>(StringComparer.Ordinal) { "b", "a", "" }, holds: ["", "a", "b"]);
        AssertSample("B19 immutable list", declared: typeof(ImmutableList<string>), value: ImmutableList.Create("b", "a", ""), holds: ["b", "a", ""]);
        AssertSample("B19 frozen set", declared: typeof(FrozenSet<string>), value: FrozenSet.ToFrozenSet(["b", "a", ""]), holds: ["", "a", "b"]);
        AssertSample("B20 closed record", declared: typeof(ProbeShapes.Wrap<string>), value: new ProbeShapes.Wrap<string>([""]), holds: [""]);
        AssertSample("B20 list of records", declared: typeof(List<ProbeShapes.Wrap<string>>), value: new List<ProbeShapes.Wrap<string>> { new([""]) }, holds: [""]);
        AssertSample("B21 interface", declared: typeof(List<ProbeShapes.IProbeRow>), value: new List<ProbeShapes.IProbeRow> { new ProbeShapes.ProbeRow("") }, holds: [""]);
        AssertSample("B21 engine marker", declared: typeof(List<IOptionalOriginalValue>), value: new List<IOptionalOriginalValue> { new ProbeShapes.MarkerRow("") }, holds: [""]);
        AssertSample("B22", declared: typeof(IReadOnlyDictionary<string, string>), value: new Dictionary<string, string> { ["b"] = "B", ["a"] = "" }, holds: ["a", "", "b", "B"]);
        AssertSample("B23", declared: typeof(List<ProbeShapes.DictionaryRow>), value: new List<ProbeShapes.DictionaryRow> { new(new() { ["k"] = ["", "kept"] }) }, holds: ["k", "", "kept"]);
        AssertProvenNoText("B24 function", declared: typeof(Func<string[]>));
        AssertProvenNoText("B24 action", declared: typeof(Action<string>));

        // The fold 2 recheck probe.
        AssertSample("jagged", declared: typeof(string[][]), value: new string[][] { ["a"], ["b"] }, holds: ["a", "b"]);
        AssertSample("grid", declared: typeof(string[,]), value: new string[,] { { "a", "b" } }, holds: ["a", "b"]);
        AssertSample("cube", declared: typeof(string[,,]), value: new string[,,] { { { "a" } } }, holds: ["a"]);
        AssertSample("key dictionary", declared: typeof(Dictionary<string, int>), value: new Dictionary<string, int> { ["a"] = 1 }, holds: ["a"]);
        AssertSample("value dictionary", declared: typeof(Dictionary<int, string>), value: new Dictionary<int, string> { [1] = "a" }, holds: ["a"]);
        AssertSample("frozen key dictionary", declared: typeof(FrozenDictionary<string, int>), value: new Dictionary<string, int> { ["a"] = 1 }.ToFrozenDictionary(), holds: ["a"]);
        AssertSample("frozen value dictionary", declared: typeof(FrozenDictionary<int, string>), value: new Dictionary<int, string> { [1] = "a" }.ToFrozenDictionary(), holds: ["a"]);
        AssertSample("frozen set", declared: typeof(FrozenSet<string>), value: FrozenSet.ToFrozenSet(["a"]), holds: ["a"]);
        AssertSample("immutable array", declared: typeof(ImmutableArray<string>), value: ImmutableArray.Create("a"), holds: ["a"]);
        AssertSample("nested immutable array", declared: typeof(ImmutableArray<ImmutableArray<string>>), value: ImmutableArray.Create(ImmutableArray.Create("a")), holds: ["a"]);
        AssertSample("read-only memory", declared: typeof(ReadOnlyMemory<string>), value: new ReadOnlyMemory<string>(["a"]), holds: ["a"]);
        AssertSample("memory", declared: typeof(Memory<string>), value: new Memory<string>(["a"]), holds: ["a"]);
        AssertSample("tuple", declared: typeof((string, string)), value: ("a", "b"), holds: ["a", "b"]);
        AssertSample("nested tuple", declared: typeof((string, (string, int))), value: ("a", ("b", 1)), holds: ["a", "b"]);
        AssertSample("eight tuple", declared: typeof((int, int, int, int, int, int, int, string)), value: (1, 2, 3, 4, 5, 6, 7, "h"), holds: ["h"]);
        AssertSample("system tuple", declared: typeof(Tuple<string, string>), value: Tuple.Create("a", "b"), holds: ["a", "b"]);
        AssertSample("lazy list", declared: typeof(Lazy<List<string>>), value: new Lazy<List<string>>(() => ["a"]), holds: ["a"]);
        AssertSample("lazy array", declared: typeof(Lazy<string[]>), value: new Lazy<string[]>(() => ["a"]), holds: ["a"]);
        AssertSample("lazy string", declared: typeof(Lazy<string>), value: new Lazy<string>(() => "a"), holds: ["a"]);
        AssertSample("lazy lazy", declared: typeof(Lazy<Lazy<string[]>>), value: new Lazy<Lazy<string[]>>(() => new(() => ["a"])), holds: ["a"]);
        AssertSample("record list", declared: typeof(List<ProbeShapes.TextRecord>), value: new List<ProbeShapes.TextRecord> { new("a") }, holds: ["a"]);
        AssertSample("record struct list", declared: typeof(List<ProbeShapes.TextRecordStruct>), value: new List<ProbeShapes.TextRecordStruct> { new("a") }, holds: ["a"]);
        AssertSample("plain class list", declared: typeof(List<ProbeShapes.PlainClass>), value: new List<ProbeShapes.PlainClass> { new() }, holds: ["x"]);
        AssertSample("plain struct list", declared: typeof(List<ProbeShapes.PlainStruct>), value: new List<ProbeShapes.PlainStruct> { new() { Text = "a" } }, holds: ["a"]);
        AssertSample("class interface list", declared: typeof(List<ProbeShapes.IHasText>), value: new List<ProbeShapes.IHasText> { new ProbeShapes.HasText() }, holds: ["x"]);
        AssertSample("abstract record list", declared: typeof(List<ProbeShapes.BaseRecord>), value: new List<ProbeShapes.BaseRecord> { new ProbeShapes.DerivedRecord("a") }, holds: ["a"]);
        AssertSample("private field record list", declared: typeof(List<ProbeShapes.PrivateFieldRecord>), value: new List<ProbeShapes.PrivateFieldRecord> { new() }, holds: ["x"]);
        AssertSample("nested record list", declared: typeof(List<ProbeShapes.NestedRecord>), value: new List<ProbeShapes.NestedRecord> { new(new("a")) }, holds: ["a"]);
        AssertSample("record array", declared: typeof(ProbeShapes.TextRecord[]), value: new ProbeShapes.TextRecord[] { new("a") }, holds: ["a"]);
        AssertSample("plain class array", declared: typeof(ProbeShapes.PlainClass[]), value: new ProbeShapes.PlainClass[] { new() }, holds: ["x"]);
        AssertSample("list values", declared: typeof(Dictionary<int, List<string>>), value: new Dictionary<int, List<string>> { [1] = ["a"] }, holds: ["a"]);
        AssertSample("number list values", declared: typeof(Dictionary<string, List<int>>), value: new Dictionary<string, List<int>> { ["a"] = [1] }, holds: ["a"]);
        AssertSample("hash set", declared: typeof(HashSet<string>), value: new HashSet<string> { "b", "a" }, holds: ["a", "b"]);
        AssertSample("queue", declared: typeof(Queue<string>), value: new Queue<string>(["a"]), holds: ["a"]);
        AssertSample("stack", declared: typeof(Stack<string>), value: new Stack<string>(["a"]), holds: ["a"]);
        AssertSample("pair", declared: typeof(KeyValuePair<string, int>), value: new KeyValuePair<string, int>("a", 1), holds: ["a"]);
        AssertSample("pair list", declared: typeof(List<KeyValuePair<string, int>>), value: new List<KeyValuePair<string, int>> { new("a", 1) }, holds: ["a"]);
        AssertSample("tuple array", declared: typeof((string, int)[]), value: new (string, int)[] { ("a", 1) }, holds: ["a"]);
        AssertSample("string collection", declared: typeof(StringCollection), value: new StringCollection { "a" }, holds: ["a"]);
        AssertSample("string dictionary", declared: typeof(StringDictionary), value: new StringDictionary { { "a", "b" } }, holds: ["a", "b"]);
        AssertSample("name values", declared: typeof(NameValueCollection), value: new NameValueCollection { { "a", "b" } }, holds: ["a", "b"]);
        AssertSample("array list", declared: typeof(ArrayList), value: new ArrayList { "a" }, holds: ["a"]);
        AssertSample("object list", declared: typeof(List<object>), value: new List<object> { "a" }, holds: ["a"]);
        AssertSample("object", declared: typeof(object), value: "a", holds: ["a"]);
        AssertSample("enumerable", declared: typeof(IEnumerable<string>), value: new List<string> { "a" }, holds: ["a"]);
        AssertSample("read-only key dictionary", declared: typeof(IReadOnlyDictionary<string, int>), value: new Dictionary<string, int> { ["a"] = 1 }, holds: ["a"]);
        AssertSample("immutable dictionary", declared: typeof(ImmutableDictionary<string, int>), value: ImmutableDictionary<string, int>.Empty.Add("a", value: 1), holds: ["a"]);
        AssertSample("sorted dictionary", declared: typeof(SortedDictionary<string, int>), value: new SortedDictionary<string, int>(StringComparer.Ordinal) { ["a"] = 1 }, holds: ["a"]);
        AssertSample("read-only dictionary", declared: typeof(ReadOnlyDictionary<string, int>), value: new ReadOnlyDictionary<string, int>(new Dictionary<string, int> { ["a"] = 1 }), holds: ["a"]);
        AssertSample("list of lists", declared: typeof(List<List<string>>), value: new List<List<string>> { new() { "a" } }, holds: ["a"]);
        AssertSample("three jagged", declared: typeof(string[][][]), value: new string[][][] { [["a"]] }, holds: ["a"]);
        AssertSample("nullable records", declared: typeof(ProbeShapes.TextRecordStruct?[]), value: new ProbeShapes.TextRecordStruct?[] { new("a"), null }, holds: ["a", ""]);
        AssertSample("text and number", declared: typeof((string, int)), value: ("a", 1), holds: ["a"]);
        AssertSample("number and text array", declared: typeof((int, string)[]), value: new (int, string)[] { (1, "a") }, holds: ["a"]);
        AssertSample("frozen text dictionary", declared: typeof(FrozenDictionary<string, string>), value: new Dictionary<string, string> { ["a"] = "b" }.ToFrozenDictionary(), holds: ["a", "b"]);
        AssertSample("immutable records", declared: typeof(ImmutableArray<ProbeShapes.TextRecord>), value: ImmutableArray.Create(new ProbeShapes.TextRecord("a")), holds: ["a"]);
        AssertSample("list", declared: typeof(List<string>), value: new List<string> { "a" }, holds: ["a"]);
        AssertSample("string", declared: typeof(string), value: "a", holds: ["a"]);
        AssertSample("characters", declared: typeof(char[]), value: new[] { 'a' }, holds: []);
        AssertSample("bytes", declared: typeof(byte[]), value: new byte[] { 1 }, holds: []);
        AssertSample("character arrays", declared: typeof(List<char[]>), value: new List<char[]> { new[] { 'a' } }, holds: []);

        // The static members of the fold 2 probe holder and its open generics.
        foreach (FieldInfo field in typeof(ProbeShapes.Holder).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
        {
            StaticShape shape = ClassifyStatic(field.DeclaringType!, memberName: field.Name, memberType: field.FieldType);
            Assert.True(shape.Verdict != TextVerdict.None, userMessage: $"Holder.{field.Name} answers no text.");
        }

        AssertOpenMembers("open", typeof(ProbeShapes.Holder.OpenNested<>), typeof(UnlistedShapes.Open<>));

        // Every bad table of the fold 2 probe fails the guard by name.
        List<string> failures = Failures([typeof(ProbeShapes.BadHolder)], exemptions: s_emptyByDesign);
        foreach (FieldInfo field in typeof(ProbeShapes.BadHolder).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
        {
            string name = typeof(ProbeShapes.BadHolder).FullName + "." + field.Name;
            Assert.True(failures.Any(failure => failure.StartsWith(name, comparisonType: StringComparison.Ordinal)), userMessage: name + "\n" + string.Join(separator: "\n", values: failures));
        }
    }

    [Fact]
    public void EachSilentFamilyAnswersUnknownOrReadsBack()
    {
        // A constraint that string breaks, and a parameter the member does not use.
        AssertOpenMembers("constraint", typeof(ProbeShapes.OpenStruct<>), typeof(ProbeShapes.OpenTwo<,>), typeof(ProbeShapes.OpenInterface<>));

        // A bare record or struct as the whole member is walked field by field.
        FieldInfo texts = typeof(ProbeShapes.BareMembers).GetField(nameof(ProbeShapes.BareMembers.Texts), bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
        StaticShape bare = ClassifyStatic(texts.DeclaringType!, memberName: texts.Name, memberType: texts.FieldType);
        Assert.Equal(TextVerdict.Text, bare.Verdict);
        Assert.Equal(["a", "b"], TextsOf(texts.GetValue(null), declared: texts.FieldType));
        FieldInfo row = typeof(ProbeShapes.BareMembers).GetField(nameof(ProbeShapes.BareMembers.Row), bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(TextVerdict.Text, ClassifyStatic(row.DeclaringType!, memberName: row.Name, memberType: row.FieldType).Verdict);
        Assert.Equal(["priv", "pub"], TextsOf(row.GetValue(null), declared: row.FieldType));

        // The non-generic enumerables and dictionaries, and anything that implements one of
        // them and no generic enumerable.
        Type[] nonGeneric =
        [
            typeof(IEnumerable), typeof(IList), typeof(IDictionary), typeof(ICollection), typeof(Hashtable), typeof(SortedList),
            typeof(Queue), typeof(Stack), typeof(ArrayList), typeof(BitArray), typeof(ProbeShapes.LegacyBag),
        ];
        foreach (Type type in nonGeneric)
        {
            Assert.True(Plan(type, asMember: true).Verdict == TextVerdict.Unknown, userMessage: type.FullName);
        }

        // An interface from another assembly with a record here, and a record struct implementer.
        AssertSample("Formats interface", declared: typeof(List<ICaseUnit>), value: new List<ICaseUnit> { new ProbeShapes.CaseRow("case") }, holds: ["case"]);
        AssertSample("record struct implementer", declared: typeof(List<ProbeShapes.IValueRow>), value: new List<ProbeShapes.IValueRow> { new ProbeShapes.ValueRow("value") }, holds: ["value"]);
    }

    // A product type built on a container answers unknown, whatever its facets and fields hold.
    // Each sample lists every string it holds, so a read of one facet fails too.
    [Fact]
    public void EachProductContainerAnswersUnknown()
    {
        (Type Declared, object Value, string[] Holds)[] samples =
        [
            (typeof(ProbeShapes.CaptionedBag), new ProbeShapes.CaptionedBag("caption") { "a", "b" }, ["a", "b", "caption"]),
            (typeof(ProbeShapes.LabeledBag), new ProbeShapes.LabeledBag(Items: ["a"], Label: "label"), ["a", "label"]),
            (typeof(ProbeShapes.TitledMap), new ProbeShapes.TitledMap("title") { [1] = "one" }, ["one", "title"]),
            (typeof(ProbeShapes.ExtraTuple), new ProbeShapes.ExtraTuple("extra"), ["t", "extra"]),
            (typeof(ProbeShapes.PlainTuple), new ProbeShapes.PlainTuple(), ["p", "q"]),
            (typeof(ProbeShapes.TwoSequences), new ProbeShapes.TwoSequences(), ["s1", "r1"]),
            (typeof(ProbeShapes.NumberTupleCaptioned), new ProbeShapes.NumberTupleCaptioned("cap"), ["cap"]),
            (typeof(List<ProbeShapes.NumberTupleCaptioned>), new List<ProbeShapes.NumberTupleCaptioned> { new("cap") }, ["cap"]),
            (typeof(ProbeShapes.MapWithSecondSequence), new ProbeShapes.MapWithSecondSequence { [1] = "one" }, ["one", "hidden"]),
            (typeof(ProbeShapes.TupleWithSecondSequence), new ProbeShapes.TupleWithSecondSequence(), ["t", "hidden"]),
            (typeof(ProbeShapes.TextAndTupleSequences), new ProbeShapes.TextAndTupleSequences(), ["s1", "deep"]),
            (typeof(ProbeShapes.NamedListWithSecondSequence), new ProbeShapes.NamedListWithSecondSequence { "a" }, ["a", "hidden"]),
            (typeof(ProbeShapes.NamedMapWithSecondSequence), new ProbeShapes.NamedMapWithSecondSequence { ["k"] = "v" }, ["k", "v", "hidden"]),
        ];
        // Every sample runs, so a failure names each shape that is not unknown.
        List<string> failures = [];
        foreach ((Type declared, object value, string[] holds) in samples)
        {
            TextPlan plan = Plan(declared, asMember: true);
            if (plan.Verdict == TextVerdict.Unknown)
            {
                continue;
            }

            string read = plan.Verdict == TextVerdict.Text ? string.Join(separator: "|", values: TextsOf(value, declared: declared)) : "";
            failures.Add($"{declared.Name} answers {plan.Verdict}, reads [{read}] and holds [{string.Join(separator: "|", values: holds)}].");
        }

        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures));
    }

    // A text verdict holds only for a value of the type it was proven for. A product container
    // value under a framework declared type fails the walk by member and slot, whole or nested.
    [Fact]
    public void EachProductValueUnderAFrameworkTypeAnswersUnknown()
    {
        string holder = typeof(ProbeShapes.ValueHolder).FullName + ".";
        (string Member, string Slot, string[] Holds)[] samples =
        [
            ("DeclaredList", "", ["a", "b", "caption"]),
            ("DeclaredSequence", "", ["a", "label"]),
            ("DeclaredMap", "", ["one", "title"]),
            ("DeclaredTuple", "", ["t", "extra"]),
            ("DeclaredNamedList", "", ["a", "caption"]),
            ("InArray", "[1]", ["plain", "a", "caption"]),
            ("InRecord", ".Names", ["a", "caption"]),
            ("InLazy", "", ["a", "caption"]),
        ];
        List<string> found = Failures([typeof(ProbeShapes.ValueHolder)], exemptions: s_emptyByDesign);
        List<string> failures = [];
        foreach ((string member, string slot, string[] holds) in samples)
        {
            FieldInfo field = typeof(ProbeShapes.ValueHolder).GetField(member, bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
            if (Plan(field.FieldType, asMember: true).Verdict != TextVerdict.Text)
            {
                failures.Add($"{member} is not declared as a text type.");
                continue;
            }

            string expected = holder + member + slot + " is an unknown shape";
            if (!found.Any(failure => failure.StartsWith(expected, comparisonType: StringComparison.Ordinal)))
            {
                string read = string.Join(separator: "|", values: TextsOf(field.GetValue(null), declared: field.FieldType));
                failures.Add($"{member}{slot} reads [{read}] and holds [{string.Join(separator: "|", values: holds)}].");
            }
        }

        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures.Concat(found)));
    }

    // A no-text verdict holds without a check only for a closed type. A value with text under an
    // open slot that answers no text fails by member and slot, at the top level, in a dictionary
    // key or value, in a record field and in a tuple item. A member the census reads only
    // through a getter is unknown.
    [Fact]
    public void EachTextValueUnderANoTextSlotAnswersUnknown()
    {
        string holder = typeof(ProbeShapes.NoTextHolder).FullName + ".";
        string[] expected =
        [
            "TopLevel",
            "KeySide[" + typeof(ProbeShapes.CaptionedNumbers).FullName + "].Key",
            "ValueSide[\"key\"]",
            "RecordField.Numbers",
            "TupleItem[1]",
            "AutoNumbers",
            "Computed",
        ];
        List<string> found = Failures([typeof(ProbeShapes.NoTextHolder)], exemptions: s_emptyByDesign);
        List<string> failures = [];
        foreach (string slot in expected)
        {
            if (!found.Contains(holder + slot + " is an unknown shape"))
            {
                failures.Add($"{slot} answers no text and holds [caption].");
            }
        }

        failures.AddRange(found.Where(failure => failure.StartsWith(holder + "PlainNumbers", comparisonType: StringComparison.Ordinal)));
        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures.Concat(found)));
    }

    // Every wrapper the compiler built for a collection expression in the walked assemblies has
    // the one field its name gives, so the reader reads it as the array or list it holds. Any
    // other type of that name form fails here.
    [Fact]
    public void EachCollectionWrapperHasTheShapeTheReaderReads()
    {
        List<string> failures = [];
        HashSet<string> names = [];
        foreach (Assembly assembly in SearchedAssemblies(typeof(TextTableTests)))
        {
            foreach (Type type in TypesIn(assembly))
            {
                if (!type.Name.StartsWith("<>z__", comparisonType: StringComparison.Ordinal))
                {
                    continue;
                }

                _ = names.Add(type.Name);
                if (!IsCollectionWrapper(type) || WrapperField(type) is null)
                {
                    string fields = string.Join(separator: ", ", values: InstanceFields(type).Select(field => field.FieldType.Name + " " + field.Name));
                    failures.Add($"{assembly.GetName().Name} {type.Name} holds [{fields}].");
                }
            }
        }

        Assert.True(failures.Count == 0, userMessage: string.Join(separator: "\n", values: failures));
        Assert.Equal(["<>z__ReadOnlyArray`1", "<>z__ReadOnlyList`1", "<>z__ReadOnlySingleElementList`1"], names.Order(StringComparer.Ordinal));
    }

    // With no implementing or deriving type found, the set proves nothing.
    [Fact]
    public void AnEmptyImplementerSetAnswersUnknown()
    {
        Type[] lonely = [typeof(ProbeShapes.ILonely), typeof(ProbeShapes.LonelyBase), typeof(ProbeShapes.LonelyClass)];
        foreach (Type type in lonely)
        {
            Assert.True(Plan(type, asMember: true).Verdict == TextVerdict.Unknown, userMessage: $"{type.Name} as a member");
            Type list = typeof(List<>).MakeGenericType(type);
            Assert.True(Plan(list, asMember: true).Verdict == TextVerdict.Unknown, userMessage: $"{type.Name} in a list");
        }
    }

    // Text reads back the strings, no text holds none, and unknown fails the walk by name.
    private static void AssertSample(string name, Type declared, object? value, string[] holds)
    {
        TextPlan plan = Plan(declared, asMember: false);
        switch (plan.Verdict)
        {
            case TextVerdict.None:
                Assert.True(holds.Length == 0, userMessage: $"{name} answers no text and holds [{string.Join(separator: "|", values: holds)}].");
                break;
            case TextVerdict.Text:
                string[] read = TextsOf(value, declared: declared);
                Assert.True(holds.SequenceEqual(read), userMessage: $"{name} reads [{string.Join(separator: "|", values: read)}] and holds [{string.Join(separator: "|", values: holds)}].");
                break;
            case TextVerdict.Unknown:
                break;
            default:
                throw new InvalidOperationException($"{name} has no verdict.");
        }
    }

    // A whole static member of this type is walked like any other type.
    private static void AssertMemberSample(string name, Type declared, object value, string[] holds)
    {
        Assert.True(Plan(declared, asMember: true).Verdict != TextVerdict.None, userMessage: $"{name} answers no text as a member.");
        AssertSample(name, declared: declared, value: value, holds: holds);
    }

    private static void AssertCanHoldText(string name, Type declared)
        => Assert.True(Plan(declared, asMember: false).Verdict != TextVerdict.None, userMessage: $"{name} answers no text.");

    private static void AssertProvenNoText(string name, Type declared)
        => Assert.True(Plan(declared, asMember: false).Verdict == TextVerdict.None, userMessage: $"{name} is not proven no text.");

    // A member of a generic definition whose type mentions a type parameter is unknown. A type
    // argument can carry text.
    private static void AssertOpenMembers(string name, params Type[] definitions)
    {
        foreach (Type definition in definitions)
        {
            foreach (FieldInfo field in definition.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (!MentionsParameter(field.FieldType))
                {
                    continue;
                }

                StaticShape shape = ClassifyStatic(definition, memberName: field.Name, memberType: field.FieldType);
                Assert.True(shape.Verdict == TextVerdict.Unknown, userMessage: $"{name} {definition.Name}.{field.Name} answers {shape.Verdict}.");
            }
        }
    }

#pragma warning disable CS0649, CS0169, IDE0051, IDE0052
    private static class ProbeShapes
    {
        internal sealed record TextRecord(string Text);

        internal readonly record struct TextRecordStruct(string Text);

        internal sealed record Outer(Inner Inner);

        internal sealed record Inner
        {
            internal Inner(string hidden) => _hidden = hidden;

            private readonly string _hidden;

            internal int HiddenLength => _hidden.Length;
        }

        internal struct RowStruct(string priv, string pub)
        {
            private readonly string _priv = priv;

            public string Pub = pub;

            internal readonly int PrivateLength => _priv.Length;
        }

        internal sealed class Holder<T>(T value)
        {
            internal T Value { get; } = value;
        }

        internal sealed record Wrap<T>(List<T> Items);

        internal interface IProbeRow
        {
            string Text { get; }
        }

        internal sealed record ProbeRow(string Text) : IProbeRow;

        internal sealed record MarkerRow(string Text) : IOptionalOriginalValue;

        internal sealed record DictionaryRow
        {
            internal DictionaryRow(Dictionary<string, List<string>> map) => _map = map;

            private readonly Dictionary<string, List<string>> _map;

            internal int Count => _map.Count;
        }

        internal sealed class PlainClass
        {
            internal string Text { get; } = "x";
        }

        internal struct PlainStruct
        {
            public string Text;
        }

        internal interface IHasText
        {
            string Text { get; }
        }

        internal sealed class HasText : IHasText
        {
            public string Text { get; } = "x";
        }

        internal abstract record BaseRecord;

        internal sealed record DerivedRecord(string Text) : BaseRecord;

        internal sealed record PrivateFieldRecord
        {
            private readonly string _text = "x";

            public override string ToString() => _text;
        }

        internal sealed record NestedRecord(TextRecord Inner);

        internal interface IValueRow
        {
            string Text { get; }
        }

        internal readonly record struct ValueRow(string Text) : IValueRow;

        internal sealed record CaseRow(string Text) : ICaseUnit
        {
            public IReadOnlyDictionary<string, long> Written(long key, IReadOnlyDictionary<string, long> stored) => stored;
        }

        internal sealed class LegacyBag : IEnumerable
        {
            private readonly string _text = "bag";

            public IEnumerator GetEnumerator() => new[] { _text }.GetEnumerator();
        }

        internal static class OpenStruct<T> where T : struct
        {
            internal static List<T>? s_list;

            internal static T[]? s_array;
        }

        internal static class OpenTwo<T, TValue> where TValue : struct
        {
            internal static List<T>? s_list;
        }

        internal static class OpenClass<T> where T : class
        {
            internal static List<T>? s_list;
        }

        internal static class OpenPlain<T>
        {
            internal static List<T>? s_list;

            internal static T? s_single;
        }

        internal static class OpenInterface<T> where T : IProbeRow
        {
            internal static List<T>? s_list;

            internal static T? s_single;
        }

        internal static class BareMembers
        {
            internal static TextList Texts = new(["a", "b"]);

            internal static RowStruct Row = new("priv", pub: "pub");
        }

        internal sealed record TextList(List<string> Items);

        internal sealed class CaptionedBag(string caption) : List<string>
        {
            private readonly string _caption = caption;

            internal int CaptionLength => _caption.Length;
        }

        internal sealed record LabeledBag(List<string> Items, string Label) : IEnumerable<string>
        {
            public IEnumerator<string> GetEnumerator() => Items.GetEnumerator();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        internal sealed class TitledMap(string title) : Dictionary<int, string>
        {
            private readonly string _title = title;

            internal int TitleLength => _title.Length;
        }

        internal sealed class ExtraTuple(string extra) : Tuple<string, int>("t", 1)
        {
            private readonly string _extra = extra;

            internal int ExtraLength => _extra.Length;
        }

        internal sealed class PlainTuple() : Tuple<string, string>("p", "q");

        internal sealed class TwoSequences : IEnumerable<string>, IEnumerable<TextRecord>
        {
            IEnumerator<string> IEnumerable<string>.GetEnumerator()
            {
                yield return "s1";
            }

            IEnumerator<TextRecord> IEnumerable<TextRecord>.GetEnumerator()
            {
                yield return new TextRecord("r1");
            }

            IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<string>)this).GetEnumerator();
        }

        internal sealed class NumberTupleCaptioned(string caption) : Tuple<int, int>(1, 2)
        {
            private readonly string _caption = caption;

            internal int CaptionLength => _caption.Length;
        }

        internal sealed class MapWithSecondSequence : Dictionary<int, string>, IEnumerable<TextRecord>
        {
            IEnumerator<TextRecord> IEnumerable<TextRecord>.GetEnumerator()
            {
                yield return new TextRecord("hidden");
            }
        }

        internal sealed class TupleWithSecondSequence() : Tuple<string, int>("t", 1), IEnumerable<TextRecord>
        {
            IEnumerator<TextRecord> IEnumerable<TextRecord>.GetEnumerator()
            {
                yield return new TextRecord("hidden");
            }

            IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<TextRecord>)this).GetEnumerator();
        }

        internal sealed class TextAndTupleSequences : IEnumerable<string>, IEnumerable<NumberTupleCaptioned>
        {
            IEnumerator<string> IEnumerable<string>.GetEnumerator()
            {
                yield return "s1";
            }

            IEnumerator<NumberTupleCaptioned> IEnumerable<NumberTupleCaptioned>.GetEnumerator()
            {
                yield return new NumberTupleCaptioned("deep");
            }

            IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<string>)this).GetEnumerator();
        }

        internal sealed class NamedListWithSecondSequence : StringCollection, IEnumerable<TextRecord>
        {
            IEnumerator<TextRecord> IEnumerable<TextRecord>.GetEnumerator()
            {
                yield return new TextRecord("hidden");
            }
        }

        internal sealed class NamedMapWithSecondSequence : NameValueCollection, IEnumerable<TextRecord>
        {
            IEnumerator<TextRecord> IEnumerable<TextRecord>.GetEnumerator()
            {
                yield return new TextRecord("hidden");
            }
        }

        internal sealed class CaptionedStrings(string caption) : StringCollection
        {
            private readonly string _caption = caption;

            internal int CaptionLength => _caption.Length;
        }

        internal sealed record ListRow(List<string> Names);

        // Product container values under framework declared types, whole and nested.
        internal static class ValueHolder
        {
            internal static readonly List<string> DeclaredList = new CaptionedBag("caption") { "a", "b" };
            internal static readonly IEnumerable<string> DeclaredSequence = new LabeledBag(Items: ["a"], Label: "label");
            internal static readonly Dictionary<int, string> DeclaredMap = new TitledMap("title") { [1] = "one" };
            internal static readonly Tuple<string, int> DeclaredTuple = new ExtraTuple("extra");
            internal static readonly StringCollection DeclaredNamedList = new CaptionedStrings("caption") { "a" };
            internal static readonly List<string>[] InArray = [["plain"], new CaptionedBag("caption") { "a" }];
            internal static readonly ListRow InRecord = new(new CaptionedBag("caption") { "a" });
            internal static readonly Lazy<List<string>> InLazy = new(() => new CaptionedBag("caption") { "a" });
        }

        internal sealed class CaptionedNumbers(string caption) : List<int>
        {
            private readonly string _caption = caption;

            internal int CaptionLength => _caption.Length;
        }

        internal sealed record NumberRow(string Name, IEnumerable<int> Numbers);

        // Product container values with text under declared types that answer no text.
        internal static class NoTextHolder
        {
            internal static readonly IEnumerable<int> TopLevel = new CaptionedNumbers("caption") { 1 };
            internal static readonly Dictionary<IEnumerable<int>, string> KeySide = new() { [new CaptionedNumbers("caption") { 1 }] = "value" };
            internal static readonly Dictionary<string, IEnumerable<int>> ValueSide = new() { ["key"] = new CaptionedNumbers("caption") { 1 } };
            internal static readonly NumberRow RecordField = new(Name: "row", Numbers: new CaptionedNumbers("caption") { 1 });
            internal static readonly (string, IEnumerable<int>) TupleItem = ("item", new CaptionedNumbers("caption") { 1 });
            internal static readonly IEnumerable<int> PlainNumbers = new List<int> { 1 };

            internal static IEnumerable<int> AutoNumbers { get; } = new CaptionedNumbers("caption") { 1 };

            internal static IEnumerable<int> Computed => TopLevel;
        }

        internal interface ILonely
        {
        }

        internal abstract class LonelyBase
        {
            private readonly string _text = "base";

            internal int TextLength => _text.Length;
        }

        internal class LonelyClass
        {
            internal int Count { get; }
        }

        internal static class Holder
        {
            internal static string[][]? Jagged;
            internal static string[,]? Grid;
            internal static Dictionary<string, int>? KeyDictionary;
            internal static Dictionary<int, string>? ValueDictionary;
            internal static (string, string)? TupleTexts;
            internal static (string, (string, int))? NestedTupleTexts;
            internal static Lazy<List<string>>? LazyList;
            internal static List<TextRecord>? RecordList;
            internal static List<PlainClass>? ClassList;
            internal static List<PlainStruct>? StructList;
            internal static FrozenDictionary<string, int>? FrozenMap;
            internal static FrozenSet<string>? FrozenTexts;
            internal static ImmutableArray<string> ImmutableTexts;
            internal static ImmutableArray<ImmutableArray<string>> NestedImmutable;
            internal static ReadOnlyMemory<string> ReadOnlyMemoryTexts;
            internal static Tuple<string, string>? SystemTuple;
            internal static List<KeyValuePair<string, int>>? PairList;
            internal static StringCollection? StringCollectionTexts;
            internal static StringDictionary? StringDictionaryTexts;
            internal static ArrayList? ArrayListTexts;
            internal static List<object>? ObjectList;
            internal static List<IHasText>? InterfaceList;
            internal static List<BaseRecord>? BaseRecordList;

            internal static class OpenNested<T>
            {
                internal static List<string>? Texts;
                internal static List<T>? GenericTexts;
            }
        }

        internal static class BadHolder
        {
            internal static string[][] BadJagged = [[""]];
            internal static string[,] BadGrid = new string[1, 1] { { "" } };
            internal static (string, string) BadTuple = ("", "x");
            internal static Lazy<IReadOnlyList<string>> BadLazy = new(() => new List<string> { "" });
            internal static FrozenDictionary<string, int> BadKeyDictionary = new Dictionary<string, int> { [""] = 1 }.ToFrozenDictionary();
            internal static Dictionary<int, string> BadValueDictionary = new() { [1] = "" };
            internal static FrozenSet<string> BadFrozenSet = [""];
            internal static List<TextRecord> BadRecordList = [new("")];
            internal static List<PlainClass> BadClassList = [new()];
            internal static StringCollection BadStringCollection = [""];
            internal static ImmutableArray<ImmutableArray<string>> BadNestedImmutable = [[""]];
            internal static ReadOnlyMemory<string> BadReadOnlyMemory = new([""]);
        }
    }
#pragma warning restore CS0649, CS0169, IDE0051, IDE0052
}
