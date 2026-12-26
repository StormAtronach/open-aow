// Translated from ImageLib.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;

using Aow.Rtl;
using static Aow.Rtl.DelphiConversions;
using static Aow.Rtl.DelphiFormat;
using static Aow.Rtl.DelphiMemory;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Draw.Images;

public class FrameTableList : Persistent
{
    private int _count;
    private int _capacity;
    private int _defaultValue;

    // ImageLib.pas:9434
    protected internal int Get(int index)
    {
        if (index < 0 || index >= _count)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        return List[index];
    }

    // ImageLib.pas:9440
    protected internal virtual void Grow()
    {
        int delta = _capacity > 64 ? _capacity / 4 : _capacity > 8 ? 16 : 4;
        SetCapacity(_capacity + delta);
    }

    // ImageLib.pas:9486
    // { Unlike TList.Put, an index past the end grows the list }
    protected internal void Put(int index, int imageIndex)
    {
        if (index < 0)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        if (index >= _count)
        {
            SetCount(index + 1);
        }

        List[index] = imageIndex;
    }

    // ImageLib.pas:9506
    protected internal void SetCapacity(int newCapacity)
    {
        if (newCapacity < _count || newCapacity > 134_217_727)
        {
            Error("List capacity out of bounds (%d)", value: newCapacity);
        }

        if (newCapacity != _capacity)
        {
            List = ReallocArray(List, count: newCapacity);
            _capacity = newCapacity;
        }
    }

    // ImageLib.pas:9517
    protected internal void SetCount(int newCount)
    {
        if (newCount is < 0 or > 134_217_727)
        {
            Error("List count out of bounds (%d)", value: newCount);
        }

        if (newCount > _capacity)
        {
            SetCapacity(newCount);
        }

        if (newCount > _count)
        {
            // FillChar: each byte of a new item is the low byte of the default.
            List.AsSpan(_count, length: newCount - _count).Fill(unchecked((byte)_defaultValue * 0x0101_0101));
        }

        _count = newCount;
    }

    // ImageLib.pas:9360
    public override void Dispose() => Clear();

    // ImageLib.pas:9365
    public override void Assign(Persistent? source)
    {
        if (source is FrameTableList frameTableList)
        {
            SetCapacity(frameTableList._count);
            _count = frameTableList._count;
            MoveElements(frameTableList.List, sourceIndex: 0, destination: List, destinationIndex: 0, _count);
            _defaultValue = frameTableList._defaultValue;
        }
        else
        {
            base.Assign(source);
        }
    }

    // ImageLib.pas:9379
    public int Add(int imageIndex)
    {
        int result = _count;
        if (result == _capacity)
        {
            Grow();
        }

        List[result] = imageIndex;
        _count += 1;
        return result;
    }

    // ImageLib.pas:9387
    public void Clear()
    {
        SetCount(0);
        SetCapacity(0);
    }

    // ImageLib.pas:9393
    public void Delete(int index)
    {
        if (index < 0 || index >= _count)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        _count -= 1;
        if (index < _count)
        {
            MoveElements(List, sourceIndex: index + 1, destination: List, destinationIndex: index, count: _count - index);
        }
    }

    // ImageLib.pas:9412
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

