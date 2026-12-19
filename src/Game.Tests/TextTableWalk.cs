using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Aow.Game.Tests;

public sealed partial class TextTableTests
{
    private enum TextVerdict
    {
        None,
        Text,
        Unknown,
    }

    private enum TextRead
    {
        None,
        String,
        Storage,
        Members,
        Runtime,
        Slot,
    }

    private readonly record struct TextPlan(TextVerdict Verdict, TextRead Read);

    private readonly record struct TextPiece(string Slot, string Text);

    private readonly record struct StaticShape(TextVerdict Verdict, TextRead Read, string ReportedName);

    // The types on the current path of one classification, with the verdict each one assumes
    // when the path reaches it again. A type whose verdict leans on an assumption about a type
    // further up the path is not cached.
    private sealed class PlanWalk
    {
        internal List<Type> Path { get; } = [];

        internal List<TextPlan> Assumed { get; } = [];

        internal List<bool> Reached { get; } = [];

        internal int LowestReached { get; set; } = int.MaxValue;
    }

    private static readonly TextPlan s_noText = new(TextVerdict.None, Read: TextRead.None);

    private static readonly TextPlan s_unknown = new(TextVerdict.Unknown, Read: TextRead.None);

    // The assemblies whose types can implement or derive from a declared element type, besides
    // the declaring assembly of that type and this test assembly.
    private static readonly ImmutableArray<string> s_productAssemblies = ["Aow.Game", "Aow.Formats", "Aow.Rtl", "Aow.Platform", "Aow.Graphics"];

    private static readonly Dictionary<Type, TextPlan> s_plans = [];

    private static readonly Dictionary<Assembly, Type[]> s_assemblyTypes = [];

    private static readonly Dictionary<Type, bool> s_closed = [];

    // The framework collections whose enumeration yields every entry they store, by generic
    // definition.
    private static readonly FrozenSet<Type> s_sequenceDefinitions = new Type[]
    {
        typeof(List<>), typeof(HashSet<>), typeof(SortedSet<>), typeof(Queue<>), typeof(Stack<>), typeof(LinkedList<>),
        typeof(ImmutableArray<>), typeof(ImmutableList<>), typeof(ImmutableHashSet<>), typeof(ImmutableSortedSet<>),
        typeof(ImmutableQueue<>), typeof(ImmutableStack<>),
    }.ToFrozenSet();

    private static readonly FrozenSet<Type> s_mapDefinitions = new Type[]
    {
        typeof(Dictionary<,>), typeof(SortedDictionary<,>), typeof(SortedList<,>), typeof(ConcurrentDictionary<,>),
        typeof(ImmutableDictionary<,>), typeof(ImmutableSortedDictionary<,>),
    }.ToFrozenSet();

    private static readonly FrozenSet<Type> s_tupleDefinitions = new Type[]
    {
        typeof(Tuple<>), typeof(Tuple<,>), typeof(Tuple<,,>), typeof(Tuple<,,,>), typeof(Tuple<,,,,>), typeof(Tuple<,,,,,>),
        typeof(Tuple<,,,,,,>), typeof(Tuple<,,,,,,,>), typeof(ValueTuple<>), typeof(ValueTuple<,>), typeof(ValueTuple<,,>),
        typeof(ValueTuple<,,,>), typeof(ValueTuple<,,,,>), typeof(ValueTuple<,,,,,>), typeof(ValueTuple<,,,,,,>), typeof(ValueTuple<,,,,,,,>),
    }.ToFrozenSet();

    private static readonly Type s_runtimeMetadata = typeof(int).GetType();

    private static readonly Dictionary<Type, Storage?> s_storages = [];

    private static readonly Lock s_planGate = new();

    private static StaticShape ClassifyStatic(Type declaringType, string memberName, Type memberType)
    {
        string openName = TableName(declaringType, memberName: memberName);
        TextPlan plan = Plan(memberType, asMember: true);
        if (!MentionsParameter(memberType) || plan.Verdict == TextVerdict.None)
        {
            return new StaticShape(plan.Verdict, Read: plan.Read, ReportedName: openName);
        }

        // A type argument can carry text, so the member is unknown. A pin names a closed form
        // and an exemption names the open member.
        if (!TryClose(declaringType, memberType: memberType, closedDeclaring: out Type closedDeclaring, closedMember: out Type closedMember))
        {
            return new StaticShape(TextVerdict.Unknown, Read: TextRead.None, ReportedName: openName);
        }

        string closedName = TableName(closedDeclaring, memberName: memberName);
        string reported = s_originalTexts.ContainsKey(closedName) || s_workingStorage.ContainsKey(closedName) ? closedName : openName;
        return new StaticShape(TextVerdict.Unknown, Read: Plan(closedMember, asMember: true).Read, ReportedName: reported);
    }

    // No text only with proof, text only with a reader case, unknown otherwise. A single string
    // as the whole member is not a table.
    private static TextPlan Plan(Type type, bool asMember)
    {
        type = UnwrapNullable(type);
        return asMember && type == typeof(string) ? s_noText : PlanWithin(type, walk: new PlanWalk());
    }

    private static TextPlan PlanWithin(Type type, PlanWalk walk)
    {
        type = UnwrapNullable(type);
        if (LeafPlan(type) is TextPlan leaf)
        {
            return leaf;
        }

        lock (s_planGate)
        {
            if (s_plans.TryGetValue(type, out TextPlan cached))
            {
                return cached;
            }
        }

        int index = walk.Path.IndexOf(type);
        if (index >= 0)
        {
            walk.Reached[index] = true;
            walk.LowestReached = Math.Min(walk.LowestReached, index);
            return walk.Assumed[index];
        }

        int depth = walk.Path.Count;
        int outerLowest = walk.LowestReached;
        walk.Path.Add(type);
        walk.Assumed.Add(s_noText);
        walk.Reached.Add(false);
        TextPlan plan;
        int lowest;
        try
        {
            // The verdicts only rise from no text to text to unknown, so the assumption settles
            // within three rounds.
            for (int round = 0; ; round++)
            {
                walk.LowestReached = int.MaxValue;
                walk.Reached[depth] = false;
                plan = PlanCore(type, walk: walk);
                lowest = walk.LowestReached;
                if (!walk.Reached[depth] || plan.Verdict == walk.Assumed[depth].Verdict)
                {
                    break;
                }

                if (round == 3)
                {
                    throw new InvalidOperationException($"The verdict for {type.FullName} does not settle.");
                }

                walk.Assumed[depth] = plan;
            }
        }
        finally
        {
            walk.Path.RemoveAt(depth);
            walk.Assumed.RemoveAt(depth);
            walk.Reached.RemoveAt(depth);
        }

        walk.LowestReached = Math.Min(outerLowest, lowest);
        if (plan.Verdict == TextVerdict.Text && plan.Read == TextRead.None)
        {
            throw new InvalidOperationException($"No reader for {type.FullName}.");
        }

        if (lowest >= depth)
        {
            lock (s_planGate)
            {
                s_plans[type] = plan;
            }
        }

        return plan;
    }

