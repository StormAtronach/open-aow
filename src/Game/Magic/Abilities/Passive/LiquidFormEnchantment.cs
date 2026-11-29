#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Abilities.Passive;

// (name, ID, selection types, ability type.)
public class LiquidFormEnchantment : UnitEnchantmentAbility
{
    // PassiveAb.pas:1357
    public LiquidFormEnchantment(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.LiquidFormText);
        AbilityId = AbilityId.LiquidForm;
    }

    // PassiveAb.pas:1364
    public override bool Remove(AbilityOwner owner)
    {
        bool result = base.Remove(owner);
        if (result && owner is Troop troop && owner.Owner is Army army)
        {
            MapCoordinate coordinate88 = troop.GetLocation();
            int x = coordinate88.X;
            int y = coordinate88.Y;
            int l = coordinate88.MapLevel;
            if (x != -1)
            {
                MapField mapField = troop.GetEngine().StrategicMap.MapContainer.GetField(x, y, l);
                army.ValidateTerrain(terrainType: mapField.TerrainNumber, overlayType: mapField.OverlayType.ToOriginal());
            }
        }

        return result;
    }

    // PassiveAb.pas:1378
    public override int GetAIUpkeepPriority(AbilityOwner owner)
    {
        if (owner is not Troop troop)
        {
            return 0;
        }

        int result = troop.UnitLevel + 300;
        if (troop is Leader)
        {
            result += 50;
        }

        return result;
    }
}
