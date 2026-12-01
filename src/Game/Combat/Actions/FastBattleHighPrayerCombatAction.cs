#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

public class FastBattleHighPrayerCombatAction(CustomNode owner) : MultiTargetCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:937
    public new const int ClassId = 131_783;

    // CombatSpells.pas:943
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        for (int i = TargetIds.Count - 1; i >= 0; i--)
        {
            byte targetId = TargetIds[i];
            if (combat.CombatData.FindId(targetId) is CombatUnit { Troop.IsRetired: false } target)
            {
                target.SetHitPoints((target.HitPoints + 5).TruncateToByte());
                _ = GetEngine().GamePack.AbilityControl[AbilityId.HighPrayerBlessing].Expand(target.Troop);
            }
        }
    }

    // CombatSpells.pas:958
    public void Generate(CombatObject source)
    {
        SpellId = Magic.Spells.SpellId.HighPrayer;
        SourceId = source.Id;
        Battle combat = source.Combat;
        CombatSideIndex side = source.Side;
        CombatSide combatSide = combat.Sides[(int)side];

        for (int i = combatSide.GetCount() - 1; i >= 0; i--)
        {
            CombatObject target = combatSide.GetObjects(i);
            if (target is CombatUnit { Troop.IsRetired: false } && !target.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                _ = TargetIds.Add(target.Id);
            }
        }
    }
}
