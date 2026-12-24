// Translated from MainAG.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// city location, enemy strength, required strength, target selector
public class FortifyAIGroupControl : AIGroupControl
{
    private MapCoordinate _fortifyLocation;
    private int _enemyStrength;
    private int _requiredStrength;
    private readonly AIGroupTargetSelector _targetSelector;

    // MainAG.pas:262
    public override void Dispose()
    {
        _ = _targetSelector.Release();
        base.Dispose();
    }

    // MainAG.pas:256
    public FortifyAIGroupControl(CustomNode? owner) : base(owner)
    {
        _targetSelector = RefCountedInitialization.Run(
            () => new AIGroupTargetSelector(null),
            initialize: built => built.Holder = CreationHolder());
    }

    // MainAG.pas:278
    public override void TargetFoundEvent(AIGroupTargetFinder sender, AIGroupControlTarget target, ref bool searchDone)
    {
        switch (sender.Selector.TargetInfo.Mode)
        {
            case AITargetMode.Fortify:
                base.TargetFoundEvent(sender, target, ref searchDone);
                break;
            case AITargetMode.AttackArmies:
                base.TargetFoundEvent(sender, target, ref searchDone);
                break;
            case AITargetMode.Attack:
                base.TargetFoundEvent(sender, target, ref searchDone);
                break;
            case AITargetMode.Raid:
            case AITargetMode.Recruit:
            case AITargetMode.Produce:
            case AITargetMode.Hunt:
            case AITargetMode.Defend:
            case AITargetMode.GuardArea:
            default:
                break;
        }
    }

