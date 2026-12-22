using System.Text;

namespace Aow.Game.Magic;

/// <summary>
/// The ordered-set key of a catalog row. The mod id is compared ordinally, then the local name.
/// That order is the set order. It is not the catalog walk.
/// The hash is FNV-1a of the spelling <c>ModId + ":" + Name</c>, colon included when the mod id is empty.
/// </summary>
public readonly record struct CatalogKey(string ModId, string Name) : IComparable<CatalogKey>
{
    /// <summary>The mod id of the base game. No assigned base-game mod id literal exists, so the half is empty.</summary>
    public const string BaseModId = "";

    /// <summary>Ordinal equality of <see cref="ModId"/> and <see cref="Name"/>.</summary>
    public bool Equals(CatalogKey other)
        => string.Equals(ModId, other.ModId, comparisonType: StringComparison.Ordinal)
            && string.Equals(Name, other.Name, comparisonType: StringComparison.Ordinal);

    /// <summary>FNV-1a 32-bit over the UTF-8 bytes of the qualified spelling. A null field hashes as 0.</summary>
    public override int GetHashCode()
    {
        if (ModId is null || Name is null)
        {
            return 0;
        }

        const uint offsetBasis = 2_166_136_261;
        const uint prime = 16_777_619;
        uint hash = offsetBasis;
        string spelling = ModId + ":" + Name;
        foreach (byte encoded in Encoding.UTF8.GetBytes(spelling))
        {
            hash ^= encoded;
            hash *= prime;
        }

        return unchecked((int)hash);
    }

    /// <summary>Ordinal on <see cref="ModId"/>, then <see cref="Name"/>. Zero only when <see cref="Equals(CatalogKey)"/> is true.</summary>
    public int CompareTo(CatalogKey other)
    {
        int modIdComparison = string.CompareOrdinal(ModId, strB: other.ModId);
        return modIdComparison != 0 ? modIdComparison : string.CompareOrdinal(Name, strB: other.Name);
    }
}
