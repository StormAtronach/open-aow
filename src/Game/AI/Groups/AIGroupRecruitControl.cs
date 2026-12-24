// Translated from AoWE.pas.

using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;

using Aow.Game.Units;
using Aow.Game.World.Movement;

using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// mode, control, completion, units, remaining strengths, remaining maximum, requested maximum,
// damage types, requested strengths, superiority, move types, moves, path-strength factor
public class AIGroupRecruitControl : AIGroupTask
{
    // AIGroup.pas:2070
    public AIGroupRecruitControl(CustomNode? owner) : base(owner)
    {
        try
        {
            Units = new UnitUserList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public AIGroupRecruitControlMode Mode { get; set; }

    // Activate sets it before the task runs.
    private AIGroupControl _control = null!;

    public bool Complete { get; private set; }
    public UnitUserList Units { get; }

    private readonly int[] _remainingStrengths = new int[10];
    private int _remainingStrength;

    public int RecruitStrength { get; internal set; }

    private DamageTypes _damageTypes;
    private readonly int[] _recruitStrengths = new int[10];

    public int Superiority { get; set; }

    private MoveTypes _moveTypes;
    private int _movesMin;
    private float _pathStrengthFactor;

    // AIGroup.pas:2076
    public override void Dispose()
    {
        // A task whose constructor threw is released half built, so this test is live.
        Units?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:2097
    public override bool Busy => State != -1;

    // AIGroup.pas:2268
    public override bool Activate(AIGroupControl control)
    {
        _control = control;
        _remainingStrength = RecruitStrength;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Copy(_recruitStrengths, destinationArray: _remainingStrengths, length: _recruitStrengths.Length);
        }

        UpdateCompletion();
        return true;
    }

    // AIGroup.pas:2276
    public override bool Process()
    {
        switch (State)
        {
            case 0:
                GetEngine().StrategicMap.AIExecutor.UseProcessTime(500);
                int index = 0;
                _ = _control.RecruitmentGroups.Validate(_control);
                while (!Complete && index != _control.RecruitmentGroups.Count)
                {
                    if (ValidRecruitmentGroup(_control.RecruitmentGroups.GetRecruitmentGroups(index)))
                    {
                        _ = RecruitFromGroup(_control.RecruitmentGroups.GetRecruitmentGroups(index));
                    }

                    index += 1;
                }

                if (Mode is AIGroupRecruitControlMode.AutoRecruit or AIGroupRecruitControlMode.ForceRecruit || (Mode == AIGroupRecruitControlMode.CompleteRecruitOnly && Complete))
                {
                    ExecuteRecruitment();
                }

                Done();
                break;
            default:
                Done();
                break;
        }

        return false;
    }

    // AIGroup.pas:2262
    public virtual bool Setup(AIGroupControl control)
    {
        Reset();
        return true;
    }

    // AIGroup.pas:2082
    public int RecruitedStrength => RecruitStrength - _remainingStrength;

    // AIGroup.pas:2087
    public int GetRecruitStrength(DamageType damageType) => _recruitStrengths[(int)damageType];

    // AIGroup.pas:2092
    public void SetRecruitStrength(DamageType damageType, int strength) => _recruitStrengths[(int)damageType] = strength;

    // AIGroup.pas:2102
    // GetUnit(i) is the enumerated troop. FindUnit and Moves only read. A negative day stays -1.
    public int GetRecruitMoveDays() => Units.Select(troop =>
    {
        AIRecruitmentGroup? group = _control.RecruitmentGroups.FindUnit(troop);
        return group is not null && troop.Moves != 0 ? Math.Max((group.MovePoints - 1) / troop.Moves, val2: -1) : -1;
    }).DefaultIfEmpty(-1).Max();

    // AIGroup.pas:2119
    public bool UsefulRecruitUnit(Troop troop)
    {
        bool result = troop.Moves > _movesMin && (troop.GetMoveTypes() & _moveTypes) != MoveTypes.None;
        if (result)
        {
            result = _remainingStrength > 0 && troop.GetStrengthMax(_damageTypes) > 0;
            if (!result)
            {
                for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                {
                    DamageType damageType = (DamageType)damageTypeOrdinal;
                    result = _remainingStrengths[(int)damageType] > 0 && troop.GetStrength(damageType) > 0;
                    if (result)
                    {
                        return result;
                    }
                }

                if (!result && Superiority != -1)
                {
                    return (_control.CombatPredictor.Usefullness(troop) & 0b1000_0000_0000_0000_0000_0000) != 0;
                }
            }
        }

        return result;
    }

    // AIGroup.pas:2140
    public void UpdateCompletion()
    {
        Complete = _remainingStrength <= 0;
        if (Complete)
        {
            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
            {
                DamageType damageType = (DamageType)damageTypeOrdinal;
                if (_remainingStrengths[(int)damageType] > 0)
                {
                    Complete = false;
                    return;
                }
            }

            if (Superiority != -1)
            {
                _ = _control.CombatPredictor.Execute();
                if (_control.CombatPredictor.GetSuperiority() < Superiority)
                {
                    Complete = false;
                }
            }
        }
    }

    // AIGroup.pas:2162
    public void AddRecruitUnit(Troop troop)
    {
        _ = Units.AddUnit(troop);
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            int strength = troop.GetStrength(damageType);
            _remainingStrengths[(int)damageType] -= strength;
        }

        int strengthMax = troop.GetStrengthMax(_damageTypes);
        _remainingStrength -= strengthMax;
        if (Superiority != -1)
        {
            _control.CombatPredictor.AddUnit(troop);
        }

        UpdateCompletion();
    }

    // AIGroup.pas:2175
    public void DeleteRecruitUnit(Troop troop)
    {
        if (Units.IndexOf(troop) != -1)
        {
            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
            {
                DamageType damageType = (DamageType)damageTypeOrdinal;
                int strength = troop.GetStrength(damageType);
                _remainingStrengths[(int)damageType] += strength;
            }

            int strengthMax = troop.GetStrengthMax(_damageTypes);
            _remainingStrength += strengthMax;
            if (Superiority != -1)
            {
                _control.CombatPredictor.DeleteUnit(troop);
            }

            _ = Units.DeleteUnit(troop);
            UpdateCompletion();
        }
    }

    // AIGroup.pas:2191
    public void ExecuteRecruitment() => _control.Group.AddUnits(Units.Units);

    // AIGroup.pas:2196
    public bool ValidRecruitmentGroup(AIRecruitmentGroup group)
    {
        bool result;
        if (group.PathStrength != 0)
        {
            result = group.Group.Units.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall) >= Round((double)group.PathStrength * _pathStrengthFactor);
            if (!result)
            {
                return Mode != AIGroupRecruitControlMode.ForceRecruit
                    ? group.Group.GetMovePointsMin() >= group.MovePoints
                    : group.Group.GetMovePointsMin() + 20 >= group.MovePoints;
            }
        }
        else
        {
            return true;
        }

        return result;
    }

