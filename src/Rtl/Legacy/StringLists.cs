using static Aow.Rtl.DelphiFormat;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Rtl;

public sealed class IndexedProperty<TKey, TValue>(Func<TKey, TValue> get, Action<TKey, TValue>? set = null) where TKey : notnull
{
    public TValue this[TKey key]
    {
        get => get(key); set
        {
            if (set is null)
            {
                throw new InvalidOperationException("Read-only property");
            }

            set(key, value);
        }
    }
}

public abstract class DelphiStringCollection : Persistent, IReadOnlyList<string>
{
    protected int UpdateCount { get; private set; }

    public abstract int Count { get; }
    public virtual int Capacity { get => Count; set { } }
    public abstract string this[int index] { get; set; }

    protected virtual object? GetObject(int index) => null;

    protected virtual void PutObject(int index, object? value) { }

    public IndexedProperty<int, string> Strings => new(i => this[i], (i, s) => this[i] = s);
    public IndexedProperty<int, object?> Objects => new(GetObject, set: PutObject);

    // CLASSES.PAS TStrings.GetName, GetValue and SetValue.
    public IndexedProperty<int, string> Names => new(i =>
    {
        string s = this[i];
        return Copy(s, index: 1, count: Pos((string?)"=", haystack: (string?)s) - 1);
    });

    public IndexedProperty<string, string> Values => new(name =>
    {
        int i = IndexOfName(name);
        return i < 0 ? "" : Copy(this[i], index: name.Length + 2, count: int.MaxValue);
    }, (name, value) =>
    {
        int i = IndexOfName(name);
        if (value.Length > 0)
        {
            if (i < 0)
            {
                i = Add("");
            }

            this[i] = $"{name}={value}";
        }
        else if (i >= 0)
        {
            Delete(i);
        }
    });

    // CLASSES.PAS TStrings.Add, AddObject and InsertObject.
    public virtual int Add(string value)
    {
        int i = Count;
        Insert(i, value);
        return i;
    }

    public int AddObject(string value, object? item)
    {
        int i = Add(value);
        PutObject(i, value: item);
        return i;
    }

    public void InsertObject(int index, string value, object? item)
    {
        Insert(index, value);
        PutObject(index, value: item);
    }

    public abstract void Insert(int index, string value);
    public abstract void Delete(int index);
    public abstract void Clear();

    // CLASSES.PAS TStrings.IndexOf, IndexOfName and IndexOfObject.
    public virtual int IndexOf(string value) => this.FindIndex(item => AnsiCompareText(item, value) == 0);

    // Pos, Copy and AnsiCompareText only read the string. The enumerator yields this[i].
    public int IndexOfName(string name) => this.FindIndex(value =>
    {
        int separator = Pos((string?)"=", haystack: (string?)value);
        return separator > 0 && AnsiCompareText(Copy(value, index: 1, count: separator - 1), b: name) == 0;
    });

    public int IndexOfObject(object? item)
    {
        for (int i = 0; i < Count; i++)
        {
            if (ReferenceEquals(GetObject(i), item))
            {
                return i;
            }
        }

        return -1;
    }

    // CLASSES.PAS TStrings.GetTextStr and SetTextStr. The reader stops at NUL.
    public string Text
    {
        get => string.Concat(this.Select(static line => $"{line}\r\n"));
        set
        {
            BeginUpdate();
            try
            {
                Clear();
                int p = 1;
                while (p <= value.Length && value[p - 1] != 0)
                {
                    int start = p;
                    while (p <= value.Length && value[p - 1] is not ('\0' or '\n' or '\r'))
                    {
                        p++;
                    }

                    _ = Add(Copy(value, index: start, count: p - start));
                    if (p <= value.Length && value[p - 1] == 13)
                    {
                        p++;
                    }

                    if (p <= value.Length && value[p - 1] == 10)
                    {
                        p++;
                    }
                }
            }
            finally
            {
                EndUpdate();
            }
        }
    }

