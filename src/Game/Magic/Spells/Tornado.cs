// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;
using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Magic.Spells;

public class Tornado : GlobalTargetSpell
{
    // GlobalTargetSpells.pas:1798
    public Tornado(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Tornado)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.TornadoText);
        AboveGroundOnly = true;
    }

    // GlobalTargetSpells.pas:1885
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        TargetSelectionControl target = targetSelection;
        base.SetupTargetSelection(source, targetSelection: target);
        target.HexNumbers.Clear();
    }

    // GlobalTargetSpells.pas:1865
    public override bool TargetSelected(Troop source, int x, int y, int mapLevel)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            TornadoTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new TornadoTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: GetCastingManaWithOriginalSlip());
                    built.SetLocation(x.TruncateToSByte(), y.TruncateToSByte(), layer: mapLevel.TruncateToSByte());
                    ArmyHexSprite? armyHexSprite = strategicMap.MapContainer.GetField(x, y, mapLevel).GetArmyHexSprite();
                    if (armyHexSprite is not null)
                    {
                        built.ArmyId = armyHexSprite.Army.CreateId(255);
                    }
                    tokenControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () =>
            {
                tokenControl.AddEvent(tokenEvent);
                // Original queues through AddEvent
            });
            return true;
        }
        else
        {
            return false;
        }
    }

    // GlobalTargetSpells.pas:1806
    public bool ValidWarpLocation(ArmyHexSprite armyHexSprite, int x, int y, int mapLevel)
    {
        MapField mapField = GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
        bool result = mapField.GetArmyHexSprite() is null && mapField.GetPlayer() is null;
        return result
            ? mapField.Ask<IFieldHazard, bool>((hazard, visit) => hazard.Endangers(armyHexSprite, visit: visit)) is null
                && armyHexSprite.Army.CanPlace(x, y, mapLevel: mapLevel)
            : result;
    }

    // GlobalTargetSpells.pas:1823
    public MapCoordinate CalculateWarpLocation(ArmyHexSprite armyHexSprite, int selection)
    {
        DelphiList<MapField> locations = [];
        MovePointTable table = armyHexSprite.Army.CreateMovePointTable(selection);
        int hexY = armyHexSprite.HexY;
        int hexX = armyHexSprite.HexX;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 10);
        MapLevel mapLevel = GetEngine().StrategicMap.MapContainer.MapLevels[armyHexSprite.HexLevel];
        MapField mapField;
        while (walk.Radius < 15)
        {
            int x = walk.X;
            if (x >= 0 && walk.Y >= 0 && x < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapField = mapLevel.GetField(x, walk.Y);
                if (SpellTableCost(table, terrainType: mapField.TerrainNumber, overlayType: mapField.OverlayType.ToOriginal()) != -1)
                {
                    _ = locations.Add(mapField);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        bool found = false;
        MapCoordinate result = MapCoordinate.None;
        while (locations.Count != 0 && !found)
        {
            int index = Random(locations.Count);
            // The index is below the count, and the list holds no empty slot.
            mapField = locations[index]!;
            if (ValidWarpLocation(armyHexSprite, mapField.HexX, mapField.HexY, mapLevel: mapField.HexLevel.TruncateToSByte()))
            {
                found = true;
                result = mapField.Location;
            }
            else
            {
                locations.Delete(index);
            }
        }
        return result;
    }

    // The original fills a TSpellMoveTable (a Flags byte, then Cost: array[0..15, 0..15]) through the
    // untyped table of TArmy.CreateMovePointTable, which writes 256 bytes from the start of the
    // record, and then reads Cost[TerrainType, OverlayType]. That entry is byte 1 + 16 t + o of the
    // army's table, one byte after where the Cost index points, which cancels the table's overlay base
    // of -1: overlays -1 to 14 read the army's own cost. Cost[15, 15] lies past the 256 written bytes
    // and reads 0 here (the original read whatever the stack held).
    internal static int SpellTableCost(in MovePointTable table, int terrainType, int overlayType)
    {
        // Issue 548 (docs/specs/deviations.md section 44): terrain -1 is byte offset -16, in front of the
        // local table. A blank field is not a warp candidate. An offset at or above the table still reads 0.
        if (terrainType < 0)
        {
            return -1;
        }

        int offset = 1 + (16 * terrainType) + overlayType;
        return offset < MovePointTable.EntryCount ? table.AtOffset(offset) : 0;
    }
}