    // The proven leaves: a primitive, an enum, a pointer, a delegate and the runtime metadata
    // type hold no text. Type and TypeInfo answer no text as slots that only runtime metadata
    // fills, and any other metadata type is unknown. A string is text. A type parameter is
    // unknown.
    private static TextPlan? LeafPlan(Type type)
    {
        if (type.IsGenericParameter)
        {
            return s_unknown;
        }

        if (type.IsPrimitive || type.IsEnum || type.IsPointer || type.IsFunctionPointer || type == typeof(Enum))
        {
            return s_noText;
        }

        if (type == typeof(Delegate) || type.IsSubclassOf(typeof(Delegate)))
        {
            return s_noText;
        }

        if (typeof(Type).IsAssignableFrom(type))
        {
            return type == s_runtimeMetadata || IsMetadataSlot(type) ? s_noText : s_unknown;
        }

        if (type == typeof(string))
        {
            return new TextPlan(TextVerdict.Text, Read: TextRead.String);
        }

        bool holdsAnything = type == typeof(object) || type == typeof(ValueType) || type == typeof(Array);
        return holdsAnything ? s_unknown : null;
    }

    // Type and TypeInfo hold metadata of any implementation, so a value in them is checked.
    private static bool IsMetadataSlot(Type type) => type == typeof(Type) || type == typeof(TypeInfo);

    private static TextPlan PlanCore(Type type, PlanWalk walk)
    {
        if (type.IsByRef)
        {
            // A reference to a text slot cannot be read.
            TextPlan target = PlanWithin(type.GetElementType()!, walk: walk);
            return target.Verdict == TextVerdict.None ? s_noText : s_unknown;
        }

        Holder holder = HolderOf(type);
        return holder.Kind switch
        {
            // The plan keeps the storage for no text too, so a no-text value is visited by the
            // same storage.
            HolderKind.Storage => Content(TextRead.Storage, verdict: ArgumentsVerdict([.. holder.Storage!.Children], walk: walk)),
            HolderKind.Slot => SlotPlan(type, walk: walk),

            // No reader visits the element, so only a closed element with no text is proven.
            HolderKind.Element => PlanWithin(holder.Element!, walk: walk).Verdict == TextVerdict.None && IsClosed(holder.Element!) ? s_noText : s_unknown,
            HolderKind.Fields => !type.IsValueType && !type.IsSealed ? DerivedPlan(type, walk: walk) : FieldPlan(type, walk: walk),
            HolderKind.Unknown => s_unknown,
            _ => throw new InvalidOperationException($"No holder kind {holder.Kind}."),
        };
    }

    // The verdict of a framework interface or abstract container from what it holds: the key
    // and value of a map, else its element types.
    private static TextPlan SlotPlan(Type type, PlanWalk walk)
    {
        TextVerdict verdict;
        if (TryDictionary(type, key: out Type key, value: out Type value))
        {
            verdict = Combine(PlanWithin(key, walk: walk).Verdict, right: PlanWithin(value, walk: walk).Verdict);
        }
        else
        {
            List<Type> elements = SequenceElements(type);
            if (elements.Count == 0)
            {
                return s_unknown;
            }

            verdict = ArgumentsVerdict([.. elements], walk: walk);
        }

        return Content(TextRead.Slot, verdict: verdict);
    }

    private static TextPlan Content(TextRead read, TextVerdict verdict) => verdict switch
    {
        TextVerdict.None => s_noText,
        TextVerdict.Text => new TextPlan(TextVerdict.Text, Read: read),
        TextVerdict.Unknown => s_unknown,
        _ => throw new InvalidOperationException($"No verdict {verdict}."),
    };

    // How the walk sees a value of a type that is not a leaf. This is the one decision that the
    // plan, the closure check and both visitors share, and it runs no code of the value.
    private enum HolderKind
    {
        // An audited storage: its entries are every value it holds.
        Storage,

        // A framework interface or abstract container: a slot whose value needs a storage of its
        // own runtime type.
        Slot,

        // An inline array, AsyncLocal or ReadOnlySpan: no reader visits its element, so it holds
        // no text only for a closed element with no text, and nothing reads it.
        Element,

        // Product data or a test shape whose fields define the data, or an audited framework
        // value read by its fields: the instance fields are its whole contents.
        Fields,

        // Any other holder: an unaudited container, a handle, a context key, a framework type
        // that keeps state in its own way, or a product type built on such a base.
        Unknown,
    }

    private readonly record struct Holder(HolderKind Kind, Storage? Storage = null, Type? Element = null);

    private static readonly Holder s_unknownHolder = new(HolderKind.Unknown);

    // The framework values whose instance fields are their whole contents, by exact type or
    // generic definition.
    private static readonly FrozenSet<Type> s_fieldValues = new Type[] { typeof(Guid), typeof(TimeSpan), typeof(KeyValuePair<,>) }.ToFrozenSet();

    // The framework types that hold one value of their argument in a way no reader visits.
    private static readonly FrozenSet<Type> s_elementHolders = new Type[] { typeof(AsyncLocal<>), typeof(ReadOnlySpan<>) }.ToFrozenSet();

    // The holder of a type that is not a leaf, a pointer or a reference. An audited storage
    // comes first, then every other container answers a slot or unknown before any layout or
    // field rule, then an inline array or an element holder, then the fields of product data
    // and of the audited framework values. Every other type is unknown.
    private static Holder HolderOf(Type type) => type switch
    {
        _ when StorageOf(type) is Storage storage => new Holder(HolderKind.Storage, Storage: storage),
        _ when IsContainer(type) || IsCollectionWrapper(type)
            => IsFrameworkAssembly(type.Assembly) && (type.IsInterface || type.IsAbstract) && !IsCollectionWrapper(type) ? new Holder(HolderKind.Slot) : s_unknownHolder,
        _ when IsInlineArray(type) => new Holder(HolderKind.Element, Element: InstanceFields(type)[0].FieldType),
        { IsGenericType: true, ContainsGenericParameters: false } when s_elementHolders.Contains(type.GetGenericTypeDefinition())
            => new Holder(HolderKind.Element, Element: type.GenericTypeArguments[0]),
        _ => HoldsFieldData(type) ? new Holder(HolderKind.Fields) : s_unknownHolder,
    };