    // CLASSES.PAS TStrings.GetCommaText and SetCommaText.
    public string CommaText
    {
        get
        {
            if (Count == 1 && this[0].Length == 0)
            {
                return "\"\"";
            }

            string text = "";
            for (int i = 0; i < Count; i++)
            {
                string s = this[i];
                bool quote = false;
                for (int p = 1; p <= s.Length && s[p - 1] != 0; p++)
                {
                    if (s[p - 1] is <= (char)32 or '"' or ',')
                    {
                        quote = true;
                        break;
                    }
                }

                if (quote)
                {
                    s = $"\"{s.Replace("\"", "\"\"")}\"";
                }

                if (i > 0)
                {
                    text += ",";
                }

                text += s;
            }
            return text;
        }
        set
        {
            BeginUpdate();
            try
            {
                Clear();
                int p = 1;
                byte At() => p <= value.Length ? Cp1252.Byte(value[p - 1]) : (byte)0;
                void Spaces()
                {
                    while (At() is >= 1 and <= 32)
                    {
                        p++;
                    }
                }
                Spaces();
                while (At() != 0)
                {
                    string s = "";
                    if (At() == 34)
                    {
                        p++;
                        while (At() != 0)
                        {
                            // The char itself, so a char outside the table stays itself (strings.md 2.6).
                            char character = value[p - 1];
                            byte c = At();
                            p++;
                            if (c == 34)
                            {
                                if (At() != 34)
                                {
                                    break;
                                }

                                p++;
                            }
                            s += character;
                        }
                    }
                    else
                    {
                        int start = p;
                        while (At() is > 32 and not 44)
                        {
                            p++;
                        }

                        s = Copy(value, index: start, count: p - start);
                    }
                    _ = Add(s);
                    Spaces();
                    if (At() == 44)
                    {
                        p++;
                        Spaces();
                    }
                }
            }
            finally
            {
                EndUpdate();
            }
        }
    }

    // CLASSES.PAS TStrings.BeginUpdate, EndUpdate and SetUpdateState.
    public void BeginUpdate()
    {
        if (UpdateCount == 0)
        {
            SetUpdateState(true);
        }

        UpdateCount++;
    }

    public void EndUpdate()
    {
        UpdateCount--;
        if (UpdateCount == 0)
        {
            SetUpdateState(false);
        }
    }

    protected virtual void SetUpdateState(bool updating) { }

    // CLASSES.PAS TStrings.AddStrings and Assign.
    public void AddStrings(DelphiStringCollection source)
    {
        BeginUpdate();
        try
        {
            int count = source.Count;
            for (int i = 0; i < count; i++)
            {
                _ = AddObject(source[i], item: source.Objects[i]);
            }
        }
        finally
        {
            EndUpdate();
        }
    }

    public override void Assign(Persistent? source)
    {
        if (source is not DelphiStringCollection strings)
        {
            base.Assign(source);
            return;
        }
        BeginUpdate();
        try
        {
            Clear();
            AddStrings(strings);
        }
        finally
        {
            EndUpdate();
        }
    }

    // CLASSES.PAS TStrings.Exchange and Move.
    public virtual void Exchange(int first, int second)
    {
        BeginUpdate();
        try
        {
            string s = this[first];
            object? o = GetObject(first);
            this[first] = this[second];
            PutObject(first, value: GetObject(second));
            this[second] = s;
            PutObject(second, value: o);
        }
        finally
        {
            EndUpdate();
        }
    }

    public void Move(int current, int target)
    {
        if (current == target)
        {
            return;
        }

        BeginUpdate();
        try
        {
            string s = this[current];
            object? o = GetObject(current);
            Delete(current);
            InsertObject(target, value: s, item: o);
        }
        finally
        {
            EndUpdate();
        }
    }

    // CLASSES.PAS TStrings.LoadFromStream and SaveToStream.
    public virtual void LoadFromStream(Stream stream)
    {
        BeginUpdate();
        try
        {
            byte[] bytes = new byte[(int)(stream.Length - stream.Position)];
            int read = stream.Read(bytes);
            if (read < bytes.Length)
            {
                Array.Clear(bytes, index: read, length: bytes.Length - read);
            }

            Text = Cp1252.Decode(bytes);
        }
        finally
        {
            EndUpdate();
        }
    }

    public virtual void SaveToStream(Stream stream) => stream.WriteBuffer(Cp1252.Encode(Text));

    // CLASSES.PAS TStrings.LoadFromFile and SaveToFile.
    public void LoadFromFile(string name)
    {
        using Stream stream = OpenFile(name, mode: FileOpenMode.Read);
        LoadFromStream(stream);
    }

    public void SaveToFile(string name)
    {
        using Stream stream = OpenFile(name, mode: FileOpenMode.Create);
        SaveToStream(stream);
    }

    // CLASSES.PAS TStrings.Error. The message selects the .NET exception.
    public static void Error(string message, int data)
    {
        string text = Format(message, data);
        if (message.AsSpan().StartsWith("List index out of bounds")
            || message.AsSpan().StartsWith("List capacity out of bounds"))
        {
            throw new ArgumentOutOfRangeException(paramName: null, message: text);
        }

        if (message.AsSpan().StartsWith("Operation not allowed on sorted string list"))
        {
            throw new InvalidOperationException(text);
        }

        throw new ArgumentException(text);
    }

    // The strings from the first to the last in index order, read through the indexer. Each step
    // reads the count again, as the index loop over a live count does.
    public IEnumerator<string> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public enum Duplicates : byte { Ignore, Accept, Error }

