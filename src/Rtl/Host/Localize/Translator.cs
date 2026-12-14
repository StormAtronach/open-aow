namespace Aow.Rtl.Localize;

public sealed record TranslationTarget(string ClassName, string PropertyName, int Options = 0)
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("TranslationTarget does not support identity hashing on the game thread (issue 417).");
}

public static class TranslatorProperties
{
    internal sealed record Binding(Type Type, string Name, Func<Component, string[]> Read,
        Action<Component, string[]> Write, bool IsList)
    {
        // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("Binding does not support identity hashing on the game thread (issue 417).");
    }

    // Keyed by the property name only: a Type key takes the type's identity hash, which moves the
    // game thread's hash sequence (issue 417). The few bindings of one name are told apart by
    // reference equality of their types.
    private static readonly Dictionary<string, List<Binding>> s_bindings = [];

    public static void Register<T>(string name, Func<T, string> read, Action<T, string> write) where T : Component
        => Add(new(typeof(T), name, Read: component => [read((T)component)],
            Write: (component, values) => write((T)component, values[0]), IsList: false));

    private static void Add(Binding binding)
    {
        if (!s_bindings.TryGetValue(binding.Name, out List<Binding>? bindings))
        {
            s_bindings.Add(binding.Name, bindings = []);
        }

        int index = bindings.FindIndex(existing => existing.Type == binding.Type);
        if (index < 0)
        {
            bindings.Add(binding);
        }
        else
        {
            bindings[index] = binding;
        }
    }

    public static void RegisterStrings<T>(string name, Func<T, DelphiStringCollection?> read) where T : Component
    {
        Add(new(typeof(T), name, Read: component =>
        {
            DelphiStringCollection? strings = read((T)component);
            return strings is null ? [] : [.. Enumerable.Range(0, strings.Count).Select(i => strings[i])];
        }, Write: (component, values) =>
        {
            DelphiStringCollection? strings = read((T)component);
            if (strings is null)
            {
                return;
            }

            strings.BeginUpdate();
            try
            {
                strings.Clear();
                foreach (string value in values)
                {
                    _ = strings.Add(value);
                }
            }
            finally
            {
                strings.EndUpdate();
            }
        }, IsList: true));
    }

    internal static Binding? Find(Type type, string name)
    {
        if (!s_bindings.TryGetValue(name, out List<Binding>? bindings))
        {
            return null;
        }

        for (Type? current = type; current is not null; current = current.BaseType)
        {
            foreach (Binding binding in bindings)
            {
                if (binding.Type == current)
                {
                    return binding;
                }
            }
        }

        return null;
    }
}

public class IvCustomTranslator(Component? owner = null) : Component(owner)
{
    // The untranslated values of each translated component, found by reference. A weak table
    // takes each component's identity hash on the game thread (issue 417). The ephemeron entries
    // keep the weak table's lifetime.
    private readonly EphemeronList<Component, Dictionary<string, string[]>> _nativeValues = new();

    public string DictionaryName { get; set; } = "AoW";
    public IList<TranslationTarget> TargetsData { get; } = [];
    public MldDictionary? Dictionary { get; init; }
    public int? Language { get; set; }

    public virtual void Translate()
    {
        if (Owner is not null)
        {
            Translate(Owner);
        }
    }

    public void ClearNativeValues() => _nativeValues.Clear();

    private Dictionary<string, string[]> NativeValues(Component component)
        => _nativeValues.GetOrAdd(component, create: static () => []);

    public void Translate(Component module)
    {
        MldDictionary dictionary = Dictionary ?? LocalizationRuntime.Dictionary(DictionaryName, Language);
        if (Language is int language && dictionary.Language != language)
        {
            dictionary.SetLanguage(language);
        }

        string form = NameTable.Delphi(module.GetType());
        Visit(module);

        void Visit(Component component)
        {
            foreach (TranslationTarget target in TargetsData)
            {
                if (!Matches(component.GetType(), name: target.ClassName))
                {
                    continue;
                }

                string name = target.PropertyName;
                TranslatorProperties.Binding? binding = TranslatorProperties.Find(component.GetType(), name);
                if (binding is null)
                {
                    continue;
                }

                Dictionary<string, string[]> values = NativeValues(component);
                if (!values.TryGetValue(name, out string[]? native))
                {
                    native = binding.Read(component);
                    values.Add(name, native);
                }
                string componentName = ReferenceEquals(component, module) ? "" : component.Name;
                if (binding.IsList)
                {
                    if (native.Length == 0)
                    {
                        continue;
                    }

                    string joined = Join(native);
                    string translated = dictionary.TranslateContext(joined, form, component: componentName);
                    binding.Write(component, translated == joined ? native : Split(translated));
                }
                else
                {
                    binding.Write(component, [dictionary.TranslateContext(native[0], form, component: componentName)]);
                }
            }
            for (int index = 0; index < component.ComponentCount; index++)
            {
                Visit(component.Components[index]);
            }
        }
    }

    private static bool Matches(Type type, string name)
    {
        if (name.Length == 0)
        {
            return true;
        }

        for (Type? current = type; current is not null; current = current.BaseType)
        {
            if (NameTable.Delphi(current) == name)
            {
                return true;
            }
        }

        return false;
    }

    private static string Join(string[] values) => string.Join(separator: "<eol>", value: values);

    private static string[] Split(string value)
    {
        List<string> result = [];
        do
        {
            int marker = DelphiStrings.Pos("<eol>", haystack: value);
            int lineFeed = DelphiStrings.Pos("\n", haystack: value);
            if (marker != 0 && (lineFeed == 0 || marker < lineFeed))
            {
                result.Add(DelphiStrings.Copy(value, index: 1, count: marker - 1));
                value = DelphiStrings.Copy(value, index: marker + 5, count: value.Length - marker - 4);
            }
            else if (lineFeed != 0)
            {
                // The same break as TranslateTextStream. A carriage return that touches no line feed stays.
                LineFeedSplit.Cut cut = LineFeedSplit.BreakAt(value, lineFeed: lineFeed);
                result.Add(DelphiStrings.Copy(value, index: 1, count: cut.LineLength));
                value = DelphiStrings.Copy(value, index: cut.Next, count: value.Length - cut.Next + 1);
            }
            else
            {
                result.Add(value);
                break;
            }
        }
        while (value.Length > 0);
        return [.. result];
    }
}
