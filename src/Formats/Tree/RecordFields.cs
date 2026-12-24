using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Aow.Formats.Json;
using Aow.Formats.Original;

namespace Aow.Formats.Tree;

/// <summary>The stored shape of one record field. Names and types come from the C# struct.</summary>
internal enum RecordFieldKind
{
    Integer,
    Boolean,
    Enum,
    Set,
    Record,
    Array,
}

/// <summary>
/// One named field of an explicit record, in storage order.
/// Each kind transfers its own bytes and builds its own codec.
/// </summary>
internal abstract class RecordFieldInfo
{
    public required string Name { get; init; }
    public required int Offset { get; init; }
    public required int Size { get; init; }
    public abstract RecordFieldKind Kind { get; }
    public virtual int Width => 0;
    public virtual bool Signed => false;
    public virtual string? TypeName => null;
    public virtual int Count => 0;

    /// <summary>The C# type of an enum, a set element, a nested record or an array element.</summary>
    internal virtual Type? ClrType => null;

    internal abstract void Transfer(IPersister persister, Span<byte> image);

    internal abstract PropertyCodec CreateCodec();

    /// <summary>A zero integer and an explicit false are absent in the document.</summary>
    internal virtual bool OmitsDocument(JsonValue value) => value is JsonBoolean { Value: false };

    /// <summary>A zero integer is absent in the tree of a record.</summary>
    internal virtual bool OmitsImage(TreeValue value) => false;

    protected static long ReadBytes(ReadOnlySpan<byte> bytes, int width, bool signed) => width switch
    {
        1 => signed ? (sbyte)bytes[0] : bytes[0],
        2 => signed ? BinaryPrimitives.ReadInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes),
        _ => signed ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes),
    };

    protected static void WriteBytes(Span<byte> bytes, long value, int width)
    {
        if (width == 1)
        {
            bytes[0] = (byte)value;
        }
        else if (width == 2)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes, value: (short)value);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value: (int)value);
        }
    }
}

internal sealed class IntegerRecordField : RecordFieldInfo
{
    public required int ElementWidth { get; init; }
    public required bool ElementSigned { get; init; }
    public override RecordFieldKind Kind => RecordFieldKind.Integer;
    public override int Width => ElementWidth;
    public override bool Signed => ElementSigned;

    internal override bool OmitsDocument(JsonValue value) => value is JsonInteger { Value: 0 } or JsonBoolean { Value: false };

    internal override bool OmitsImage(TreeValue value) => value is IntegerNode { Value: 0 };

    internal override PropertyCodec CreateCodec() => new IntegerCodec(ElementWidth, signed: ElementSigned);

    internal override void Transfer(IPersister persister, Span<byte> image)
    {
        if (ElementWidth == 4 && ElementSigned)
        {
            Move<int>(persister, image, move: Int32);
        }
        else if (ElementWidth == 4 && !ElementSigned)
        {
            Move<uint>(persister, image, move: UInt32);
        }
        else if (ElementWidth == 2 && ElementSigned)
        {
            Move<short>(persister, image, move: Int16);
        }
        else if (ElementWidth == 2 && !ElementSigned)
        {
            Move<ushort>(persister, image, move: UInt16);
        }
        else if (ElementWidth == 1 && ElementSigned)
        {
            Move<sbyte>(persister, image, move: SByte);
        }
        else if (ElementWidth == 1 && !ElementSigned)
        {
            Move<byte>(persister, image, move: Byte);
        }
        else
        {
            throw new InvalidOperationException($"{Name} is not a transferred integer.");
        }
    }

    private static long Int32(IPersister body, string name, long value) => body.Int32(name, checked((int)value));

    private static long UInt32(IPersister body, string name, long value) => body.UInt32(name, checked((uint)value));

    private static long Int16(IPersister body, string name, long value) => body.Int16(name, checked((short)value));

    private static long UInt16(IPersister body, string name, long value) => body.UInt16(name, checked((ushort)value));

