// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Combat.Actions;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Combat;

// The melee token holds a strike the moment it is built, so a throw inside damage generation
// still has an action the failure end can release.
internal interface IMeleeStrikeHolder
{
    void HoldStrike(StrikeCombatAction action);
}

// count, capacity, strikes, combat objects, cached damage values, units, strike counts,
// attacker/defender damage types
public sealed class MeleeRound(EngineObject creator) : IDisposable
{

    // The node that created this round. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; } = creator;

    public int Count { get; private set; }

    private int _capacity;
    private Strike[] _strikes = [];
    // A round compares two objects of a battle or two units. The calculation that starts it sets the pair, and
    // the strikes read only that pair.
    private CombatObject? _attacker;
    private CombatObject? _defender;
    private int _attackerDamageValue;
    private int _defenderDamageValue;
    private Troop? _attackerUnit;
    private Troop? _defenderUnit;
    private int _attackerStrikes;
    private int _defenderStrikes;

    public DamageTypes AttackerDamageTypes { get; private set; }

    private DamageTypes _defenderDamageTypes;

    // AoWAb.PAS:1492
    public void Dispose() => SetCapacity(0);

    // AoWAb.PAS:1498
    public void SetCapacity(int newCapacity)
    {
        _capacity = newCapacity;
        if (_capacity < Count)
        {
            Count = _capacity;
        }

        Array.Resize(ref _strikes, newSize: newCapacity);
    }

    // AoWAb.PAS:1505
    public void SetCount(int newCount)
    {
        if (newCount > _capacity)
        {
            SetCapacity(newCount);
        }

        if (newCount > Count)
        {
            _strikes.AsSpan(Count, length: newCount - Count).Clear();
        }

        Count = newCount;
    }

    // AoWAb.PAS:1513
    public Strike GetMeleeStrike(int index) => _strikes[index];

    // AoWAb.PAS:1518
    public void Reset()
    {
        SetCount(0);
        _attacker = null;
        _defender = null;
        _attackerUnit = null;
        _defenderUnit = null;
        _attackerDamageValue = -1;
        _defenderDamageValue = -1;
        _attackerStrikes = 0;
        _defenderStrikes = 0;
    }

