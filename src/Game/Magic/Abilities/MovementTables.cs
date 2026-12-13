using Aow.Game.World.Movement;

namespace Aow.Game.Magic.Abilities;

internal static class MovementTables
{
    // The overlay index of a move point table starts at -1, no overlay.
    internal const int FirstOverlay = -1;

    internal static MovePointTable[] MovePointTables { get; } = new MovePointTable[256];

    // Issue 518 (docs/specs/deviations.md section 26): terrain -1 is the row in front of this mask's
    // table. For a mask above 0 that row is terrain 15 of the previous mask, and InitializeMovePoints
    // leaves every terrain 15 entry at -1, impassable. Mask 0 has no previous table. The bytes in front
    // of the global array are not derived, so that index stays the direct read and still throws.
    // ValidTerrain answers terrain -1 through section 21.
    internal static sbyte Cost(int mask, int terrain, int overlay)
        => terrain == -1 && mask > 0
            ? (sbyte)-1
            : MovePointTables[mask][terrain][overlay - FirstOverlay];
}
