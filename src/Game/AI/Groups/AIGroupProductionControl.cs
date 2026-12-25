// Translated from AoWE.pas.

using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

using Aow.Rtl.Host;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.AI.Groups;

// control, mode, completion, costs, upkeep, productions, candidates, remaining strengths,
// remainder, requested strength, damage types, requested strengths, priority range, multiple,
// group ID, superiority, move-point priority, allow research, research priority, move types,
// minimum moves, path-strength factor
public class AIGroupProductionControl : AIGroupTask
{
    // AIGroup.pas:2440
    public AIGroupProductionControl(CustomNode? owner) : base(owner)
    {
        try
        {
            Productions = new AIGroupUnitProductionList(null) { Holder = CreationHolder() };
            _producibleUnits = new AIGroupUnitProductionList(null) { Holder = CreationHolder() };
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // Activate sets it before the task runs.
    private AIGroupControl _control = null!;

    public AIGroupProductionControlMode Mode { get; set; }
    public bool Complete { get; private set; }

    private int _gold;
    private int _mana;
    private int _goldUpkeep;
    private int _manaUpkeep;

    // The constructor makes it. Only a disposed control has none, and a reader that asks for that state reads the
    // nullable twin.
    [AllowNull]
    public AIGroupUnitProductionList Productions { get => field!; private set; }
    public AIGroupUnitProductionList? ProductionsOrNull => Productions;

    // The constructor makes it, and only Dispose drops it, so the readers below read on.
    private AIGroupUnitProductionList? _producibleUnits;
    private readonly int[] _remainingStrengths = new int[10];
    private int _remainingStrength;

    public int ProduceStrength { get; set; }

    private DamageTypes _damageTypes;
    private readonly int[] _produceStrengths = new int[10];
    private readonly int _priorityRange;
    private bool _multiple;
    private int _groupId;

    public int Superiority { get; set; }

    private int _movePointPriority;
    private bool _allowResearch;
    private int _researchPriority;
    private MoveTypes _moveTypes;
    private int _movesMin;
    private float _pathStrengthFactor;

    // AIGroup.pas:2447
    public override void Dispose()
    {
        // A task whose constructor threw is released half built, so this test is live.
        TeardownSequence teardown = new();
        teardown.Step("productions", step: () => ProductionsOrNull?.Dispose());
        Productions = null;
        teardown.Step("producible units", step: () => _producibleUnits?.Dispose());
        _producibleUnits = null;
        teardown.Step("production control", step: base.Dispose);
        teardown.Finish();
    }

    // AIGroup.pas:2471
    public override bool Busy => State != -1;

    // AIGroup.pas:2654
    public override bool Activate(AIGroupControl control)
    {
        _control = control;
        _remainingStrength = ProduceStrength;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Copy(_produceStrengths, destinationArray: _remainingStrengths, length: _produceStrengths.Length);
        }

        UpdateCompletion();
        return true;
    }

    // AIGroup.pas:2772
    public override bool Process()
    {
        switch (State)
        {
            case 0:
                if (_control.Group.Productions.Count == 0)
                {
                    GetEngine().StrategicMap.AIExecutor.UseProcessTime(500);
                    bool finished = false;
                    _ = _control.ProductionLocations.Validate(_control);
                    while (!Complete && !finished)
                    {
                        UpdateProducibleUnits();
                        if (_producibleUnits!.Count != 0)
                        {
                            int index = 0;
                            while (true)
                            {
                                bool isNearBest = _producibleUnits!.Count > index + 1;
                                if (isNearBest)
                                {
                                    AIGroupUnitProduction production = _producibleUnits!.GetUnitProductions(index + 1);
                                    AIGroupUnitProduction bestProduction = _producibleUnits!.GetUnitProductions(0);
                                    isNearBest = production.Priority > bestProduction.Priority - _priorityRange;
                                }

                                if (!isNearBest)
                                {
                                    break;
                                }

                                index += 1;
                            }

                            index = GetEngine().StrategicMap.Random(ProductionCandidateDrawCount(index));
                            AddProduction(_producibleUnits!.GetUnitProductions(index));
                            if (!_multiple)
                            {
                                finished = true;
                            }
                        }
                        else
                        {
                            finished = true;
                        }
                    }

                    if ((Productions.Count != 0 && Mode == AIGroupProductionControlMode.AutoProduce) || (Mode == AIGroupProductionControlMode.CompleteProduceOnly && Complete))
                    {
                        _ = ExecuteProductions(_groupId);
                    }

                    Done();
                }
                else
                {
                    for (int i = 0, last = _control.Group.Productions.Count - 1; i <= last; i++)
                    {
                        AIGroupUnitProduction production = RefCountedInitialization.Run(
                            () => new AIGroupUnitProduction(null),
                            initialize: built => built.Holder = CreationHolder());
                        RefCountedInitialization.HandOffAndRelease(production, handOff: () =>
                        {
                            production.SetU(_control.Group.Productions.GetProductions(i).Control.Settings.Unit);
                            if (production.Unit is not null)
                            {
                                production.Gold = 0;
                                production.Mana = 0;
                                production.GoldUpkeep = 0;
                                production.ManaUpkeep = 0;
                                AIGroupProduction groupProduction = _control.Group.Productions.GetProductions(i);
                                production.SetProductionLocation(_control.ProductionLocations.FindPC(groupProduction.Control));
                                production.Priority = 0;
                                production.Research = false;
                                if (production.ProductionLocation is not null)
                                {
                                    AddProduction(production);
                                }
                            }
                        });
                    }

                    Done();
                }

                break;
            default:
                Done();
                break;
        }

        return false;
    }

    // AIGroup.pas:2647
    public virtual bool Setup(AIGroupControl control)
    {
        Reset();
        _groupId = control.Group.GroupId;
        return true;
    }

    // AIGroup.pas:2456
    public int ProducedStrength => ProduceStrength - _remainingStrength;

    // AIGroup.pas:2461
    public int GetProduceStrength(DamageType damageType) => _produceStrengths[(int)damageType];

    // AIGroup.pas:2466
    public void SetProduceStrength(DamageType damageType, int strength) => _produceStrengths[(int)damageType] = strength;

    // AIGroup.pas:2476
    public int UnitProductionPriority(Unit unit)
    {
        int result = -1;
        bool isUseful = unit.Moves > _movesMin && (unit.GetMoveTypes() & _moveTypes) != MoveTypes.None;
        isUseful = isUseful && unit.GetUnitMoraleValue(_control.Group.Player, _control.Group.IndependentRelation) >= 50;
        if (isUseful && _control.Group.Player == PlayerId.Independent)
        {
            isUseful = _control.Group.IndependentRelation < 0 || unit.GetIndependentRelation() < 0 || unit.GetIndependentRelation() == _control.Group.IndependentRelation;
        }

        if (isUseful)
        {
            isUseful = _remainingStrength > 0 && unit.GetStrengthMax(_damageTypes) > 0;
            if (!isUseful)
            {
                for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
                {
                    DamageType damageType = (DamageType)damageTypeOrdinal;
                    isUseful = _remainingStrengths[(int)damageType] > 0 && unit.GetStrength(damageType) > 0;
                    if (isUseful)
                    {
                        if (GateSwitches.EmulateOriginalBugs)
                        {
                            return result;
                        }

                        break;
                    }
                }

                if (!isUseful && Superiority != -1)
                {
                    isUseful = (_control.CombatPredictor.Usefullness(unit) & 0b1000_0000_0000_0000_0000_0000) != 0;
                    if (isUseful)
                    {
                        result += 50;
                    }
                }
            }
        }

        if (isUseful)
        {
            result += RosterTables.GetUnitIndexAIPriority(unit.UnitResource.UnitResourceIndex(), _control.Group.Player, relation: _control.Group.IndependentRelation, engine: GetEngine());
        }
        else
        {
            return -1;
        }

        return result;
    }

    // AIGroup.pas:2514
    // GetUnitProductions(i) is the enumerated production. ProductionTime is a field. A time at or
    // below the seed stays -1.
    public int GetCurrentProductionTime() => Math.Max(Productions.Select(static production => production.ProductionTime).DefaultIfEmpty(-1).Max(), val2: -1);

    // AIGroup.pas:2524
    public int GetCompleteProductionTime()
    {
        int result = GetCurrentProductionTime();
        if (result != -1 && _remainingStrength > 0 && ProducedStrength > 0)
        {
            int producedStrength = ProducedStrength;
            result += (int)((double)((double)((double)_remainingStrength / producedStrength) * result) + 0.999);
        }

        return result;
    }

    // AIGroup.pas:2531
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

    // AIGroup.pas:2553
    public bool ExecuteProductions(int groupId)
    {
        bool result = true;
        for (int i = 0, last = Productions.Count - 1; i <= last; i++)
        {
            AIGroupUnitProduction production = Productions.GetUnitProductions(i);
            ProductionControl control = production.ProductionLocation.ProductionControl;
            if (!production.Research)
            {
                int unitResourceIndex = production.Unit.UnitResource.UnitResourceIndex();
                if (control.ExecuteAIProduction(control.UnitProductions.IndexOf(unitResourceIndex), groupId))
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(_control.Group.Player).AIBudget.ProductionExpenseMade(production.Gold, production.GoldUpkeep, production.Mana, production.ManaUpkeep);
                }
                else
                {
                    result = false;
                }
            }
            else
            {
                int unitResourceIndex = production.Unit.UnitResource.UnitResourceIndex();
                if (control.ExecuteAIResearch(control.UnitProductions.IndexOf(unitResourceIndex)))
                {
                    _ = GetEngine().StrategicMap.Players.GetPlayers(_control.Group.Player).AIBudget.ProductionExpenseMade(production.Gold, production.GoldUpkeep, production.Mana, production.ManaUpkeep);
                }
            }
        }

        return result;
    }