    // The field rule covers the types of the product and test assemblies, and the audited
    // framework values. A product type qualifies only when every framework type it derives from
    // declares no instance field, so no external storage hides in a base class.
    private static bool HoldsFieldData(Type type)
    {
        if (s_fieldValues.Contains(type) || (type.IsGenericType && s_fieldValues.Contains(type.GetGenericTypeDefinition())))
        {
            return true;
        }

        if (!IsProductAssembly(type.Assembly))
        {
            return false;
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (Type? current = type.BaseType; current is not null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
        {
            if (!IsProductAssembly(current.Assembly) && current.GetFields(flags).Length != 0)
            {
                return false;
            }
        }

        return true;
    }

    // The product assemblies and this test assembly, whose types define their data by their
    // fields.
    private static bool IsProductAssembly(Assembly assembly)
        => assembly == typeof(TextTableTests).Assembly || s_productAssemblies.Contains(assembly.GetName().Name ?? "");

    private static bool IsInlineArray(Type type) => type.IsValueType && type.IsDefined(typeof(InlineArrayAttribute), inherit: false);

    // A collection expression under an interface type builds a wrapper type of the compiler in
    // the declaring assembly, recognized by its attribute and its name.
    private static bool IsCollectionWrapper(Type type)
        => type.Name.StartsWith("<>z__ReadOnly", comparisonType: StringComparison.Ordinal) && type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    // The one field a collection wrapper holds its items in, by the shape its name gives: an
    // array, a List or the single item. The held type is the type the reader reads, an array
    // for a single item. A wrapper with any other field has no held type.
    private static (FieldInfo Field, Type Held)? WrapperField(Type type)
    {
        if (!type.IsGenericType || type.GetGenericArguments().Length != 1)
        {
            return null;
        }

        Type item = type.GetGenericArguments()[0];
        Type? expected = type.Name switch
        {
            "<>z__ReadOnlyArray`1" => item.MakeArrayType(),
            "<>z__ReadOnlyList`1" => typeof(List<>).MakeGenericType(item),
            "<>z__ReadOnlySingleElementList`1" => item,
            _ => null,
        };
        List<FieldInfo> fields = InstanceFields(type);
        return expected is not null && fields.Count == 1 && fields[0].FieldType == expected
            ? (fields[0], expected == item ? item.MakeArrayType() : expected)
            : null;
    }

    // The items of a collection wrapper as the held type, a single item as an array of one.
    private static StorageEntry WrapperEntry(object value, Type type)
    {
        (FieldInfo field, Type held) = WrapperField(type) ?? throw new InvalidOperationException($"No wrapper reader for {type.FullName}.");
        object? items = field.GetValue(value);
        if (held == field.FieldType)
        {
            return new StorageEntry(items, Declared: held, Slot: "");
        }

        Array single = Array.CreateInstance(field.FieldType, length: 1);
        single.SetValue(items, index: 0);
        return new StorageEntry(single, Declared: held, Slot: "");
    }

    // A list, a map, a dictionary, a tuple, a sequence or Lazy, by what the type implements or
    // derives from.
    private static bool IsContainer(Type type)
    {
        if (typeof(IEnumerable).IsAssignableFrom(type) || typeof(ITuple).IsAssignableFrom(type))
        {
            return true;
        }

        for (Type? current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(Lazy<>))
            {
                return true;
            }
        }

        return false;
    }

    // One supported kind of storage: the types of the values it holds and the visit of those
    // values, each with its declared type and the slot it adds. A set is read in sorted order.
    private sealed record Storage(ImmutableArray<Type> Children, bool IsSet, Func<object, IEnumerable<StorageEntry>> Entries);

    private readonly record struct StorageEntry(object? Value, Type Declared, string Slot);

    // The storage of a type: an array, an audited framework collection by exact type or generic
    // definition, a frozen collection of the framework, a view through its one store, a tuple,
    // Lazy, Memory or a compiler collection wrapper. No interface, assembly name or verdict
    // gives a storage.
    private static Storage? StorageOf(Type type)
    {
        lock (s_planGate)
        {
            if (s_storages.TryGetValue(type, value: out Storage? cached))
            {
                return cached;
            }
        }

        Storage? storage = FindStorage(type);
        lock (s_planGate)
        {
            s_storages[type] = storage;
        }

        return storage;
    }

    private static Storage? FindStorage(Type type)
    {
        if (type.IsArray)
        {
            Type element = type.GetElementType()!;
            return new Storage([element], IsSet: false, Entries: value => Indexed((IEnumerable)value, element: element));
        }

        if (IsCollectionWrapper(type))
        {
            return WrapperField(type) is (_, Type held) ? new Storage([held], IsSet: false, Entries: value => [WrapperEntry(value, type: type)]) : null;
        }

        if (type == typeof(StringCollection))
        {
            return new Storage([typeof(string)], IsSet: false, Entries: value => Indexed((IEnumerable)value, element: typeof(string)));
        }

        if (type == typeof(StringDictionary))
        {
            return new Storage([typeof(string)], IsSet: false, Entries: StringDictionaryEntries);
        }

        if (type == typeof(NameValueCollection))
        {
            return new Storage([typeof(string), typeof(string[])], IsSet: false, Entries: NameValueEntries);
        }

        if (FrozenStorage(type) is Storage frozen)
        {
            return frozen;
        }

        if (!type.IsGenericType || type.ContainsGenericParameters)
        {
            return null;
        }

        Type definition = type.GetGenericTypeDefinition();
        Type[] arguments = type.GenericTypeArguments;
        return definition switch
        {
            _ when s_sequenceDefinitions.Contains(definition) => new Storage([arguments[0]], IsSet: IsSet(type), Entries: value => Indexed((IEnumerable)value, element: arguments[0])),
            _ when s_mapDefinitions.Contains(definition) => new Storage([arguments[0], arguments[1]], IsSet: false, Entries: value => MapEntries((IEnumerable)value, keyType: arguments[0], valueType: arguments[1])),
            _ when s_tupleDefinitions.Contains(definition) => new Storage([.. arguments], IsSet: false, Entries: value => TupleEntries(value, type: type, offset: 0)),
            _ when definition == typeof(Lazy<>) => new Storage([arguments[0]], IsSet: false, Entries: value => [new StorageEntry(type.GetProperty("Value")!.GetValue(value), Declared: arguments[0], Slot: "")]),
            _ when definition == typeof(Memory<>) || definition == typeof(ReadOnlyMemory<>) => new Storage([arguments[0]], IsSet: false, Entries: value => Indexed((Array)type.GetMethod(name: "ToArray", types: Type.EmptyTypes)!.Invoke(value, parameters: null)!, element: arguments[0])),
            _ when definition == typeof(ReadOnlyCollection<>) => ViewStorage(type, store: typeof(IList<>).MakeGenericType(arguments)),
            _ when definition == typeof(ReadOnlyDictionary<,>) => ViewStorage(type, store: typeof(IDictionary<,>).MakeGenericType(arguments)),
            _ => null,
        };
    }

    private static string Index(int index) => "[" + index.ToString(CultureInfo.InvariantCulture) + "]";

    private static IEnumerable<StorageEntry> Indexed(IEnumerable values, Type element)
    {
        // Default storage holds no live values.
        if (IsDefaultImmutableArray(values))
        {
            yield break;
        }

        int index = 0;
        foreach (object? entry in values)
        {
            yield return new StorageEntry(entry, Declared: element, Slot: Index(index));
            index++;
        }
    }

    private static IEnumerable<StorageEntry> MapEntries(IEnumerable pairs, Type keyType, Type valueType)
    {
        List<(object? Key, object? Value)> entries = [];
        foreach (object pair in pairs)
        {
            Type pairType = pair.GetType();
            entries.Add((pairType.GetProperty("Key")!.GetValue(pair), pairType.GetProperty("Value")!.GetValue(pair)));
        }

        entries.Sort((left, right) => KeyOrder.Instance.Compare(left.Key, right: right.Key));
        foreach ((object? key, object? item) in entries)
        {
            string keySlot = FormatKeySlot(key);
            yield return new StorageEntry(key, Declared: keyType, Slot: keySlot + ".Key");
            yield return new StorageEntry(item, Declared: valueType, Slot: keySlot);
        }
    }

    private static IEnumerable<StorageEntry> StringDictionaryEntries(object value)
    {
        StringDictionary dictionary = (StringDictionary)value;
        List<string> keys = [];
        foreach (object key in dictionary.Keys)
        {
            keys.Add((string)key);
        }

        keys.Sort(StringComparer.Ordinal);
        foreach (string key in keys)
        {
            string keySlot = FormatKeySlot(key);
            yield return new StorageEntry(key, Declared: typeof(string), Slot: keySlot + ".Key");
            yield return new StorageEntry(dictionary[key], Declared: typeof(string), Slot: keySlot);
        }
    }

    // Every entry of a NameValueCollection by index, a null key and a null value list included.
    // A null key sorts first.
    private static IEnumerable<StorageEntry> NameValueEntries(object value)
    {
        NameValueCollection collection = (NameValueCollection)value;
        List<(string? Key, string[]? Values)> entries = [];
        for (int index = 0; index < collection.Count; index++)
        {
            entries.Add((collection.GetKey(index), collection.GetValues(index)));
        }

        entries.Sort((left, right) => string.CompareOrdinal(left.Key, strB: right.Key));
        foreach ((string? key, string[]? values) in entries)
        {
            string keySlot = FormatKeySlot(key);
            yield return new StorageEntry(key, Declared: typeof(string), Slot: keySlot + ".Key");
            yield return new StorageEntry(values, Declared: typeof(string[]), Slot: keySlot);
        }
    }

    // The items of a tuple, then its actual Rest under the eighth declared argument. A Rest of
    // exactly that tuple type continues the flattened indices, and any other Rest is visited at
    // .Rest.
    private static IEnumerable<StorageEntry> TupleEntries(object value, Type type, int offset)
    {
        Type[] arguments = type.GenericTypeArguments;
        for (int index = 0; index < Math.Min(arguments.Length, val2: 7); index++)
        {
            yield return new StorageEntry(TupleMember(value, type: type, name: "Item" + (index + 1).ToString(CultureInfo.InvariantCulture)), Declared: arguments[index], Slot: Index(offset + index));
        }

        if (arguments.Length != 8)
        {
            yield break;
        }

        object? rest = TupleMember(value, type: type, name: "Rest");
        Type restType = arguments[7];
        if (rest is not null && rest.GetType() == restType && restType.IsGenericType && s_tupleDefinitions.Contains(restType.GetGenericTypeDefinition()))
        {
            foreach (StorageEntry entry in TupleEntries(rest, type: restType, offset: offset + 7))
            {
                yield return entry;
            }
        }
        else
        {
            yield return new StorageEntry(rest, Declared: restType, Slot: ".Rest");
        }
    }

    // A reference tuple has Item and Rest properties, a value tuple has fields.
    private static object? TupleMember(object value, Type type, string name)
        => type.IsValueType ? type.GetField(name)!.GetValue(value) : type.GetProperty(name)!.GetValue(value);

    // A framework view over one store, read through the store. Its other fields may only be its
    // own lazy key and value collections over that store, which hold no entry of their own. Any
    // other shape has no storage.
    private static Storage? ViewStorage(Type type, Type store)
    {
        List<FieldInfo> fields = InstanceFields(type);
        List<FieldInfo> stores = [.. fields.Where(field => field.FieldType == store)];
        bool onlyStore = fields.All(field => field.FieldType == store
            || (field.FieldType.IsNested && field.FieldType.IsGenericType && field.FieldType.GetGenericTypeDefinition().DeclaringType == type.GetGenericTypeDefinition()));
        if (stores.Count != 1 || !onlyStore)
        {
            return null;
        }

        FieldInfo storeField = stores[0];
        return new Storage([store], IsSet: false, Entries: value => [new StorageEntry(storeField.GetValue(value), Declared: store, Slot: "")]);
    }

    // A frozen collection of the framework. Its base types have constructors no other assembly
    // can call, so every implementation is the framework's own, and enumerating one yields
    // every entry it stores.
    private static Storage? FrozenStorage(Type type)
    {
        if (type.IsAbstract || type.ContainsGenericParameters || type.Assembly != typeof(FrozenSet<>).Assembly)
        {
            return null;
        }

        for (Type? current = type; current is not null; current = current.BaseType)
        {
            if (!current.IsGenericType)
            {
                continue;
            }

            Type definition = current.GetGenericTypeDefinition();
            Type[] arguments = current.GenericTypeArguments;
            if (definition == typeof(FrozenDictionary<,>))
            {
                return new Storage([arguments[0], arguments[1]], IsSet: false, Entries: value => MapEntries((IEnumerable)value, keyType: arguments[0], valueType: arguments[1]));
            }

            if (definition == typeof(FrozenSet<>))
            {
                return new Storage([arguments[0]], IsSet: true, Entries: value => Indexed((IEnumerable)value, element: arguments[0]));
            }
        }

        return null;
    }

    private static TextVerdict Combine(TextVerdict left, TextVerdict right)
        => left == TextVerdict.Unknown || right == TextVerdict.Unknown
            ? TextVerdict.Unknown
            : left == TextVerdict.Text || right == TextVerdict.Text ? TextVerdict.Text : TextVerdict.None;

    private static TextVerdict ArgumentsVerdict(Type[] arguments, PlanWalk walk)
    {
        TextVerdict verdict = TextVerdict.None;
        foreach (Type argument in arguments)
        {
            verdict = Combine(verdict, right: PlanWithin(argument, walk: walk).Verdict);
        }

        return verdict;
    }

    // An interface, an abstract type or an unsealed class holds any type that implements or
    // derives from it. It is text only when every such type in the product assemblies, the
    // declaring assembly and this test assembly is proven no text or read, and the reader then
    // reads the value by its own type. An abstract type or a class starts from its own fields.
    // With no such type found, the set proves nothing, so the type is unknown.
    private static TextPlan DerivedPlan(Type type, PlanWalk walk)
    {
        if (type.ContainsGenericParameters)
        {
            return s_unknown;
        }

        List<Type> candidates = DerivedTypes(type);
        if (candidates.Count == 0)
        {
            return s_unknown;
        }

        TextVerdict verdict = type.IsInterface ? TextVerdict.None : FieldPlan(type, walk: walk).Verdict;
        foreach (Type candidate in candidates)
        {
            if (verdict == TextVerdict.Unknown)
            {
                break;
            }

            verdict = candidate.ContainsGenericParameters
                ? DerivesFromDefinition(candidate, type: type) ? TextVerdict.Unknown : verdict
                : Combine(verdict, right: PlanWithin(candidate, walk: walk).Verdict);
        }

        return verdict switch
        {
            TextVerdict.Text => new TextPlan(TextVerdict.Text, Read: TextRead.Runtime),
            TextVerdict.Unknown => s_unknown,
            TextVerdict.None => s_noText,
            _ => throw new InvalidOperationException($"No verdict {verdict}."),
        };
    }

    // Every instance field along the base types, private ones included, for a holder of the field
    // rule only. A value type or a product record with a text field is read field by field. Any
    // other type with a text field is unknown.
    private static TextPlan FieldPlan(Type type, PlanWalk walk)
    {
        if (HolderOf(type).Kind != HolderKind.Fields)
        {
            return s_unknown;
        }

        TextVerdict verdict = TextVerdict.None;
        foreach (FieldInfo field in InstanceFields(type))
        {
            verdict = Combine(verdict, right: PlanWithin(field.FieldType, walk: walk).Verdict);
            if (verdict == TextVerdict.Unknown)
            {
                return s_unknown;
            }
        }

        if (verdict == TextVerdict.None)
        {
            return s_noText;
        }

        bool readable = (type.IsValueType && !type.IsByRefLike) || IsRecord(type);
        return readable ? new TextPlan(TextVerdict.Text, Read: TextRead.Members) : s_unknown;
    }

    private static List<FieldInfo> InstanceFields(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        List<FieldInfo> fields = [];
        for (Type? current = type; current is not null && current != typeof(object) && current != typeof(ValueType); current = current.BaseType)
        {
            fields.AddRange(current.GetFields(flags));
        }

        fields.Sort((left, right) => left.MetadataToken.CompareTo(right.MetadataToken));
        return fields;
    }

    private static HashSet<Assembly> SearchedAssemblies(Type type)
    {
        HashSet<Assembly> assemblies = [type.Assembly, typeof(TextTableTests).Assembly];
        foreach (string name in s_productAssemblies)
        {
            _ = assemblies.Add(Assembly.Load(new AssemblyName(name)));
        }

        return assemblies;
    }

    private static List<Type> DerivedTypes(Type type)
    {
        List<Type> derived = [];
        foreach (Assembly assembly in SearchedAssemblies(type))
        {
            foreach (Type candidate in TypesIn(assembly))
            {
                if (candidate != type && (candidate.ContainsGenericParameters ? DerivesFromDefinition(candidate, type: type) : type.IsAssignableFrom(candidate)))
                {
                    derived.Add(candidate);
                }
            }
        }

        derived.Sort((left, right) => string.CompareOrdinal(left.AssemblyQualifiedName, right.AssemblyQualifiedName));
        return derived;
    }

    // A generic definition whose closed form can implement or derive from the type.
    private static bool DerivesFromDefinition(Type candidate, Type type)
    {
        Type? target = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        for (Type? current = candidate; current is not null; current = current.BaseType)
        {
            if (Matches(current, target: target))
            {
                return true;
            }
        }

        foreach (Type implemented in candidate.GetInterfaces())
        {
            if (Matches(implemented, target: target))
            {
                return true;
            }
        }

        return false;

        static bool Matches(Type candidate, Type target)
            => candidate == target || (candidate.IsGenericType && candidate.GetGenericTypeDefinition() == target);
    }

    private static Type[] TypesIn(Assembly assembly)
    {
        lock (s_planGate)
        {
            if (s_assemblyTypes.TryGetValue(assembly, out Type[]? cached))
            {
                return cached;
            }
        }

        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = [.. exception.Types.OfType<Type>()];
        }

        lock (s_planGate)
        {
            s_assemblyTypes[assembly] = types;
        }

        return types;
    }

