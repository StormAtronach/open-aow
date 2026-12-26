// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

using Aow.Rtl.Host;

namespace Aow.Game.Units;

// NextUnitId. UnitTable. Units
public sealed class UnitControl(CustomNode? owner) : EngineObject(owner)
{

    private const int HighestUnitId = 268_435_455;

    // The next id that no unit had. The original reads it as the first id to try, and so do the
    // files that it wrote (deviations.md section 276).
    private int _nextUnitId = 1;

    // The stored registration order of a load. ApplyStoredLoad writes it after activation.
    private int[]? _pendingUnitOrder;

    public Dictionary<int, Troop> UnitTable { get; internal set; } = [];
    public List<Troop> Units { get; } = [];

    // Unit.PAS:8
    public override void Dispose()
    {
        Units.Clear();
        base.Dispose();
    }

    // Unit.PAS:14
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        _nextUnitId = persister.Int32("NextUnitId", value: _nextUnitId);
        if (_nextUnitId <= 0)
        {
            _nextUnitId = 1;
        }

        int[] unitIds = new int[Units.Count];
        for (int index = 0; index < unitIds.Length; index++)
        {
            unitIds[index] = Units[index].UnitId;
        }

        _pendingUnitOrder = persister.PortIdList("UnitOrder", liveIds: unitIds);
    }

    /// <summary>Moves the stored unit ids to the front. An absent list leaves the live order.</summary>
    internal void ApplyStoredLoad()
    {
        int[]? order = _pendingUnitOrder;
        _pendingUnitOrder = null;
        if (order is null)
        {
            return;
        }

        StoredOrder.MoveToFront(
            count: Units.Count,
            idAt: index => Units[index].UnitId,
            move: MoveUnit,
            storedIds: order);
    }

    /// <summary>Stages a stored unit order for a reorder test.</summary>
    internal void StageStoredLoad(int[] unitOrder) => _pendingUnitOrder = unitOrder;

    private void MoveUnit(int current, int target)
    {
        Troop troop = Units[current];
        Units.RemoveAt(current);
        Units.Insert(index: target, item: troop);
    }

    // Unit.PAS:20
    public int GetCount() => Units.Count;

    // Unit.PAS:24
    public void TriggerUnitsChanged()
    {
        for (int i = Units.Count - 1; i >= 0; i--)
        {
            Troop troop = Units[i];
            int offensiveBefore = troop.MaxOffensiveStrength;
            int defensiveBefore = troop.DefensiveStrength;
            troop.Changed();
            if (FindEngine()?.Hooks.LoadProbe is { } probe)
            {
                probe($"unit-changed id={troop.UnitId} before={offensiveBefore},{defensiveBefore} after={troop.MaxOffensiveStrength},{troop.DefensiveStrength} stats={troop.GetDefense()},{troop.GetResistance()},{troop.GetHitPoints()},{troop.GetDamage()} activated={troop.UnitStatus.Contains(UnitStatuses.Activated)}");
            }
        }
    }

    public void RefreshStrengthCaches()
    {
        for (int index = Units.Count - 1; index >= 0; index--)
        {
            Units[index].RefreshStrengthCache();
        }
    }

    // Unit.PAS:31
    public Troop this[int index] => Units[index];

    // Unit.PAS:35
    public Troop? FindUnit(int id) => UnitTable.TryGetValue(id, out Troop? found) ? found : null;

    /// <summary>
    /// The unit with this id that a player can still act with, or null. <see cref="Troop.HasLeftGame"/> says when a
    /// unit is gone. A dead hero keeps its id.
    /// </summary>
    public Troop? FindUnitInPlay(int id) => FindUnit(id) is { HasLeftGame: false } troop ? troop : null;

    /// <inheritdoc cref="FindUnitInPlay(int)"/>
    public T? FindUnitInPlay<T>(int id) where T : Troop => FindUnitInPlay(id) as T;

    // Null when the id is missing or the stored unit is not a T.
    public T? FindUnit<T>(int id) where T : Troop
        => UnitTable.TryGetValue(id, out Troop? found) && found is T typed ? typed : null;

    // Unit.PAS:39
    public int GetFreeId()
    {
        while (UnitTable.ContainsKey(_nextUnitId))
        {
            _nextUnitId = After(_nextUnitId);
        }

        int unitId = _nextUnitId;
        if (!GateSwitches.EmulateOriginalBugs)
        {
            _nextUnitId = After(unitId);
        }

        return unitId;
    }

    private static int After(int unitId) => unitId < HighestUnitId ? unitId + 1 : 1;

    // A counter of the original can stand at or below the id of a unit that is loaded. When that
    // unit dies, its id is not given again.
    private void StepPast(int unitId)
    {
        if (unitId >= _nextUnitId && !GateSwitches.EmulateOriginalBugs)
        {
            _nextUnitId = After(unitId);
        }
    }

    // Unit.PAS:48
    public void RegisterUnit(Troop troop)
    {
        if (!troop.UnitStatus.Contains(UnitStatuses.Registered))
        {
            if (troop.UnitId == -1)
            {
                troop.UnitId = GetFreeId();
                troop.UnitStatus |= UnitStatuses.Registered;
                HashTables.Add(UnitTable, key: troop.UnitId, value: troop);
                Units.Add(troop);
            }
            else
            {
                Troop? existingUnit = UnitTable.TryGetValue(troop.UnitId, out Troop? found) ? found : null;
                if (existingUnit != troop)
                {
                    Units.Add(troop);
                    troop.UnitStatus |= UnitStatuses.Registered;
                    if (existingUnit is null)
                    {
                        HashTables.Add(UnitTable, key: troop.UnitId, value: troop);
                        StepPast(troop.UnitId);
                    }
                    else
                    {
                        if (GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
                        {
                            troop.UnitId = GetFreeId();
                            HashTables.Add(UnitTable, key: troop.UnitId, value: troop);
                        }
                        else
                        {
                            try
                            {
                                throw new InvalidOperationException("UnitID Failure");
                            }
                            catch
                            {
                                troop.UnitId = GetFreeId();
                                HashTables.Add(UnitTable, key: troop.UnitId, value: troop);
                            }
                        }
                    }
                }
            }
        }
    }

    // Unit.PAS:86
    public void UnregisterUnit(Troop troop)
    {
        if (troop.UnitStatus.Contains(UnitStatuses.Registered))
        {
            troop.UnitStatus &= ~UnitStatuses.Registered;
            if (UnitTable.TryGetValue(troop.UnitId, out Troop? stored) && stored == troop)
            {
                _ = UnitTable.Remove(troop.UnitId);
            }

            _ = Units.Remove(troop);
        }
    }
}
