// Translated from Engine.pas.
using System.Runtime.InteropServices;

using Aow.Formats;
using Aow.Rtl;

namespace Aow.Engine;

public sealed class PropertyTable : IDisposable
{
    private Item[] _items = [];
    private int _capacity;
    private int _nextIndex;
    private int _maxId;
    private Settings[] _stack = [];
    private int _stackCount;
    private int _stackCapacity;

    // Engine.pas:2260
    internal void SetCapacity(int newCapacity)
    {
        if (newCapacity > 0)
        {
            newCapacity = (newCapacity + 31) & ~0b0001_1111;
        }

        if (newCapacity != _capacity)
        {
            Array.Resize(ref _items, newSize: newCapacity);
            _capacity = newCapacity;
            if (_capacity < Count)
            {
                Count = _capacity;
            }
        }
    }

    // Engine.pas:2253
    public void Dispose()
    {
        SetCapacity(0);
        Array.Resize(ref _stack, newSize: 0);
    }

    // Engine.pas:2273
    public void Add(int id, int offset)
    {
        if (_capacity == Count)
        {
            SetCapacity(_capacity + 1);
        }

        _items[Count].Id = id;
        _items[Count].Offset = offset;
        Count += 1;
        if (id > _maxId)
        {
            _maxId = id;
        }
    }

    // Engine.pas:2284
    public void Clear()
    {
        _nextIndex = 0;
        _maxId = 0;
        SetCapacity(0);
    }

    // Engine.pas:2291
    public int FindOffset(int id)
    {
        int index = _nextIndex;
        int result;
        if (index >= Count || _items[index].Id != id)
        {
            index = First;
            result = -1;
            while (index < Count && _items[index].Id != id)
            {
                index += 1;
            }

            if (index != Count)
            {
                result = _items[index].Offset;
                _nextIndex = index + 1;
            }
        }
        else
        {
            result = _items[index].Offset;
            _nextIndex += 1;
        }

        return result;
    }

    // Engine.pas:2315
    public bool PropertyExist(int id)
    {
        if (id <= _maxId)
        {
            int index = First;
            while (index < Count && _items[index].Id != id)
            {
                index += 1;
            }

            return index != Count;
        }
        else
        {
            return false;
        }
    }

    // The smallest stored offset of the current table above an offset, or -1. A stored value runs
    // to the next larger offset, as the original backend bounds it.
    public int NextOffset(int offset)
    {
        int result = -1;
        for (int i = First; i < Count; i++)
        {
            if (_items[i].Offset > offset && (result == -1 || _items[i].Offset < result))
            {
                result = _items[i].Offset;
            }
        }

        return result;
    }

    // Engine.pas:2330
    public void BackupSettings()
    {
        if (_stackCount == _stackCapacity)
        {
            _stackCapacity += 16;
            Array.Resize(ref _stack, newSize: _stackCapacity);
        }

        _stack[_stackCount] = new Settings(First: First, NextIndex: _nextIndex, MaxId: _maxId);

        _stackCount += 1;
        _nextIndex = Count;
        First = Count;
        _maxId = 0;
    }

    // Engine.pas:2349
    public void RestoreSettings()
    {
        _stackCount -= 1;
        Count = First;
        (First, _nextIndex, _maxId) = _stack[_stackCount];
    }

    // Engine.pas:2361
    public void LoadFromStream(Stream stream)
    {
        int longCount = default;
        byte shortCount = default;
        _ = stream.ReadAtLeast(Bytes.Of(ref shortCount), minimumBytes: 1, throwOnEndOfStream: false);
        if ((shortCount & 0b1000_0000) != 0)
        {
            shortCount = (byte)(shortCount & 0b0111_1111);
            _ = stream.ReadAtLeast(Bytes.Of(ref longCount), minimumBytes: 4, throwOnEndOfStream: false);
        }
        else
        {
            longCount = 0;
        }

        if (shortCount != 0)
        {
            for (int ordinal = 0, last = shortCount - 1; ordinal <= last; ordinal++)
            {
                ushort pair = default;
                if (stream.ReadAtLeast(Bytes.Of(ref pair), minimumBytes: 2, throwOnEndOfStream: false) == 0)
                {
                    break;
                }

                Add(pair & 0xFF, offset: pair >>> 8);
            }
        }

        if (longCount != 0)
        {
            for (int ordinal = 0, last = longCount - 1; ordinal <= last; ordinal++)
            {
                int id = default;
                int offset = default;
                if (stream.ReadAtLeast(Bytes.Of(ref id), minimumBytes: 4, throwOnEndOfStream: false) == 0)
                {
                    break;
                }

                _ = stream.ReadAtLeast(Bytes.Of(ref offset), minimumBytes: 4, throwOnEndOfStream: false);
                Add(id, offset);
            }
        }
    }

    // Engine.pas:2391
    public void SaveToStream(Stream stream)
    {
        int longCount = 0;
        int shortCount = 0;
        for (int i = First, last = Count - 1; i <= last; i++)
        {
            if (_items[i].Id <= 127 && _items[i].Offset <= 255)
            {
                shortCount++;
            }
            else
            {
                longCount += 1;
            }
        }

        if (shortCount > 127)
        {
            throw new ConversionException(new FormatDiagnostic(Codes.Unrepresentable, Message: "An object has more short property entries than the original table can count.")
            {
                Path = DocumentNodePath.Root.ToString(),
                Value = shortCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Constraint = "at most 127 short entries",
            });
        }

        if (longCount != 0)
        {
            byte marker = (byte)(shortCount | 0b1000_0000);
            stream.Write(Bytes.Of(ref marker));
            stream.Write(Bytes.Of(ref longCount));
        }
        else
        {
            byte marker = (byte)shortCount;
            stream.Write(Bytes.Of(ref marker));
        }

        if (shortCount != 0)
        {
            for (int i = First, last = Count - 1; i <= last; i++)
            {
                if (_items[i].Id <= 127 && _items[i].Offset <= 255)
                {
                    int pair = _items[i].Id + (_items[i].Offset << 8);
                    stream.Write(Bytes.Of(ref pair, count: 2));
                }
            }
        }

        if (longCount != 0)
        {
            for (int i = First, last = Count - 1; i <= last; i++)
            {
                if (_items[i].Id > 127 || _items[i].Offset > 255)
                {
                    stream.Write(Bytes.Of(ref _items[i].Id));
                    stream.Write(Bytes.Of(ref _items[i].Offset));
                }
            }
        }
    }

    public Item[] Items => _items;
    public int Count { get; private set; }
    public int First { get; private set; }

    [StoredLayout]
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    public struct Item
    {
        [FieldOffset(0)]
        public int Id;
        [FieldOffset(4)]
        public int Offset;
    }

    // The table state that BackupSettings saves and RestoreSettings brings back.
    public readonly record struct Settings(int First, int NextIndex, int MaxId);
}