    private static long SByte(IPersister body, string name, long value) => body.SByte(name, checked((sbyte)value));

    private static long Byte(IPersister body, string name, long value) => body.Byte(name, checked((byte)value));

    private void Move<T>(IPersister persister, Span<byte> image, Func<IPersister, string, long, long> move) where T : unmanaged
    {
        long value = move(persister, Name, persister.Loading ? 0 : Convert.ToInt64(ReadNumber<T>(image), provider: System.Globalization.CultureInfo.InvariantCulture));
        if (persister.Loading)
        {
            WriteNumber<T>(image, value: Convert.ToInt64(PersistNarrowing.Narrow<T>(persister, Name, value)));
        }
    }

    private static T ReadNumber<T>(ReadOnlySpan<byte> bytes) where T : unmanaged
    {
        return typeof(T) == typeof(int)
            ? (T)(object)BinaryPrimitives.ReadInt32LittleEndian(bytes)
            : typeof(T) == typeof(uint)
            ? (T)(object)BinaryPrimitives.ReadUInt32LittleEndian(bytes)
            : typeof(T) == typeof(short)
            ? (T)(object)BinaryPrimitives.ReadInt16LittleEndian(bytes)
            : typeof(T) == typeof(ushort)
            ? (T)(object)BinaryPrimitives.ReadUInt16LittleEndian(bytes)
            : typeof(T) == typeof(byte)
            ? (T)(object)bytes[0]
            : typeof(T) == typeof(sbyte)
            ? (T)(object)(sbyte)bytes[0]
            : throw new InvalidOperationException("An integer width is 1, 2 or 4 bytes.");
    }

    private static void WriteNumber<T>(Span<byte> bytes, long value) where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value: checked((int)value));
        }
        else if (typeof(T) == typeof(uint))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value: checked((uint)value));
        }
        else if (typeof(T) == typeof(short))
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes, value: checked((short)value));
        }
        else if (typeof(T) == typeof(ushort))
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value: checked((ushort)value));
        }
        else
        {
            bytes[0] = typeof(T) == typeof(byte)
                ? checked((byte)value)
                : typeof(T) == typeof(sbyte)
                ? (byte)checked((sbyte)value)
                : throw new InvalidOperationException("An integer width is 1, 2 or 4 bytes.");
        }
    }
}

internal sealed class BooleanRecordField : RecordFieldInfo
{
    public override RecordFieldKind Kind => RecordFieldKind.Boolean;
    public override int Width => 1;

    internal override bool OmitsImage(TreeValue value) => value is IntegerNode { Value: 0 } or BooleanNode { Value: false };

    internal override PropertyCodec CreateCodec() => new RecordBooleanCodec(Name);

    internal override void Transfer(IPersister persister, Span<byte> image)
    {
        int value = persister.Loading ? 0 : image[0];
        value = persister.Byte(Name, value);
        if (persister.Loading)
        {
            image[0] = PersistNarrowing.Narrow<byte>(persister, Name, value);
        }
    }
}

internal sealed class EnumRecordField : RecordFieldInfo
{
    public required string ElementType { get; init; }
    public required int ElementWidth { get; init; }
    public required bool ElementSigned { get; init; }
    internal Type? ElementClrType { get; init; }
    public override RecordFieldKind Kind => RecordFieldKind.Enum;
    public override int Width => ElementWidth;
    public override bool Signed => ElementSigned;
    public override string? TypeName => ElementType;
    internal override Type? ClrType => ElementClrType;

    internal override PropertyCodec CreateCodec() => new EnumCodec(ElementType, width: ElementWidth, signed: ElementSigned);

