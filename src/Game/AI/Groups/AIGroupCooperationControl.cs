// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// completion, control, groups, mode, remaining strength, remaining strengths, path factor,
// target, strength, damage types, strengths, required superiority
public class AIGroupCooperationControl : AIGroupTask
{
    // AIGroup.pas:2839
    public AIGroupCooperationControl(CustomNode? owner) : base(owner)
    {
        try
        {
            Groups = new AIRecruitmentGroupList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public bool Complete { get; private set; }

    // Activate sets it before the task runs.
    private AIGroupControl _control = null!;

    public AIRecruitmentGroupList Groups { get; }
    public CooperationMode Mode { get; set; }

    private int _remainingStrength;
    private readonly int[] _remainingStrengths = new int[10];
    private float _pathStrengthFactor;
    private AIGroupControlTarget? _target;

    public int CooperateStrength { get; set; }

    private DamageTypes _damageTypes;
    private readonly int[] _cooperateStrengths = new int[10];

    public int Superiority { get; set; }

    // AIGroup.pas:2845
    public override void Dispose()
    {
        // A task whose constructor threw is released half built, so this test is live.
        Groups?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:2919
    public override bool Busy => State != -1;

    // AIGroup.pas:2932
    public override bool Activate(AIGroupControl control)
    {
        _control = control;
        _remainingStrength = CooperateStrength;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Copy(_cooperateStrengths, destinationArray: _remainingStrengths, length: _cooperateStrengths.Length);
        }

        UpdateCompletion();
        return true;
    }

    // AIGroup.pas:3017
    public override bool Process()
    {
        switch (State)
        {
            case 0:
                GetEngine().StrategicMap.AIExecutor.UseProcessTime(500);
                _ = _control.RecruitmentGroups.Validate(_control);
                int index = 0;
                while (!Complete && index != _control.RecruitmentGroups.Count)
                {
                    if (ValidCooperationGroup(_control.RecruitmentGroups.GetRecruitmentGroups(index)))
                    {
                        AddCooperationGroup(_control.RecruitmentGroups.GetRecruitmentGroups(index));
                    }

                    index += 1;
                }

                if ((Groups.Count != 0 && Mode == CooperationMode.AutoCooperate) || (Mode == CooperationMode.CompleteCooperateOnly && Complete))
                {
                    ExecuteCooperation();
                }

                Done();
                break;
            default:
                break;
        }

        return false;
    }

    // AIGroup.pas:2924
    public virtual bool Setup(AIGroupControl control, AIGroupControlTarget target)
    {
        Reset();
        _target = target;
        return true;
    }

    // AIGroup.pas:2851
    // GetMovesMin and MovePoints only read. A negative day stays at the seed, which is -1.
    public int GetCooperateMoveDays()
    {
        IEnumerable<AIRecruitmentGroup> groups = GateSwitches.EmulateOriginalBugs ? Groups.Skip(1) : Groups;
        return Math.Max(groups.Select(static recruit =>
        {
            int moves = recruit.Group.GetMovesMin();
            return moves > 0 ? (recruit.MovePoints - 1) / moves : -1;
        }).DefaultIfEmpty(-1).Max(), val2: -1);
    }

    // AIGroup.pas:2868
    public int CooperatedStrength => CooperateStrength - _remainingStrength;

    // AIGroup.pas:2873
    public int GetCooperateStrength(DamageType damageType) => _cooperateStrengths[(int)damageType];

    // AIGroup.pas:2878
    public void SetCooperateStrength(DamageType damageType, int strength) => _cooperateStrengths[(int)damageType] = strength;

    // AIGroup.pas:2883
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

    // AIGroup.pas:2905
    public void Reset()
    {
        Groups.Clear();
        Complete = false;
        Mode = CooperationMode.None;
        _target = null;
        CooperateStrength = 0;
        _damageTypes = AbilityRules.AllDamageTypes & ~DamageTypes.Wall;
        Array.Clear(_cooperateStrengths);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Clear(_remainingStrengths);
        }

        Superiority = 120;
        _pathStrengthFactor = (float)0.8;
        State = 0;
    }

    // AIGroup.pas:2940
    public void AddCooperationGroup(AIRecruitmentGroup group)
    {
        _ = Groups.AddChild(group);
        for (int i = group.Group.Units.Count - 1; i >= 0; i--)
        {
            Troop? troop = group.Group.Units.GetUnit(i);
            int strengthMax = troop.GetStrengthMax(_damageTypes);
            _remainingStrength -= strengthMax;
            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
            {
                DamageType damageType = (DamageType)damageTypeOrdinal;
                int strength = troop.GetStrength(damageType);
                _remainingStrengths[(int)damageType] -= strength;
            }

            if (Superiority != -1)
            {
                _control.CombatPredictor.AddUnit(troop);
            }
        }

        UpdateCompletion();
    }

    // AIGroup.pas:2958
    public bool ValidCooperationGroup(AIRecruitmentGroup group)
    {
        MapCoordinate[] locationCell = new MapCoordinate[1];
        ref MapCoordinate location = ref locationCell[0];
        // Setup gave the control its target.
        if (group.Group.TransporterId == -1 && ((group.Group.TargetLocation == _target!.Location && group.Group.TargetType == AIGroupTargetStatus.Setup) || group.Group.TargetType is AIGroupTargetStatus.None or AIGroupTargetStatus.Idle) && group.Group.CooperateWithGroup(_control.Group, _target))
        {
            if (group.PathStrength != 0)
            {
                location = group.Group.GetLocation();
                int otherStrength = group.Group.Units.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                StrategicMap strategicMap = GetEngine().StrategicMap;
                AIGroup otherGroup = group.Group;
                int otherAdvantage = -GetBattleFieldStrengthAdvantage(strategicMap, location, player: otherGroup.Player, relation: otherGroup.IndependentRelation, units: otherGroup.Units, friendlyRadius: 1, enemyRadius: 10, damageTypes: AbilityRules.AllDamageTypes & ~DamageTypes.Wall);

                location = _control.Group.GetLocation();
                int ownStrength = _control.Group.Units.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                AIGroup ownGroup = _control.Group;
                int ownAdvantage = -GetBattleFieldStrengthAdvantage(strategicMap, location, player: ownGroup.Player, relation: ownGroup.IndependentRelation, units: ownGroup.Units, friendlyRadius: 1, enemyRadius: 10, damageTypes: AbilityRules.AllDamageTypes & ~DamageTypes.Wall);

                int strength = otherStrength < ownStrength ? otherStrength : ownStrength;

                otherAdvantage = SelectCooperationAdvantage(otherAdvantage, ownAdvantage);

                int threshold = Round((double)group.PathStrength * _pathStrengthFactor);
                if (strength < threshold && strength >= otherAdvantage)
                {
                    int moves = group.Group.GetMovePointsMin();
                    int ownMoves = _control.Group.GetMovePointsMin();
                    if (ownMoves < moves)
                    {
                        moves = ownMoves;
                    }

                    return moves >= group.MovePoints;
                }
                else
                {
                    return true;
                }
            }
            else
            {
                return true;
            }
        }
        else
        {
            return false;
        }
    }

    // AIGroup.pas:2998
    public void ExecuteCooperation()
    {
        for (int i = Groups.Count - 1; i >= 0; i--)
        {
            // Setup gave the control its target.
            AIGroup group = Groups.GetRecruitmentGroups(i).Group;
            Troop? leader = group.TargetType == AIGroupTargetStatus.Setup && _target!.MovePoints > group.TargetMovePoints
                ? group.Leader
                : _control.Group.Leader;

            for (int j = group.Productions.Count - 1; j >= 0; j--)
            {
                group.Productions.ChangeGroup(j, _control.Group);
            }

            _ = _control.Group.AddUnits(group.Units);
            _control.Group.SetLeader(leader);
        }
    }

    private static int SelectCooperationAdvantage(int otherAdvantage, int ownAdvantage)
        => GateSwitches.EmulateOriginalBugs ? ownAdvantage : Math.Max(otherAdvantage, ownAdvantage);

    private static int GetBattleFieldStrengthAdvantage(StrategicMap strategicMap, MapCoordinate location, PlayerId? player, int relation, UnitCollection units, int friendlyRadius, int enemyRadius, DamageTypes damageTypes)
    {
        BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo info, player, relation, requests: BattleFieldInfoRequests.None, damageTypes);
        info.EnemyRelations = DiplomaticRelations.None;
        info.Units = units;
        info.Requests |= BattleFieldInfoRequests.IgnorePassiveIndependents;
        strategicMap.RetrieveBattleFieldInfo(location.X, location.Y, location.MapLevel, radius: friendlyRadius, ref info);
        int friendlyStrength = info.FriendlyStrength;
        BattleFieldInfo.SetupBattleFieldInfo(out info, player, relation, requests: BattleFieldInfoRequests.None, damageTypes);
        info.FriendlyRelations = DiplomaticRelations.None;
        info.Units = units;
        info.Requests |= BattleFieldInfoRequests.IgnorePassiveIndependents;
        strategicMap.RetrieveBattleFieldInfo(location.X, location.Y, location.MapLevel, radius: enemyRadius, ref info);
        int strength = info.Strength;
        return friendlyStrength - strength;
    }

    public enum CooperationMode : byte
    {
        None = 0, AutoCooperate = 1, CompleteCooperateOnly = 2
    }
}
