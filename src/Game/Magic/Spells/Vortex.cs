// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

public class Vortex : GlobalTargetSpell
{
    // GlobalTargetSpells.pas:2069
    public Vortex(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Vortex)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.VortexText);
        AboveGroundOnly = false;
    }

    // GlobalTargetSpells.pas:2120
    public override void SetupTargetSelection(Troop source, TargetSelectionControl targetSelection)
    {
        // { Use the incoming target. }
        base.SetupTargetSelection(source, targetSelection);
        targetSelection.HexNumbers.Clear();
        targetSelection.SetValidateTargetHandler(ValidateTargetEvent);
    }

    // GlobalTargetSpells.pas:2100
    public override bool TargetSelected(Troop source, int x, int y, int mapLevel)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl tokenControl = null!;
            VortexTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new VortexTokenEvent(null),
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

    // GlobalTargetSpells.pas:2077
    public override bool ValidTargetSelection(TargetSelectionControl targetSelection)
    {
        if (targetSelection.Target.X != -1)
        {
            MapField mapField = GetEngine().StrategicMap.MapContainer.MapLevels[targetSelection.Target.MapLevel].GetField(targetSelection.Target.X, targetSelection.Target.Y);
            return mapField.TerrainNumber is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater;
        }
        else
        {
            return false;
        }
    }

    // GlobalTargetSpells.pas:2088
    public void ValidateTargetEvent(TargetSelectionControl target, sbyte x, sbyte y, sbyte mapLevel, ref bool isValid)
    {
        if (x != -1)
        {
            MapLevel level = GetEngine().StrategicMap.MapContainer.MapLevels[mapLevel];
            MapField field = level.GetField(x, y);
            isValid = field.TerrainNumber is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater;
        }
        else
        {
            isValid = false;
        }
    }
}
