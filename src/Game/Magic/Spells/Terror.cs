// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class Terror : CombatSpell
{
    // CombatSpells.pas:1759
    public Terror(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.Terror)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_terrorText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 6;
        spellCombatInfo.Damage = 0;
        spellCombatInfo.DamageTypes = DamageTypes.Death;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = -1;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:1775
    public override CombatAction CreateCombatAction(CombatObject source, CombatObject target, bool chargeMana)
    {
        TacticalBattleTerrorCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.Generate(source, target);
            if (chargeMana && source is CombatUnit sourceUnit)
            {
                action.ManaCost = sourceUnit.Troop.CastingMana(this);
            }
        });
    }

    // CombatSpells.pas:1862
    public override void TacticalBattleGetDamageValues(CombatObject source, CombatObject target, ref AbilityDamageValues values)
    {
        int terrorValue = !target.GetAbilityEnabled(AbilityId.Panicked) && target.CombatValue != 0 && target is CombatUnit && !target.GetImmunityTypes().Contains(DamageTypes.Death)
            ? Round((double)HitChance.HitRoleProbability(6 - target.GetResistance()) * 100)
            : 0;
        if (terrorValue != 0)
        {
            values.SourceDamage = terrorValue;
            values.SourceCost = terrorValue / 100;
            values.TargetDamage = 0;
            values.TargetCost = 0;
            values.DamageTypes = DamageTypes.Death;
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

    // CombatSpells.pas:1786
    public override void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
        int terrorValue = 0;
        CombatSideIndex opponentSide = commands.Source.OpponentSide;
        CombatSide side = commands.Combat.Sides[(int)opponentSide];
        for (int i = side.GetCount() - 1; i >= 0; i--)
        {
            CombatObject target = side.GetObjects(i);
            if (!target.GetAbilityEnabled(AbilityId.Panicked) && target.CombatValue != 0 && target is CombatUnit && !target.GetImmunityTypes().Contains(DamageTypes.Death))
            {
                terrorValue += target.GetTargetPriority();
            }
        }

        if (terrorValue != 0)
        {
            FastBattleSpellCommand command = new(AbilityId.SpellCasting, creator: this)
            {
                Target = null,
                MoveCost = 1,
                SpellId = SpellId,
                ExpectedDamageValue = terrorValue
            };
            commands.Add(command);
        }
    }

    // CombatSpells.pas:1815
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        FastBattleTerrorCombatAction action = new(null);
        _ = RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.Generate(source);
            if (source is CombatUnit sourceUnit)
            {
                action.ManaCost = sourceUnit.Troop.CastingMana(this);
            }
        });
        RefCountedInitialization.HandOffAndRelease(action, handOff: () => source.Combat.ExecuteCombatAction(action));
        return true;
    }

    // CombatSpells.pas:1828
    public override void FastBattleGetDamageValues(CombatObject source, CombatObject target, WallSituation wallSituation, ref AbilityDamageValues values)
    {
        CombatSideIndex opponentSide = source.OpponentSide;
        CombatSide side = source.Combat.Sides[(int)opponentSide];
        int terrorValue = side.Sum(static opponent => !opponent.GetAbilityEnabled(AbilityId.Panicked) && opponent.CombatValue != 0 && opponent is CombatUnit && !opponent.GetImmunityTypes().Contains(DamageTypes.Death) ? Round((double)HitChance.HitRoleProbability(6 - opponent.GetResistance()) * 100) : 0);

        if (terrorValue != 0)
        {
            values.SourceDamage = terrorValue;
            values.SourceCost = terrorValue / 100;
            values.TargetDamage = 0;
            values.TargetCost = 0;
            values.DamageTypes = DamageTypes.Death;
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

    private static readonly string s_terrorText = "Terror";
}