    internal override void Transfer(IPersister persister, Span<byte> image)
    {
        object[] box = [ReadBytes(image, width: ElementWidth, signed: ElementSigned)];
        try
        {
            _ = typeof(EnumRecordField).GetMethod(nameof(Move), bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(ElementClrType!)
                .Invoke(null, parameters: [persister, Name, box]);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
        }
        if (persister.Loading)
        {
            WriteBytes(image, value: (long)box[0]!, width: ElementWidth);
        }
    }

    private static void Move<TEnum>(IPersister persister, string name, object[] box) where TEnum : struct, Enum
    {
        TEnum value = (TEnum)Enum.ToObject(typeof(TEnum), value: (long)box[0]);
        value = persister.Enum(name, value);
        box[0] = Convert.ToInt64(value);
    }
}

internal sealed class SetRecordField : RecordFieldInfo
{
    public required string ElementType { get; init; }
    public required int ElementWidth { get; init; }
    internal Type? ElementClrType { get; init; }
    internal Type? FlagsClrType { get; init; }
    public override RecordFieldKind Kind => RecordFieldKind.Set;
    public override int Width => ElementWidth;
    public override string? TypeName => ElementType;
    internal override Type? ClrType => ElementClrType;

    internal override PropertyCodec CreateCodec() => new SetCodec(ElementType, width: ElementWidth);

    internal override void Transfer(IPersister persister, Span<byte> image) => TransferNamed(persister, Name, image);

    internal void TransferNamed(IPersister persister, string name, Span<byte> image)
    {
        object[] box = [image.ToArray()];
        _ = typeof(SetRecordField).GetMethod(nameof(Move), bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(FlagsClrType!)
            .Invoke(null, parameters: [persister, name, box]);
        if (persister.Loading)
        {
            ((byte[])box[0]!).CopyTo(image);
        }
    }

    private static void Move<F>(IPersister persister, string name, object[] box) where F : unmanaged, Enum
    {
        byte[] image = (byte[])box[0];
        ulong mask = 0;
        for (int i = 0; i < image.Length; i++)
        {
            mask |= (ulong)image[i] << (8 * i);
        }

        F value = persister.Set(name, FlagsExtensions.FromBits<F>(mask));
        ulong bits = FlagsExtensions.Bits(value);
        byte[] written = new byte[image.Length];
        for (int i = 0; i < written.Length; i++)
        {
            written[i] = (byte)(bits >> (8 * i));
        }

        box[0] = written;
    }
}

internal sealed class ArrayRecordField : RecordFieldInfo
{
    public required int ElementWidth { get; init; }
    public required bool ElementSigned { get; init; }
    public required int ElementCount { get; init; }
    internal Type? ElementClrType { get; init; }
    public override RecordFieldKind Kind => RecordFieldKind.Array;
    public override int Width => ElementWidth;
    public override bool Signed => ElementSigned;
    public override int Count => ElementCount;
    internal override Type? ClrType => ElementClrType;

    internal override PropertyCodec CreateCodec() => new FixedArrayCodec(ElementWidth, signed: ElementSigned, count: ElementCount);

    internal override void Transfer(IPersister persister, Span<byte> image)
    {
        if (ElementWidth == 4 && ElementSigned)
        {
            Move<int>(persister, image, transfer: Int32Item);
        }
        else if (ElementWidth == 4 && !ElementSigned)
        {
            Move<uint>(persister, image, transfer: UInt32Item);
        }
        else if (ElementWidth == 2 && ElementSigned)
        {
            Move<short>(persister, image, transfer: Int16Item);
        }
        else if (ElementWidth == 2 && !ElementSigned)
        {
            Move<ushort>(persister, image, transfer: UInt16Item);
        }
        else if (ElementWidth == 1 && ElementSigned)
        {
            Move<sbyte>(persister, image, transfer: SByteItem);
        }
        else if (ElementWidth == 1 && !ElementSigned)
        {
            Move<byte>(persister, image, transfer: ByteItem);
        }
        else
        {
            throw new InvalidOperationException($"{Name} is not a transferred array.");
        }
    }

    private static long Int32Item(IItemSlot slot, long value) => slot.Int32(checked((int)value));

    private static long UInt32Item(IItemSlot slot, long value) => slot.UInt32(checked((uint)value));

    private static long Int16Item(IItemSlot slot, long value) => slot.Int16(checked((short)value));

