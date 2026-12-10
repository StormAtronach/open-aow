namespace Aow.Game.Magic;

/// <summary>
/// The ordered-set key of a catalog row. The mod id is compared ordinally, then the original index.
/// The hash is the index only. A string hash changes from run to run, so this key does not hash <see cref="ModId"/>.
/// </summary>
public readonly record struct CatalogKey(string ModId, int Index) : IComparable<CatalogKey>
{
    /// <summary>The mod id of the base game. No assigned base-game mod id literal exists, so the half is empty.</summary>
    public const string BaseModId = "";

    /// <summary>Ordinal on <see cref="ModId"/>, then <see cref="Index"/>.</summary>
    public int CompareTo(CatalogKey other)
    {
        int modIdComparison = string.CompareOrdinal(ModId, other.ModId);
        return modIdComparison != 0 ? modIdComparison : Index.CompareTo(other.Index);
    }

    /// <summary>The index. Equal keys share it, so the hash contract holds. Distinct mods with one index can collide.</summary>
    public override int GetHashCode() => Index;
}
