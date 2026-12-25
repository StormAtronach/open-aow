// Translated from AoWTC.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Combat;

// Positions: the unit positions, eight per army position, each with the direction the unit faces
public sealed class UnitPositionControl : EngineObject, IEditorDropTarget
{
    // AoWTC.pas:4990. The border test reads the stored terrain number, and -1 is not the border.
    public void EditDropAfterChildren(EditorDrop drop)
    {
        int mapLevel = drop.Level;
        HexGeometry.PixelToHex(drop.PixelX, vertical: drop.PixelY, out int x, out int y);
        CombatMap combatMap = GetEngine().CombatMap;
        if (combatMap.MapContainer.GetField(x, y, mapLevel).TerrainNumber != TerrainType.Border.ToOriginal())
        {
            UnitPositionHexSprite? hexSprite = combatMap.MapContainer.GetField(x, y, mapLevel).FindOwnedChild<UnitPositionHexSprite>(UnitPositionHexSprite.ClassId);
            if (hexSprite is null)
            {
                hexSprite = new UnitPositionHexSprite(null) { Holder = CreationHolder() };
                if (!combatMap.PlaceHex(hexSprite, x, y, L: mapLevel))
                {
                    hexSprite.Dispose();
                    hexSprite = null;
                }
            }

            if (hexSprite is not null)
            {
            }
        }
    }

    // The constructor makes it. Only a disposed control has none, and Dispose asks the nullable twin.
    [AllowNull]
    public DefaultItemList<UnitPosition> Positions { get => field!; private set; }
    public DefaultItemList<UnitPosition>? PositionsOrNull => Positions;

    // AoWTC.pas:4943
    public override void Dispose()
    {
        try
        {
            PositionsOrNull?.Dispose();
        }
        finally
        {
            Positions = null;
        }

        base.Dispose();
    }

    // AoWTC.pas:4936
    public UnitPositionControl(CustomNode? owner) : base(owner) => Positions = new DefaultItemList<UnitPosition> { Default = UnitPosition.None };

    // AoWTC.pas:4950
    public UnitPosition GetUnitPosition(int position, int index)
    {
        int slot = (position * 8) + index;
        return slot < Positions.Count ? Positions[slot] : UnitPosition.None;
    }

    // AoWTC.pas:4963
    public void SetUnitPosition(int position, int index, UnitPosition unitPosition)
    {
        if (position < 7 && index < 8)
        {
            Positions[(position * 8) + index] = unitPosition;
        }
    }

    // AoWTC.pas:4969
    public bool ValidatePosition(ref sbyte position, ref sbyte index)
    {
        bool result = Positions[(position * 8) + index].Location.X == -1;
        if (!result)
        {
            index = 0;
            while (Positions[(position * 8) + index].Location.X != -1 && index != 8)
            {
                index = (sbyte)(index + 1);
            }

            result = index != 8;
        }

        if (!result)
        {
            position = 0;
            while (!result && position < 7)
            {
                while (Positions[(position * 8) + index].Location.X != -1 && index != 8)
                {
                    index = (sbyte)(index + 1);
                }

                result = index != 8;
                if (!result)
                {
                    index = 0;
                    position = (sbyte)(position + 1);
                }
            }
        }

        return result;
    }
}