    private static bool IsRecord(Type type)
        => type.GetMethod(name: "<Clone>$", bindingAttr: BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;

    private static bool TryDictionary(Type type, out Type key, out Type value)
    {
        if (TryMapArguments(type, key: out key, value: out value))
        {
            return true;
        }

        foreach (Type implemented in type.GetInterfaces())
        {
            if (TryMapArguments(implemented, key: out key, value: out value))
            {
                return true;
            }
        }

        key = typeof(void);
        value = typeof(void);
        return false;
    }

    private static bool TryMapArguments(Type type, out Type key, out Type value)
    {
        if (type.IsGenericType
            && type.GetGenericArguments().Length == 2
            && (type.GetGenericTypeDefinition() == typeof(IDictionary<,>)
                || type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)
                || type.GetGenericTypeDefinition() == typeof(IImmutableDictionary<,>)))
        {
            key = type.GetGenericArguments()[0];
            value = type.GetGenericArguments()[1];
            return true;
        }

        key = typeof(void);
        value = typeof(void);
        return false;
    }

    private static List<Type> SequenceElements(Type type)
    {
        List<Type> elements = [];
        foreach (Type candidate in SelfAndInterfaces(type))
        {
            if (candidate.IsGenericType && candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>) && !elements.Contains(candidate.GetGenericArguments()[0]))
            {
                elements.Add(candidate.GetGenericArguments()[0]);
            }
        }

