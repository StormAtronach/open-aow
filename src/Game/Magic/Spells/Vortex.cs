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
    public override bool TargetSelected(Troop source, int X, int Y, int L)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!strategicMap.Players.GetPlayers(source.Player).GetBusy())
        {
            // The initialize step below sets it.
            TokenControl eventValueControl = null!;
            VortexTokenEvent eventValue = RefCountedInitialization.Run(
                () => new VortexTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Initialize(SpellId, playerIndex: PlayerId.FromOriginal((byte)PlayerIdExtensions.ToOriginal(source.Player)), sourceId: source.UnitId, mana: BaseManaCost);
                    built.SetLocation(X.TruncateToSByte(), Y.TruncateToSByte(), layer: L.TruncateToSByte());
                    ArmyHexSprite? army = strategicMap.MapContainer.GetField(X, Y, L).GetArmyHexSprite();
                    if (army is not null)
                    {
                        built.ArmyId = army.Army.CreateId(255);
                    }
                    eventValueControl = strategicMap.TokenManager.GetTokenControl(source.Player);
                });
            RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () =>
            {
                eventValueControl.AddEvent(eventValue);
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
    public void ValidateTargetEvent(TargetSelectionControl target, sbyte X, sbyte Y, sbyte layer, ref bool valid)
    {
        if (X != -1)
        {
            MapLevel mapLevel = GetEngine().StrategicMap.MapContainer.MapLevels[layer];
            MapField fieldValue = mapLevel.GetField(X, Y);
            valid = fieldValue.TerrainNumber is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater;
        }
        else
        {
            valid = false;
        }
    }
}
