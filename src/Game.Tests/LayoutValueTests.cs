using Aow.Engine.Collections;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

// The typed value lists and move point tables of issue 192 (LY-3 and LY-5): the values the byte
// views read, without the byte views.
public sealed class LayoutValueTests
{
    [Fact]
    public void ValueListsMoveCompareAndFillTypedItems()
    {
        using QuadItemList quads = new();
        for (int i = 0; i < 4; i++)
        {
            _ = quads.AddABCD(i, i + 1, C: i + 2, D: i + 3);
        }

        quads.Insert(0, item: new QuadItemList.QuadInteger(First: 7, Second: 7, Third: 7, Fourth: 7));
        quads.Delete(2);
        Assert.Equal([7, 0, 2, 3], Enumerable.Range(0, quads.Count).Select(i => quads[i].First));

        using SByteList bytes = new() { Default = -3 };
        bytes.Count = 3;
        Assert.Equal([-3, -3, -3], bytes.List.Take(3));
    }

    [Fact]
    public void AFrameTableFillsEachByteWithTheDefault()
    {
        // ImageLib.pas:9517 fills new items with FillChar, so each byte of a new item is the low
        // byte of the default.
        using FrameTableList frames = new() { DefaultValue = 0x1234 };
        frames.Count = 2;
        Assert.Equal(0x34343434, frames[0]);
        Assert.Equal(0x34343434, frames[1]);
    }

    [Fact]
    public void TerrainPairsKeepTheWordView()
    {
        TerrainList terrain = new();
        terrain.SetTandO(0, value: 0x05FE);
        Assert.Equal(-2, actual: terrain.GetTerrain(0).ToOriginal());
        Assert.Equal(5, actual: terrain.GetOverlay(0).ToOriginal());
        Assert.True(terrain.GetUsed(0));
        terrain.SetTerrain(1, value: 3);
        Assert.Equal(0xFE03, terrain.GetTandO(1));
        Assert.Equal(0xFEFE, terrain.GetTandO(2));
        terrain.SetTandO(2, value: 0x8080);
        Assert.False(terrain.GetUsed(2));
        terrain.SetTandO(2, value: 0x807F);
        Assert.True(terrain.GetUsed(2));
    }

    [Fact]
    public void TornadoReadsTheArmyTableOneByteShifted()
    {
        // GlobalTargetSpells.pas:1834 passes a TSpellMoveTable (Flags, then Cost[0..15, 0..15]) as
        // the untyped table of TArmy.CreateMovePointTable, which fills its first 256 bytes. Cost[t, o]
        // is then byte 1 + 16 t + o of the army table, and Cost[15, 15] is the byte after it.
        MovePointTable army = default;
        byte[] image = new byte[257];
        for (int offset = 0; offset < MovePointTable.EntryCount; offset++)
        {
            sbyte value = (sbyte)((offset * 7) - 100);
            army[offset / 16][offset % 16] = value;
            image[offset] = (byte)value;
        }

        for (int terrain = 0; terrain < 16; terrain++)
        {
            for (int overlay = -1; overlay < 16; overlay++)
            {
                int costOffset = (16 * terrain) + overlay;
                if (costOffset < 0)
                {
                    continue;
                }

                Assert.Equal((sbyte)image[1 + costOffset], (sbyte)Tornado.SpellTableCost(army, terrainType: terrain, overlayType: overlay));
            }
        }

        // The shift cancels the overlay base of -1: every overlay -1 to 14 reads the army's own cost.
        for (int terrain = 0; terrain < 16; terrain++)
        {
            for (int overlay = -1; overlay <= 14; overlay++)
            {
                Assert.Equal(army[terrain][overlay - MovementTables.FirstOverlay], (sbyte)Tornado.SpellTableCost(army, terrainType: terrain, overlayType: overlay));
            }
        }
    }

    [Fact]
    public void MovePointTablesFillAndMaximize()
    {
        MovePointTable table = default;
        table.Fill(1);
        MovePointTable other = default;
        other.Fill(4);
        other[2][3] = -1;
        other[5][13] = 9;
        table[6][0] = -1;
        table.Maximize(other);
        Assert.Equal(4, table[0][0]);
        Assert.Equal(-1, table[2][3]);
        Assert.Equal(-1, table[6][0]);
        Assert.Equal(1, table[5][13]);
        Assert.Equal(4, table[15][12]);
    }
}
