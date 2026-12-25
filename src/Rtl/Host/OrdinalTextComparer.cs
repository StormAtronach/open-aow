namespace Aow.Rtl.Host;

// Ordinal case-sensitive text. Two strings that differ only in case stay different.
public sealed class OrdinalTextComparer : IEqualityComparer<string>
{
    public static OrdinalTextComparer Instance { get; } = new();

    private OrdinalTextComparer()
    {
    }

    public bool Equals(string? x, string? y)
        => ReferenceEquals(x, y)
            || (x is not null
                && y is not null
                && string.Equals(x, y, comparisonType: StringComparison.Ordinal));

    public int GetHashCode(string obj)
        => string.GetHashCode(obj, comparisonType: StringComparison.Ordinal);
}
