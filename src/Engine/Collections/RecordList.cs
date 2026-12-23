// Translated from Engine.pas.
using Aow.Engine.Nodes;

using Aow.Rtl;

namespace Aow.Engine.Collections;

public class RecordList<TRecord> : Persistent, IReadOnlyList<TRecord> where TRecord : struct
{
    private TRecord[] _list = [];
    private int _count;
    private int _capacity;

    internal TRecord Get(int index) => index < 0 || index >= _count ? default : _list[index];

    internal void Put(int index, TRecord item)
    {
        if (index < 0)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        if (index >= _count)
        {
            SetCount(index + 1);
        }

        _list[index] = item;
    }

    internal void SetCapacity(int newCapacity)
    {
        if (newCapacity < _count || newCapacity > EngineServices.MaxListSize)
        {
            Error("List capacity out of bounds (%d)", value: newCapacity);
        }

        if (newCapacity != _capacity)
        {
            Array.Resize(ref _list, newSize: newCapacity);
            _capacity = newCapacity;
        }
    }

    internal void SetCount(int newCount)
    {
        if (newCount is < 0 or > EngineServices.MaxListSize)
        {
            Error("List count out of bounds (%d)", value: newCount);
        }

        if (newCount > _capacity)
        {
            SetCapacity(newCount);
        }

        if (newCount > _count)
        {
            Array.Clear(_list, index: _count, length: newCount - _count);
        }
        else
        {
            Array.Clear(_list, index: newCount, length: _count - newCount);
        }

        _count = newCount;
    }

    protected internal virtual void Grow()
    {
        int delta = _capacity > 64 ? _capacity / 4 : _capacity > 8 ? 16 : 4;
        SetCapacity(_capacity + delta);
    }

    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    public override void Assign(Persistent? source)
    {
        if (source is RecordList<TRecord> list)
        {
            Clear();
            SetCapacity(list._count);
            Array.Copy(list._list, destinationArray: _list, length: list._count);
            _count = list._count;
        }
        else
        {
            base.Assign(source);
        }
    }

    public int Add(in TRecord item)
    {
        int result = _count;
        if (result == _capacity)
        {
            Grow();
        }

        _list[result] = item;
        _count += 1;
        return result;
    }

    public void Clear()
    {
        SetCount(0);
        SetCapacity(0);
    }

    public void Delete(int index)
    {
        if (index < 0 || index >= _count)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        _count -= 1;
        Array.Copy(_list, sourceIndex: index + 1, destinationArray: _list, destinationIndex: index, length: _count - index);
        _list[_count] = default;
    }

    public void Exchange(int firstIndex, int secondIndex)
    {
        if (firstIndex < 0 || firstIndex >= _count)
        {
            Error("List index out of bounds (%d)", value: firstIndex);
        }

        if (secondIndex < 0 || secondIndex >= _count)
        {
            Error("List index out of bounds (%d)", value: secondIndex);
        }

        (_list[firstIndex], _list[secondIndex]) = (_list[secondIndex], _list[firstIndex]);
    }

    public TRecord First() => Get(0);

    public void Insert(int index, in TRecord item)
    {
        if (index < 0 || index > _count)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        if (_count == _capacity)
        {
            Grow();
        }

        Array.Copy(_list, sourceIndex: index, destinationArray: _list, destinationIndex: index + 1, length: _count - index);
        _list[index] = item;
        _count += 1;
    }

    public TRecord Last() => Get(_count - 1);

    public void Sort(RecordSortCompare<TRecord> compare)
    {
        if (_count > 0)
        {
            QuickSort(_list, first: 0, last: _count - 1, compare: compare);
        }
    }

    // Engine.pas:5254, the quicksort of QuickSortDoubleItem.
    private static void QuickSort(Span<TRecord> sortList, int first, int last, RecordSortCompare<TRecord> compare)
    {
        int leftIndex;
        do
        {
            leftIndex = first;
            int rightIndex = last;
            TRecord pivot = sortList[(first + last) >>> 1];
            do
            {
                while (compare(sortList[leftIndex], secondItem: pivot) < 0)
                {
                    leftIndex += 1;
                }

                while (compare(sortList[rightIndex], secondItem: pivot) > 0)
                {
                    rightIndex -= 1;
                }

                if (leftIndex <= rightIndex)
                {
                    (sortList[leftIndex], sortList[rightIndex]) = (sortList[rightIndex], sortList[leftIndex]);
                    leftIndex += 1;
                    rightIndex -= 1;
                }
            }
            while (!(leftIndex > rightIndex));
            if (first < rightIndex)
            {
                QuickSort(sortList, first, last: rightIndex, compare);
            }

            first = leftIndex;
        }
        while (!(leftIndex >= last));
    }

    public int Capacity { get => _capacity; set => SetCapacity(value); }
    public int Count { get => _count; set => SetCount(value); }

    public TRecord this[int index] { get => Get(index); set => Put(index, item: value); }

    public TRecord[] List => _list;

    protected internal static void Error(string message, int value) => throw new ArgumentOutOfRangeException(paramName: null, message: DelphiFormat.Format(message, args: [value]));

    // The record lists above with an object column. These lists keep the reference itself,
    // so no id table holds the object and the owner of the list alone decides its lifetime. Every
    // column that held a number stays an int. Sort runs the quicksort of EngineUnit.QuickSortDoubleItem,
    // so a list sorted on its int columns keeps the original order.
    public delegate int RecordSortCompare<TItem>(in TItem firstItem, in TItem secondItem);

    // The records from the first to the last in index order, read through the indexer. Each step
    // reads the count again, as the index loop over a live count does.
    public IEnumerator<TRecord> GetEnumerator()
    {
        for (int i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
