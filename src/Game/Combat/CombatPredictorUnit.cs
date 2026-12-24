// Translated from AoWE.pas.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Collections;

using Aow.Game.Magic.Abilities;
using Aow.Game.World.Terrain;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Combat;

// { Interface declaration run owned by P3. }
// Troop. CpuId. Predictor. InitialHitPoints. Side. Opponents. Enabled. BehindWall.
// Targets. CombatValue. WallTargets. WallCombatValue. cache flags. RoundTargets.
// CombatValueTotal. CombatRounds. IncomingCombatValue. IneffectiveAttackers.
// TargetPriority. HitPoints. Status
public sealed partial class CombatPredictorUnit : IDisposable
{
    // CombatPredictor.pas:1
    public CombatPredictorUnit() => RoundTargets = [];

    public Troop? Troop { get; private set; }
    public int CpuId { get; set; }

    // Setup sets it right after construction.
    private CombatPredictor _predictor = null!;

    public int InitialHitPoints { get; private set; }
    public int Side { get; private set; }

    // Setup sets it right after construction.
    private CombatPredictorSide _opponents = null!;

    public int Enabled { get; set; }
    public int BehindWall { get; set; }
    public List<PredictorTarget>? Targets { get; set; }
    public int CombatValue { get; private set; }
    public List<PredictorTarget>? WallTargets { get; private set; }
    public int WallCombatValue { get; private set; }

    private int _targetsInvalid;
    private int _wallTargetsInvalid;

    public List<PredictorTarget> RoundTargets { get; }
    public int CombatValueTotal { get; private set; }

    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private int _combatRounds;

    public int IncomingCombatValue { get; private set; }

    private int _ineffectiveAttackers;
    private int _targetPriority;

    public int HitPoints { get; set; }
    public CombatPredictorUnitStatuses Status { get; private set; }

    // CombatPredictor.pas:4
    public void Dispose()
    {
        Targets = null;
        WallTargets = null;

        Troop? troop = Troop;
        if (troop is not null)
        {
            if (troop.IsScopeTemporary)
            {
                Debug.Assert(!troop.IsDisposed, message: "A predictor slot still points at a discarded scope troop.");
            }
            else if (troop.IsDisposed || troop.IsRetired)
            {
                // Shape (a). The troop left play on its own. The slot only drops the reference.
            }
            else if (troop.IsProductionPrototype)
            {
                troop.ProductionPredictorDetached();
            }
            else if (troop.IsPredictorOwned)
            {
                troop.Dispose();
            }

            Troop = null;
        }
    }

    // CombatPredictor.pas:36
    public void SetEnabled(int enabled)
    {
        if (enabled != Enabled)
        {
            Enabled = enabled;
            _predictor.Invalid = 1;
        }
    }

    // Issue 493 (docs/specs/deviations.md section 16). Removes the stale row at the index and returns
    // the combat value the total loses, the removed row's own value. The original reads the slot at the
    // index after the delete (CombatPredictor.pas 54 to 56 and 99 to 101): the row that slid down into
    // it, or the removed row itself when it was the last one, because TQuadItemList.Delete leaves the
    // vacated slot as it was. The gate's emulation keeps that read.
    private static int RemoveStaleTarget(List<PredictorTarget> targets, int index)
    {
        int removedValue = targets[index].CombatValue;
        targets.RemoveAt(index);
        return GateSwitches.EmulateOriginalBugs && index < targets.Count ? targets[index].CombatValue : removedValue;
    }

