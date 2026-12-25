using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Movement;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 685, docs/specs/deviations.md section 261: an army whose unit fails in an update or at the start of a turn gives
/// its update lock back. An army that keeps the lock never updates again, so its sprite, its view and its upkeep stay
/// as they are, and it stays on the map when its last unit has left.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class ArmyLock685Tests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnArmyWhoseUnitFailsUpdatesAgain(bool isStartOfTurn)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        (Army army, Unit first) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        FailingUnit unit = new() { Holder = EngineFixture.Engine, UnitResource = first.UnitResource, Player = PlayerId.Player1, UnitId = 9_000, MoraleValue = 50 };
        world.Join(army, troop: unit);
        unit.IsFailing = true;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
        {
            if (isStartOfTurn)
            {
                ITurnCycle.WalkStartTurnBelow(world.Map, player: PlayerId.Player1);
            }
            else
            {
                army.Update();
            }
        });

        Assert.Equal(FailingUnit.Failure, error.Message);
        Assert.Equal(0, army.UpdateCount);
        unit.IsFailing = false;
        int updateCount = 0;
        army.SetUpdateHandler(_ => updateCount++);
        army.Update();
        Assert.Equal(1, updateCount);
        army.SetUpdateHandler(null);
    }

    // One of two units deserts and fails once, at each question in turn. It stands in one army on the map or in none,
    // the other unit stays, and both armies update again.
    [Fact]
    public void AnArmyOfDesertersThatFailsGivesTheLockBack()
    {
        int failureCount = 0;
        int from = 0;
        while (true)
        {
            using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
            (Army army, Unit first) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
            FailingUnit unit = new() { Holder = EngineFixture.Engine, UnitResource = first.UnitResource, Player = PlayerId.Player1, UnitId = 9_000, MoraleValue = 50 };
            world.Join(army, troop: unit);
            int selection = 1 << army.Units.FindIndex(troop => troop == unit);
            using ArmyHSList armies = new(null) { Holder = EngineFixture.Engine };
            unit.QuestionsBeforeFailure = from;
            bool isThrown = false;
            try
            {
                army.MakeIndependent(selection, armies);
            }
            catch (InvalidOperationException error) when (error.Message == FailingUnit.Failure)
            {
                isThrown = true;
            }

            bool isFailed = unit.QuestionsBeforeFailure is null;
            unit.QuestionsBeforeFailure = null;
            string place = $"question {from}";
            Assert.True(army.UpdateCount == 0, userMessage: place);
            Assert.True(first.Owner == army, userMessage: place);
            Assert.True(!isThrown || unit.Owner == army, userMessage: place);
            Assert.True(unit.Owner is not Army { UpdateCount: not 0 }, userMessage: place);
            for (int i = 0; i < armies.GetCount(); i++)
            {
                Assert.True(armies[i].Army is { UpdateCount: 0, Units.Count: 1 } deserters && deserters.Player == PlayerId.Independent, userMessage: place);
                Assert.True(unit.Owner == armies[i].Army, userMessage: place);
            }

            if (!isFailed)
            {
                Assert.Equal(1, armies.GetCount());
                break;
            }

            failureCount++;
            from++;
        }

        Assert.InRange(failureCount, low: 5, high: 500);
    }

    // A game of an older version can have an army with such a lock. The lock is not in the save, so the loaded army
    // has none.
    [InstalledManifestFact(playedSave: true)]
    public void ASaveAndALoadGiveTheLockBack()
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical: false);
        board.Prepare([board.NewUnit("Human Swordsman"), board.NewUnit("Human Archer")], defenders: [board.NewUnit("Human Archer")]);
        Assert.Single(board.ArmiesOn(board.From)).Army.LockChanged();

        board.SaveAndLoad();

        ArmyHexSprite loaded = Assert.Single(board.ArmiesOn(board.From));
        Assert.Equal((2, 0), (loaded.Army.Units.Count, loaded.Army.UpdateCount));
        loaded.Army.Kill(255);
        Assert.Empty(board.ArmiesOn(board.From));
    }

    internal sealed class FailingUnit() : Unit(null)
    {
        internal const string Failure = "The unit fails.";

        internal bool IsFailing { get; set; }

        // The unit answers this many questions and fails once at the next one. Null never fails.
        internal int? QuestionsBeforeFailure { get; set; }

        public override int GetAbilityLevel(AbilityId abilityId)
        {
            Ask();
            return IsFailing ? throw new InvalidOperationException(Failure) : 0;
        }

        public override void StartTurnAfterChildren(PlayerId? player)
        {
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 16;

        public override int GetHits() => 16;

        public override MoveTypes GetMoveTypes()
        {
            Ask();
            return MoveTypes.Walking;
        }

        public override int GetRace()
        {
            Ask();
            return -1;
        }

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 50;

        private void Ask()
        {
            if (QuestionsBeforeFailure == 0)
            {
                QuestionsBeforeFailure = null;
                throw new InvalidOperationException(Failure);
            }

            QuestionsBeforeFailure -= 1;
        }
    }
}
