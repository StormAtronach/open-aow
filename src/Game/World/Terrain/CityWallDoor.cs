#nullable disable warnings
// Translated from CityWall.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.World.Terrain;

public class CityWallDoor(CustomNode? owner) : CityWall(owner)
{

    // CityWall.pas:381
    public new const int ClassId = 2_229_510;

    // CityWall.pas:428
    public override FootprintCell<OverlayType> GetOverlay(int index) => FootprintCell<OverlayType>.Keep;

    // CityWall.pas:431
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        CombatMap statusCombatMap = GetEngine().CombatMap;
        if (statusCombatMap.Status.Contains(HexSpriteMapStatuses.Editting) || statusCombatMap.Combat is null)
        {
            base.Show(pixelXSurface, pixelYSurface, lockedSurface);
        }
        else
        {
            int hexY = HexY;
            int hexX = HexX;
            CombatMap doorCombatMap = GetEngine().CombatMap;
            TacticalBattleUnitHexSprite? combatUnit = doorCombatMap.MapContainer.GetMapLevel(0).GetField(hexX, hexY).FindOwnedChild<TacticalBattleUnitHexSprite>(TacticalBattleUnitHexSprite.ClassId);
            if (combatUnit is not null)
            {
                if (combatUnit.Unit.Side != CombatSideIndex.Defender)
                {
                    combatUnit = null;
                }
            }

            bool condition = HitPoints == 0;
            if (!condition)
            {
                int indexOfPlayer = doorCombatMap.Combat.CombatData.Players.IndexOfPlayer((byte)PlayerIdExtensions.ToOriginal(doorCombatMap.CurrentPlayer));
                condition = GetEngine().CombatMap.Combat.CombatData.Players.GetPlayers((sbyte)indexOfPlayer).SideIndex != 1 && combatUnit is null;
            }

            if (condition)
            {
                base.Show(pixelXSurface, pixelYSurface, lockedSurface);
            }
        }
    }

    // CityWall.pas:384
    public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
    {
        if (info.HexNumber == 0)
        {
            if (HitPoints == 0)
            {
                moveResult.Code = ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 6 - MovementTables.FirstOverlay);
            }
            else
            {
                if (((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Wall))
                {
                    moveResult.Code = 25;
                    moveResult.Done = true;
                }
                else
                {
                    moveResult.Code = ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.WallCrushing) && HexX == ((MoveControl)info.Sender).Destination.X && HexY == ((MoveControl)info.Sender).Destination.Y
                        ? 0
                        : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Flying) || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.PassWall) || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side == CombatSideIndex.Defender
                            ? ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: -1 - MovementTables.FirstOverlay)
                            : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating)
                                ? -1
                                : ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 8 - MovementTables.FirstOverlay);
                }
            }

            moveResult.Done = true;
        }
    }

    // CityWall.pas:409
    // A negative terrain number does not reach this check in play: every shipped tactical map covers
    // wall hexes with hexagons, ClearTerrain keeps hexagons, RandomMap skips negative samples, and
    // CanMoveOn rejects a blank field except for WallCrushing at its destination. In Delphi
    // FMovePointTable[-1, 8] reads byte 1 of FProcessedCount in front of the table.
    public override int CanMoveOver(in HexSpriteSenderInfo info)
    {
        return info.HexNumber == 0
            ? HitPoints == 0 || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.Side == CombatSideIndex.Defender || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.PassWall) || ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.WallClimbing) || ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Climbing) || ((CombatMoveControl)info.Sender).MoveFlags.Contains(CombatMoveModes.Wall)
                ? 1
                : ((CombatMoveControl)info.Sender).UnitHexSprite.Unit.GetAbilityEnabled(AbilityId.Floating)
                    ? 0
                    : info.MapField.TerrainNumber < 0
                        ? 0
                        : ((MoveControl)info.Sender).MovePointTable.CostOf(info.MapField.TerrainNumber, overlayIndex: 8 - MovementTables.FirstOverlay) != 0 ? 1 : 0
            : 1;
    }

    public new class Resource(CustomNode owner) : CityWall.Resource(owner)
    {

        // CityWall.pas:451
        public new const int ClassId = 2_229_511;

        // CityWall.pas:457
        public override int ResourceUserClassId() => 2_229_510;

        // CityWall.pas:454
        public override string ResourceEditName() => "Combat City Door";

    }
}
