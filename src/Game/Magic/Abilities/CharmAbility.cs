#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Units;

namespace Aow.Game.Magic.Abilities;

public class CharmAbility : CommandAbility
{
    // AoWAb.PAS:5339
    public CharmAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityId = AbilityId.Charm;
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_charmText);
        CommandedAbilityId = AbilityId.Charmed;
    }

    // AoWAb.PAS:5346
    public override int GetTouchAttack(int level) => 5;

    // AoWAb.PAS:5355
    public override bool CanTouch(CombatObject source, CombatObject target) => base.CanTouch(source, target) && target is CombatUnit combatUnit && combatUnit.Troop.GetUnitType() == UnitType.Humanoid && (ushort)combatUnit.Troop.GetRace() != 11 && !combatUnit.Troop.GetAbilityEnabled(AbilityId.Animated);

    // AoWAb.PAS:5350
    public override bool CanTouchUnit(Troop source, Troop target) => base.CanTouchUnit(source, target) && target.GetUnitType() == UnitType.Humanoid && (ushort)target.GetRace() != 11 && !target.GetAbilityEnabled(AbilityId.Animated);

    private static readonly string s_charmText = "Charm";
}
