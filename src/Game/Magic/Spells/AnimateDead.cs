#nullable disable warnings
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

// inherited spell ID, combat statistics, damage mode
public class AnimateDead : CombatSpell
{
    // CombatSpells.pas:2046
    public AnimateDead(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.AnimateDead)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_animateDeadText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 0;
        spellCombatInfo.Damage = 0;
        spellCombatInfo.DamageTypes = DamageTypes.None;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = -1;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:2079
    public override CombatAction CreateCombatAction(CombatObject? source, CombatObject target, bool chargeMana)
    {
        AnimateDeadCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.SourceId = source.Id;
            action.TargetId = target.Id;
            action.Succeeded = target.Status.Contains(CombatObjectStatuses.Destroyed);
            action.SpellId = SpellId;
            if (chargeMana)
            {
                action.ManaCost = BaseManaCost;
            }
        });
    }

    // CombatSpells.pas:2061
    public override void FastBattleGetDamageValues(CombatObject source, CombatObject target, WallSituation wallSituation, ref AbilityDamageValues values)
    {
        if (target.Status.Contains(CombatObjectStatuses.Destroyed))
        {
            // { Original leaves the other damage-value fields unchanged on success. }
            values.SourceDamage = 200;
            values.DamageTypes = DamageTypes.None;
        }
        else
        {
            values.SourceDamage = 0;
            values.SourceCost = 0;
            values.TargetDamage = 0;
            values.TargetCost = 0;
            values.DamageTypes = DamageTypes.None;
        }
    }

    private static readonly string s_animateDeadText = "Animate Dead";
}