    // AoWAb.PAS:1531
    public void CalculateUnitStrikes(CombatSideIndex firstSide)
    {
        CombatSideIndex side = firstSide;
        int attackerCount = 0;
        int defenderCount = 0;
        SetCount(_attackerStrikes + _defenderStrikes);
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            Troop source;
            Troop target;
            if (side == CombatSideIndex.Attacker)
            {
                source = _attackerUnit!;
                target = _defenderUnit!;
            }
            else
            {
                source = _defenderUnit!;
                target = _attackerUnit!;
            }

            ref Strike strike = ref _strikes[i];
            strike.Side = side;
            if (i == 0 || (i == 1 && side != firstSide))
            {
                if (side == CombatSideIndex.Attacker && i == 0 && source.GetAbilityEnabled(AbilityId.Charge))
                {
                    strike.DamageBonus += 2;
                }

                if (target.GetAbilityEnabled(AbilityId.Parry))
                {
                    strike.AttackBonus -= 2;
                }
            }

            bool isHolyStrike = source.GetAbilityEnabled(AbilityId.HolyChampion) || source.GetAbilityEnabled(AbilityId.HolyChampionEnchantment);
            if (isHolyStrike)
            {
                Alignment alignment = target.GetAlignment();
                isHolyStrike = alignment is Alignment.Evil or Alignment.PureEvil;
            }

            if (isHolyStrike)
            {
                strike.DamageBonus += 2;
                strike.AttackBonus += 2;
            }

            bool isUnholyStrike = source.GetAbilityEnabled(AbilityId.UnholyChampion) || source.GetAbilityEnabled(AbilityId.UnholyChampionEnchantment);
            if (isUnholyStrike)
            {
                Alignment alignment = target.GetAlignment();
                isUnholyStrike = alignment is Alignment.PureGood or Alignment.Good;
            }

            if (isUnholyStrike)
            {
                strike.DamageBonus += 2;
                strike.AttackBonus += 2;
            }

            if (source.GetAbilityEnabled(AbilityId.DragonSlaying) && target.GetAbilityEnabled(AbilityId.Dragon))
            {
                strike.AttackBonus += 3;
                strike.DamageBonus += 3;
            }

            // deviations.md section 93. The original uses the attacker's damage types for both sides.
            DamageTypes damageTypes = !GateSwitches.EmulateOriginalBugs && side == CombatSideIndex.Defender ? _defenderDamageTypes : AttackerDamageTypes;
            int defense = target.GetDefense();
            int resistance = target.GetResistance();
            DamageTypes immunityTypes = target.GetImmunityTypes();
            DamageTypes protectionTypes = target.GetProtectionTypes();
            int damage = source.GetDamage();
            int statisticsToDamageValue = StatisticsToDamageValue(source.GetAttack() + strike.AttackBonus, damage: damage + strike.DamageBonus, damageTypes: damageTypes, defense, resistance, immunityTypes, protectionTypes);
            strike.DamageValue = statisticsToDamageValue;
            switch (side)
            {
                case CombatSideIndex.Attacker:
                    attackerCount += 1;
                    if (_defenderStrikes != defenderCount)
                    {
                        side = CombatSideIndex.Defender;
                    }

                    break;
                case CombatSideIndex.Defender:
                    defenderCount += 1;
                    if (_attackerStrikes != attackerCount)
                    {
                        side = CombatSideIndex.Attacker;
                    }

                    break;
                case CombatSideIndex.Neutral:
                default:
                    break;
            }
        }
    }

    // AoWAb.PAS:1600
    public void CalculateFreeUnitSwing(Troop attacker, Troop defender)
    {
        Reset();
        _attackerUnit = attacker;
        _defenderUnit = defender;
        AttackerDamageTypes = Creator.GetEngine().GamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).GetDamageTypes(attacker);
        _defenderDamageTypes = DamageTypes.None;
        if (AttackerDamageTypes != DamageTypes.None)
        {
            _attackerStrikes = 1;
            CalculateUnitStrikes(CombatSideIndex.Attacker);
        }
    }

    // AoWAb.PAS:1614
    public void CalculateUnit(Troop attacker, Troop defender)
    {
        Reset();
        _attackerUnit = attacker;
        _defenderUnit = defender;
        GamePack gamePack = Creator.GetEngine().GamePack;
        AttackerDamageTypes = gamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).GetDamageTypes(attacker);
        if (AttackerDamageTypes != DamageTypes.None)
        {
            _attackerStrikes = 2;
            if (_attackerUnit.GetAbilityEnabled(AbilityId.ExtraStrike))
            {
                _attackerStrikes += 1;
            }
        }
        else
        {
            _attackerStrikes = 0;
        }

        _defenderDamageTypes = gamePack.AbilityControl.GetAbility<StrikeAbility>(AbilityId.Strike).GetDamageTypes(defender);
        _defenderStrikes = _defenderDamageTypes != DamageTypes.None ? 2 : 0;

        CombatSideIndex side = _defenderUnit.GetAbilityEnabled(AbilityId.FirstStrike) && !_attackerUnit.GetAbilityEnabled(AbilityId.FirstStrike) && _defenderStrikes != 0
            ? CombatSideIndex.Defender
            : CombatSideIndex.Attacker;

        CalculateUnitStrikes(side);
    }

    // AoWAb.PAS:1642
    public void CalculateStrikes(CombatSideIndex firstSide)
    {
        CombatSideIndex side = firstSide;
        int attackerCount = 0;
        int defenderCount = 0;
        SetCount(_attackerStrikes + _defenderStrikes);
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            CombatObject source;
            CombatObject target;
            if (side == CombatSideIndex.Attacker)
            {
                source = _attacker!;
                target = _defender!;
            }
            else
            {
                source = _defender!;
                target = _attacker!;
            }

            ref Strike strike = ref _strikes[i];
            strike.Side = side;
            if (i == 0 || (i == 1 && side != firstSide))
            {
                if (side == CombatSideIndex.Attacker && i == 0 && source.GetAbilityEnabled(AbilityId.Charge))
                {
                    strike.DamageBonus += 2;
                }

                if (target.GetAbilityEnabled(AbilityId.Parry))
                {
                    strike.AttackBonus -= 2;
                }
            }

            bool isHolyStrike = source.GetAbilityEnabled(AbilityId.HolyChampion) || source.GetAbilityEnabled(AbilityId.HolyChampionEnchantment);
            if (isHolyStrike)
            {
                Alignment alignment = target.GetAlignment();
                isHolyStrike = alignment is Alignment.Evil or Alignment.PureEvil;
            }

            if (isHolyStrike)
            {
                strike.AttackBonus += 2;
                strike.DamageBonus += 2;
            }

            bool isUnholyStrike = source.GetAbilityEnabled(AbilityId.UnholyChampion) || source.GetAbilityEnabled(AbilityId.UnholyChampionEnchantment);
            if (isUnholyStrike)
            {
                Alignment alignment = target.GetAlignment();
                isUnholyStrike = alignment is Alignment.PureGood or Alignment.Good;
            }

            if (isUnholyStrike)
            {
                strike.AttackBonus += 2;
                strike.DamageBonus += 2;
            }

            if (source.GetAbilityEnabled(AbilityId.DragonSlaying) && target.GetAbilityEnabled(AbilityId.Dragon))
            {
                strike.AttackBonus += 3;
                strike.DamageBonus += 3;
            }

            // deviations.md section 93. The original uses the attacker's damage types for both sides.
            DamageTypes damageTypes = !GateSwitches.EmulateOriginalBugs && side == CombatSideIndex.Defender ? _defenderDamageTypes : AttackerDamageTypes;
            int defense = target.GetDefense();
            int resistance = target.GetResistance();
            DamageTypes immunityTypes = target.GetImmunityTypes();
            DamageTypes protectionTypes = target.GetProtectionTypes();
            int damage = source.GetDamage();
            int statisticsToDamageValue = StatisticsToDamageValue(source.GetAttack() + strike.AttackBonus, damage: damage + strike.DamageBonus, damageTypes: damageTypes, defense, resistance, immunityTypes, protectionTypes);
            strike.DamageValue = statisticsToDamageValue;
            switch (side)
            {
                case CombatSideIndex.Attacker:
                    attackerCount += 1;
                    if (_defenderStrikes != defenderCount)
                    {
                        side = CombatSideIndex.Defender;
                    }

                    break;
                case CombatSideIndex.Defender:
                    defenderCount += 1;
                    if (_attackerStrikes != attackerCount)
                    {
                        side = CombatSideIndex.Attacker;
                    }

                    break;
                case CombatSideIndex.Neutral:
                default:
                    break;
            }
        }
    }

    // AoWAb.PAS:1711
    public void Calculate(CombatObject attacker, CombatObject defender)
    {
        Reset();
        _attacker = attacker;
        _defender = defender;
        AttackerDamageTypes = CombatObject.MeleeDamageTypes(attacker);
        if (AttackerDamageTypes != DamageTypes.None && !attacker.GetLocked())
        {
            _attackerStrikes = 2;
            if (_attacker.GetAbilityEnabled(AbilityId.ExtraStrike))
            {
                _attackerStrikes += 1;
            }
        }
        else
        {
            _attackerStrikes = 0;
        }

        _defenderDamageTypes = CombatObject.MeleeDamageTypes(defender);
        _defenderStrikes = _defenderDamageTypes != DamageTypes.None && !defender.GetLocked() ? 2 : 0;

        CombatSideIndex side = defender.GetAbilityEnabled(AbilityId.FirstStrike) && !attacker.GetAbilityEnabled(AbilityId.FirstStrike) && _defenderStrikes != 0
            ? CombatSideIndex.Defender
            : CombatSideIndex.Attacker;

        CalculateStrikes(side);
    }

    // AoWAb.PAS:1739
    public void CalculateSingleSide(CombatObject attacker, CombatObject defender)
    {
        Reset();
        _attacker = attacker;
        _defender = defender;
        AttackerDamageTypes = CombatObject.MeleeDamageTypes(attacker);
        _defenderDamageTypes = DamageTypes.None;
        if (AttackerDamageTypes != DamageTypes.None && !_attacker.GetLocked())
        {
            _attackerStrikes = 2;
            if (_attacker.GetAbilityEnabled(AbilityId.ExtraStrike))
            {
                _attackerStrikes += 1;
            }
        }

        CalculateStrikes(CombatSideIndex.Attacker);
    }

    // AoWAb.PAS:1754
    public StrikeCombatAction? CreateStrikeCombatAction(int index)
    {
        StrikeCombatAction? result = null;
        if (index < Count)
        {
            ref Strike strike = ref _strikes[index];
            switch (strike.Side)
            {
                case CombatSideIndex.Attacker:
                    // The round has strikes, so its calculation set both objects.
                    if (!_attacker!.GetLocked())
                    {
                        result = new StrikeCombatAction(null);
                        _ = RefCountedInitialization.Run(result, initialize: hold =>
                        {
                            result.Holder = Creator.CreationHolder();
                            if (Creator is IMeleeStrikeHolder holder)
                            {
                                holder.HoldStrike(result);
                                hold.HandOff();
                            }

                            int damage = _attacker.GetDamage();
                            int attack = _attacker.GetAttack();
                            result.Generate(_attacker, target: _defender!, attack: (attack + _strikes[index].AttackBonus).TruncateToSByte(), damage: (damage + _strikes[index].DamageBonus).TruncateToSByte(), damageTypes: AttackerDamageTypes);
                            if (_attacker.GetAbilityEnabled(AbilityId.LifeStealing))
                            {
                                result.StrikeMode |= StrikeModes.LifeStealing;
                            }
                        });
                    }

                    break;
                case CombatSideIndex.Defender:
                    // The round has strikes, so its calculation set both objects.
                    if (!_defender!.GetLocked())
                    {
                        result = new StrikeCombatAction(null);
                        _ = RefCountedInitialization.Run(result, initialize: hold =>
                        {
                            result.Holder = Creator.CreationHolder();
                            if (Creator is IMeleeStrikeHolder holder)
                            {
                                holder.HoldStrike(result);
                                hold.HandOff();
                            }

                            result.SetDefensive(true);
                            int damage = _defender.GetDamage();
                            int attack = _defender.GetAttack();
                            result.Generate(_defender, target: _attacker!, attack: (attack + _strikes[index].AttackBonus).TruncateToSByte(), damage: (damage + _strikes[index].DamageBonus).TruncateToSByte(), damageTypes: _defenderDamageTypes);
                        });
                    }

                    break;
                case CombatSideIndex.Neutral:
                default:
                    break;
            }
        }

        return result;
    }

    // AoWAb.PAS:1786
    public void CalculateDamageValue()
    {
        _attackerDamageValue = 0;
        _defenderDamageValue = 0;
        int index = 0;
        int lifeStealingDamageValue = 0;
        CombatObject? source = _attacker;
        bool isLifeStealing;
        if (source is not null)
        {
            isLifeStealing = source.GetAbilityEnabled(AbilityId.LifeStealing);
            if (isLifeStealing && _defender is CombatUnit defender && defender.Troop.GetUnitType() == UnitType.Machine)
            {
                isLifeStealing = false;
            }
        }
        else
        {
            // A round without objects compares two units.
            isLifeStealing = _attackerUnit!.GetAbilityEnabled(AbilityId.LifeStealing);
            if (isLifeStealing && _defenderUnit!.GetUnitType() == UnitType.Machine)
            {
                isLifeStealing = false;
            }
        }

        while (index != Count)
        {
            if (_strikes[index].Side == CombatSideIndex.Attacker)
            {
                _attackerDamageValue += _strikes[index].DamageValue;
                if (_strikes[index].DamageValue > 100)
                {
                    lifeStealingDamageValue += 100;
                }
                else
                {
                    lifeStealingDamageValue += _strikes[index].DamageValue;
                }
            }
            else
            {
                _defenderDamageValue += _strikes[index].DamageValue;
            }

            index += 1;
        }

        if (isLifeStealing && _defenderDamageValue > 0)
        {
            _defenderDamageValue -= lifeStealingDamageValue;
            if (_defenderDamageValue <= 0)
            {
                _defenderDamageValue = 1;
            }
        }
    }

    // AoWAb.PAS:1831
    public int GetAttackerDamageValue()
    {
        if (_attackerDamageValue == -1)
        {
            CalculateDamageValue();
        }

        return _attackerDamageValue;
    }

    // AoWAb.PAS:1837
    public int GetDefenderDamageValue()
    {
        if (_defenderDamageValue == -1)
        {
            CalculateDamageValue();
        }

        return _defenderDamageValue;
    }

    [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The Delphi damage calculation signature keeps resistance.")]
    internal static int StatisticsToDamageValue(int attack, int damage, DamageTypes damageTypes, int defense, int resistance, DamageTypes immunityTypes, DamageTypes protectionTypes)
    {
        damageTypes &= ~immunityTypes;
        if (damageTypes != DamageTypes.None)
        {
            attack -= defense;
            if ((damageTypes & ~protectionTypes) == DamageTypes.None)
            {
                damage = damage + 1 >>> 1;
            }
            return AbilityRules.ExpectedDamage(damage, attackDefense: attack);
        }
        return 0;
    }

    public struct Strike
    {
        public int AttackBonus { get; internal set; }
        public int DamageBonus { get; internal set; }
        public int DamageValue { get; internal set; }
        public CombatSideIndex Side { get; internal set; }
    }
}
