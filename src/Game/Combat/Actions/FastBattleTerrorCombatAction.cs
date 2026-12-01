#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;

namespace Aow.Game.Combat.Actions;

public class FastBattleTerrorCombatAction(CustomNode owner) : MultiTargetCombatSpellCombatAction(owner)
{
    // CombatSpells.pas:1666
    public new const int ClassId = 131_777;

    // CombatSpells.pas:1672
    protected override void ExecuteCore(Battle combat)
    {
        base.ExecuteCore(combat);
        for (int i = TargetIds.Count - 1; i >= 0; i--)
        {
            byte targetId = TargetIds[i];
            if (combat.CombatData.FindId(targetId) is CombatUnit { Troop.IsRetired: false } target)
            {
                _ = GetEngine().GamePack.AbilityControl[AbilityId.Panicked].Expand(target.Troop);
            }
        }
    }

    // CombatSpells.pas:1686
    public void Generate(CombatObject source)
    {
        SpellId = Magic.Spells.SpellId.Terror;
        SourceId = source.Id;
        Battle combat = source.Combat;
        CombatSideIndex opponentSide = source.OpponentSide;
        CombatSide side = combat.Sides[(int)opponentSide];

        for (int i = side.GetCount() - 1; i >= 0; i--)
        {
            CombatObject target = side.GetObjects(i);
            if (!target.Status.Contains(CombatObjectStatuses.Destroyed) && !target.GetAbilityEnabled(AbilityId.Panicked) && !target.GetAbilityEnabled(AbilityId.Fearless) && target is CombatUnit { Troop.IsRetired: false } targetUnit && !target.GetImmunityTypes().Contains(DamageTypes.Death) && targetUnit.Troop.GetUnitType() != UnitType.Machine && HitChance.HitRole(6 - target.GetResistance()))
            {
                _ = TargetIds.Add(target.Id);
            }
        }
    }
}
