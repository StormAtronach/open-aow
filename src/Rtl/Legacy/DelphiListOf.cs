namespace Aow.Rtl;

// CLASSES.PAS TList with a typed element. The algorithms are DelphiListCore.
public class DelphiList<T> : IDisposable, IReadOnlyList<T?> where T : class
{
    private T?[] items = [];
    private int count;

    public T?[] List => items;

    public int Count
    {
        get => count;
        // CLASSES.PAS TList.SetCount.
        set => DelphiListCore.SetCount(ref items, ref count, newCount: value);
    }

    public int Capacity
    {
        get => items.Length;
        // CLASSES.PAS TList.SetCapacity.
        set => DelphiListCore.SetCapacity(ref items, count, newCapacity: value);
    }

    // CLASSES.PAS TList.Get and TList.Put.
    public T? this[int index]
    {
        get
        {
            DelphiListCore.Check(index, count);
            return items[index];
        }
        set
        {
            DelphiListCore.Check(index, count);
            items[index] = value;
        }
    }

    // CLASSES.PAS TList.Grow.
    protected virtual void Grow() => Capacity += DelphiListCore.Growth(Capacity);

    // CLASSES.PAS TList.Add.
    public int Add(T? item)
    {
        if (count == Capacity)
        {
            Grow();
        }

        items[count] = item;
        return count++;
    }

    // CLASSES.PAS TList.Insert.
    public void Insert(int index, T? item)
    {
        DelphiListCore.CheckInsert(index, count);
        if (count == Capacity)
        {
            Grow();
        }

        DelphiListCore.InsertAt(items, ref count, index, item);
    }

    // CLASSES.PAS TList.Delete leaves the spare slot intact.
    public void Delete(int index) => DelphiListCore.Delete(items, ref count, index);

    // CLASSES.PAS TList.IndexOf compares pointer identity, including IPointerBox aliases.
    public int IndexOf(T? item) => DelphiListCore.IndexOf(items, count, item);

    // CLASSES.PAS TList.Remove returns the index, or -1.
    public int Remove(T? item) => DelphiListCore.Remove(items, ref count, item);

    // CLASSES.PAS TList.Exchange.
    public void Exchange(int first, int second) => DelphiListCore.Exchange(items, count, first, second);

    // CLASSES.PAS TList.Move.
    public void Move(int current, int target)
    {
        if (current == target)
        {
            return;
        }

        DelphiListCore.Check(target, count);
        T? item = this[current];
        Delete(current);
        Insert(target, item);
    }

    // CLASSES.PAS TList.First and TList.Last.
    public T? First() => this[0];
    public T? Last() => this[count - 1];

    // CLASSES.PAS TList.Clear.
    public void Clear()
    {
        Count = 0;
        Capacity = 0;
    }

    // CLASSES.PAS TList.Pack.
    public void Pack() => DelphiListCore.Pack(items, ref count);

    // CLASSES.PAS TList.Expand.
    public DelphiList<T> Expand()
    {
        if (count == Capacity)
        {
            Grow();
        }

        return this;
    }

    // CLASSES.PAS TList.Sort. Equal keys retain the Delphi swap order. The trace sees each sort
    // of a list of this element type, and its comparer, before it runs.
    public static Action<DelphiList<T>, Delegate>? TraceSort { get; set; }

    public void Sort(Comparison<T?> compare)
    {
        TraceSort?.Invoke(this, compare);
        DelphiListCore.Sort(items, count, compare);
    }

    // The same sort with a comparer of a type derived from T, for a list whose owner admits only
    // TItem. Each slot is a TItem or empty.
    public void Sort<TItem>(Comparison<TItem?> compare)
        where TItem : class, T
    {
        TraceSort?.Invoke(this, compare);
        DelphiListCore.SortAs(items, count, compare);
    }

    // Keeps the order of equal items. The address tie-breaks call this, and every other sort keeps the quicksort.
    public void SortStable(Comparison<T?> compare)
    {
        TraceSort?.Invoke(this, compare);
        DelphiListCore.SortStable(items, count, compare);
    }

    public void SortStable<TItem>(Comparison<TItem?> compare)
        where TItem : class, T
    {
        TraceSort?.Invoke(this, compare);
        DelphiListCore.SortStableAs(items, count, compare);
    }

    // CLASSES.PAS TList.Destroy.
    public virtual void Dispose() => Clear();

    // The items from the first to the last in index order, read through the indexer. Each step
    // reads the count again, as the index loop over a live count does.
    public IEnumerator<T?> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
