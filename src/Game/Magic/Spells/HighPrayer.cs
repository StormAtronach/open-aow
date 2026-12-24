// Translated from CombatSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Combat.Actions;

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

// inherited combat statistics, damage mode
public class HighPrayer : CombatSpell
{
    // CombatSpells.pas:996
    public HighPrayer(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, spellId: SpellId.HighPrayer)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_highPrayerText);
        SpellCombatInfo spellCombatInfo = CombatInfo;
        spellCombatInfo.Attack = 6;
        spellCombatInfo.Damage = 0;
        spellCombatInfo.DamageTypes = DamageTypes.None;
        spellCombatInfo.RepeatCount = 1;
        spellCombatInfo.Range = -1;
        spellCombatInfo.TargetTypes = CombatTargetTypes.Friend;

        CombatInfo = spellCombatInfo;
    }

    // CombatSpells.pas:1013
    public override CombatAction CreateCombatAction(CombatObject source, CombatObject target, bool chargeMana)
    {
        TacticalBattleHighPrayerCombatAction action = new(null);
        return RefCountedInitialization.Run(action, initialize: () =>
        {
            action.Holder = CreationHolder();
            action.Succeeded = true;
            action.SourceId = source.Id;
            action.TargetId = target.Id;
            action.SpellId = SpellId;
            if (chargeMana)
            {
                action.ManaCost = GetCastingManaWithOriginalSlip();
            }
        });
    }

    // CombatSpells.pas:1104
    public override void TacticalBattleGetDamageValues(CombatObject source, CombatObject target, ref AbilityDamageValues values)
    {
        int healing = target.GetHits() - target.HitPoints;
        if (healing > 5)
        {
            healing = 5;
        }

        int healingValue = healing * 100;
        if (healingValue != 0)
        {
            values.SourceDamage = healingValue;
            values.SourceCost = healingValue / 100;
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

    // CombatSpells.pas:1026
    public override void FastBattlePrefetchCombatCommands(FastBattleCommandList commands)
    {
        int healingValue = 0;
        CombatSideIndex side = commands.Source.Side;
        CombatSide combatSide = commands.Combat.Sides[(int)side];
        for (int i = combatSide.GetCount() - 1; i >= 0; i--)
        {
            CombatObject target = combatSide.GetObjects(i);
            if (target.CombatValue != 0 && target is CombatUnit)
            {
                healingValue += AbilityRules.DamageValueToDamageEvaluation((target.GetHits() - target.HitPoints) * 100, targetDamageValue: 0, commands.Source, target);
            }
        }

        if (healingValue != 0)
        {
            FastBattleSpellCommand command = new(AbilityId.SpellCasting, creator: this)
            {
                Target = null,
                MoveCost = 1,
                SpellId = SpellId,
                ExpectedDamageValue = healingValue
            };
            commands.Add(command);
        }
    }

    // CombatSpells.pas:1054
    public override bool FastBattleExecuteCombatCommand(FastBattleUnit source, FastBattleCommand command)
    {
        FastBattleHighPrayerCombatAction action = new(null);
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

    // CombatSpells.pas:1067
    public override void FastBattleGetDamageValues(CombatObject source, CombatObject target, WallSituation wallSituation, ref AbilityDamageValues values)
    {
        CombatSideIndex side = source.Side;
        CombatSide combatSide = source.Combat.Sides[(int)side];
        int healingValue = combatSide.Sum(static ally => ally.CombatValue != 0 && ally is CombatUnit ? Math.Min(ally.GetHits() - ally.HitPoints, val2: 5) * 100 : 0);

        if (healingValue != 0)
        {
            values.SourceDamage = healingValue;
            values.SourceCost = healingValue / 100;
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

    private static readonly string s_highPrayerText = "High Prayer";
}