    private static long UInt16Item(IItemSlot slot, long value) => slot.UInt16(checked((ushort)value));

    private static long SByteItem(IItemSlot slot, long value) => slot.SByte(checked((sbyte)value));

    private static long ByteItem(IItemSlot slot, long value) => slot.Byte(checked((byte)value));

    private void Move<T>(IPersister persister, Span<byte> image, Func<IItemSlot, long, long> transfer) where T : unmanaged
    {
        List<long> items = [with(ElementCount)];
        for (int i = 0; i < ElementCount; i++)
        {
            items.Add(Convert.ToInt64(ReadItem<T>(image.Slice(i * ElementWidth, length: ElementWidth)), provider: System.Globalization.CultureInfo.InvariantCulture));
        }

        persister.List(Name, items, transfer);
        if (!persister.Loading)
        {
            return;
        }

        if (items.Count > ElementCount)
        {
            throw new InvalidOperationException($"{Name} holds at most {ElementCount} values.");
        }

        for (int i = 0; i < ElementCount; i++)
        {
            Span<byte> slot = image.Slice(i * ElementWidth, length: ElementWidth);
            if (i < items.Count)
            {
                WriteItem<T>(slot, value: Convert.ToInt64(PersistNarrowing.Narrow<T>(persister, $"{Name}[{i}]", items[i])));
            }
            else
            {
                slot.Clear();
            }
        }
    }

    private static T ReadItem<T>(ReadOnlySpan<byte> bytes)
    {
        return typeof(T) == typeof(int)
            ? (T)(object)BinaryPrimitives.ReadInt32LittleEndian(bytes)
            : typeof(T) == typeof(uint)
            ? (T)(object)BinaryPrimitives.ReadUInt32LittleEndian(bytes)
            : typeof(T) == typeof(short)
            ? (T)(object)BinaryPrimitives.ReadInt16LittleEndian(bytes)
            : typeof(T) == typeof(ushort)
            ? (T)(object)BinaryPrimitives.ReadUInt16LittleEndian(bytes)
            : typeof(T) == typeof(byte)
            ? (T)(object)bytes[0]
            : typeof(T) == typeof(sbyte)
            ? (T)(object)(sbyte)bytes[0]
            : throw new InvalidOperationException("An integer width is 1, 2 or 4 bytes.");
    }

    private static void WriteItem<T>(Span<byte> bytes, long value) where T : unmanaged
    {
        if (typeof(T) == typeof(int))
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value: checked((int)value));
        }
        else if (typeof(T) == typeof(uint))
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value: checked((uint)value));
        }
        else if (typeof(T) == typeof(short))
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes, value: checked((short)value));
        }
        else if (typeof(T) == typeof(ushort))
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, value: checked((ushort)value));
        }
        else
        {
            bytes[0] = typeof(T) == typeof(byte)
                ? checked((byte)value)
                : typeof(T) == typeof(sbyte)
                ? (byte)checked((sbyte)value)
                : throw new InvalidOperationException("An integer width is 1, 2 or 4 bytes.");
        }
    }
}

internal sealed class NestedRecordField : RecordFieldInfo
{
    public required string ElementType { get; init; }
    internal Type? ElementClrType { get; init; }
    public override RecordFieldKind Kind => RecordFieldKind.Record;
    public override string? TypeName => ElementType;
    internal override Type? ClrType => ElementClrType;

    internal override PropertyCodec CreateCodec() => new CatalogRecordCodec(ElementType, Size);

    internal override void Transfer(IPersister persister, Span<byte> image)
    {
        RecordTypeInfo nested = RecordCatalog.Require(ElementType, file: null, path: Name);
        if (nested.BareSet)
        {
            ((SetRecordField)nested.Fields[0]).TransferNamed(persister, Name, image);
            return;
        }
        byte[] copy = image.ToArray();
        persister.Record(Name, body => RecordValues.Apply(body, info: nested, image: copy));
        copy.CopyTo(image);
    }
}
