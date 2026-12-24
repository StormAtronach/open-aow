using System.Runtime.CompilerServices;

using Aow.Engine.Buffers;

namespace Aow.Game.World.Movement;

// The move points of each terrain and overlay (Delphi TMovePointTable, array[0..15, -1..14] of
// Shortint). A table is a value: the code copies whole tables. The overlay index starts at -1, so an
// index subtracts MovementTables.FirstOverlay: table[terrain][overlay - FirstOverlay].
[InlineArray(TerrainCount)]
public struct MovePointTable
{
    internal const int TerrainCount = 16;
    internal const int OverlayCount = 16;

    // The entry count, the byte size of the Delphi table.
    internal const int EntryCount = TerrainCount * OverlayCount;

    private Array16<sbyte> _terrain0;

    // Every entry set to one value (the Delphi FillChar of the whole table).
    public void Fill(sbyte points)
    {
        for (int terrainNumber = 0; terrainNumber < TerrainCount; terrainNumber++)
        {
            for (int overlay = 0; overlay < OverlayCount; overlay++)
            {
                this[terrainNumber][overlay] = points;
            }
        }
    }

    // MoveT.PAS:1, MaximizeMovePointTable: each entry of overlays -1 to 11 takes the larger cost of
    // the two tables, and -1 (impassable) in either table wins. Overlays 12 to 14 keep this table's
    // entry.
    public void Maximize(in MovePointTable other)
    {
        for (int overlayNumber = 0; overlayNumber <= 12; overlayNumber++)
        {
            for (int terrainNumber = 0; terrainNumber < TerrainCount; terrainNumber++)
            {
                sbyte cost = this[terrainNumber][overlayNumber];
                sbyte otherCost = other[terrainNumber][overlayNumber];
                if (cost != -1 && (cost < otherCost || otherCost == -1))
                {
                    this[terrainNumber][overlayNumber] = otherCost;
                }
            }
        }
    }

    // The entry at a byte offset of the Delphi table, row by row: terrain offset / 16, overlay index
    // offset % 16. The original reads some tables through a view that starts one byte into the table
    // (Cave.pas:269, GlobalTargetSpells.pas:1834), and this names that read.
    public readonly sbyte AtOffset(int offset) => this[offset / OverlayCount][offset % OverlayCount];

    // A field with no terrain stores -1. That row sits in front of the table, and the cost is impassable.
    // A byte copy of -1 is 255, and that index is impassable too. A terrain of 0 to 15 reads the same
    // entry as the indexer. The overlay index is already shifted by MovementTables.FirstOverlay.
    public readonly sbyte CostOf(int terrainType, int overlayIndex)
        => terrainType is >= 0 and <= 15 ? this[terrainType][overlayIndex] : (sbyte)-1;
}