        (List[secondIndex], List[firstIndex]) = (List[firstIndex], List[secondIndex]);
    }

    // ImageLib.pas:9423
    public FrameTableList Expand()
    {
        if (_count == _capacity)
        {
            Grow();
        }

        return this;
    }

    // ImageLib.pas:9429
    public int First() => Get(0);

    // ImageLib.pas:9450
    public int IndexOf(int imageIndex)
    {
        int result = 0;
        while (result < _count && List[result] != imageIndex)
        {
            result += 1;
        }

        return result == _count ? -1 : result;
    }

    // ImageLib.pas:9457
    public void Insert(int index, int imageIndex)
    {
        if (index < 0 || index > _count)
        {
            Error("List index out of bounds (%d)", value: index);
        }

        if (_count == _capacity)
        {
            Grow();
        }

        if (index < _count)
        {
            MoveElements(List, sourceIndex: index, destination: List, destinationIndex: index + 1, count: _count - index);
        }

        List[index] = imageIndex;
        _count += 1;
    }

    // ImageLib.pas:9467
    public int Last() => Get(_count - 1);

    // ImageLib.pas:9472
    public void Move(int currentIndex, int newIndex)
    {
        if (currentIndex != newIndex)
        {
            if (newIndex < 0 || newIndex >= _count)
            {
                Error("List index out of bounds (%d)", value: newIndex);
            }

            int imageIndex = Get(currentIndex);
            Delete(currentIndex);
            Insert(newIndex, imageIndex);
        }
    }

    // ImageLib.pas:9493
    public int Remove(int imageIndex)
    {
        int result = IndexOf(imageIndex);
        if (result != -1)
        {
            Delete(result);
        }

        return result;
    }

    // ImageLib.pas:9499
    public void Pack()
    {
        for (int i = _count - 1; i >= 0; i--)
        {
            if (this[i] == 0)
            {
                Delete(i);
            }
        }
    }

    // ImageLib.pas:9554
    public void Sort(Comparison<int> compare)
    {
        if (Count > 0)
        {
            FrameTableQuickSort(List, first: 0, last: Count - 1, comparison: compare);
        }
    }

    // ImageLib.pas:9560
    public bool Compare(FrameTableList list) => list._count == _count && List.AsSpan(0, length: _count).SequenceEqual(list.List.AsSpan(0, length: _count));

    // ImageLib.pas:9566
    public void LoadFromStream(Stream stream)
    {
        int count = default;
        Clear();
        stream.ReadExactly(Bytes.Of(ref _defaultValue));
        stream.ReadExactly(Bytes.Of(ref count));
        SetCapacity(count);
        stream.ReadExactly(MemoryMarshal.AsBytes(List.AsSpan(0, length: count)));
        _count = count;
    }

    /// <summary><see cref="LoadFromStream"/> from a stored default and stored items.</summary>
    internal void LoadItems(int defaultValue, IReadOnlyList<int> items)
    {
        Clear();
        _defaultValue = defaultValue;
        SetCapacity(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            List[i] = items[i];
        }

        _count = items.Count;
    }

    // ImageLib.pas:9578
    public void SaveToStream(Stream stream)
    {
        stream.Write(Bytes.Of(ref _defaultValue));
        stream.Write(Bytes.Of(ref _count));
        stream.Write(MemoryMarshal.AsBytes(List.AsSpan(0, length: _count)));
    }

    // ImageLib.pas:9586
    // { The items separated by commas }
    public string GetItemString()
    {
        string result = "";
        for (int i = 0, last = _count - 1; i <= last; i++)
        {
            result = $"{result}{List[i].ToString(CultureInfo.InvariantCulture)},";
        }

        return !IsEmpty(result) ? Copy(result, index: 1, count: result.Length - 1) : result;
    }

    // ImageLib.pas:9597
    // { Reads items separated by commas; other characters than digits are dropped, an empty item
    //   is 0 }
    public void SetItemString(string text)
    {
        int position = text.Length;
        for (; position >= 1; position -= 1)
        {
            if (Cp1252.Byte(text[position - 1]) is not (44 or (>= 48 and <= 57)))
            {
                text = DelphiStrings.Delete(text, index: position, count: 1);
            }
        }

        Clear();
        position = Pos(",", haystack: text);
        while (!IsEmpty(text))
        {
            string itemText;
            if (position != 0)
            {
                itemText = Copy(text, index: 1, count: position - 1);
                text = DelphiStrings.Delete(text, index: 1, count: position);
            }
            else
            {
                itemText = text;
                text = "";
            }

            int imageIndex = !IsEmpty(itemText) ? StrToInt(itemText) : 0;

            _ = Add(imageIndex);
            position = Pos(",", haystack: text);
        }
    }

    public int Capacity { get => _capacity; set => SetCapacity(value); }
    public int Count { get => _count; internal set => SetCount(value); }

    public int this[int index] { get => Get(index); set => Put(index, imageIndex: value); }

    // ReallocArray gives null for a capacity of 0, and a table without items reads none.
    [AllowNull]
    public int[] List { get; private set; }
    public int DefaultValue { get => _defaultValue; init => _defaultValue = value; }
    public string ItemString => GetItemString();

    // ImageLib.pas:9401
    public static void Error(string message, int value) => throw new ArgumentOutOfRangeException(paramName: null, message: Format(message, args: [value]));

    private static void FrameTableQuickSort(int[] sortList, int first, int last, Comparison<int> comparison)
    {
        int left;
        do
        {
            left = first;
            int right = last;
            int pivot = sortList[first + last >>> 1];
            while (true)
            {
                if (comparison(sortList[left], pivot) < 0)
                {
                    left++;
                    continue;
                }
                while (comparison(sortList[right], pivot) > 0)
                {
                    right--;
                }
                if (left <= right)
                {
                    (sortList[right], sortList[left]) = (sortList[left], sortList[right]);
                    left++;
                    right--;
                }
                if (left > right)
                {
                    break;
                }
            }
            if (first < right)
            {
                FrameTableQuickSort(sortList, first, last: right, comparison);
            }
            first = left;
        }
        while (left < last);
    }
}