    // CombatPredictor.pas:45
    public void UpdateTargets()
    {
        Targets ??= [];
        if (Troop is null || Troop.IsDisposed)
        {
            Debug.Assert(Troop is null, message: "CombatPredictor timing gate broke: cached troop was disposed before UpdateTargets.");
            Targets.Clear();
            CombatValue = 0;
            _targetsInvalid = 0;
            return;
        }

        if (Troop.IsRetired)
        {
            Targets.Clear();
            CombatValue = 0;
            _targetsInvalid = 0;
            return;
        }

        int targetIndex;
        for (int i = Targets.Count - 1; i >= 0; i--)
        {
            targetIndex = _opponents.IndexOfCpuId(Targets[i].CpuId);
            if (targetIndex == -1)
            {
                CombatValue -= RemoveStaleTarget(Targets, index: i);
            }
        }

        int combatValue;
        CombatPredictorUnit opponent;
        if (Targets.Count != 0)
        {
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                opponent = _opponents.GetUnits(i);
                if (opponent.Troop is null || opponent.Troop.IsDisposed)
                {
                    Debug.Assert(opponent.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateTargets.");
                    continue;
                }

                if (opponent.Troop.IsRetired)
                {
                    continue;
                }

                targetIndex = Targets.FindIndex(opponent.CpuId, match: static (cpuId, target) => target.CpuId == cpuId);
                if (targetIndex == -1)
                {
                    _predictor.Work += 1;
                    combatValue = Troop.GetCombatValue(opponent.Troop, mode: 0);
                    if (combatValue < 0)
                    {
                        combatValue = 0;
                    }

                    Targets.Add(new PredictorTarget(opponent, CombatValue: combatValue, CpuId: opponent.CpuId, Priority: 0));
                    CombatValue += combatValue;
                }
            }
        }
        else
        {
            CombatValue = 0;
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                _predictor.Work += 1;
                opponent = _opponents.List[i]!;
                if (opponent.Troop is null || opponent.Troop.IsDisposed)
                {
                    Debug.Assert(opponent.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateTargets.");
                    continue;
                }

                if (opponent.Troop.IsRetired)
                {
                    continue;
                }

                combatValue = Troop.GetCombatValue(opponent.Troop, mode: 0);
                if (combatValue < 0)
                {
                    combatValue = 0;
                }

                Targets.Add(new PredictorTarget(opponent, CombatValue: combatValue, CpuId: opponent.CpuId, Priority: 0));
                CombatValue += combatValue;
            }
        }

        _targetsInvalid = 0;
    }

    // CombatPredictor.pas:89
    public void UpdateWallTargets()
    {
        WallTargets ??= [];
        if (Troop is null || Troop.IsDisposed)
        {
            Debug.Assert(Troop is null, message: "CombatPredictor timing gate broke: cached troop was disposed before UpdateWallTargets.");
            WallTargets.Clear();
            WallCombatValue = 0;
            _wallTargetsInvalid = 0;
            return;
        }

        if (Troop.IsRetired)
        {
            WallTargets.Clear();
            WallCombatValue = 0;
            _wallTargetsInvalid = 0;
            return;
        }

        // Issue 409 (docs/specs/deviations.md section 8): the port takes the tactical reading that
        // CombatPredictor.CanPassWall takes. The gate's emulation keeps the original's wall passing.
        bool passing = GateSwitches.EmulateOriginalBugs
            ? Troop.GetWallCombatFeatures().Contains(WallCombatFeatures.WallPassing)
            : CityWall.CanCross(Troop, terrainNumber: _predictor.WallTerrain);

        int targetIndex;
        for (int i = WallTargets.Count - 1; i >= 0; i--)
        {
            targetIndex = _opponents.IndexOfCpuId(WallTargets[i].CpuId);
            if (targetIndex == -1)
            {
                WallCombatValue -= RemoveStaleTarget(WallTargets, index: i);
            }
        }

        int combatValue;
        CombatPredictorUnit opponent;
        int mode;
        if (WallTargets.Count != 0)
        {
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                opponent = _opponents.List[i]!;
                if (opponent.Troop is null || opponent.Troop.IsDisposed)
                {
                    Debug.Assert(opponent.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateWallTargets.");
                    continue;
                }

                if (opponent.Troop.IsRetired)
                {
                    continue;
                }

                targetIndex = WallTargets.FindIndex(opponent.CpuId, match: static (cpuId, target) => target.CpuId == cpuId);
                if (targetIndex == -1)
                {
                    mode = !passing ? BehindWall != 0 ? opponent.BehindWall == 0 ? 1 : 0 : opponent.BehindWall != 0 ? 2 : 0 : 0;

                    _predictor.Work += 1;
                    combatValue = Troop.GetCombatValue(opponent.Troop, mode);
                    if (combatValue < 0)
                    {
                        combatValue = 0;
                    }

                    // deviations.md section 89. The original stores cpu id 0 in every wall row.
                    WallTargets.Add(new PredictorTarget(opponent, CombatValue: combatValue, CpuId: GateSwitches.EmulateOriginalBugs ? 0 : opponent.CpuId, Priority: 0));
                    WallCombatValue += combatValue;
                }
            }
        }
        else
        {
            WallCombatValue = 0;
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                opponent = _opponents.List[i]!;
                if (opponent.Troop is null || opponent.Troop.IsDisposed)
                {
                    Debug.Assert(opponent.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateWallTargets.");
                    continue;
                }

                if (opponent.Troop.IsRetired)
                {
                    continue;
                }

                mode = !passing ? BehindWall != 0 ? opponent.BehindWall == 0 ? 1 : 0 : opponent.BehindWall != 0 ? 2 : 0 : 0;

                _predictor.Work += 1;
                combatValue = Troop.GetCombatValue(opponent.Troop, mode);
                if (combatValue < 0)
                {
                    combatValue = 0;
                }

                // deviations.md section 89. The original stores cpu id 0 in every wall row.
                WallTargets.Add(new PredictorTarget(opponent, CombatValue: combatValue, CpuId: GateSwitches.EmulateOriginalBugs ? 0 : opponent.CpuId, Priority: 0));
                WallCombatValue += combatValue;
            }
        }

        _wallTargetsInvalid = 0;
    }

