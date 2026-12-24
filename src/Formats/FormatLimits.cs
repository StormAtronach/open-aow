namespace Aow.Formats;

/// <summary>
/// Allocation limits (own-formats.md 2.7). Sizes, offsets and dimension products are checked
/// against them before allocation, and a limit error is located and never yields a partial load.
/// </summary>
public sealed record FormatLimits
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("FormatLimits does not support identity hashing on the game thread (issue 417).");

    public long DecompressedBytes { get; init; } = 128L * 1024 * 1024;
    public int Depth { get; init; } = 256;
    public long Nodes { get; init; } = 8_000_000;
    public long DecodedValues { get; init; } = 8_000_000;
    public int CollectionItems { get; init; } = 1_000_000;
    public int StringBytes { get; init; } = 16 * 1024 * 1024;

    public static FormatLimits Default { get; } = new();
}
