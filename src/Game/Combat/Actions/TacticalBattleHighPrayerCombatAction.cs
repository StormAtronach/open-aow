// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

public class TacticalBattleHighPrayerCombatAction(CustomNode? owner) : ExclusiveCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:976
    public new const int ClassId = 131_786;

    // CombatSpells.pas:982
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        if (Succeeded)
        {
            // The action names an object of the battle, which keeps its objects until it ends.
            CombatUnit target = combat.CombatData.FindId<CombatUnit>(TargetId)!;
            target.SetHitPoints((target.HitPoints + 5).TruncateToByte());
            _ = GetEngine().GamePack.AbilityControl[AbilityId.HighPrayerBlessing].Expand(target.Troop);
        }
    }
}
