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

    public IndexedProperty<int, string> Strings => new(index => this[index], (index, text) => this[index] = text);
    public IndexedProperty<int, object?> Objects => new(GetObject, set: PutObject);

    // CLASSES.PAS TStrings.GetName, GetValue and SetValue.
    public IndexedProperty<int, string> Names => new(index =>
    {
        string line = this[index];
        return Copy(line, index: 1, count: Pos((string?)"=", haystack: (string?)line) - 1);
    });

    public IndexedProperty<string, string> Values => new(name =>
    {
        int index = IndexOfName(name);
        return index < 0 ? "" : Copy(this[index], index: name.Length + 2, count: int.MaxValue);
    }, (name, value) =>
    {
        int index = IndexOfName(name);
        if (value.Length > 0)
        {
            if (index < 0)
            {
                index = Add("");
            }

            this[index] = $"{name}={value}";
        }
        else if (index >= 0)
        {
            Delete(index);
        }
    });

    // CLASSES.PAS TStrings.Add, AddObject and InsertObject.
    public virtual int Add(string value)
    {
        int index = Count;
        Insert(index, value);
        return index;
    }

    public int AddObject(string value, object? item)
    {
        int index = Add(value);
        PutObject(index, value: item);
        return index;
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
    public virtual int IndexOf(string value) => this.FindIndex(text => AnsiCompareText(text, value) == 0);

    // Pos, Copy and AnsiCompareText only read the string. The enumerator yields this[i].
    public int IndexOfName(string name) => this.FindIndex(line =>
    {
        int separator = Pos((string?)"=", haystack: (string?)line);
        return separator > 0 && AnsiCompareText(Copy(line, index: 1, count: separator - 1), right: name) == 0;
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
                int position = 1;
                while (position <= value.Length && value[position - 1] != 0)
                {
                    int start = position;
                    while (position <= value.Length && value[position - 1] is not ('\0' or '\n' or '\r'))
                    {
                        position++;
                    }

                    _ = Add(Copy(value, index: start, count: position - start));
                    if (position <= value.Length && value[position - 1] == 13)
                    {
                        position++;
                    }

                    if (position <= value.Length && value[position - 1] == 10)
                    {
                        position++;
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
                string itemText = this[i];
                bool needsQuotes = false;
                for (int position = 1; position <= itemText.Length && itemText[position - 1] != 0; position++)
                {
                    if (itemText[position - 1] is <= (char)32 or '"' or ',')
                    {
                        needsQuotes = true;
                        break;
                    }
                }

                if (needsQuotes)
                {
                    itemText = $"\"{itemText.Replace("\"", "\"\"")}\"";
                }

                if (i > 0)
                {
                    text += ",";
                }

                text += itemText;
            }
            return text;
        }
        set
        {
            BeginUpdate();
            try
            {
                Clear();
                int position = 1;
                byte At() => position <= value.Length ? Cp1252.Byte(value[position - 1]) : (byte)0;
                void Spaces()
                {
                    while (At() is >= 1 and <= 32)
                    {
                        position++;
                    }
                }
                Spaces();
                while (At() != 0)
                {
                    string itemText = "";
                    if (At() == 34)
                    {
                        position++;
                        while (At() != 0)
                        {
                            // The char itself, so a char outside the table stays itself (strings.md 2.6).
                            char character = value[position - 1];
                            byte code = At();
                            position++;
                            if (code == 34)
                            {
                                if (At() != 34)
                                {
                                    break;
                                }

                                position++;
                            }
                            itemText += character;
                        }
                    }
                    else
                    {
                        int start = position;
                        while (At() is > 32 and not 44)
                        {
                            position++;
                        }

                        itemText = Copy(value, index: start, count: position - start);
                    }
                    _ = Add(itemText);
                    Spaces();
                    if (At() == 44)
                    {
                        position++;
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
            string firstText = this[first];
            object? firstObject = GetObject(first);
            this[first] = this[second];
            PutObject(first, value: GetObject(second));
            this[second] = firstText;
            PutObject(second, value: firstObject);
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
            string text = this[current];
            object? storedObject = GetObject(current);
            Delete(current);
            InsertObject(target, value: text, item: storedObject);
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
    public static void Error(string message, int value)
    {
        string text = Format(message, value);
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
                Error("List capacity out of bounds (%d)", value: value);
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
            Error("List index out of bounds (%d)", value: index);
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
                Error("Operation not allowed on sorted string list", value: 0);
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
        int index = count;
        if (Sorted && Find(value, index: out index))
        {
            if (Duplicates == Duplicates.Ignore)
            {
                return index;
            }

            if (Duplicates == Duplicates.Error)
            {
                Error("String list does not allow duplicates", value: 0);
            }
        }
        InsertItem(index, value);
        return index;
    }

    // CLASSES.PAS TStringList.Insert, Delete and Clear.
    public override void Insert(int index, string value)
    {
        if (Sorted)
        {
            Error("Operation not allowed on sorted string list", value: 0);
        }

        if (index < 0 || index > count)
        {
            Error("List index out of bounds (%d)", value: index);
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
            int middle = (low + high) >> 1, comparison = AnsiCompareText(items[middle].Text, value);
            if (comparison < 0)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
                if (comparison == 0)
                {
                    result = true;
                    if (Duplicates != Duplicates.Accept)
                    {
                        low = middle;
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
        QuickSort(0, last: count - 1);
        Changed();
    }

    private void QuickSort(int first, int last)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            string pivot = items[(first + last) >> 1].Text;
            do
            {
                while (AnsiCompareText(items[leftIndex].Text, pivot) < 0)
                {
                    leftIndex++;
                }

                while (AnsiCompareText(items[rightIndex].Text, pivot) > 0)
                {
                    rightIndex--;
                }

                if (leftIndex <= rightIndex)
                {
                    (items[leftIndex], items[rightIndex]) = (items[rightIndex], items[leftIndex]);
                    leftIndex++;
                    rightIndex--;
                }
            } while (leftIndex <= rightIndex);
            if (first < rightIndex)
            {
                QuickSort(first, last: rightIndex);
            }

            first = leftIndex;
        } while (leftIndex < last);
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
