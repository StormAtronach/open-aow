// Translated from HSEngine.pas.
using Aow.Rtl;

namespace Aow.Game.World.Map;

public sealed class TerrainChangedNotification
{
    public TerrainChangedInfo Info { get; internal set; }

    public struct TerrainChangedInfo
    {
        public Rect Rectangle { get; set; }
        public int Level { get; set; }
        public MapLevel MapLevel { get; set; }

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override readonly bool Equals(object? obj)
            => throw new NotSupportedException("TerrainChangedInfo does not support value equality or identity hashing (issue 417).");

        public override readonly int GetHashCode()
            => throw new NotSupportedException("TerrainChangedInfo does not support identity hashing on the game thread (issue 417).");
    }
}
