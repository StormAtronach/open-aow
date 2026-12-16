#nullable disable warnings
// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

// inherited spell ID, combat statistics, damage mode
public class RecallSpirit : CombatSpell
{
    // CombatSpells.pas:1975
    public RecallSpirit(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.RecallSpirits)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_recallSpiritText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 0;
        spellCombatInfo.Damage = 0;
        spellCombatInfo.DamageTypes = DamageTypes.None;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = -1;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:2008
    public override CombatAction CreateCombatAction(CombatObject? source, CombatObject target, bool chargeMana)
    {
        RecallSpiritCombatAction action = new(null);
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

    // CombatSpells.pas:1990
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

    private static readonly string s_recallSpiritText = "Recall Spirits";
}
