#nullable disable warnings
// Translated from AoWE.pas.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Collections;

using Aow.Game.Magic.Abilities;
using Aow.Game.World.Terrain;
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

    private CombatPredictor _predictor;

    public int InitialHitPoints { get; private set; }
    public int Side { get; private set; }

    private CombatPredictorSide _opponents;

    public int Enabled { get; set; }
    public int BehindWall { get; set; }
    public QuadItemList<CombatPredictorUnit>? Targets { get; set; }
    public int CombatValue { get; private set; }
    public QuadItemList<CombatPredictorUnit>? WallTargets { get; private set; }
    public int WallCombatValue { get; private set; }

    private int _targetsInvalid;
    private int _wallTargetsInvalid;

    public QuadItemList<CombatPredictorUnit> RoundTargets { get; }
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
        object? objectValue = Targets;
        if (objectValue is not null)
        {
            (objectValue as IDisposable)?.Dispose();
            Targets = null;
        }

        objectValue = WallTargets;
        if (objectValue is not null)
        {
            (objectValue as IDisposable)?.Dispose();
            WallTargets = null;
        }

        Troop? u = Troop;
        if (u is not null)
        {
            if (u.IsScopeTemporary)
            {
                Debug.Assert(!u.IsDisposed, message: "A predictor slot still points at a discarded scope troop.");
            }
            else if (u.IsDisposed)
            {
                // Retired in-play troop already disposed when it left play.
            }
            else if (u.IsProductionPrototype)
            {
                u.ProductionPredictorDetached();
            }
            else if (u.IsPredictorOwned)
            {
                u.Dispose();
            }
            else
            {
                _ = u.Release();
            }

            Troop = null;
        }
    }

    // CombatPredictor.pas:36
    public void SetEnabled(int value)
    {
        if (value != Enabled)
        {
            Enabled = value;
            _predictor.Invalid = 1;
        }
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

        int j;
        for (int i = Targets.Count - 1; i >= 0; i--)
        {
            j = _opponents.IndexOfCpuId(Targets.List[i].Third);
            if (j == -1)
            {
                Targets.Delete(i);
                // { Original reads the shifted entry after deletion. }
                CombatValue -= Targets.List[i].Second;
            }
        }

        int v;
        CombatPredictorUnit? u;
        if (Targets.Count != 0)
        {
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                u = _opponents.GetUnits(i);
                if (u.Troop is null || u.Troop.IsDisposed)
                {
                    Debug.Assert(u.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateTargets.");
                    continue;
                }

                if (u.Troop.IsRetired)
                {
                    continue;
                }

                j = Targets.IndexOfItemC(u.CpuId);
                if (j == -1)
                {
                    _predictor.Work += 1;
                    v = Troop.GetCombatValue(u.Troop, mode: 0);
                    if (v < 0)
                    {
                        v = 0;
                    }

                    _ = Targets.AddABCD(u, v, C: u.CpuId, D: 0);
                    CombatValue += v;
                }
            }
        }
        else
        {
            CombatValue = 0;
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                _predictor.Work += 1;
                u = _opponents.List[i];
                if (u.Troop is null || u.Troop.IsDisposed)
                {
                    Debug.Assert(u.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateTargets.");
                    continue;
                }

                if (u.Troop.IsRetired)
                {
                    continue;
                }

                v = Troop.GetCombatValue(u.Troop, mode: 0);
                if (v < 0)
                {
                    v = 0;
                }

                _ = Targets.AddABCD(u, v, C: u.CpuId, D: 0);
                CombatValue += v;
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
            : CityWall.CanCross(Troop, terrain: _predictor.WallTerrain);

        int j;
        for (int i = WallTargets.Count - 1; i >= 0; i--)
        {
            j = _opponents.IndexOfCpuId(WallTargets.List[i].Third);
            if (j == -1)
            {
                WallTargets.Delete(i);
                // { Original reads the shifted entry after deletion. }
                WallCombatValue -= WallTargets.List[i].Second;
            }
        }

        int v;
        CombatPredictorUnit? u;
        int mode;
        if (WallTargets.Count != 0)
        {
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                u = _opponents.List[i];
                if (u.Troop is null || u.Troop.IsDisposed)
                {
                    Debug.Assert(u.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateWallTargets.");
                    continue;
                }

                if (u.Troop.IsRetired)
                {
                    continue;
                }

                j = WallTargets.IndexOfItemC(u.CpuId);
                if (j == -1)
                {
                    mode = !passing ? BehindWall != 0 ? u.BehindWall == 0 ? 1 : 0 : u.BehindWall != 0 ? 2 : 0 : 0;

                    _predictor.Work += 1;
                    v = Troop.GetCombatValue(u.Troop, mode);
                    if (v < 0)
                    {
                        v = 0;
                    }

                    _ = WallTargets.AddABCD(u, v, C: 0, D: 0);
                    WallCombatValue += v;
                }
            }
        }
        else
        {
            WallCombatValue = 0;
            for (int i = _opponents.Count - 1; i >= 0; i--)
            {
                u = _opponents.List[i];
                if (u.Troop is null || u.Troop.IsDisposed)
                {
                    Debug.Assert(u.Troop is null, message: "CombatPredictor timing gate broke: cached opponent troop was disposed before UpdateWallTargets.");
                    continue;
                }

                if (u.Troop.IsRetired)
                {
                    continue;
                }

                mode = !passing ? BehindWall != 0 ? u.BehindWall == 0 ? 1 : 0 : u.BehindWall != 0 ? 2 : 0 : 0;

                _predictor.Work += 1;
                v = Troop.GetCombatValue(u.Troop, mode);
                if (v < 0)
                {
                    v = 0;
                }

                // { Original initializes both C and D to zero in the wall cache. }
                _ = WallTargets.AddABCD(u, v, C: 0, D: 0);
                WallCombatValue += v;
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

                RoundTargets.Assign(WallTargets);
            }
            else
            {
                if (_targetsInvalid != 0)
                {
                    UpdateTargets();
                }

                RoundTargets.Assign(Targets);
            }

            for (int i = RoundTargets.Count - 1; i >= 0; i--)
            {
                // { Read the round list directly. }
                CombatPredictorUnit u = RoundTargets.List[i].First;
                if (u.Enabled != 0)
                {
                    int v = RoundTargets.List[i].Second;
                    if (v > 0)
                    {
                        u.IncomingCombatValue += v;
                        CombatValueTotal += v;
                    }
                    else
                    {
                        u._ineffectiveAttackers += 1;
                        RoundTargets.Delete(i);
                    }
                }
                else
                {
                    RoundTargets.Delete(i);
                }
            }
        }
    }

    // CombatPredictor.pas:201
    public void UpdateRoundTargetPriority() => _targetPriority = Enabled != 0 ? RoundTargets.Sum(static entry => entry.First._ineffectiveAttackers) : 0;

    // CombatPredictor.pas:213
    private static int CompareRoundTargets(in QuadItem<CombatPredictorUnit> item1, in QuadItem<CombatPredictorUnit> item2) => item1.Fourth - item2.Fourth;

    // CombatPredictor.pas:216
    public void SortRoundTargets()
    {
        for (int i = RoundTargets.Count - 1; i >= 0; i--)
        {
            CombatPredictorUnit u = RoundTargets.List[i].First;
            int v = RoundTargets.List[i].Second;
            int priority = u.CombatValueTotal != 0 ? (v * 100 * 1_000 / u.IncomingCombatValue) + (u._targetPriority * 100) + v : 0;

            RoundTargets.List[i].Fourth = priority;
        }

        RoundTargets.Sort(CompareRoundTargets);
    }

    // CombatPredictor.pas:231
    public bool ExecuteRound()
    {
        int i = RoundTargets.Count;
        bool result = false;
        if (i != 0)
        {
            _combatRounds += 1;
        }

        while (i != 0 && !result)
        {
            i -= 1;
            CombatPredictorUnit u = RoundTargets.List[i].First;
            if (u.HitPoints > 0)
            {
                u.HitPoints -= RoundTargets.List[i].Second;
                result = true;
            }
            else
            {
                RoundTargets.Delete(i);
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