public class DelphiStringList : DelphiStringCollection
{
    private record struct StringItem(string Text, object? Object)
    {
        // The default hash reaches the identity hash of a reference field, and game code takes no identity hash (issue 417).
        public override readonly int GetHashCode()
            => throw new NotSupportedException("StringItem does not support identity hashing on the game thread (issue 417).");
    }

    private StringItem[] items = [];
    private int count;

    public override int Count => count;

    // CLASSES.PAS TStringList.SetCapacity.
    public override int Capacity
    {
        get => items.Length; set
        {
            if (value < count)
            {
                Error("List capacity out of bounds (%d)", data: value);
            }

            Array.Resize(ref items, newSize: value);
        }
    }

    public Duplicates Duplicates { get; set; }
    public NotifyEvent<DelphiStringList>? OnChange { get; set; }
    public NotifyEvent<DelphiStringList>? OnChanging { get; set; }

    // CLASSES.PAS TStringList.Changed, Changing and SetUpdateState.
    protected virtual void Changed()
    {
        if (UpdateCount == 0)
        {
            OnChange?.Invoke(this);
        }
    }

    protected virtual void Changing()
    {
        if (UpdateCount == 0)
        {
            OnChanging?.Invoke(this);
        }
    }

    protected override void SetUpdateState(bool updating)
    {
        if (updating)
        {
            Changing();
        }
        else
        {
            Changed();
        }
    }

    private void Check(int index)
    {
        if (index < 0 || index >= count)
        {
            Error("List index out of bounds (%d)", data: index);
        }
    }

    // CLASSES.PAS TStringList.Get and Put.
    public override string this[int index]
    {
        get
        {
            Check(index);
            return items[index].Text;
        }
        set
        {
            if (Sorted)
            {
                Error("Operation not allowed on sorted string list", data: 0);
            }

            Check(index);
            Changing();
            items[index].Text = value;
            Changed();
        }
    }

    // CLASSES.PAS TStringList.GetObject and PutObject.
    protected override object? GetObject(int index)
    {
        Check(index);
        return items[index].Object;
    }

    protected override void PutObject(int index, object? value)
    {
        Check(index);
        Changing();
        items[index].Object = value;
        Changed();
    }

    // CLASSES.PAS TStringList.SetSorted.
    public bool Sorted
    {
        get; set
        {
            if (field == value)
            {
                return;
            }

            if (value)
            {
                Sort();
            }

            field = value;
        }
    }

    // CLASSES.PAS TStringList.Grow.
    private void Grow() => Capacity += Capacity > 64 ? Capacity / 4 : Capacity > 8 ? 16 : 4;

    // CLASSES.PAS TStringList.InsertItem.
    private void InsertItem(int index, string value)
    {
        Changing();
        if (count == Capacity)
        {
            Grow();
        }

        Array.Copy(items, sourceIndex: index, destinationArray: items, destinationIndex: index + 1, length: count - index);
        items[index] = new(value, Object: null);
        count++;
        Changed();
    }