    // CombatPredictor.pas:145
    public void InvalidateTargets()
    {
        _targetsInvalid = 1;
        _wallTargetsInvalid = 1;
    }

    // CombatPredictor.pas:148
    public void ResetCombat()
    {
        HitPoints = InitialHitPoints;
        _combatRounds = 0;
        Status = CombatPredictorUnitStatuses.None;
    }

    // CombatPredictor.pas:155
    public void ResetRoundTargets()
    {
        RoundTargets.Clear();
        CombatValueTotal = 0;
        IncomingCombatValue = 0;
        _ineffectiveAttackers = 0;
    }

    // CombatPredictor.pas:163
    public void SetupRoundTargets(int wallStanding)
    {
        if (Enabled != 0)
        {
            if (wallStanding != 0)
            {
                if (_wallTargetsInvalid != 0)
                {
                    UpdateWallTargets();
                }

                RoundTargets.Clear();
                // Setup marks the targets invalid, so the first round made the list.
                RoundTargets.AddRange(WallTargets!);
            }
            else
            {
                if (_targetsInvalid != 0)
                {
                    UpdateTargets();
                }

                RoundTargets.Clear();
                // Setup marks the targets invalid, so the first round made the list.
                RoundTargets.AddRange(Targets!);
            }

            for (int i = RoundTargets.Count - 1; i >= 0; i--)
            {
                PredictorTarget roundTarget = RoundTargets[i];
                CombatPredictorUnit targetUnit = roundTarget.Unit;
                if (targetUnit.Enabled != 0)
                {
                    int combatValue = roundTarget.CombatValue;
                    if (combatValue > 0)
                    {
                        targetUnit.IncomingCombatValue += combatValue;
                        CombatValueTotal += combatValue;
                    }
                    else
                    {
                        targetUnit._ineffectiveAttackers += 1;
                        RoundTargets.RemoveAt(i);
                    }
                }
                else
                {
                    RoundTargets.RemoveAt(i);
                }
            }
        }
    }

    // CombatPredictor.pas:201
    public void UpdateRoundTargetPriority() => _targetPriority = Enabled != 0 ? RoundTargets.Sum(static target => target.Unit._ineffectiveAttackers) : 0;

    // CombatPredictor.pas:216
    public void SortRoundTargets()
    {
        for (int i = RoundTargets.Count - 1; i >= 0; i--)
        {
            PredictorTarget roundTarget = RoundTargets[i];
            CombatPredictorUnit targetUnit = roundTarget.Unit;
            int combatValue = roundTarget.CombatValue;
            int priority = targetUnit.CombatValueTotal != 0 ? (combatValue * 100 * 1_000 / targetUnit.IncomingCombatValue) + (targetUnit._targetPriority * 100) + combatValue : 0;
            RoundTargets[i] = roundTarget with { Priority = priority };
        }

        RoundTargets.SortDelphiAscending(key: static target => target.Priority);
    }

    // CombatPredictor.pas:231
    public bool ExecuteRound()
    {
        int index = RoundTargets.Count;
        bool result = false;
        if (index != 0)
        {
            _combatRounds += 1;
        }

        while (index != 0 && !result)
        {
            index -= 1;
            PredictorTarget roundTarget = RoundTargets[index];
            CombatPredictorUnit targetUnit = roundTarget.Unit;
            if (targetUnit.HitPoints > 0)
            {
                targetUnit.HitPoints -= roundTarget.CombatValue;
                result = true;
            }
            else
            {
                RoundTargets.RemoveAt(index);
            }
        }

        return result;
    }

    // CombatPredictor.pas:250
    public void FinishCombat()
    {
        if (HitPoints <= 0)
        {
            Status |= CombatPredictorUnitStatuses.Destroyed;
        }
    }
}

// Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
public readonly record struct PredictorTarget(CombatPredictorUnit Unit, int CombatValue, int CpuId, int Priority)
{
    public bool Equals(PredictorTarget other)
        => throw new NotSupportedException("PredictorTarget does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("PredictorTarget does not support identity hashing on the game thread (issue 417).");
}