    // MainAG.pas:407
    public override void ProcessStates()
    {
        AIGroupTargetFinder finder;
        AIProductionLocationFinder productionFinder;
        AIGroupRecruitControl recruit;
        AIGroupDefenseControl defense;
        int targetIndex;
        City? city;
        switch (State)
        {
            case 0:
                finder = RefCountedInitialization.Run(
                    () => new AIGroupTargetFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                {
                    _ = finder.Setup(this);
                    AITargetInfo targetInfo = finder.Selector.TargetInfo;
                    targetInfo.Mode = AITargetMode.Fortify;
                    finder.Selector.TargetInfo = targetInfo;
                    finder.Mode |= AIGroupTargetFinderModes.CalculateMovePathBfs;
                    finder.Range = 12;
                    ActivatePlugin(finder);
                });
                State += 1;
                break;
            case 1:
                // FindIndex returns -1 where the loop left the count. Status.Contains reads the set.
                targetIndex = Targets.FindIndex(static target => !target.Status.Contains(AIGroupTargetFlags.Done));
                if (targetIndex >= 0)
                {
                    int surroundingEnemyStrength = GetSurroundingEnemyStrength(Targets.GetTargets(targetIndex).Location, radius: 70);
                    Targets.GetTargets(targetIndex).DataA = surroundingEnemyStrength;
                    AIGroupControlTarget target = Targets.GetTargets(targetIndex);
                    Targets.GetTargets(targetIndex).Status = target.Status | AIGroupTargetFlags.Done;
                }
                else
                {
                    State += 1;
                }

                break;
            case 2:
                _ = Targets.Validate();
                AIGroupControlTarget? newTarget = null;
                targetIndex = Targets.IndexOfMapCoordinate(Location);
                AIGroupControlTarget? currentTarget = targetIndex == -1 ? null : Targets.GetTargets(targetIndex);

                {
                    targetIndex = 0;
                    int last = Targets.Count - 1;
                    for (; targetIndex <= last; targetIndex += 1)
                    {
                        AIGroupControlTarget targetData = Targets.GetTargets(targetIndex);
                        AIGroupControlTarget targetMovePoints = Targets.GetTargets(targetIndex);
                        Targets.GetTargets(targetIndex).DataB = (targetData.Data.Priority * 10) + (targetMovePoints.MovePoints * -2);
                        int excess = Targets.GetTargets(targetIndex).DataA - StrengthMax;
                        if (excess > 0)
                        {
                            AIGroupControlTarget target = Targets.GetTargets(targetIndex);
                            target.DataB -= excess >>> 4;
                        }

                        excess = Targets.GetTargets(targetIndex).PathStrength;
                        if (excess > 0)
                        {
                            AIGroupControlTarget target = Targets.GetTargets(targetIndex);
                            target.DataB -= excess >>> 3;
                        }

                        if (Targets.GetTargets(targetIndex).Location != Location)
                        {
                            AIGroupControlTarget targetLocation = Targets.GetTargets(targetIndex);
                            ArmyHexSprite? army = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(targetLocation.Location).GetArmyHexSprite();
                            if (army is not null)
                            {
                                int count = army.Army.Units.Count;
                                AIGroupControlTarget target = Targets.GetTargets(targetIndex);
                                target.DataB -= count << 2;
                            }
                        }
                    }
                }

                Targets.SortOnPriority();
                if (Targets.Count != 0 && Targets.GetTargets(0) != currentTarget)
                {
                    Targets.SortOnDataB();
                    bool isBetterTarget = currentTarget is null;
                    if (!isBetterTarget)
                    {
                        AIGroupControlTarget target = Targets.GetTargets(0);
                        isBetterTarget = currentTarget!.Data.Priority < target.Data.Priority;
                    }

                    newTarget = isBetterTarget ? Targets.GetTargets(0) : currentTarget;
                }

                _fortifyLocation = newTarget is not null && newTarget != currentTarget
                    ? newTarget.Location
                    : currentTarget is not null ? currentTarget.Location : MapCoordinate.None;

                State += 1;
                break;
            case 3:
                _enemyStrength = _fortifyLocation == MapCoordinate.None
                    ? GetSurroundingEnemyStrength(Location, radius: 70)
                    : GetSurroundingEnemyStrength(_fortifyLocation, radius: 70);

                UpdateRequiredStrength();
                State += 1;
                break;
            case 4:
                AIRecruitmentGroupFinder recruitment = RefCountedInitialization.Run(
                    () => new AIRecruitmentGroupFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(recruitment, handOff: () =>
                {
                    _ = recruitment.Setup(this);
                    ActivatePlugin(recruitment);
                });
                State += 1;
                break;
            case 5:
                ProductionLocations.Clear();
                productionFinder = RefCountedInitialization.Run(
                    () => new AIProductionLocationFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(productionFinder, handOff: () =>
                {
                    _ = productionFinder.Setup(this);
                    productionFinder.Selector.MovePointsMax = 24;
                    ActivatePlugin(productionFinder);
                });
                State += 1;
                break;
            case 6:
                if (RecruitmentGroups.Count != 0 && _requiredStrength > StrengthMax)
                {
                    recruit = RefCountedInitialization.Run(
                        () => new AIGroupRecruitControl(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(recruit, handOff: () =>
                    {
                        _ = recruit.Setup(this);
                        int strengthMax = Group.Productions.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        recruit.RecruitStrength = _requiredStrength - (strengthMax + StrengthMax);
                        recruit.Mode = AIGroupRecruitControlMode.AutoRecruit;
                        ActivatePlugin(recruit);
                    });
                    State += 1;
                }
                else
                {
                    State = 10;
                }

                break;
            case 7:
                _ = RecruitmentGroups.Validate(this);
                if (StrengthMax < _requiredStrength && RecruitmentGroups.Count != 0)
                {
                    recruit = RefCountedInitialization.Run(
                        () => new AIGroupRecruitControl(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(recruit, handOff: () =>
                    {
                        _ = recruit.Setup(this);
                        int strengthMax = Group.Productions.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        recruit.RecruitStrength = _requiredStrength - (strengthMax + StrengthMax);
                        recruit.Mode = AIGroupRecruitControlMode.ForceRecruit;
                        ActivatePlugin(recruit);
                    });
                }

                State = 10;
                break;
            case 10:
                if (StrengthMax >= _enemyStrength && Group.GetAdjacent())
                {
                    Targets.Clear();
                    finder = RefCountedInitialization.Run(
                        () => new AIGroupTargetFinder(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                    {
                        _ = finder.Setup(this);
                        AITargetInfo targetInfo = finder.Selector.TargetInfo;
                        targetInfo.Mode = AITargetMode.AttackArmies;
                        finder.Selector.TargetInfo = targetInfo;
                        finder.Selector.MovePointsMax = 55;
                        finder.Selector.SourceLocation = _fortifyLocation == MapCoordinate.None ? Location : _fortifyLocation;

                        finder.Mode |= AIGroupTargetFinderModes.CalculateMovePathBfs;
                        finder.Range = 12;
                        ActivatePlugin(finder);
                    });
                    State += 1;
                }
                else
                {
                    State = StrengthMax < _enemyStrength ? 18 : 17;
                }

                break;
            case 11:
                if (Targets.Count >= 1)
                {
                    if (Targets.Count == 1 || FortifyCity() is null || CanBreachWall())
                    {
                        _ = _targetSelector.Setup(this);
                        _targetSelector.PathStrengthFactor = (float)1.5;
                        _targetSelector.CurrentPathStrengthFactor = (float)1.3;
                        _targetSelector.Superiority = (float)1.6;
                        _targetSelector.NearSuperiority = (float)1.4;
                        _targetSelector.Mode &= ~AIGroupTargetingModes.MultiTargets;
                        ActivatePlugin(_targetSelector);
                        State += 1;
                    }
                    else
                    {
                        State = 18;
                    }
                }
                else
                {
                    State = 13;
                }

                break;
            case 12:
                if (_targetSelector.TargetStatus == AIGroupTargetingStatus.TargetConquered)
                {
                    State = 10;
                }
                else
                {
                    if (_fortifyLocation != MapCoordinate.None)
                    {
                        SetupME();
                        ExecuteME(_fortifyLocation.X, _fortifyLocation.Y, mapLevel: _fortifyLocation.MapLevel);
                    }

                    State = 20;
                }

                break;
            case 13:
                city = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(Location).FindNoneTransparentHexSprite<City>();
                if (city is not null && city.ActiveAction == CityAction.Migrate)
                {
                    defense = RefCountedInitialization.Run(
                        () => new AIGroupDefenseControl(null)
                        {
                            DefendMode = AIGroupDefenseControl.GroupDefendMode.Custom,
                            CustomState = 19
                        },
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(defense, handOff: () => ActivatePlugin(defense));
                }

                State += 1;
                break;
            case 14:
                Targets.Clear();
                finder = RefCountedInitialization.Run(
                    () => new AIGroupTargetFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                {
                    _ = finder.Setup(this);
                    AITargetInfo targetInfo = finder.Selector.TargetInfo;
                    targetInfo.Mode = AITargetMode.Attack;
                    finder.Selector.TargetInfo = targetInfo;
                    finder.Selector.MovePointsMax = 55;
                    finder.Selector.SourceLocation = _fortifyLocation == MapCoordinate.None ? Location : _fortifyLocation;

                    finder.Mode |= AIGroupTargetFinderModes.CalculateMovePathBfs;
                    finder.Range = 12;
                    ActivatePlugin(finder);
                });
                State += 1;
                break;
            case 15:
                if (Targets.Count >= 1)
                {
                    _ = _targetSelector.Setup(this);
                    _targetSelector.PathStrengthFactor = (float)1.5;
                    _targetSelector.CurrentPathStrengthFactor = (float)1.3;
                    _targetSelector.Superiority = (float)1.6;
                    _targetSelector.NearSuperiority = (float)1.4;
                    _targetSelector.Mode &= ~AIGroupTargetingModes.MultiTargets;
                    ActivatePlugin(_targetSelector);
                    State += 1;
                }
                else
                {
                    State = 18;
                }

                break;
            case 16:
                if (_targetSelector.TargetStatus == AIGroupTargetingStatus.TargetConquered)
                {
                    State = 13;
                }
                else
                {
                    if (_fortifyLocation != MapCoordinate.None && _targetSelector.TargetStatus is not (AIGroupTargetingStatus.SettingUpTarget or AIGroupTargetingStatus.ExecutingTarget))
                    {
                        SetupME();
                        ExecuteME(_fortifyLocation.X, _fortifyLocation.Y, mapLevel: _fortifyLocation.MapLevel);
                    }

                    State = 20;
                }

                break;
            case 17:
                if (StrengthMax >= _enemyStrength)
                {
                    city = GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(Location).FindNoneTransparentHexSprite<City>();
                    if (city is not null && city.ActiveAction == CityAction.Migrate)
                    {
                        defense = RefCountedInitialization.Run(
                            () => new AIGroupDefenseControl(null)
                            {
                                DefendMode = AIGroupDefenseControl.GroupDefendMode.Custom,
                                CustomState = 19
                            },
                            initialize: built => built.Holder = CreationHolder());
                        RefCountedInitialization.HandOffAndRelease(defense, handOff: () => ActivatePlugin(defense));
                    }
                }

                State += 1;
                break;
            case 18:
                if (_fortifyLocation == MapCoordinate.None)
                {
                    SetupME();
                    ExecuteME(Location.X, Location.Y, mapLevel: Location.MapLevel);
                }
                else
                {
                    SetupME();
                    ExecuteME(_fortifyLocation.X, _fortifyLocation.Y, mapLevel: _fortifyLocation.MapLevel);
                }

                State = 20;
                break;
            case 19:
                SetupME();
                ExecuteME(Location.X, Location.Y, mapLevel: Location.MapLevel);
                State = 20;
                break;
            case 20:
                if (FortifyCity() is not null)
                {
                    State = 21;
                }
                else
                {
                    Done();
                }

                break;
            case 21:
                city = FortifyCity();
                if (city is not null && city.Production.Status == ProductionControlStatus.Idle)
                {
                    if (city.WallType == 0)
                    {
                        int fortifyCost = city.FortifyCost();
                        if (GetEngine().StrategicMap.Players.GetPlayers(Group.Player).AIBudget.RequestExpense(fortifyCost, mana: 0))
                        {
                            if (city.Fortify(false))
                            {
                                int aCityFortifyCost = city.FortifyCost();
                                _ = GetEngine().StrategicMap.Players.GetPlayers(Group.Player).AIBudget.ExpenseMade(aCityFortifyCost, mana: 0);
                            }
                        }
                    }
                    else
                    {
                        if (city.WallType == 1 && GetEngine().StrategicMap.Day > 29)
                        {
                            int fortifyCost = city.FortifyCost();
                            if (GetEngine().StrategicMap.Players.GetPlayers(Group.Player).AIBudget.RequestExpense(fortifyCost, mana: 0))
                            {
                                if (city.Fortify(false))
                                {
                                    int aCityFortifyCost = city.FortifyCost();
                                    _ = GetEngine().StrategicMap.Players.GetPlayers(Group.Player).AIBudget.ExpenseMade(aCityFortifyCost, mana: 0);
                                }
                            }
                        }
                    }
                }

                State += 1;
                break;
            case 22:
                if (Group.Productions.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall) + StrengthMax < _requiredStrength)
                {
                    ProductionLocations.Clear();
                    productionFinder = RefCountedInitialization.Run(
                        () => new AIProductionLocationFinder(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(productionFinder, handOff: () =>
                    {
                        _ = productionFinder.Setup(this);
                        productionFinder.Selector.MovePointsMax = 24;
                        ActivatePlugin(productionFinder);
                    });
                    State += 1;
                }
                else
                {
                    State += 1;
                }

                break;
            case 23:
                if (ProductionLocations.Count > 0)
                {
                    AIGroupProductionControl produce = RefCountedInitialization.Run(
                        () => new AIGroupProductionControl(null),
                        initialize: built => built.Holder = CreationHolder());
                    RefCountedInitialization.HandOffAndRelease(produce, handOff: () =>
                    {
                        _ = produce.Setup(this);
                        int strengthMax = Group.Productions.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                        produce.ProduceStrength = _requiredStrength - (strengthMax + StrengthMax);
                        produce.Mode = AIGroupProductionControlMode.AutoProduce;
                        ActivatePlugin(produce);
                    });
                }

                State += 1;
                break;
            case 24:
                switch (Group.TargetType)
                {
                    case AIGroupTargetStatus.None:
                    case AIGroupTargetStatus.Idle:
                        MakeUselessUnitsPassive();
                        break;
                    case AIGroupTargetStatus.Setup:
                    case AIGroupTargetStatus.Execute:
                    default:
                        break;
                }

                State += 1;
                break;
            case 25:
                Done();
                break;
            default:
                break;
        }
    }

    // MainAG.pas:275
    public override bool Split() => false;

    // MainAG.pas:268
    public City? FortifyCity()
    {
        return _fortifyLocation != MapCoordinate.None
            ? GetEngine().StrategicMap.MapContainer.GetFieldMapCoordinate(_fortifyLocation).FindNoneTransparentHexSprite<City>()
            : null;
    }

    // MainAG.pas:287
    public int GetSurroundingEnemyStrength(MapCoordinate location, int radius)
    {
        MoveControlSettings settings = RefCountedInitialization.Run(
            () => new MoveControlSettings(null),
            initialize: built =>
            {
                built.Player = Group.Player;
                built.Holder = CreationHolder();
            });
        int result = 0;
        RefCountedInitialization.HandOffAndRelease(settings, handOff: () =>
        {
            settings.Mode |= MoveModes.LogProcessedMapFields | MoveModes.AI;
            settings.SetSourcePosition(location);
            settings.MovePointsMax = radius;
            settings.ArmyHexSprite = null;
            settings.Selection = 0;
            int moveTypesIndex = (byte)MoveTypes.Flying;
            settings.MovePointTable = MovementTables.MovePointTables[moveTypesIndex];
            GetEngine().StrategicMap.MoveControl.ProcessMove(settings);
            BattleFieldInfo.SetupBattleFieldInfo(out BattleFieldInfo info, Group.Player, relation: Group.IndependentRelation, requests: BattleFieldInfoRequests.IgnorePassiveIndependents, damageTypes: AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
            info.FriendlyRelations = DiplomaticRelations.None;
            BattleFieldStrength totalStrength = default;
            for (int i = settings.ProcessedMapFields.Count - 1; i >= 0; i--)
            {
                // The index is below the count, and the move control lists only fields.
                MapField mapField = settings.ProcessedMapFields[i]!;
                totalStrength += mapField.GetBattleFieldStrength(in info);
            }

            info.FriendlyStrength += totalStrength.FriendlyStrength;
            info.Strength += totalStrength.Strength;
            result = info.Strength;
        });
        return result;
    }

    // MainAG.pas:315
    public void UpdateRequiredStrength()
    {
        _requiredStrength = _enemyStrength;
        int strength;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day > 5)
        {
            strength = strategicMap.Day / 5 * 5_000;
            if (strength > 50_000)
            {
                strength = 50_000;
            }

            if (strength > _enemyStrength)
            {
                _requiredStrength = strength;
            }
        }

        if (_requiredStrength > 0 && strategicMap.Day < 10)
        {
            _requiredStrength = Round(_requiredStrength * strategicMap.Day * 0.1);
        }

        PlayerStatistics statistics = GetEngine().StrategicMap.Players.GetPlayers(Group.Player).Statistics;
        if (statistics.TurnInfo.Count > 0)
        {
            int count = statistics.TurnInfo.Count;
            strength = statistics.TurnInfo.GetTurnInfo(count - 1).ArmyStrength >>> 1;
            if (strength < _requiredStrength)
            {
                _requiredStrength = strength;
            }

            int turnInfoCount = statistics.TurnInfo.Count;
            strength = Round(statistics.TurnInfo.GetTurnInfo(turnInfoCount - 1).ArmyStrength * 0.1);
            if (strength > 50_000)
            {
                strength = 50_000;
            }

            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.Day < 10)
            {
                strength = Round(strength * engineStrategicMap.Day * 0.1);
            }

            if (strength > _requiredStrength)
            {
                _requiredStrength = strength;
            }
        }
    }

    // MainAG.pas:352
    public void MakeUselessUnitsPassive()
    {
        int excess = StrengthMax - _requiredStrength;
        if (excess > 0)
        {
            UnitUserList units = new(null)
            {
                Holder = CreationHolder()
            };
            UnitUserList passive = new(null) { Holder = CreationHolder() };
            _ = units.AddUnits(Group.Units);
            units.SortChildren<Troop>(CompareFortifyUnits);
            int index = units.Count;
            while (index != 0 && excess > 0)
            {
                index -= 1;
                if (units.GetUnit(index) is not Leader)
                {
                    excess -= units.GetUnit(index).GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
                    if (excess >= 0)
                    {
                        _ = passive.AddUnit(units.GetUnit(index));
                        _ = units.DeleteUnit(units.GetUnit(index));
                    }
                }
            }

            if (passive.Count != 0)
            {
                AIGroup group = GetEngine().StrategicMap.AIGroupManager.CreateGroup(Group.Player, relation: Group.IndependentRelation, behavior: GroupBehavior.Passive);
                RefCountedInitialization.HandOffAndRelease(group, handOff: () => _ = group.AddUnits(passive.Units));
            }

            passive.Dispose();
            units.Dispose();
        }
    }

    // MainAG.pas:391
    public bool CanBreachWall()
    {
        int index = Group.Units.Count;
        bool result = Group.Units.GetStrength(DamageType.Wall) != 0;
        while (!result && index != 0)
        {
            index -= 1;
            Troop? troop = Group.Units.GetUnit(index);
            result = troop.GetAbilityEnabled(AbilityId.SpellCasting) && GetEngine().GamePack.AbilityControl.GetAbility<SpellCastingAbility>(AbilityId.SpellCasting).CanCastBreachWallSpell(troop);
        }

        return result;
    }

    private static int CompareFortifyUnits(Troop firstTroop, Troop secondTroop)
    {
        int firstStrength = firstTroop.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
        int secondStrength = secondTroop.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall);
        if (firstTroop is Leader)
        {
            firstStrength = secondStrength + 16_777_215;
        }
        if (secondTroop is Leader)
        {
            secondStrength += 16_777_215;
        }
        return secondStrength - firstStrength;
    }
}