    // CLASSES.PAS TStringList.Add.
    public override int Add(string value)
    {
        int i = count;
        if (Sorted && Find(value, index: out i))
        {
            if (Duplicates == Duplicates.Ignore)
            {
                return i;
            }

            if (Duplicates == Duplicates.Error)
            {
                Error("String list does not allow duplicates", data: 0);
            }
        }
        InsertItem(i, value);
        return i;
    }

    // CLASSES.PAS TStringList.Insert, Delete and Clear.
    public override void Insert(int index, string value)
    {
        if (Sorted)
        {
            Error("Operation not allowed on sorted string list", data: 0);
        }

        if (index < 0 || index > count)
        {
            Error("List index out of bounds (%d)", data: index);
        }

        InsertItem(index, value);
    }

    public override void Delete(int index)
    {
        Check(index);
        Changing();
        count--;
        Array.Copy(items, sourceIndex: index + 1, destinationArray: items, destinationIndex: index, length: count - index);
        items[count] = default;
        Changed();
    }

    public override void Clear()
    {
        if (count == 0)
        {
            return;
        }

        Changing();
        count = 0;
        Capacity = 0;
        Changed();
    }

    // CLASSES.PAS TStringList.Exchange and ExchangeItems.
    public override void Exchange(int first, int second)
    {
        Check(first);
        Check(second);
        Changing();
        (items[first], items[second]) = (items[second], items[first]);
        Changed();
    }

    // CLASSES.PAS TStringList.Find. dupAccept keeps searching to the left.
    public bool Find(string value, out int index)
    {
        bool result = false;
        int low = 0, high = count - 1;
        while (low <= high)
        {
            int i = (low + high) >> 1, c = AnsiCompareText(items[i].Text, value);
            if (c < 0)
            {
                low = i + 1;
            }
            else
            {
                high = i - 1;
                if (c == 0)
                {
                    result = true;
                    if (Duplicates != Duplicates.Accept)
                    {
                        low = i;
                    }
                }
            }
        }
        index = low;
        return result;
    }

    // CLASSES.PAS TStringList.IndexOf.
    public override int IndexOf(string value) => !Sorted ? base.IndexOf(value) : Find(value, out int index) ? index : -1;

    // CLASSES.PAS TStringList.Sort and QuickSort.
    public void Sort()
    {
        if (Sorted || count <= 1)
        {
            return;
        }

        Changing();
        QuickSort(0, count - 1);
        Changed();
    }

    private void QuickSort(int left, int right)
    {
        int i;
        do
        {
            i = left;
            int j = right;
            string pivot = items[(left + right) >> 1].Text;
            do
            {
                while (AnsiCompareText(items[i].Text, pivot) < 0)
                {
                    i++;
                }

                while (AnsiCompareText(items[j].Text, pivot) > 0)
                {
                    j--;
                }

                if (i <= j)
                {
                    (items[i], items[j]) = (items[j], items[i]);
                    i++;
                    j--;
                }
            } while (i <= j);
            if (left < j)
            {
                QuickSort(left, j);
            }

            left = i;
        } while (i < right);
    }

    // CLASSES.PAS TStringList.Destroy does not destroy associated objects.
    public override void Dispose()
    {
        OnChange = null;
        OnChanging = null;
        base.Dispose();
        count = 0;
        Capacity = 0;
    }
}

// A string list whose object slots hold a T each. A write of anything else, through the untyped
// Objects or AddObject of the base, throws, so the typed reads below need no check.
public class DelphiStringList<T> : DelphiStringList
    where T : class
{
    public new IndexedProperty<int, T?> Objects => new(GetItem, (index, item) => PutObject(index, value: item));

    public int AddObject(string value, T? item) => base.AddObject(value, item);

    public void InsertObject(int index, string value, T? item) => base.InsertObject(index, value, item);

    public int IndexOfObject(T? item) => base.IndexOfObject(item);

    protected override void PutObject(int index, object? value)
    {
        if (value is not (null or T))
        {
            throw new ArgumentException($"A {typeof(T).Name} string list does not hold a {value.GetType().Name}.", paramName: nameof(value));
        }

        base.PutObject(index, value);
    }

    private T? GetItem(int index) => GetObject(index) as T;
}
