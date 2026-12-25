using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using FailingUnit = Aow.Game.Tests.ArmyLock685Tests.FailingUnit;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 685, docs/specs/deviations.md section 260: a unit that fails on its way from one army to another one is in
/// one of the two, and a split that fails gives its units back.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class UnitMove685Tests
{
    [Fact]
    public void AUnitThatFailsBetweenTwoArmiesIsInOneOfThem()
    {
        int failureCount = 0;
        bool isFailed;
        do
        {
            using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
            (Army source, Unit first) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
            (Army target, _) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player1);
            FailingUnit unit = Join(world, army: source, resourceOf: first);
            unit.QuestionsBeforeFailure = failureCount;

            Exception? error = Record.Exception(() => target.AddUnit(unit));

            isFailed = unit.QuestionsBeforeFailure is null;
            unit.QuestionsBeforeFailure = null;
            string place = $"question {failureCount}";
            Assert.True(isFailed == (error is InvalidOperationException { Message: FailingUnit.Failure }), userMessage: $"{place}: {error}");
            Assert.True(new[] { source, target }.Count(army => army.Units.Contains(unit)) == 1, userMessage: $"{place}, owner {unit.Owner?.GetType().Name ?? "none"}, failed {isFailed}");
            Assert.True(unit.Owner is Army owner && owner.Units.Contains(unit), userMessage: place);
            Assert.True(isFailed || unit.Owner == target, userMessage: place);
            Assert.True(source.UpdateCount == 0 && target.UpdateCount == 0, userMessage: place);
            failureCount += isFailed ? 1 : 0;
        }
        while (isFailed);

        Assert.InRange(failureCount, low: 2, high: 200);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASplitThatFailsGivesItsUnitsBack(bool isFailingAgain)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        (Army source, Unit first) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        FailingUnit unit = Join(world, army: source, resourceOf: first);
        Unit second = Join(world, army: source, resourceOf: first);
        ArmyHexSprite split = new(null) { Holder = EngineFixture.Engine };
        split.Army.SetPlayer(PlayerId.Player1);
        Assert.True(split.Army.AddUnit(unit));
        Assert.True(split.Army.AddUnit(second));
        unit.IsFailing = isFailingAgain;

        split.GiveUnitsBack(source);

        unit.IsFailing = false;
        Assert.Equal(3, source.Units.Count);
        Assert.All(new Troop[] { first, unit, second }, troop => Assert.Same(source, troop.Owner));
        Assert.Equal(0, source.UpdateCount);
        Assert.Null(split.ArmyOrNull);
    }

    private static FailingUnit Join(NetworkWorld world, Army army, Unit resourceOf)
    {
        FailingUnit unit = new() { Holder = EngineFixture.Engine, UnitResource = resourceOf.UnitResource, Player = army.Player, UnitId = 9_000 + army.Units.Count, MoraleValue = 50 };
        world.Join(army, troop: unit);
        return unit;
    }
}
