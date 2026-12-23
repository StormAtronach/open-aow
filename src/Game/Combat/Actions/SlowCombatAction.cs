// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

namespace Aow.Game.Combat.Actions;

public class SlowCombatAction(CustomNode? owner) : ExclusiveCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:1257
    public new const int ClassId = 131_792;

    // CombatSpells.pas:1263
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Succeeded)
        {
            // The action names two objects of the battle, which keeps its objects until it ends.
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            CombatObject source = combat.CombatData.FindId(SourceId)!;
            if (target.Troop.ExpandAbility(AbilityId.Slow))
            {
                UnitEnchantment enchantment = target.Troop.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Slow).Enchantment;
                enchantment.SetUpkeep(0);
                enchantment.SetSource(source.GetPlayer());
            }
        }
    }
}
