using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 493 (docs/specs/deviations.md section 16). The predictor's stale target scan subtracts the
/// removed row's own combat value. Under the gate's emulation switch it reads the slot at the removed
/// index after the delete, as the original does: the row that slid down into it, or the removed row
/// itself when it was the last one.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PredictorStaleTargetTests
{
    private const int StaleCpuId = 99;

    // Each letter is a row of the cached target list. S is a stale row, whose cpu id no opponent has,
    // and B and C are the two opponents. The digits are the stored combat values. The scan runs from
    // the last row down.
    [Theory]
    [InlineData("S3 B7 C11", false, -3)]
    [InlineData("S3 B7 C11", true, -7)]
    [InlineData("B7 C11 S5", false, -5)]
    [InlineData("B7 C11 S5", true, -5)]
    [InlineData("S3 S5 B7 C11", false, -8)]
    [InlineData("S3 S5 B7 C11", true, -14)]
    [InlineData("B7 C11 S3 S5", false, -8)]
    [InlineData("B7 C11 S3 S5", true, -8)]
    [InlineData("B7 S3 C11 S5", false, -8)]
    [InlineData("B7 S3 C11 S5", true, -16)]
    public void TheStaleScanSubtractsTheRemovedRowOrUnderEmulationTheSlotAfterTheDelete(string rows, bool emulatesOriginalBugs, int expected)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorSetup setup = new();
        CombatPredictorUnit attacker = setup.Attacker;
        CombatPredictorUnit staleUnit = new();
        attacker.Targets = [.. rows.Split(' ').Select(row => row[0] switch
        {
            'B' => Row(setup.FirstOpponent, row: row),
            'C' => Row(setup.SecondOpponent, row: row),
            _ => new PredictorTarget(staleUnit, CombatValue: int.Parse(row[1..], provider: null), CpuId: StaleCpuId, Priority: 0),
        })];

        attacker.UpdateTargets();

        // Every opponent still has its row, so the scan adds nothing and the total is the subtraction.
        Assert.Equal(expected, actual: attacker.CombatValue);
        Assert.Equal(rows.Split(' ').Where(row => row[0] != 'S').Select(row => int.Parse(row[1..], provider: null)), actual: attacker.Targets.Select(target => target.CombatValue));
    }

    // A scan that removes every row leaves an empty list, so the total is reset to 0 and rebuilt from
    // fresh rows for both opponents. The subtracted values are discarded, with the switch off or on.
    // Every removal of the oracle census had this shape.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStaleScanThatRemovesEveryRowRebuildsTheTotal(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorSetup setup = new();
        CombatPredictorUnit attacker = setup.Attacker;
        CombatPredictorUnit staleUnit = new();
        attacker.Targets =
        [
            new PredictorTarget(staleUnit, CombatValue: 3, CpuId: StaleCpuId, Priority: 0),
            new PredictorTarget(staleUnit, CombatValue: 5, CpuId: StaleCpuId + 1, Priority: 0),
        ];

        attacker.UpdateTargets();

        Assert.Equal([setup.SecondOpponent, setup.FirstOpponent], actual: attacker.Targets.Select(target => target.Unit));
        Assert.Equal(attacker.Targets.Sum(target => target.CombatValue), actual: attacker.CombatValue);
    }

    // deviations.md section 89. The corrected wall cache keeps its rows on a repeated update.
    // Emulation stores cpu id 0, so this setup with no opponent 0 removes and rebuilds every row.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWallScanKeepsRowsOrRebuildsThemUnderEmulation(bool emulatesOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using PredictorSetup setup = new();
        CombatPredictorUnit attacker = setup.Attacker;
        Assert.Equal(0, attacker.CpuId);

        attacker.UpdateWallTargets();
        int firstWallCombatValue = attacker.WallCombatValue;
        int firstWork = setup.Work;
        int[] firstRows = [.. attacker.WallTargets!.Select(target => target.CombatValue)];
        attacker.UpdateWallTargets();

        Assert.Equal(2, firstRows.Length);
        Assert.Equal(firstWallCombatValue, actual: attacker.WallCombatValue);
        Assert.Equal(firstRows, actual: attacker.WallTargets!.Select(target => target.CombatValue));
        Assert.Equal(emulatesOriginalBugs ? [0, 0] : [setup.SecondOpponent.CpuId, setup.FirstOpponent.CpuId], attacker.WallTargets!.Select(target => target.CpuId));
        Assert.Equal(emulatesOriginalBugs ? firstWork * 2 : firstWork, setup.Work);
    }

    private static PredictorTarget Row(CombatPredictorUnit unit, string row)
        => new(unit, CombatValue: int.Parse(row[1..], provider: null), CpuId: unit.CpuId, Priority: 0);

    private sealed class PredictorSetup : IDisposable
    {
        private readonly StrategicMap _map = new(null, holder: EngineFixture.Engine);
        private readonly IDisposable _mapScope;
        private readonly CombatPredictor _predictor;

        public PredictorSetup()
        {
            _mapScope = EngineFixture.UseMap(_map);
            _predictor = new CombatPredictor(_map);
            Attacker = _predictor.AddUnit(FixedTroop.Create(hitPoints: 10), side: 0, behindWall: 0)!;
            FirstOpponent = _predictor.AddUnit(FixedTroop.Create(hitPoints: 6), side: 1, behindWall: 0)!;
            SecondOpponent = _predictor.AddUnit(FixedTroop.Create(hitPoints: 8), side: 1, behindWall: 0)!;
        }

        public CombatPredictorUnit Attacker { get; }

        public CombatPredictorUnit FirstOpponent { get; }

        public CombatPredictorUnit SecondOpponent { get; }

        public int Work => _predictor.Work;

        public void Dispose()
        {
            _predictor.Dispose();
            _mapScope.Dispose();
            _map.Dispose();
        }
    }

    private sealed class FixedTroop(CustomNode? owner) : Troop(owner)
    {
        private int HitPointsValue { get; init; }

        public override int GetHitPoints() => HitPointsValue;

        public override int GetHits() => HitPointsValue;

        public override int GetAttack() => 5;

        internal static FixedTroop Create(int hitPoints) => new(null) { Holder = EngineFixture.Engine, HitPointsValue = hitPoints };
    }
}
