// Translated from GlobalSpells.pas.

using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Magic.Spells;

// inherited name, ID, mana, sphere, level, spell type
public class WarpParty : Spell
{
    // GlobalSpells.pas:632
    public WarpParty(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.WarpParty)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_warpPartyText);
        SpellType = SpellType.Global;
        BaseManaCost = 1;
        SpellLevel = 2;
        MagicSphere = MagicSphere.Fire;
    }

    // GlobalSpells.pas:719
    public override bool Activate(Troop source)
    {
        string reason = "";
        _ = base.Activate(source);
        bool result = false;
        if (CanActivate(source, messageText: ref reason) && !GetEngine().StrategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // Without an army the source has no party to move.
            if (source.ArmyOwner is not Army armyOwner)
            {
                return false;
            }

            WarpPartyTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new WarpPartyTokenEvent(null),
                initialize: built => built.Holder = CreationHolder());
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenEvent.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                tokenEvent.ArmyId = armyOwner.CreateId(255);
                // The army of a unit that casts on the map has its sprite there.
                MapCoordinate warpLocation = CalculateWarpLocation(armyOwner.GetArmyHexSprite()!);
                tokenEvent.WarpLocation = warpLocation;
                GetEngine().StrategicMap.SelectedArmy.Unselect();
                if (tokenEvent.WarpLocation != MapCoordinate.None)
                {
                    GetEngine().StrategicMap.TokenManager.GetTokenControl(source.Player).AddEvent(tokenEvent);
                    result = true;
                }
                else
                {
                    result = false;
                }
            });
        }
        else
        {
            return false;
        }

        return result;
    }

    // GlobalSpells.pas:643
    public bool ValidTarget(ArmyHexSprite armyHexSprite, int x, int y, int mapLevel)
    {
        MapField field = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        bool result = field.GetArmyHexSprite() is null && field.GetPlayer() is null;
        return result
            ? field.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(armyHexSprite, visit: visit)) is null
                && armyHexSprite.Army.CanPlace(x, y, mapLevel: mapLevel)
            : result;
    }

    // GlobalSpells.pas:660
    public MapCoordinate CalculateWarpLocation(ArmyHexSprite armyHexSprite)
    {
        DelphiList<MapField> candidates = [];
        MovePointTable table = armyHexSprite.Army.CreateMovePointTable(255);
        int hexY = armyHexSprite.HexY;
        int hexX = armyHexSprite.HexX;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 10);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        MapLevel level = strategicMap.MapContainer.MapLevels[armyHexSprite.HexLevel];
        MapField field;
        while (walk.Radius < 20)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                field = level.GetField(walk.X, walk.Y);
                if (table.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay) != -1)
                {
                    _ = candidates.Add(field);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        for (int mapLevel = 0, last = strategicMap.MapContainer.LevelCount - 1; mapLevel <= last; mapLevel++)
        {
            if (Math.Abs(mapLevel - armyHexSprite.HexLevel) == 1)
            {
                level = strategicMap.MapContainer.MapLevels[mapLevel];
                int armyHexY = armyHexSprite.HexY;
                int armyHexX = armyHexSprite.HexX;
                HexNumberWalkData.InitializeHexNumberWalk(out walk, armyHexX, armyHexY, radius: 0);
                while (walk.Radius < 10)
                {
                    if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                    {
                        field = level.GetField(walk.X, walk.Y);
                        if (table.CostOf(field.TerrainNumber, overlayIndex: field.OverlayType.ToOriginal() - MovementTables.FirstOverlay) != -1)
                        {
                            _ = candidates.Add(field);
                        }
                    }

                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                }
            }
        }

        bool found = false;
        MapCoordinate result = MapCoordinate.None;
        while (candidates.Count != 0 && !found)
        {
            int candidateIndex = Random(candidates.Count);
            // The index is below the count, and the list holds no empty slot.
            field = candidates[candidateIndex]!;
            if (field.GetArmyHexSprite() is null && field.GetPlayer() is null)
            {
                found = field.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(armyHexSprite, visit: visit)) is null && armyHexSprite.Army.CanPlace(field.HexX, field.HexY, mapLevel: field.HexLevel);
            }

            if (found)
            {
                result = field.MapCoordinate;
            }
            else
            {
                candidates.Delete(candidateIndex);
            }
        }
        return result;
    }

    private static readonly string s_warpPartyText = "Warp Party";
}
