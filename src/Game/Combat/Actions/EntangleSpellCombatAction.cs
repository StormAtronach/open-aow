// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;

namespace Aow.Game.Combat.Actions;

public class EntangleSpellCombatAction(CustomNode? owner) : ExclusiveCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:1328
    public new const int ClassId = 131_784;

    // CombatSpells.pas:1334
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Succeeded)
        {
            // The action names two objects of the battle, which keeps its objects until it ends.
            CombatObject source = combat.CombatData.FindId(SourceId)!;
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            _ = GetEngine().GamePack.AbilityControl[AbilityId.Entangled].Expand(target.Troop);
            UnitEnchantmentAbilityData? data = target.Troop.FindAbilityData<UnitEnchantmentAbilityData>(AbilityId.Entangled);
            data?.EnchantmentPlayerIndex = PlayerId.FromOriginal(source.CombatPlayer);
        }
    }
}
