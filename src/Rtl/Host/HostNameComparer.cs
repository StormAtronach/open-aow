namespace Aow.Rtl.Host;

// Two host names are one name when their Unicode form C fold matches under
// ordinal ignore case. Turkish dotless i and German sharp s follow the .NET
// ordinal case rule.
public sealed class HostNameComparer : IEqualityComparer<string>
{
    public static HostNameComparer OrdinalIgnoreCase { get; } = new();

    private HostNameComparer()
    {
    }

    public bool Equals(string? x, string? y)
        => ReferenceEquals(x, y)
            || (x is not null
                && y is not null
                && string.Equals(
                    PhysicalFileSystem.FormC(x),
                    PhysicalFileSystem.FormC(y),
                    comparisonType: StringComparison.OrdinalIgnoreCase));

    public int GetHashCode(string obj)
        => string.GetHashCode(PhysicalFileSystem.FormC(obj), comparisonType: StringComparison.OrdinalIgnoreCase);
}
