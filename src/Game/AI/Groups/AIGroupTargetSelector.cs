// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Buffers;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// status, plugin, recruitment, production, cooperation, mode, minimum moves, target, priority,
// spare units, next target, battlefield factors, radius, damage types, superiority, move-day
// factor, minimum strength, split factor, path factors, target limit, transport, valid limit,
// priority settings
public class AIGroupTargetSelector : AIGroupTask
{
    // AIGroup.pas:3041
    public AIGroupTargetSelector(CustomNode? owner) : base(owner)
    {
        try
        {
            _recruitment = RefCountedInitialization.Run(
                () => new AIGroupRecruitControl(null),
                initialize: built => built.Holder = CreationHolder());
            _production = RefCountedInitialization.Run(
                () => new AIGroupProductionControl(null),
                initialize: built => built.Holder = CreationHolder());
            _cooperation = RefCountedInitialization.Run(
                () => new AIGroupCooperationControl(null),
                initialize: built => built.Holder = CreationHolder());
            Priorities = new PrioritySettings();
            _spareUnits = new UnitUserList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    public AIGroupTargetingStatus TargetStatus { get; private set; }

    private AIGroupTask? _aiGroupTask;
    private readonly AIGroupRecruitControl _recruitment;
    private readonly AIGroupProductionControl _production;
    private readonly AIGroupCooperationControl _cooperation;

    public AIGroupTargetingModes Mode { get; set; }

    private int _movesMin;
    // State 0 or 10 takes the target, and the states after them and the methods that they call read it with `!`.
    // Validate sends a state whose target is gone back to 0 or 10.
    private AIGroupControlTarget? _target;
    private int _priority;
    private readonly UnitUserList _spareUnits;
    private AIGroupControlTarget? _nextTarget;

    public float BattleFieldFactor { get; set; }
    public float CurrentBattleFieldFactor { get; set; }

    private float _battleFieldMoveFactor;
    private int _battleFieldRadius;
    private DamageTypes _damageTypes;

    public float Superiority { get; set; }
    public float NearSuperiority { get; set; }
    public float MoveDayFactor { get; set; }
    public int MinimumStrength { get; set; }
    public float MultiTargetFactor { get; set; }
    public float PathStrengthFactor { get; set; }
    public float CurrentPathStrengthFactor { get; set; }

    private int _targetLimit;

    private int _validTargetLimit;

    public PrioritySettings Priorities { get; }

    // AIGroup.pas:3051
    public override void Dispose()
    {
        DeactivatePlugin();
        _ = _recruitment.Release();
        _ = _production.Release();
        _ = _cooperation.Release();
        // A task whose constructor threw is released half built, so this test is live.
        _spareUnits?.Dispose();
        base.Dispose();
    }

    // AIGroup.pas:3421
    public override void Validate()
    {
        for (int i = _spareUnits.Count - 1; i >= 0; i--)
        {
            Troop? troop = _spareUnits.GetUnit(i);
            if (GroupControl.Group.Units.IndexOf(troop) == -1)
            {
                _ = _spareUnits.DeleteUnit(troop);
            }
        }

        // The spare-list release can dispose a retiree. Each predictor reader also prunes on
        // entry, so a later release in this frame cannot meet the next reader.
        GroupControl.CombatPredictor.PruneDepartedUnits();
        _ = GroupControl.Targets.Validate();
        if (State != 21)
        {
            DropTargetsWithoutTransporter();
        }

        if (State != 21 && _target is not null)
        {
            if (GroupControl.Targets.IndexOfChild(_target) == -1)
            {
                _target = null;
                if (State is > 0 and < 10)
                {
                    State = 0;
                }

                if (State > 10)
                {
                    State = 10;
                }
            }
        }
    }

    // A target that needs a transporter is gone when that transporter is gone (docs/specs/deviations.md section 152).
    // State 21 keeps its target, because the group moved already.
    private void DropTargetsWithoutTransporter()
    {
        for (int i = GroupControl.Targets.Count - 1; i >= 0; i--)
        {
            int transporterId = GroupControl.Targets.GetTargets(i).TransporterId;
            if (transporterId != -1 && GroupControl.Group.FindTargetTransporter(transporterId) is null)
            {
                GroupControl.Targets.Delete(i);
            }
        }
    }

    // AIGroup.pas:3062
    public override bool Busy => State != -1;

    // AIGroup.pas:3228
    public override bool Activate(AIGroupControl control)
    {
        GroupControl = control;
        _ = GroupControl.Targets.Validate();
        _movesMin = 50;
        foreach (Troop? troop in GroupControl.Group.Units.Reverse())
        {
            if (troop.Moves < _movesMin)
            {
                _movesMin = troop.Moves;
            }
        }

        for (int i = GroupControl.Targets.Count - 1; i >= 0; i--)
        {
            AIGroupControlTarget target = GroupControl.Targets.GetTargets(i);
            bool isValid = ValidateTargetOverlap(GroupControl.Group, target);
            bool isAffordable = isValid;
            if (isAffordable)
            {
                bool isWithinBudget = target.Data.TargetType != AITargetType.Negotiate;
                if (!isWithinBudget)
                {
                    int targetMana = target.TargetMana;
                    int targetGold = target.TargetGold;
                    isWithinBudget = GroupControl.Group.RequestTargetExpense(targetGold, mana: targetMana);
                }

                isAffordable = isWithinBudget;
            }

            isValid = isAffordable;
            bool hasGold = isValid;
            if (hasGold)
            {
                bool hasEnoughGold = target.TargetGold <= 0;
                if (!hasEnoughGold)
                {
                    Player? player = GetEngine().StrategicMap.Players.GetPlayers(GroupControl.Group.Player);
                    int targetGold = target.TargetGold;
                    hasEnoughGold = player.Gems >= targetGold;
                }

                hasGold = hasEnoughGold;
            }

            isValid = hasGold;
            bool hasMana = isValid;
            if (hasMana)
            {
                bool hasEnoughMana = target.TargetMana <= 0;
                if (!hasEnoughMana)
                {
                    Player? player = GetEngine().StrategicMap.Players.GetPlayers(GroupControl.Group.Player);
                    int targetMana = target.TargetMana;
                    hasEnoughMana = player.MagicControl.Mana >= targetMana;
                }

                hasMana = hasEnoughMana;
            }

            isValid = hasMana;
            if (isValid)
            {
                target.DataA = GetTargetSetupPriority(GroupControl.Targets.GetTargets(i));
                target.Status = AIGroupTargetFlags.None;
            }
            else
            {
                target.Status = AIGroupTargetFlags.Done;
            }
        }

        GroupControl.Targets.SortChildren<AIGroupControlTarget>(CompareTargetSetupPriority);
        TrimTargetsToLimit();

        _target = null;
        TargetStatus = AIGroupTargetingStatus.Busy;
        return true;
    }

    // AIGroup.pas:3487
    public override bool Process()
    {
        AIGroupTask? aiGroupTask = _aiGroupTask;
        bool busy;
        if (aiGroupTask is not null)
        {
            busy = aiGroupTask.MainProcess();
            if (!busy)
            {
                DeactivatePlugin();
            }
        }
        else
        {
            busy = false;
        }

        bool result;
        if (!busy)
        {
            result = false;
            int targetIndex;
            switch (State)
            {
                case 0:
                    // FindIndex returns -1 where the loop left the count.
                    targetIndex = GroupControl.Targets.FindIndex(static target => !target.Status.Contains(AIGroupTargetFlags.Done));
                    if (targetIndex >= 0 && GetValidTargets() < _validTargetLimit)
                    {
                        _target = GroupControl.Targets.GetTargets(targetIndex);
                        _priority = _target.DataA;
                        int strength = GetRequiredStrength(_target);
                        int superiority = GetRequiredCombatPredictorSuperiority(_target);
                        GetEngine().StrategicMap.AIExecutor.UseProcessTime(100);
                        busy = GroupControl.StrengthMax < strength;
                        if (!busy)
                        {
                            GroupControl.SetupCP(_target);
                            _ = GroupControl.CombatPredictor.Execute();
                            busy = busy || GroupControl.CombatPredictor.Result is 2 or 4 or 8;
                            busy = busy || GroupControl.CombatPredictor.GetSuperiority() < superiority;
                        }

                        if (busy)
                        {
                            if ((Mode & (AIGroupTargetingModes.Cooperate | AIGroupTargetingModes.Recruit | AIGroupTargetingModes.Produce)) != AIGroupTargetingModes.None)
                            {
                                GroupControl.SetupCP(_target);
                                if (Mode.Contains(AIGroupTargetingModes.Cooperate))
                                {
                                    _ = _cooperation.Setup(GroupControl, _target);
                                    _cooperation.Superiority = superiority;
                                    _cooperation.CooperateStrength = strength - GroupControl.StrengthMax;
                                    _cooperation.Mode = AIGroupCooperationControl.CooperationMode.None;
                                    ActivatePlugin(_cooperation);
                                    State = 1;
                                }
                                else
                                {
                                    if (Mode.Contains(AIGroupTargetingModes.Recruit))
                                    {
                                        State = 2;
                                    }
                                    else
                                    {
                                        if (Mode.Contains(AIGroupTargetingModes.Produce))
                                        {
                                            State = 4;
                                        }
                                        else
                                        {
                                            TargetProcessed();
                                        }
                                    }
                                }
                            }
                            else
                            {
                                TargetProcessed();
                            }
                        }
                        else
                        {
                            _target.Status |= AIGroupTargetFlags.Valid;
                            int movePointsMin = GroupControl.Group.GetMovePointsMin();
                            if (_target.MovePoints < movePointsMin)
                            {
                                AddPriority(Priorities.ImmediateBonus);
                            }

                            TargetProcessed();
                        }
                    }
                    else
                    {
                        GroupControl.Targets.SortChildren<AIGroupControlTarget>(CompareTargetSetupPriority);
                        State = 10;
                    }

                    break;
                case 1:
                    if (_cooperation.Complete)
                    {
                        _target!.Status |= AIGroupTargetFlags.Valid | AIGroupTargetFlags.Cooperate;
                        AddPriority(Priorities.CompleteCooperationPenalty);
                        bool isImmediate = _cooperation.GetCooperateMoveDays() == 0;
                        if (isImmediate)
                        {
                            int movePointsMin = GroupControl.Group.GetMovePointsMin();
                            isImmediate = _target!.MovePoints < movePointsMin;
                        }

                        if (isImmediate)
                        {
                            AddPriority(Priorities.ImmediateBonus);
                        }

                        TargetProcessed();
                    }
                    else
                    {
                        if (_cooperation.Groups.Count != 0)
                        {
                            _target!.Status |= AIGroupTargetFlags.Valid | AIGroupTargetFlags.Cooperate;
                            AddPriority(Priorities.PartialCooperationPenalty);
                        }

                        if (Mode.Contains(AIGroupTargetingModes.Recruit))
                        {
                            State = 2;
                        }
                        else
                        {
                            if (Mode.Contains(AIGroupTargetingModes.Produce))
                            {
                                State = 4;
                            }
                            else
                            {
                                TargetProcessed();
                            }
                        }
                    }

                    break;
                case 2:
                    _ = _recruitment.Setup(GroupControl);
                    int recruitmentSuperiority = GetRequiredCombatPredictorSuperiority(_target!);
                    _recruitment.Superiority = recruitmentSuperiority;
                    int recruitmentStrength = GetRequiredStrength(_target!);
                    _recruitment.RecruitStrength = recruitmentStrength - GroupControl.StrengthMax;
                    if (_target!.Status.Contains(AIGroupTargetFlags.Cooperate))
                    {
                        int cooperatedStrength = _cooperation.CooperatedStrength;
                        _recruitment.RecruitStrength -= cooperatedStrength;
                    }

                    _recruitment.Mode = AIGroupRecruitControlMode.None;
                    ActivatePlugin(_recruitment);
                    State = 3;
                    break;
                case 3:
                    if (_recruitment.Complete)
                    {
                        _target!.Status |= AIGroupTargetFlags.Valid | AIGroupTargetFlags.Recruit;
                        AddPriority(Priorities.CompleteRecruitmentPenalty);
                        TargetProcessed();
                    }
                    else
                    {
                        if (_recruitment.Units.Count != 0)
                        {
                            _target!.Status |= AIGroupTargetFlags.Recruit;
                            AddPriority(Priorities.PartialRecruitmentPenalty);
                        }

                        if (Mode.Contains(AIGroupTargetingModes.Produce))
                        {
                            State = 4;
                        }
                        else
                        {
                            TargetProcessed();
                        }
                    }

                    break;
                case 4:
                    _ = _production.Setup(GroupControl);
                    int productionSuperiority = GetRequiredCombatPredictorSuperiority(_target!);
                    _production.Superiority = productionSuperiority;
                    int productionStrength = GetRequiredStrength(_target!);
                    _production.ProduceStrength = productionStrength - GroupControl.StrengthMax;
                    if (_target!.Status.Contains(AIGroupTargetFlags.Cooperate))
                    {
                        int cooperatedStrength = _cooperation.CooperatedStrength;
                        _production.ProduceStrength -= cooperatedStrength;
                    }

                    if (_target!.Status.Contains(AIGroupTargetFlags.Recruit))
                    {
                        int recruitedStrength = _recruitment.RecruitedStrength;
                        _production.ProduceStrength -= recruitedStrength;
                    }

                    _production.Mode = AIGroupProductionControlMode.None;
                    ActivatePlugin(_production);
                    State = 5;
                    break;
                case 5:
                    int time;
                    if (_production.Complete)
                    {
                        _target!.Status |= AIGroupTargetFlags.Valid | AIGroupTargetFlags.Produce;
                        time = _production.GetCompleteProductionTime();
                        if (time > 0)
                        {
                            AddPriority(Round(Priorities.ProductionDayPenalty * time));
                        }
                    }
                    else
                    {
                        if (_production.Productions.Count != 0)
                        {
                            _target!.Status |= AIGroupTargetFlags.Valid | AIGroupTargetFlags.Produce;
                            AddPriority(Priorities.PartialProductionPenalty);
                            time = _production.GetCompleteProductionTime();
                            if (time > 0)
                            {
                                AddPriority(Priorities.ProductionDayPenalty * time);
                            }
                        }
                    }

                    TargetProcessed();
                    break;
                case 10:
                    // FindIndex returns -1 where the loop left the count.
                    targetIndex = GroupControl.Targets.FindIndex(static target => target.Status.Contains(AIGroupTargetFlags.Valid));
                    if (targetIndex < 0)
                    {
                        NoTargetsFound();
                        Done();
                    }
                    else
                    {
                        _target = GroupControl.Targets.GetTargets(targetIndex);
                        if ((_target!.Status & (AIGroupTargetFlags.Recruit | AIGroupTargetFlags.Produce | AIGroupTargetFlags.Cooperate)) != AIGroupTargetFlags.None)
                        {
                            GroupControl.SetupCP(_target!);
                            if (_target!.Status.Contains(AIGroupTargetFlags.Cooperate))
                            {
                                _ = _cooperation.Setup(GroupControl, _target);
                                int cooperationSuperiority = GetRequiredCombatPredictorSuperiority(_target!);
                                _cooperation.Superiority = cooperationSuperiority;
                                int cooperationStrength = GetRequiredStrength(_target!);
                                _cooperation.CooperateStrength = cooperationStrength - GroupControl.StrengthMax;
                                _cooperation.Mode = AIGroupCooperationControl.CooperationMode.AutoCooperate;
                                ActivatePlugin(_cooperation);
                                State = 11;
                            }
                            else
                            {
                                State = _target!.Status.Contains(AIGroupTargetFlags.Recruit)
                                    ? 12
                                    : _target!.Status.Contains(AIGroupTargetFlags.Produce)
                                    ? 14
                                    : 20;
                            }
                        }
                        else
                        {
                            _target!.Status |= AIGroupTargetFlags.Ready;
                            State = 20;
                        }
                    }

                    break;
                case 11:
                    if (_cooperation.Complete)
                    {
                        _target!.Status |= AIGroupTargetFlags.Ready;
                        State = 20;
                    }
                    else
                    {
                        State = _target!.Status.Contains(AIGroupTargetFlags.Recruit)
                            ? 12
                            : _target!.Status.Contains(AIGroupTargetFlags.Produce)
                            ? 14
                            : 20;
                    }

                    break;
                case 12:
                    _ = _recruitment.Setup(GroupControl);
                    int autoRecruitSuperiority = GetRequiredCombatPredictorSuperiority(_target!);
                    _recruitment.Superiority = autoRecruitSuperiority;
                    int autoRecruitStrength = GetRequiredStrength(_target!);
                    _recruitment.RecruitStrength = autoRecruitStrength - GroupControl.StrengthMax;
                    _recruitment.Mode = AIGroupRecruitControlMode.AutoRecruit;
                    ActivatePlugin(_recruitment);
                    State += 1;
                    break;
                case 13:
                    if (_recruitment.Complete)
                    {
                        _target!.Status |= AIGroupTargetFlags.Ready;
                        State = 20;
                    }
                    else
                    {
                        State = _target!.Status.Contains(AIGroupTargetFlags.Produce) ? 14 : 20;
                    }

                    break;
                case 14:
                    _ = _production.Setup(GroupControl);
                    int autoProduceSuperiority = GetRequiredCombatPredictorSuperiority(_target!);
                    _production.Superiority = autoProduceSuperiority;
                    int autoProduceStrength = GetRequiredStrength(_target!);
                    _production.ProduceStrength = autoProduceStrength - GroupControl.StrengthMax;
                    _production.Mode = AIGroupProductionControlMode.AutoProduce;
                    ActivatePlugin(_production);
                    State = 20;
                    break;
                case 20:
                    if (_target!.Status.Contains(AIGroupTargetFlags.Ready))
                    {
                        if (_target!.TransporterId != -1)
                        {
                            // Validate drops a target whose transporter is gone before the states of the frame run.
                            GroupControl.Group.AddTransporter(GroupControl.Group.FindTargetTransporter(_target!.TransporterId)!);
                        }
                        else
                        {
                            AIGroup group = GroupControl.Group;
                            if (group.Transporter is not null)
                            {
                                _ = group.DeleteUnit(group.Transporter);
                            }
                        }

                        if (AllowMultiTargets(_target!))
                        {
                            State = 30;
                        }
                        else
                        {
                            _ = GroupControl.Group.SetupTarget(_target, targetType: AIGroupTargetStatus.Execute, mode: 0);
                            GroupControl.SetupME();
                            GroupControl.ExecuteME(_target!.Location.X, _target!.Location.Y, mapLevel: _target!.Location.MapLevel);
                            result = true;
                            State = 21;
                        }
                    }
                    else
                    {
                        if (GroupControl.Group.Productions.Count != 0)
                        {
                            MapCoordinate controlLocation = GroupControl.Group.Productions.GetProductions(0).Control.Location;
                            int locationX = controlLocation.X;
                            int locationY = controlLocation.Y;
                            int locationMapLevel = controlLocation.MapLevel;
                            MapCoordinate location = new((sbyte)locationX, (sbyte)locationY, (sbyte)locationMapLevel);
                            GroupControl.SetupME();
                            GroupControl.ExecuteME(location.X, location.Y, mapLevel: location.MapLevel);
                            result = true;
                            State = 22;
                        }
                        else
                        {
                            GroupControl.ProductionLocations.SortOnMovePoints();
                            if (GroupControl.ProductionLocations.Count == 0 || GroupControl.ProductionLocations.GetProductionLocation(0).MovePoints > 31)
                            {
                                GroupControl.SetupME();
                                GroupControl.ExecuteME(GroupControl.Location.X, GroupControl.Location.Y, mapLevel: GroupControl.Location.MapLevel);
                                result = true;
                                State = 22;
                            }
                            else
                            {
                                GroupControl.SetupME();
                                AIGroupProductionLocation locationForLevel = GroupControl.ProductionLocations.GetProductionLocation(0);
                                AIGroupProductionLocation locationForY = GroupControl.ProductionLocations.GetProductionLocation(0);
                                AIGroupProductionLocation locationForX = GroupControl.ProductionLocations.GetProductionLocation(0);
                                GroupControl.ExecuteME(locationForX.Location.X, locationForY.Location.Y, mapLevel: locationForLevel.Location.MapLevel);
                                result = true;
                                State = 22;
                            }
                        }
                    }

                    break;
                case 21:
                    if (GroupControl.Targets.IndexOfChild(_target!) == -1)
                    {
                        GroupControl.Group.ResetTargetExpense();
                        TargetStatus = AIGroupTargetingStatus.TargetConquered;
                        Done();
                    }
                    else
                    {
                        TargetStatus = AIGroupTargetingStatus.ExecutingTarget;
                        Done();
                    }

                    break;
                case 22:
                    _ = GroupControl.Group.SetupTarget(_target, targetType: AIGroupTargetStatus.Setup, mode: 0);
                    TargetStatus = AIGroupTargetingStatus.SettingUpTarget;
                    Done();
                    break;
                case 30:
                    _ = ValidateTargetRequirements(GroupControl.Group.Units, _target!, required: null, optional: _spareUnits, MinimumStrength);
                    if (_spareUnits.Count != 0)
                    {
                        _target!.Status &= ~AIGroupTargetFlags.Valid;
                        _nextTarget = null;
                        State = 31;
                    }
                    else
                    {
                        State = 32;
                    }

                    break;
                case 31:
                    // A missing child is -1. The loop then starts at slot 0. FindIndex returns -1
                    // where the loop left the count.
                    targetIndex = GroupControl.Targets.IndexOfChild(_nextTarget);
                    targetIndex = GroupControl.Targets.FindIndex(startIndex: targetIndex < 0 ? 0 : targetIndex, match: static target => target.TransporterId == -1 && target.Status.Contains(AIGroupTargetFlags.Valid));
                    if (targetIndex >= 0)
                    {
                        UnitUserList required = new(null)
                        {
                            Holder = CreationHolder()
                        };
                        UnitUserList optional = new(null) { Holder = CreationHolder() };
                        _nextTarget = GroupControl.Targets.GetTargets(targetIndex);
                        if (ValidMultiTarget(_spareUnits, target: _nextTarget, required, optional))
                        {
                            AIGroup group = GroupControl.Group;
                            GroupBehavior behavior = group.GroupClass.Behavior;
                            AIGroup aiGroup = GetEngine().StrategicMap.AIGroupManager.CreateGroup(group.Player, relation: group.IndependentRelation, behavior);
                            RefCountedInitialization.HandOffAndRelease(aiGroup, handOff: () =>
                            {
                                _ = aiGroup.AddUnits(required.Units);
                                _ = aiGroup.SetupTarget(_nextTarget, targetType: AIGroupTargetStatus.Execute, mode: 0);
                            });
                            _spareUnits.Clear();
                            _ = _spareUnits.AddUnits(optional.Units);
                            if (_spareUnits.Count == 0)
                            {
                                State = 32;
                            }
                        }

                        _nextTarget.Status &= ~AIGroupTargetFlags.Valid;
                        optional.Dispose();
                        required.Dispose();
                    }
                    else
                    {
                        State = 32;
                    }

                    break;
                case 32:
                    _ = GroupControl.Group.SetupTarget(_target, targetType: AIGroupTargetStatus.Execute, mode: 0);
                    GroupControl.SetupME();
                    GroupControl.ExecuteME(_target!.Location.X, _target!.Location.Y, mapLevel: _target!.Location.MapLevel);
                    State = 21;
                    return true;
                case 40:
                    NoTargetsFound();
                    Done();
                    break;
                default:
                    break;
            }
        }
        else
        {
            return true;
        }

        return result;
    }

    private readonly record struct OverlapSought(AIGroupControlTarget Target, AIGroup? IgnoreGroup)
    {
        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public bool Equals(OverlapSought other)
            => throw new NotSupportedException("OverlapSought does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("OverlapSought does not support identity hashing on the game thread (issue 417).");
    }

    // AIGroup.pas:3067
    public bool TargetOverlapFound(AIGroupControlTarget target, AIGroup? ignoreGroup)
    {
        Player? player = GetEngine().StrategicMap.Players.GetPlayers(GroupControl.Group.Player);
        // GetGroups(i) is the enumerated group. The fields and the radius are reads.
        // FindLastIndex keeps the backward walk. The sought pair is state, so the predicate allocates nothing.
        OverlapSought sought = new(Target: target, IgnoreGroup: ignoreGroup);
        return player.AIGroups.FindLastIndex(sought, match: static (overlap, group) =>
        {
            MapCoordinate aimed = group.TargetLocation ?? MapCoordinate.None;
            return group != overlap.IgnoreGroup && group.TargetType == AIGroupTargetStatus.Execute && overlap.Target.Location.MapLevel == aimed.MapLevel && HexGeometry.DeltaHexToRadius(aimed.X, aimed.Y, overlap.Target.Location.X, overlap.Target.Location.Y) <= 1;
        }) != -1;
    }

    // AIGroup.pas:3088
    public bool ValidateTargetOverlap(AIGroup group, AIGroupControlTarget target)
    {
        Player? player = GetEngine().StrategicMap.Players.GetPlayers(GroupControl.Group.Player);
        int index = player.AIGroups.Count;
        bool result = true;
        while (index != 0 && result)
        {
            index -= 1;
            AIGroup otherGroup = player.AIGroups.GetGroups(index);
            MapCoordinate aimed = otherGroup.TargetLocation ?? MapCoordinate.None;
            if (otherGroup != group && otherGroup.TargetType == AIGroupTargetStatus.Execute && aimed.MapLevel == target.Location.MapLevel && HexGeometry.DeltaHexToRadius(aimed.X, aimed.Y, target.Location.X, target.Location.Y) <= 1)
            {
                int moves = otherGroup.GetMovesMin();
                int points = otherGroup.TargetMovePoints;
                if (!otherGroup.Status.Contains(AIGroupStatuses.Done))
                {
                    points -= otherGroup.GetMovePointsMin();
                }

                int otherDays = GetMoveDays(points, moves: moves);

                moves = group.GetMovesMin();
                int movePointsMin = group.GetMovePointsMin();
                points = target.MovePoints - movePointsMin;
                int days = points > 0 ? GetMoveDays(points, moves: moves) : 0;

                result = days < otherDays;
            }
        }

        return result;
    }

    // AIGroup.pas:3125
    // GetTargets(i) is the enumerated target. Contains reads the flag set. The count walks
    // backward, and the indexer allocates nothing.
    public int GetValidTargets()
    {
        int count = 0;
        for (int index = GroupControl.Targets.Count - 1; index >= 0; index--)
        {
            if (GroupControl.Targets.GetTargets(index).Status.Contains(AIGroupTargetFlags.Valid))
            {
                count += 1;
            }
        }

        return count;
    }

    // AIGroup.pas:3134
    public void Reset()
    {
        State = 0;
        TargetStatus = AIGroupTargetingStatus.Idle;
        Superiority = (float)1.5;
        NearSuperiority = (float)1.25;
        MultiTargetFactor = (float)1.25;
        MoveDayFactor = (float)0.1;
        _spareUnits.Clear();
        Mode = AIGroupTargetingModes.MultiTargets | AIGroupTargetingModes.Cooperate | AIGroupTargetingModes.Recruit | AIGroupTargetingModes.Produce;
        _damageTypes = AbilityRules.AllDamageTypes & ~DamageTypes.Wall;
        BattleFieldFactor = 1;
        CurrentBattleFieldFactor = (float)0.8;
        _battleFieldMoveFactor = 0;
        _battleFieldRadius = 10;
        _validTargetLimit = 5;
        PathStrengthFactor = 1;
        CurrentPathStrengthFactor = (float)0.8;
        _targetLimit = 100;
        Priorities.TargetFactor = 1;
        Priorities.ImmediateBonus = 500;
        Priorities.SetupBonus = 25;
        Priorities.ExecuteBonus = 75;
        Priorities.TransportPenalty = -100;
        Priorities.PartialRecruitmentPenalty = 0;
        Priorities.CompleteRecruitmentPenalty = -50;
        Priorities.CompleteCooperationPenalty = -25;
        Priorities.PartialCooperationPenalty = -50;
        Priorities.MoveDayPenalty = -25;
        Priorities.ProductionDayPenalty = -25;
        Priorities.PartialProductionPenalty = -10;
        Priorities.FarOverlapPenalty = -199;
        Priorities.NearOverlapPenalty = -50;
    }

    // AIGroup.pas:3173
    public void ActivatePlugin(AIGroupTask aiGroupTask)
    {
        DeactivatePlugin();
        _ = aiGroupTask.AddRef();
        _aiGroupTask = aiGroupTask;
        _ = _aiGroupTask.Activate(GroupControl);
    }

    // AIGroup.pas:3181
    public void DeactivatePlugin()
    {
        _ = (_aiGroupTask?.Release());
        _aiGroupTask = null;
    }

    // AIGroup.pas:3190
    public int GetTargetSetupPriority(AIGroupControlTarget target)
    {
        int priority = Round((double)target.Data.Priority * Priorities.TargetFactor);
        int movesMin = GroupControl.Group.GetMovesMin();
        int days = movesMin == 0 ? GetMoveDays(target.MovePoints, moves: movesMin) : (target.MovePoints - 1) / movesMin;
        if (days == int.MaxValue)
        {
            return int.MinValue;
        }

        if (days > 0)
        {
            priority += Round(Priorities.MoveDayPenalty * days);
        }

        if (target.TransporterId != -1)
        {
            priority += Priorities.TransportPenalty;
        }

        AIGroup group = GroupControl.Group;
        if (group.TargetLocation == target.Location)
        {
            if (group.TargetType == AIGroupTargetStatus.Execute)
            {
                priority += Priorities.ExecuteBonus;
            }
            else
            {
                if (group.TargetType == AIGroupTargetStatus.Setup)
                {
                    priority += Priorities.SetupBonus;
                }
            }
        }

        if (TargetOverlapFound(target, ignoreGroup: group))
        {
            if (target.MovePoints <= _movesMin)
            {
                priority += Priorities.NearOverlapPenalty;
            }
            else
            {
                priority += Priorities.FarOverlapPenalty;
            }
        }

        return priority;
    }

    // AIGroup.pas:3211
    public bool Setup(AIGroupControl control)
    {
        Reset();
        _validTargetLimit = (int)GetEngine().StrategicMap.Players.GetPlayers(control.Group.Player).PlayerType switch
        {
            (int)PlayerType.Cpu1 => 5,
            (int)PlayerType.Cpu2 => 7,
            (int)PlayerType.Cpu3 or (int)PlayerType.Cpu4 or (int)PlayerType.Cpu5 => 10,
            _ => 5,
        };
        return true;
    }

    // AIGroup.pas:3265
    public void TargetProcessed()
    {
        _target!.DataA = _priority;
        _target.Status |= AIGroupTargetFlags.Done;
        _target = null;
        State = 0;
    }

    // AIGroup.pas:3273
    public float GetRequiredSuperiority(AIGroupControlTarget target)
    {
        float result;
        if (target.Data.TargetType != AITargetType.Negotiate)
        {
            AIGroup group = GroupControl.Group;
            result = (group.TargetLocation == target.Location && group.TargetType == AIGroupTargetStatus.Execute) || group.GetMovesMin() >= target.MovePoints
                ? NearSuperiority
                : Superiority;

            if (GroupControl.Group.GetMovesMin() > 0)
            {
                int movesMin = GroupControl.Group.GetMovesMin();
                int days = (target.MovePoints - 1) / movesMin;
                return (float)((double)result + Round((double)days * MoveDayFactor));
            }
        }
        else
        {
            return 0;
        }

        return result;
    }

    // AIGroup.pas:3292
    public int GetRequiredCombatPredictorSuperiority(AIGroupControlTarget target) => Round((double)GetRequiredSuperiority(target) * 100);

    // AIGroup.pas:3297
    public int GetRequiredTargetStrength(AIGroupControlTarget target)
    {
        int result;
        if (target.Data.TargetType != AITargetType.Negotiate)
        {
            BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo info, GroupControl.Group.Player, relation: GroupControl.Group.IndependentRelation, requests: BattleFieldInfoRequests.None, _damageTypes);
            info.FriendlyRelations = DiplomaticRelations.None;
            GetEngine().StrategicMap.RetrieveBattleFieldInfo(target.Location.X, target.Location.Y, target.Location.MapLevel, radius: 1, ref info);
            result = Round((double)GetRequiredSuperiority(target) * info.Strength);
            GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(target.Location).GetDefenseRequirements(GroupControl.Group.Player, requirements: out DefenseRequirements strengths);
            Array10<int> damageStrengths = strengths.DamageStrengths;
            result += StrengthInfoMax(damageStrengths) / 2;
        }
        else
        {
            return 0;
        }

        return result;
    }

    // AIGroup.pas:3317
    public float GetRequiredBattleFieldSuperiority(AIGroupControlTarget target)
    {
        float result = target.Location == GroupControl.Group.TargetLocation && GroupControl.Group.TargetType == AIGroupTargetStatus.Execute
            ? CurrentBattleFieldFactor
            : BattleFieldFactor;
        return (float)((double)result + Round((double)target.MovePoints * _battleFieldMoveFactor));
    }

    // AIGroup.pas:3325
    public int GetRequiredBattleFieldStrength(AIGroupControlTarget target)
    {
        int result;
        if (((double)BattleFieldFactor > 0 || (double)CurrentBattleFieldFactor > 0) && target.Data.TargetType != AITargetType.Negotiate)
        {
            BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo info, GroupControl.Group.Player, relation: GroupControl.Group.IndependentRelation, requests: BattleFieldInfoRequests.None, _damageTypes);
            info.Units = GroupControl.Group.Units;
            info.Requests |= BattleFieldInfoRequests.IgnorePassiveIndependents;
            GetEngine().StrategicMap.RetrieveBattleFieldInfo(target.Location.X, target.Location.Y, target.Location.MapLevel, radius: _battleFieldRadius, ref info);
            result = Round((double)GetRequiredBattleFieldSuperiority(target) * (info.Strength - info.FriendlyStrength));
        }
        else
        {
            result = 0;
        }

        AIGroup group = GroupControl.Group;
        int pathStrength = group.TargetLocation == target.Location && group.TargetType == AIGroupTargetStatus.Execute
            ? Round((double)target.PathStrength * CurrentPathStrengthFactor)
            : Round((double)target.PathStrength * PathStrengthFactor);

        return result < pathStrength ? pathStrength : result;
    }

    // AIGroup.pas:3349
    public int GetRequiredStrength(AIGroupControlTarget target)
    {
        int result = GetRequiredTargetStrength(target);
        int battleFieldStrength = GetRequiredBattleFieldStrength(target);
        if (battleFieldStrength > result)
        {
            result = battleFieldStrength;
        }

        GetEngine().StrategicMap.AIExecutor.UseProcessTime(250);
        return result;
    }

    // AIGroup.pas:3359
    public bool ValidateTargetRequirements(UnitCollection units, AIGroupControlTarget target, UnitUserList? required, UnitUserList? optional, int minimumStrength)
    {
        CombatPredictor predictor = new(this);
        UnitUserList requiredUnits = new(null)
        {
            Holder = CreationHolder()
        };
        UnitUserList optionalUnits = new(null) { Holder = CreationHolder() };
        predictor.AddUnits(units);
        if (GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(target.Location).GetMoveAction(GroupControl.Group.Player) != MoveAction.Negotiate)
        {
            predictor.InitializeAdjacentOpponents((byte)PlayerIdExtensions.ToOriginal(GroupControl.Group.Player), relation: GroupControl.Group.IndependentRelation.TruncateToByte(), target.Location.X, target.Location.Y, mapLevel: target.Location.MapLevel);
        }

        int superiority = GetRequiredCombatPredictorSuperiority(target);
        _ = predictor.Execute();
        bool result = predictor.GetSuperiority() > superiority;
        predictor.ListRequiredUnits(requiredUnits, superiority);
        if (requiredUnits.Count != units.Count)
        {
            for (int i = units.Count - 1; i >= 0; i--)
            {
                if (requiredUnits.IndexOf(units.GetUnit(i)) == -1)
                {
                    _ = optionalUnits.AddUnit(units.GetUnit(i));
                }
            }
        }

        if (optionalUnits.Count != 0 || result)
        {
            int strength = GetRequiredStrength(target);
            if (strength < minimumStrength)
            {
                strength = minimumStrength;
            }

            strength -= requiredUnits.GetStrengthMax(_damageTypes);
            while (strength > 0 && optionalUnits.Count != 0)
            {
                Troop? troop = optionalUnits.GetUnit(optionalUnits.Count - 1);
                strength -= troop.GetStrengthMax(_damageTypes);
                _ = requiredUnits.AddUnit(troop);
                _ = optionalUnits.DeleteUnit(troop);
            }

            result = result && strength <= 0;
        }

        _ = (required?.AddUnits(requiredUnits.Units));

        _ = (optional?.AddUnits(optionalUnits.Units));

        optionalUnits.Dispose();
        requiredUnits.Dispose();
        predictor.Dispose();
        return result;
    }

    // AIGroup.pas:3406
    public bool ValidMultiTarget(UnitUserList units, AIGroupControlTarget target, UnitUserList required, UnitUserList optional)
    {
        bool result;
        if (!TargetOverlapFound(_nextTarget!, ignoreGroup: null) && (_target!.Location.MapLevel != target.Location.MapLevel || HexGeometry.DeltaHexToRadius(_target.Location.X, _target.Location.Y, target.Location.X, target.Location.Y) > 1))
        {
            result = ValidateTargetRequirements(_spareUnits.Units, target: _nextTarget!, required, optional, MinimumStrength);
            bool isValid = result;
            if (isValid)
            {
                int targetMana = _target.TargetMana;
                int targetTargetMana = target.TargetMana;
                int targetGold = _target.TargetGold;
                int targetTargetGold = target.TargetGold;
                isValid = GroupControl.Group.RequestTargetExpense(targetGold + targetTargetGold, mana: targetMana + targetTargetMana);
            }

            return isValid;
        }
        else
        {
            return false;
        }
    }

    // AIGroup.pas:3441
    public void ShowTargetInfo()
    {
        GetEngine().OutputDebugMessage(DebugChannel.AI, S: $"Targets for Group (ID:{GroupControl.Group.GroupId.ToString(CultureInfo.InvariantCulture)})");
        for (int i = 0, last = GroupControl.Targets.Count - 1; i <= last; i++)
        {
            AIGroupControlTarget target = GroupControl.Targets.GetTargets(i);
            string text = target.GetDebugInfo();
            text = $"{text}/TS_Prio:{target.DataA.ToString(CultureInfo.InvariantCulture)}";
            text = $"{text}/MPBFS:{target.PathStrength.ToString(CultureInfo.InvariantCulture)}";
            text = $"{text}/TG:{target.TargetGold.ToString(CultureInfo.InvariantCulture)}";
            text = $"{text}/MP:{target.MovePoints.ToString(CultureInfo.InvariantCulture)}";
            text += "/Status:";
            if (target.Status.Contains(AIGroupTargetFlags.Cooperate))
            {
                text += "c";
            }

            if (target.Status.Contains(AIGroupTargetFlags.Recruit))
            {
                text += "r";
            }

            if (target.Status.Contains(AIGroupTargetFlags.Produce))
            {
                text += "p";
            }

            if (target.Status.Contains(AIGroupTargetFlags.Valid))
            {
                text += "v";
            }

            if (target.Status.Contains(AIGroupTargetFlags.Done))
            {
                text += "d";
            }

            GetEngine().OutputDebugMessage(DebugChannel.AI, S: text);
        }
    }

    // AIGroup.pas:3467
    public void NoTargetsFound()
    {
        TargetStatus = AIGroupTargetingStatus.NoTargetsFound;
        // The cleared target: the Delphi wrote -1, all four bytes $FF, which differs from None.
        GroupControl.Group.TargetLocation = null;
        GroupControl.Group.TargetType = AIGroupTargetStatus.None;
        if (GroupControl.Group.Transporter is not null)
        {
            _ = GroupControl.Group.DeleteUnit(GroupControl.Group.Transporter);
        }
    }

    // AIGroup.pas:3476
    public bool AllowMultiTargets(AIGroupControlTarget target)
    {
        bool result = Mode.Contains(AIGroupTargetingModes.MultiTargets);
        result = result && (target.Status & (AIGroupTargetFlags.Recruit | AIGroupTargetFlags.Produce)) == AIGroupTargetFlags.None;
        bool isStrongEnough = result;
        if (isStrongEnough)
        {
            int requiredStrength = GetRequiredStrength(target);
            isStrongEnough = GroupControl.StrengthMax >= (double)requiredStrength * MultiTargetFactor;
        }

        result = isStrongEnough;
        result = result && GroupControl.StrengthMax >= MinimumStrength;
        bool isAllowed = result;
        if (isAllowed)
        {
            bool isFarEnough = target.Data.TargetType != AITargetType.Negotiate;
            if (!isFarEnough)
            {
                int movePointsMin = GroupControl.Group.GetMovePointsMin();
                isFarEnough = target.MovePoints >= movePointsMin;
            }

            isAllowed = isFarEnough;
        }

        return isAllowed;
    }

    private static int StrengthInfoMax(ReadOnlySpan<int> strengths)
    {
        int maximum = 0;
        for (int damageTypeOrdinal = 0; damageTypeOrdinal <= 9; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            if (strengths[(int)damageType] > maximum)
            {
                maximum = strengths[(int)damageType];
            }
        }
        return maximum;
    }

    private void AddPriority(int adjustment)
    {
        if (_priority != int.MinValue)
        {
            _priority += adjustment;
        }
    }

    private static int CompareTargetSetupPriority(AIGroupControlTarget firstTarget, AIGroupControlTarget secondTarget) => secondTarget.DataA.CompareTo(firstTarget.DataA);

    private static int GetMoveDays(int points, int moves)
    {
        if (moves == 0)
        {
            return points > 0 ? int.MaxValue : 0;
        }

        int days = points / moves;
        return points % moves == 0 ? days : days + 1;
    }

    private void TrimTargetsToLimit()
    {
        for (int i = GroupControl.Targets.Count - 1, last = GateSwitches.EmulateOriginalBugs ? _targetLimit + 1 : _targetLimit; i >= last; i--)
        {
            GroupControl.Targets.Delete(i);
        }
    }

    // target factor, immediate bonus, transport penalty, overlap penalties, existing-target
    // bonuses, cooperation penalties, recruitment penalties, move-day penalty, production penalties
    public sealed class PrioritySettings
    {
        public float TargetFactor { get; set; }
        public int ImmediateBonus { get; set; }
        public int TransportPenalty { get; set; }
        public int FarOverlapPenalty { get; set; }
        public int NearOverlapPenalty { get; set; }
        public int SetupBonus { get; set; }
        public int ExecuteBonus { get; set; }
        public int CompleteCooperationPenalty { get; set; }
        public int PartialCooperationPenalty { get; set; }
        public int PartialRecruitmentPenalty { get; set; }
        public int CompleteRecruitmentPenalty { get; set; }
        public int MoveDayPenalty { get; set; }
        public int PartialProductionPenalty { get; set; }
        public int ProductionDayPenalty { get; set; }
    }
}