    // AIGroup.pas:2212
    public bool RecruitFromGroup(AIRecruitmentGroup group)
    {
        bool result = false;
        UnitUserList units = new(null)
        {
            Holder = CreationHolder()
        };
        int index = group.Group.Units.Count - 1;
        for (; index >= 0; index -= 1)
        {
            if (UsefulRecruitUnit(group.Group.Units.GetUnit(index)))
            {
                _ = units.AddUnit(group.Group.Units.GetUnit(index));
            }
        }

        if (units.Count != 0)
        {
            UnitUserList recruitable = new(null) { Holder = CreationHolder() };
            _ = Mode != AIGroupRecruitControlMode.ForceRecruit
                ? group.Group.GetRecruitableUnits(_control.Group, units, recruitable)
                : recruitable.AddUnits(units.Units);

            index = 0;
            while (index < recruitable.Count && !Complete)
            {
                Troop? troop = recruitable.GetUnit(index);
                if (UsefulRecruitUnit(troop))
                {
                    AddRecruitUnit(troop);
                    result = true;
                }

                index += 1;
            }

            recruitable.Dispose();
        }

        units.Dispose();
        return result;
    }

    // AIGroup.pas:2246
    public void Reset()
    {
        Units.Clear();
        State = 0;
        _movesMin = 0;
        Superiority = -1;
        RecruitStrength = 0;
        _damageTypes = AbilityRules.AllDamageTypes & ~DamageTypes.Wall;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Clear(_recruitStrengths);
            Array.Clear(_remainingStrengths);
        }

        _moveTypes = MoveTypes.Walking | MoveTypes.Flying;
        _pathStrengthFactor = (float)0.8;
        Complete = false;
        Mode = AIGroupRecruitControlMode.AutoRecruit;
    }
}

public enum AIGroupRecruitControlMode : byte
{
    None = 0, AutoRecruit = 1, CompleteRecruitOnly = 2, ForceRecruit = 3
}