        return elements;
    }

    private static IEnumerable<Type> SelfAndInterfaces(Type type)
    {
        yield return type;
        foreach (Type implemented in type.GetInterfaces())
        {
            yield return implemented;
        }
    }

    private static bool IsSet(Type type)
    {
        foreach (Type candidate in SelfAndInterfaces(type))
        {
            if (candidate.IsGenericType
                && candidate.GenericTypeArguments.Length == 1
                && (candidate.GetGenericTypeDefinition() == typeof(ISet<>)
                    || candidate.GetGenericTypeDefinition() == typeof(IReadOnlySet<>)
                    || candidate.GetGenericTypeDefinition() == typeof(IImmutableSet<>)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsGenericDefinition(Type type, Type definition)
        => type.IsGenericType && !type.ContainsGenericParameters && type.GetGenericTypeDefinition() == definition;

    private static bool IsDefaultImmutableArray(object? value)
    {
        if (value is null)
        {
            return false;
        }

        Type type = value.GetType();
        return type.IsValueType
            && type.IsGenericType
            && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>)
            && (bool)type.GetProperty(name: "IsDefault")!.GetValue(value)!;
    }

    // Reads the strings of a value the plan calls text. The path holds the reference values
    // being read, so a cycle stops and a shared instance under two slots reads twice.
    private static void ReadPieces(object? value, Type declared, string slot, List<TextPiece> pieces, List<object> path)
    {
        declared = UnwrapNullable(declared);
        TextPlan plan = Plan(declared, asMember: false);
        if (value is null)
        {
            if (plan.Verdict == TextVerdict.Text)
            {
                pieces.Add(new TextPiece(slot, Text: ""));
            }

            return;
        }

        if (plan.Verdict == TextVerdict.None)
        {
            CheckNoText(value, declared: declared, slot: slot, path: path);
            return;
        }

        Type runtime = value.GetType();
        if (runtime != declared)
        {
            plan = ValuePlan(runtime, declared: declared, declaredPlan: plan, slot: slot);
            declared = runtime;
        }

        if (plan.Read == TextRead.Runtime)
        {
            // An unsealed type is read by its own fields.
            plan = FieldPlan(declared, walk: new PlanWalk());
        }

        if (plan.Verdict == TextVerdict.None)
        {
            CheckNoText(value, declared: declared, slot: slot, path: path);
            return;
        }

        if (plan.Verdict != TextVerdict.Text)
        {
            throw new InvalidOperationException($"No reader for {declared.FullName} at {slot}.");
        }

        if (IsDefaultImmutableArray(value))
        {
            pieces.Add(new TextPiece(slot, Text: ""));
            return;
        }

        bool tracked = !value.GetType().IsValueType && value is not string;
        if (tracked)
        {
            foreach (object outer in path)
            {
                if (ReferenceEquals(outer, value))
                {
                    return;
                }
            }

            path.Add(value);
        }

        try
        {
            ReadShape(value, declared: declared, read: plan.Read, slot: slot, pieces: pieces, path: path);
        }
        finally
        {
            if (tracked)
            {
                path.RemoveAt(path.Count - 1);
            }
        }
    }

    // A text verdict holds only for the type it was proven for. A value of another type is read
    // by the plan of its own type: under a runtime read when that type comes from the
    // assemblies the read proved, and otherwise when its own plan has the verdict of its slot.
    // Any other value is unknown.
    private static TextPlan ValuePlan(Type runtime, Type declared, TextPlan declaredPlan, string slot)
    {
        TextPlan plan = Plan(runtime, asMember: false);
        bool covered = declaredPlan.Read == TextRead.Runtime ? SearchedAssemblies(declared).Contains(runtime.Assembly) : plan.Verdict == declaredPlan.Verdict;
        return covered && plan.Verdict != TextVerdict.Unknown ? plan : throw new UnknownValueException(slot, valueType: runtime);
    }

    // A value whose type the plan of its slot does not cover, or that no reader visits whole.
    private sealed class UnknownValueException(string slot, Type valueType)
        : Exception($"The value at slot '{slot}' is a {valueType.FullName}, which the plan of its slot does not cover.")
    {
        internal string Slot { get; } = slot;

        internal Type ValueType { get; } = valueType;
    }

    // A no-text verdict needs no check of the value only when the slot is closed: its type and
    // every type it holds admit no other runtime type. A value under an open slot is checked,
    // and so is every value it holds: each one needs a type whose own plan is no text.
    private static void CheckNoText(object? value, Type declared, string slot, List<object> path)
    {
        declared = UnwrapNullable(declared);
        if (value is null || IsClosed(declared))
        {
            return;
        }

        Type runtime = value.GetType();
        if (runtime != declared)
        {
            if (Plan(runtime, asMember: false).Verdict != TextVerdict.None)
            {
                throw new UnknownValueException(slot, valueType: runtime);
            }

            if (IsClosed(runtime))
            {
                return;
            }
        }

        // Default storage holds no live values.
        if (IsDefaultImmutableArray(value))
        {
            return;
        }

        bool tracked = !runtime.IsValueType;
        if (tracked)
        {
            foreach (object outer in path)
            {
                if (ReferenceEquals(outer, value))
                {
                    return;
                }
            }

            path.Add(value);
        }

        try
        {
            CheckContents(value, type: runtime, slot: slot, path: path);
        }
        finally
        {
            if (tracked)
            {
                path.RemoveAt(path.Count - 1);
            }
        }
    }

    // Checks each value a no-text value holds: the entries of its storage, else its fields. Any
    // other holder is unknown before any of its code runs.
    private static void CheckContents(object value, Type type, string slot, List<object> path)
    {
        Holder holder = HolderOf(type);
        if (holder.Kind == HolderKind.Storage)
        {
            Storage storage = holder.Storage!;
            // The census does not run a value factory that nothing has run yet.
            if (IsGenericDefinition(type, definition: typeof(Lazy<>)) && !(bool)type.GetProperty("IsValueCreated")!.GetValue(value)!)
            {
                throw new UnknownValueException(slot, valueType: type);
            }

            int encounter = 0;
            foreach (StorageEntry entry in storage.Entries(value))
            {
                CheckNoText(entry.Value, declared: entry.Declared, slot: slot + (storage.IsSet ? EncounterSlot(encounter) : entry.Slot), path: path);
                encounter++;
            }

            return;
        }

        if (holder.Kind != HolderKind.Fields)
        {
            throw new UnknownValueException(slot, valueType: type);
        }

        foreach ((FieldInfo field, string name) in SlotFields(type))
        {
            CheckNoText(field.GetValue(value), declared: field.FieldType, slot: slot + "." + name, path: path);
        }
    }

    // The place of an entry of a set in the order the set gave it, before any sort.
    private static string EncounterSlot(int encounter) => "[encounter " + encounter.ToString(CultureInfo.InvariantCulture) + "]";

    // A closed type admits no runtime type but itself, and every type it holds is closed: a
    // proven leaf, a string, a value type or sealed class whose storage children, element or
    // fields are closed, or an array of a closed element. An interface, an abstract class, an
    // unsealed class, the metadata slots Type and TypeInfo, and a slot or unknown holder are
    // open.
    private static bool IsClosed(Type type)
    {
        List<Type> pending = [];
        bool closed = ClosedWithin(type, path: [], pending: pending);
        if (closed)
        {
            lock (s_planGate)
            {
                foreach (Type settled in pending)
                {
                    s_closed[settled] = true;
                }
            }
        }

        return closed;
    }

    // A type met again on the path is assumed closed. An open answer holds whatever the path
    // assumed, so it is kept at once. A closed answer is kept once the outermost type settles
    // closed.
    private static bool ClosedWithin(Type type, List<Type> path, List<Type> pending)
    {
        type = UnwrapNullable(type);
        if (LeafPlan(type) is TextPlan leaf)
        {
            return leaf.Verdict != TextVerdict.Unknown && !IsMetadataSlot(type);
        }

        lock (s_planGate)
        {
            if (s_closed.TryGetValue(type, value: out bool cached))
            {
                return cached;
            }
        }

        if (path.Contains(type))
        {
            return true;
        }

        path.Add(type);
        bool closed;
        try
        {
            closed = ClosedCore(type, path: path, pending: pending);
        }
        finally
        {
            path.RemoveAt(path.Count - 1);
        }

        if (closed)
        {
            pending.Add(type);
        }
        else
        {
            lock (s_planGate)
            {
                s_closed[type] = false;
            }
        }

        return closed;
    }

    private static bool ClosedCore(Type type, List<Type> path, List<Type> pending)
    {
        if (type.HasElementType)
        {
            return ClosedWithin(type.GetElementType()!, path: path, pending: pending);
        }

        if (!type.IsValueType && !type.IsSealed)
        {
            return false;
        }

        Holder holder = HolderOf(type);
        List<Type> contents;
        switch (holder.Kind)
        {
            case HolderKind.Storage:
                contents = [.. holder.Storage!.Children];
                break;
            case HolderKind.Element:
                contents = [holder.Element!];
                break;
            case HolderKind.Fields:
                contents = [.. InstanceFields(type).Select(field => field.FieldType)];
                break;
            case HolderKind.Slot:
            case HolderKind.Unknown:
            default:
                return false;
        }

        foreach (Type content in contents)
        {
            if (!ClosedWithin(content, path: path, pending: pending))
            {
                return false;
            }
        }

        return true;
    }

    private static void ReadShape(object value, Type declared, TextRead read, string slot, List<TextPiece> pieces, List<object> path)
    {
        switch (read)
        {
            case TextRead.String:
                pieces.Add(new TextPiece(slot, Text: (string)value));
                break;
            case TextRead.Storage:
                ReadStorage(value, storage: StorageOf(declared)!, slot: slot, pieces: pieces, path: path);
                break;
            case TextRead.Members:
                ReadMembers(value, slot: slot, pieces: pieces, path: path);
                break;
            case TextRead.None:
            case TextRead.Runtime:
            case TextRead.Slot:
            default:
                throw new InvalidOperationException($"No reader for {read} at {slot}.");
        }
    }

    // Reads every entry of a storage under its full slot. A set reads each entry apart and
    // sorts the entries by their strings. A child of a set that fails names its place in the
    // order the set gave it, since no sort has run.
    private static void ReadStorage(object value, Storage storage, string slot, List<TextPiece> pieces, List<object> path)
    {
        if (!storage.IsSet)
        {
            foreach (StorageEntry entry in storage.Entries(value))
            {
                ReadPieces(entry.Value, declared: entry.Declared, slot: slot + entry.Slot, pieces: pieces, path: path);
            }

            return;
        }

        List<(string Sort, List<TextPiece> Pieces)> groups = [];
        int encounter = 0;
        foreach (StorageEntry entry in storage.Entries(value))
        {
            List<TextPiece> group = [];
            try
            {
                ReadPieces(entry.Value, declared: entry.Declared, slot: "", pieces: group, path: path);
            }
            catch (UnknownValueException exception)
            {
                throw new UnknownValueException(slot + EncounterSlot(encounter) + exception.Slot, valueType: exception.ValueType);
            }

            groups.Add((string.Join(separator: "\u001f", values: group.Select(piece => piece.Text)), group));
            encounter++;
        }

        groups = [.. groups.OrderBy(group => group.Sort, comparer: StringComparer.Ordinal)];
        for (int index = 0; index < groups.Count; index++)
        {
            string prefix = slot + Index(index);
            foreach (TextPiece piece in groups[index].Pieces)
            {
                pieces.Add(piece with { Slot = prefix + piece.Slot });
            }
        }
    }

    private static void ReadMembers(object value, string slot, List<TextPiece> pieces, List<object> path)
    {
        foreach ((FieldInfo field, string name) in SlotFields(value.GetType()))
        {
            ReadPieces(field.GetValue(value), declared: field.FieldType, slot: slot + "." + name, pieces: pieces, path: path);
        }
    }

    // The fields of a type with the name a slot shows: the property a field backs or matches by
    // name, else the field name.
    private static List<(FieldInfo Field, string Name)> SlotFields(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        List<string> propertyNames = [.. type.GetProperties(flags).Select(property => property.Name)];
        List<(FieldInfo Field, string Name)> fields = [];
        foreach (FieldInfo field in InstanceFields(type))
        {
            string name = field.Name;
            if (name.StartsWith('<'))
            {
                name = name[1..name.IndexOf('>', comparisonType: StringComparison.Ordinal)];
            }

            string normalized = name.Replace("_", "", comparisonType: StringComparison.Ordinal);
            string? property = propertyNames.FirstOrDefault(propertyName => propertyName.Replace("_", "", comparisonType: StringComparison.Ordinal).Equals(normalized, comparisonType: StringComparison.OrdinalIgnoreCase));
            fields.Add((field, property ?? name));
        }

        return fields;
    }

    private static string FormatKeySlot(object? key) => key switch
    {
        null => "[null]",
        string text => "[\"" + text.Replace("\\", "\\\\", comparisonType: StringComparison.Ordinal).Replace("\"", "\\\"", comparisonType: StringComparison.Ordinal) + "\"]",
        int integer => "[" + integer.ToString(CultureInfo.InvariantCulture) + "]",
        _ => "[" + Convert.ToString(key, provider: CultureInfo.InvariantCulture) + "]",
    };

    private static bool MentionsParameter(Type type)
    {
        if (type.IsGenericParameter)
        {
            return true;
        }

        if (type.HasElementType && MentionsParameter(type.GetElementType()!))
        {
            return true;
        }

        if (!type.IsGenericType)
        {
            return false;
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            if (MentionsParameter(argument))
            {
                return true;
            }
        }

        return false;
    }

    // Fills every type parameter with string for the name a pin uses. A constraint that string
    // breaks leaves no closed form.
    private static bool TryClose(Type declaringType, Type memberType, out Type closedDeclaring, out Type closedMember)
    {
        closedDeclaring = declaringType;
        closedMember = memberType;
        Type[] parameters = declaringType.GetGenericArguments();
        if (parameters.Length == 0)
        {
            return !memberType.ContainsGenericParameters;
        }

        Type[] filled = new Type[parameters.Length];
        Array.Fill(filled, value: typeof(string));
        try
        {
            closedDeclaring = declaringType.GetGenericTypeDefinition().MakeGenericType(filled);
            closedMember = Substitute(memberType, parameters: parameters, filled: filled);
        }
        catch (ArgumentException)
        {
            return false;
        }

        return !closedMember.ContainsGenericParameters;
    }

    private static Type Substitute(Type type, Type[] parameters, Type[] filled)
    {
        if (type.IsGenericParameter)
        {
            for (int index = 0; index < parameters.Length; index++)
            {
                if (parameters[index].GenericParameterPosition == type.GenericParameterPosition && parameters[index].DeclaringType == type.DeclaringType)
                {
                    return filled[index];
                }
            }

            return type;
        }

        if (type.HasElementType)
        {
            Type element = Substitute(type.GetElementType()!, parameters: parameters, filled: filled);
            if (type.IsArray)
            {
                int rank = type.GetArrayRank();
                return rank == 1 ? element.MakeArrayType() : element.MakeArrayType(rank);
            }

            if (type.IsByRef)
            {
                return element.MakeByRefType();
            }

            if (type.IsPointer)
            {
                return element.MakePointerType();
            }
        }

        if (!type.IsGenericType)
        {
            return type;
        }

        Type[] arguments = type.GetGenericArguments();
        Type[] replaced = new Type[arguments.Length];
        for (int index = 0; index < arguments.Length; index++)
        {
            replaced[index] = Substitute(arguments[index], parameters: parameters, filled: filled);
        }

        return type.GetGenericTypeDefinition().MakeGenericType(replaced);
    }

    private sealed class PlainRow
    {
        internal string Text { get; } = "kept";
    }

    [Fact]
    public void EachTextShapeReadsBackItsStrings()
    {
        string[] texts = ["a", "b"];
        AssertReads(texts, expected: ["a", "b"]);
        string[][] jagged = [["a"], ["b", "c"]];
        AssertReads(jagged, expected: ["a", "b", "c"]);
        string[,] grid = new string[1, 2];
        grid[0, 0] = "left";
        grid[0, 1] = "right";
        AssertReads(grid, expected: ["left", "right"]);
        List<string> list = ["a", "b"];
        AssertReads(list, expected: ["a", "b"]);
        List<List<string>> nested = [["a"], ["b"]];
        AssertReads(nested, expected: ["a", "b"]);
        Dictionary<int, string> byNumber = new() { [10] = "ten", [2] = "two" };
        AssertReads(byNumber, expected: ["two", "ten"]);
        Dictionary<string, int> byName = new() { ["b"] = 1, ["a"] = 2 };
        AssertReads(byName, expected: ["a", "b"]);
        Dictionary<string, string> both = new() { ["b"] = "B", ["a"] = "A" };
        AssertReads(both, expected: ["a", "A", "b", "B"]);
        AssertReads(byName.ToFrozenDictionary(), expected: ["a", "b"]);
        AssertReads(("a", "b"), expected: ["a", "b"]);
        AssertReads((1, ("inner", 2)), expected: ["inner"]);
        AssertReads(Tuple.Create("a", "b"), expected: ["a", "b"]);
        AssertReads(new Lazy<string>(valueFactory: () => "later"), expected: ["later"]);
        AssertReads(new Lazy<IReadOnlyList<string>>(valueFactory: () => new List<string> { "later" }), expected: ["later"]);

        // A collection expression under an interface type builds a wrapper of the compiler, read
        // as the array or list it holds.
        AssertReads(new Lazy<IReadOnlyList<string>>(valueFactory: () => ["later"]), expected: ["later"]);
        IReadOnlyList<string> single = ["one"];
        IReadOnlyList<string> several = ["one", "two"];
        IReadOnlyList<string> spread = [.. Enumerable.Repeat(element: "spread", count: 2)];
        Assert.Equal(["<>z__ReadOnlySingleElementList`1", "<>z__ReadOnlyArray`1", "<>z__ReadOnlyList`1"], [single.GetType().Name, several.GetType().Name, spread.GetType().Name]);
        AssertReads(single, expected: ["one"]);
        AssertReads(several, expected: ["one", "two"]);
        AssertReads(spread, expected: ["spread", "spread"]);
        AssertReads(new Memory<string>(["mem"]), expected: ["mem"]);
        AssertReads(new ReadOnlyMemory<string>(["rom"]), expected: ["rom"]);
        AssertReads(new KeyValuePair<string, int>("key", 1), expected: ["key"]);
        List<KeyValuePair<string, int>> pairs = [new("key", 1)];
        AssertReads(pairs, expected: ["key"]);
        StringCollection strings = ["one"];
        AssertReads(strings, expected: ["one"]);
        // Each entry of a Delphi string list holds an object beside its string, and the object
        // slot holds anything, so the list is unknown.
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(DelphiStringList), asMember: false).Verdict);
        StringDictionary names = new() { { "b", "B" }, { "a", "A" } };
        AssertReads(names, expected: ["a", "A", "b", "B"]);
        NameValueCollection values = new() { { "b", "B" }, { "a", "A" } };
        AssertReads(values, expected: ["a", "A", "b", "B"]);
        List<UnlistedShapes.HiddenRow> hidden = [new("hid")];
        AssertReads(hidden, expected: ["hid"]);
        List<UnlistedShapes.IRowContract> rows = [new UnlistedShapes.RowContract("row")];
        AssertReads(rows, expected: ["row"]);
        List<UnlistedShapes.RowBase> derived = [new UnlistedShapes.RowDerived("derived")];
        AssertReads(derived, expected: ["derived"]);
        ImmutableArray<string> immutable = ["imm"];
        AssertReads(immutable, expected: ["imm"]);
        ImmutableArray<ImmutableArray<string>> nestedImmutable = [["nest"]];
        AssertReads(nestedImmutable, expected: ["nest"]);
        ImmutableHashSet<string> nameset = ["zeta", "alpha"];
        AssertReads(nameset, expected: ["alpha", "zeta"]);
        (string Text, int Number)[] tupleArray = [("a", 1)];
        AssertReads(tupleArray, expected: ["a"]);
        string weakKey = new('w', count: 2);
        ConditionalWeakTable<string, string> weakTable = [];
        weakTable.Add(weakKey, value: "weak");
        AssertUnknownOrReads(weakTable, expected: ["ww", "weak"]);
        GC.KeepAlive(weakKey);

        // The shapes the fold 3 reader called opaque answer unknown or read back their strings.
        using (ThreadLocal<List<string>> local = new(() => ["local"]))
        {
            _ = local.Value;
            AssertUnknownOrReads(local, expected: ["local"]);
        }

        string[] target = ["target"];
        AssertUnknownOrReads(new WeakReference<string[]>(target), expected: ["target"]);
        GC.KeepAlive(target);
        AssertUnknownOrReads(Task.FromResult<string[]>(["done"]), expected: ["done"]);
        AssertUnknownOrReads(new ProbeShapes.Holder<string>("held"), expected: ["held"]);
        AssertUnknownOrReads(new ProbeShapes.Holder<List<string>>(["held"]), expected: ["held"]);
        PriorityQueue<string, int> queue = new();
        queue.Enqueue("second", priority: 2);
        queue.Enqueue("first", priority: 1);
        AssertUnknownOrReads(queue, expected: ["first", "second"]);

        // A shared instance under two slots reads twice.
        string[] inner = ["shared"];
        AssertReads(new[] { inner, inner }, expected: ["shared", "shared"]);
        ProbeShapes.TextRecord row = new("row");
        AssertReads(new List<ProbeShapes.TextRecord> { row, row }, expected: ["row", "row"]);

        Assert.Equal(TextVerdict.None, Plan(typeof(string), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(ArrayList), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(List<object>), asMember: true).Verdict);
        Assert.Equal(TextVerdict.None, Plan(typeof(Action<string>), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(PlainRow), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(List<PlainRow>), asMember: true).Verdict);
        Assert.Equal(TextVerdict.Unknown, Plan(typeof(object), asMember: true).Verdict);

        FieldInfo generic = typeof(UnlistedShapes.Open<>).GetField(name: "GenericTexts", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
        StaticShape genericShape = ClassifyStatic(generic.DeclaringType!, memberName: generic.Name, memberType: generic.FieldType);
        Assert.Equal(TextVerdict.Unknown, genericShape.Verdict);
        FieldInfo array = typeof(UnlistedShapes.Open<>).GetField(name: "ArrayTexts", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(TextVerdict.Unknown, ClassifyStatic(array.DeclaringType!, memberName: array.Name, memberType: array.FieldType).Verdict);
        FieldInfo closed = typeof(UnlistedShapes.Open<>).GetField(name: "Texts", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)!;
        Assert.Equal(TextVerdict.Text, ClassifyStatic(closed.DeclaringType!, memberName: closed.Name, memberType: closed.FieldType).Verdict);
    }

    private static void AssertReads(object value, string[] expected)
    {
        TextPlan plan = Plan(value.GetType(), asMember: true);
        Assert.Equal(TextVerdict.Text, plan.Verdict);
        Assert.NotEqual(TextRead.None, plan.Read);
        string[] read = TextsOf(value, declared: value.GetType());
        Assert.NotEmpty(expected);
        Assert.NotEmpty(read);
        Assert.Equal(expected, read);
    }

    // A filled sample answers unknown, which fails the walk by name, or reads back its strings.
    private static void AssertUnknownOrReads(object value, string[] expected)
    {
        if (Plan(value.GetType(), asMember: true).Verdict != TextVerdict.Unknown)
        {
            AssertReads(value, expected: expected);
        }
    }
}
