using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Aow.Rtl;

public delegate ref T PointerElement<T>(int index);

public struct Ptr<T> : IEquatable<Ptr<T>>, IPointerBox
{
    public T[]? Array { get; init; }
    public int Index { get; private set; }

    private PointerElement<T>? view;

    private object? Storage { readonly get => field ?? Array; init; }
    private int StorageBytes { readonly get => Array is null ? field : checked(Array.Length * Unsafe.SizeOf<T>()); init; }
    public readonly object? StorageIdentity => Storage;
    public int ByteIndex { readonly get => field + (Index * Unsafe.SizeOf<T>()); private init; }
    public readonly ref T Value => ref this[0];

    private readonly ref T RawReference(int index) => ref view is null
        ? ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(Array!), elementOffset: Index + index) : ref view(Index + index);

    public readonly ref T this[int index]
    {
        get
        {
            if (Array is not null)
            {
                return ref Array[Index + index];
            }

            if (IsNull)
            {
                throw new NullReferenceException();
            }

            long offset = ByteIndex + ((long)index * Unsafe.SizeOf<T>());
            if (offset < 0 || offset + Unsafe.SizeOf<T>() > StorageBytes)
            {
                throw new IndexOutOfRangeException();
            }

            return ref RawReference(index);
        }
    }

    public readonly bool IsNull => Storage is null;

    public readonly Span<T> AsSpan(int count)
    {
        return count == 0
            ? []
            : Array is not null
            ? Array.AsSpan(Index, length: count)
            : count < 0 || ByteIndex < 0 || ByteIndex + ((long)count * Unsafe.SizeOf<T>()) > StorageBytes
            ? throw new ArgumentOutOfRangeException(nameof(count))
            : MemoryMarshal.CreateSpan(ref Value, length: count);
    }

    public readonly Span<T> AsSpan() => AsSpan((StorageBytes - ByteIndex) / Unsafe.SizeOf<T>());

    public readonly Ptr<U> Reinterpret<U>(int offset = 0)
    {
        if (IsNull)
        {
            return default;
        }

        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>() || RuntimeHelpers.IsReferenceOrContainsReferences<U>())
        {
            throw new InvalidCastException("Pointer view requires unmanaged elements");
        }
        // The same type at the same address is the pointer itself, so a box, unbox and offset
        // round trip builds no view.
        if (typeof(U) == typeof(T) && offset == 0)
        {
            return Unsafe.As<Ptr<T>, Ptr<U>>(ref Unsafe.AsRef(in this));
        }
        // A view addresses the original array at a byte offset. It never captures another view,
        // so reading through a chain of reinterpretations costs one step.
        Array root = (Array)Storage!;
        int start = ByteIndex + offset;
        return new Ptr<U> { Storage = root, StorageBytes = StorageBytes, ByteIndex = start, view = View<U>(root, start) };
    }

    private static PointerElement<U> View<U>(Array root, int start)
        => index => ref Unsafe.As<byte, U>(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(root), elementOffset: start + (index * Unsafe.SizeOf<U>())));

    // The state a view captures, for the tests that pin that views never nest.
    internal readonly object? ViewState => view?.Target;

    public static Ptr<T> To(T[] array, int index) => new() { Array = array, Index = index };

    // SYSTEM.PAS:1042 returns nil without calling the allocator for size zero.
    public static Ptr<T> Alloc(int count) => count == 0 ? default : To(new T[count], index: 0);

    public readonly Ptr<T> Realloc(int count)
    {
        if (count == 0)
        {
            return default;
        }

        Ptr<T> result = Alloc(count);
        if (!IsNull)
        {
            int copied = Math.Min(count, (StorageBytes - ByteIndex) / Unsafe.SizeOf<T>());
            AsSpan(copied).CopyTo(result.AsSpan(copied));
        }
        return result;
    }

    public static Ptr<T> operator +(Ptr<T> pointer, int offset)
    {
        pointer.Index += offset;
        return pointer;
    }

    public static Ptr<T> operator -(Ptr<T> pointer, int offset) => pointer + -offset;

    public static int operator -(Ptr<T> left, Ptr<T> right)
    {
        return !ReferenceEquals(left.Storage, right.Storage)
            ? throw new InvalidOperationException("Pointers have different backing arrays")
            : (left.ByteIndex - right.ByteIndex) / Unsafe.SizeOf<T>();
    }

    public readonly bool Equals(Ptr<T> other) => ReferenceEquals(Storage, other.Storage) && ByteIndex == other.ByteIndex;
    public override readonly bool Equals(object? obj) => obj is Ptr<T> other && Equals(other);

    // The backing array hashes by identity, which takes the next value of the game thread's hash
    // sequence (issue 417). No table keys a pointer, so the hash throws and equality stays.
    public override readonly int GetHashCode()
        => throw new NotSupportedException("Ptr does not support identity hashing on the game thread (issue 417).");

    public static bool operator ==(Ptr<T> left, Ptr<T> right) => left.Equals(right);
    public static bool operator !=(Ptr<T> left, Ptr<T> right) => !left.Equals(right);

    public static void Copy(Ptr<T> source, Ptr<T> destination, int count)
    {
        if (count <= 0)
        {
            return;
        }

        source.AsSpan(count).CopyTo(destination.AsSpan(count));
    }

    public static void Fill(Ptr<T> destination, int count, T value)
    {
        if (count <= 0)
        {
            return;
        }

        destination.AsSpan(count).Fill(value);
    }

    public readonly Ptr<U> As<U>() => Reinterpret<U>();

    public static Ptr<T> Unbox(object? value) => value is PtrBox<T> box ? box.Pointer
        : throw new InvalidCastException("Object is not a box of the requested pointer type");

    public static Ptr<T> Unbox(string value) => typeof(T) == typeof(byte) ? (Ptr<T>)(object)Ptr<byte>.To([.. Cp1252.Encode(value), 0], index: 0)
        : throw new InvalidCastException("A string pointer requires byte elements");
}

public interface IPointerBox
{
    Ptr<T> As<T>();

    object? StorageIdentity { get; }
    int ByteIndex { get; }
}

public sealed class PtrBox<T>(Ptr<T> pointer) : IPointerBox
{
    public Ptr<T> Pointer { get; } = pointer;

    public Ptr<U> As<U>() => Pointer.Reinterpret<U>();

    public object? StorageIdentity => Pointer.StorageIdentity;
    public int ByteIndex => Pointer.ByteIndex;
}

public static class Bytes
{
    public static Span<byte> Of<T>(ref T value) where T : unmanaged => MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref value, length: 1));

    public static Span<byte> Of<T>(ref T value, int count) where T : unmanaged
    {
        Span<byte> bytes = Of(ref value);
        return count < 0 || count > bytes.Length
            ? throw new ArgumentOutOfRangeException(paramName: null, message: "Buffer size exceeds the record")
            : bytes[..count];
    }
}
