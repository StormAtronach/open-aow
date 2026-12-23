#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Combat.Actions;

public class MindDecayCombatAction(CustomNode? owner) : ExclusiveCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:1162
    public new const int ClassId = 131_787;

    // CombatSpells.pas:1168
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Succeeded)
        {
            CombatObject source = combat.CombatData.FindId(SourceId);
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId);
            source.SetExperience(source.Experience + target.Level);
            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).ResetCommandedUnits(target);
            }

            for (int i = 0; i <= 2; i++)
            {
                GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(AbilityRules.CommandAbilityIds[i]).Uncommand(target);
            }

            _ = GetEngine().GamePack.AbilityControl[AbilityId.Decay].Expand(target.Troop);
            target.SetCombatPlayer((byte)source.CombatPlayer);
        }
    }
}
