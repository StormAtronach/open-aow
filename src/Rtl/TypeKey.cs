namespace Aow.Rtl;

/// <summary>
/// A type as a table key that takes no identity hash (issue 417). A <see cref="Type"/> key hashes
/// by identity, and the first identity hash of an object on the game thread moves the addresses
/// the game reads. The key hashes the type handle, a value, and compares the types by reference.
/// </summary>
public readonly struct TypeKey(Type type) : IEquatable<TypeKey>
{
    public Type Type { get; } = type ?? throw new ArgumentNullException(nameof(type));

    public static implicit operator TypeKey(Type type) => new(type);

    public bool Equals(TypeKey other) => ReferenceEquals(Type, other.Type);

    public override bool Equals(object? obj) => obj is TypeKey other && Equals(other);

    public override int GetHashCode() => Type.TypeHandle.Value.GetHashCode();

    public override string ToString() => Type.ToString();

    public static bool operator ==(TypeKey left, TypeKey right) => left.Equals(right);

    public static bool operator !=(TypeKey left, TypeKey right) => !left.Equals(right);
}