    // AIGroup.pas:2581
    public void AddProduction(AIGroupUnitProduction production)
    {
        _ = Productions.AddChild(production);
        _gold += production.Gold;
        _mana += production.Mana;
        _goldUpkeep = GateSwitches.EmulateOriginalBugs ? _gold + production.GoldUpkeep : _goldUpkeep + production.GoldUpkeep;
        _manaUpkeep = GateSwitches.EmulateOriginalBugs ? _mana + production.ManaUpkeep : _manaUpkeep + production.ManaUpkeep;
        for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
        {
            DamageType damageType = (DamageType)damageTypeOrdinal;
            int strength = production.Unit.GetStrength(damageType);
            _remainingStrengths[(int)damageType] -= strength;
        }

        int strengthMax = production.Unit.GetStrengthMax(_damageTypes);
        _remainingStrength -= strengthMax;
        if (Superiority != -1)
        {
            _control.CombatPredictor.AddUnit(production.Unit);
        }

        UpdateCompletion();
    }

    // AIGroup.pas:2599
    public void DeleteProduction(int index)
    {
        if (index >= 0 && index < Productions.Count)
        {
            AIGroupUnitProduction production = Productions.GetUnitProductions(index);
            _gold -= production.Gold;
            _mana -= production.Mana;
            _goldUpkeep -= production.GoldUpkeep;
            _manaUpkeep -= production.ManaUpkeep;
            for (int damageTypeOrdinal = (int)DamageType.Fire; damageTypeOrdinal <= (int)DamageType.NonSpecific; damageTypeOrdinal++)
            {
                DamageType damageType = (DamageType)damageTypeOrdinal;
                int strength = production.Unit.GetStrength(damageType);
                _remainingStrengths[(int)damageType] += strength;
            }

            int strengthMax = production.Unit.GetStrengthMax(_damageTypes);
            _remainingStrength += strengthMax;
            if (Superiority != -1)
            {
                _control.CombatPredictor.DeleteUnit(production.Unit);
            }

            _ = Productions.RemoveChild(production);
            UpdateCompletion();
        }
    }

