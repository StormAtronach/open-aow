// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;

using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Magic.Abilities.Passive;

// (name, ID, selection types, ability type.)
public class WindWalkingEnchantment : UnitEnchantmentAbility
{
    // PassiveAb.pas:1336
    public WindWalkingEnchantment(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.WindWalking) => AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.WindWalkingText);

    // PassiveAb.pas:1343
    public override bool Remove(AbilityOwner owner)
    {
        bool result = base.Remove(owner);
        if (result && owner is Troop troop && owner.Owner is Army army)
        {
            MapCoordinate location = troop.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            if (x != -1)
            {
                MapField mapField = troop.GetEngine().StrategicMap.MapContainer.GetField(x, y, mapLevel);
                army.ValidateTerrain(terrainType: mapField.TerrainNumber, overlayType: mapField.OverlayType.ToOriginal());
            }
        }

        return result;
    }
}