    // AIGroup.pas:2621
    public void Reset()
    {
        Productions.Clear();
        State = 0;
        _movesMin = 0;
        Superiority = -1;
        // { Original clears the production list twice and leaves the candidate list alone. }
        Productions.Clear();
        _gold = 0;
        _mana = 0;
        _goldUpkeep = 0;
        _manaUpkeep = 0;
        ProduceStrength = 0;
        _damageTypes = AbilityRules.AllDamageTypes & ~DamageTypes.Wall;
        Array.Clear(_produceStrengths);
        if (!GateSwitches.EmulateOriginalBugs)
        {
            Array.Clear(_remainingStrengths);
        }

        _moveTypes = MoveTypes.Walking | MoveTypes.Flying;
        Complete = false;
        Mode = AIGroupProductionControlMode.AutoProduce;
        _multiple = false;
        _groupId = 0;
        _movePointPriority = -5;
        _researchPriority = -500;
        _allowResearch = true;
        _pathStrengthFactor = (float)0.8;
    }

    // AIGroup.pas:2662
    public bool ListProducibleUnits(AIGroupProductionLocation location)
    {
        bool result = false;
        if (location.ProductionControl.Status == ProductionControlStatus.Idle)
        {
            Unit testUnit = new(null) { Holder = CreationHolder() };
            for (int i = 0, last = location.ProductionControl.UnitProductions.Count - 1; i <= last; i++)
            {
                if (location.ProductionControl.UnitProductions.GetItem(i).UnitIndex != -1)
                {
                    AIGroupUnitProduction production;
                    int priority;
                    Unit newUnit;
                    if (location.ProductionControl.UnitProductions.GetItem(i).Researched)
                    {
                        int unitProductionManaUpkeep = location.ProductionControl.UnitProductionManaUpkeep(i);
                        int unitProductionMana = location.ProductionControl.UnitProductionMana(i);
                        int unitProductionGoldUpkeep = location.ProductionControl.UnitProductionGoldUpkeep(i);
                        int unitProductionGold = location.ProductionControl.UnitProductionGold(i);
                        if (GetEngine().StrategicMap.Players.GetPlayers(_control.Group.Player).AIBudget.RequestProductionExpense(unitProductionGold + _gold, goldUpkeep: unitProductionGoldUpkeep + _goldUpkeep, mana: unitProductionMana + _mana, manaUpkeep: unitProductionManaUpkeep + _manaUpkeep))
                        {
                            UnitProduction? unitProduction = location.ProductionControl.UnitProductions.GetItem(i);
                            testUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex));
                            priority = UnitProductionPriority(testUnit);
                            if (priority != -1)
                            {
                                newUnit = new Unit(null) { Holder = CreationHolder() };
                                newUnit.MarkProductionPrototype();
                                UnitProduction? acceptedProduction = location.ProductionControl.UnitProductions.GetItem(i);
                                newUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(acceptedProduction.UnitIndex));
                                production = RefCountedInitialization.Run(
                                    () => new AIGroupUnitProduction(null),
                                    initialize: built =>
                                    {
                                        built.Holder = CreationHolder();
                                        built.SetU(newUnit);
                                        built.Gold = location.ProductionControl.UnitProductionGold(i);
                                        built.Mana = location.ProductionControl.UnitProductionMana(i);
                                        built.GoldUpkeep = location.ProductionControl.UnitProductionGoldUpkeep(i);
                                        built.ManaUpkeep = location.ProductionControl.UnitProductionManaUpkeep(i);
                                        built.SetProductionLocation(location);
                                        built.Priority = (_movePointPriority * location.MovePoints) + priority;
                                        built.Research = false;
                                        built.ProductionTime = location.ProductionControl.UnitProductionTime(i);
                                    });
                                RefCountedInitialization.HandOffAndRelease(production, handOff: () => _ = _producibleUnits!.AddChild(production));
                                result = true;
                            }
                        }
                    }
                    else
                    {
                        if (_allowResearch)
                        {
                            int unitResearchMana = location.ProductionControl.UnitResearchMana(i);
                            int unitResearchGold = location.ProductionControl.UnitResearchGold(i);
                            if (GetEngine().StrategicMap.Players.GetPlayers(_control.Group.Player).AIBudget.RequestProductionExpense(unitResearchGold + _gold, _goldUpkeep, mana: unitResearchMana + _mana, _manaUpkeep))
                            {
                                UnitProduction? unitProduction = location.ProductionControl.UnitProductions.GetItem(i);
                                testUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex));
                                priority = UnitProductionPriority(testUnit);
                                if (priority != -1)
                                {
                                    newUnit = new Unit(null) { Holder = CreationHolder() };
                                    newUnit.MarkProductionPrototype();
                                    UnitProduction? acceptedProduction = location.ProductionControl.UnitProductions.GetItem(i);
                                    newUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(acceptedProduction.UnitIndex));
                                    production = RefCountedInitialization.Run(
                                        () => new AIGroupUnitProduction(null),
                                        initialize: built =>
                                        {
                                            built.Holder = CreationHolder();
                                            built.SetU(newUnit);
                                            built.Gold = location.ProductionControl.UnitResearchGold(i);
                                            built.Mana = location.ProductionControl.UnitResearchMana(i);
                                            built.GoldUpkeep = location.ProductionControl.UnitProductionGoldUpkeep(i);
                                            built.ManaUpkeep = location.ProductionControl.UnitProductionManaUpkeep(i);
                                            built.SetProductionLocation(location);
                                            built.Priority = (_movePointPriority * location.MovePoints) + priority + _researchPriority;
                                            built.Research = true;
                                        });
                                    RefCountedInitialization.HandOffAndRelease(production, handOff: () => _ = _producibleUnits!.AddChild(production));
                                    result = true;
                                }
                            }
                        }
                    }
                }
            }

            testUnit.Dispose();
        }

        return result;
    }

    // AIGroup.pas:2743
    public bool ValidProductionLocation(AIGroupProductionLocation location) => location.PathStrength == 0 || _control.Group.Units.GetStrengthMax(AbilityRules.AllDamageTypes & ~DamageTypes.Wall) >= Round((double)location.PathStrength * _pathStrengthFactor) || _control.Group.GetMovePointsMin() >= location.MovePoints;

    // AIGroup.pas:2761
    public void UpdateProducibleUnits()
    {
        _producibleUnits!.Clear();
        for (int i = 0, last = _control.ProductionLocations.Count - 1; i <= last; i++)
        {
            if (ValidProductionLocation(_control.ProductionLocations.GetProductionLocation(i)))
            {
                _ = ListProducibleUnits(_control.ProductionLocations.GetProductionLocation(i));
            }
        }

        _producibleUnits!.SortChildren<AIGroupUnitProduction>(CompareProducibleUnits);
    }

    private static int CompareProducibleUnits(AIGroupUnitProduction firstProduction, AIGroupUnitProduction secondProduction) => secondProduction.Priority - firstProduction.Priority;

    private static int ProductionCandidateDrawCount(int lastEligibleIndex)
        => GateSwitches.EmulateOriginalBugs ? lastEligibleIndex : lastEligibleIndex + 1;
}

public enum AIGroupProductionControlMode : byte
{
    None = 0, AutoProduce = 1, CompleteProduceOnly = 2
}
