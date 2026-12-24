using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Draw.Images;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 677 point 1. A finished order leaves its price in the settings. A later order that
// writes no price of its own refunds that old price. The three inputs are the ones in the issue.
[Collection("Engine")]
[EngineState]
public sealed class Issue677RefundTests
{
    [Fact]
    public void MerchandiseDeletedAfterAFinishedUpgradeKeepsThePaidGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();

        board.Note("start");
        board.Add(new Upgrade());
        board.Note("upgrade");
        board.Finish();
        board.Note("finished");
        board.Add(new Trade(1));
        board.Note("merchandise");
        board.DeleteHead();
        board.Note("deleted");

        Assert.Equal(expected: "start 1000, upgrade 750, finished 750, merchandise 750, deleted 750", actual: board.Trace);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
    }

    [Fact]
    public void EmulatingRefundsTheOldUpgradePriceWhenMerchandiseIsDeleted()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();

        board.Add(new Upgrade());
        board.Finish();
        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 750, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
    }

    [Fact]
    public void TheFirstTradeButtonAfterAFinishedUpgradeKeepsThePaidGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        int unitIndex = board.EnsureUnit();
        int unitCost = board.City.Production.UnitProductionGold(unitIndex);

        board.Note("start");
        board.Add(new Upgrade());
        board.Note("upgrade");
        board.Finish();
        board.Note("finished");
        board.Add(new Trade(-1));
        board.Note("trade button");
        board.DeleteAll();
        board.Note("deleted");
        board.Add(new ProduceUnit(unitIndex, GroupId: 0));
        board.Note("unit");

        Assert.Equal(
            expected: $"start 1000, upgrade 750, finished 750, trade button 750, deleted 750, unit {750 - unitCost}",
            actual: board.Trace);
    }

    [Fact]
    public void EmulatingTheFirstTradeButtonRefundsTheOldPriceAsADebt()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        int unitIndex = board.EnsureUnit();
        int unitCost = board.City.Production.UnitProductionGold(unitIndex);

        board.Add(new Upgrade());
        board.Finish();
        board.Add(new Trade(-1));
        int beforeDelete = board.Gold;
        board.DeleteAll();
        int afterDelete = board.Gold;
        board.Add(new ProduceUnit(unitIndex, GroupId: 0));

        Assert.Equal(expected: 750, actual: beforeDelete);
        Assert.Equal(expected: 500, actual: afterDelete);
        Assert.Equal(expected: 500 - unitCost, actual: board.Gold);
    }

    [Fact]
    public void AMigrationCancelledAfterAFinishedUpgradeKeepsThePaidGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();

        board.Note("start");
        board.Add(new Upgrade());
        board.Note("upgrade");
        board.Finish();
        board.Note("finished");
        board.Add(new Migrate(1));
        board.Note("migration");
        board.DeleteHead();
        board.Note("cancelled");

        Assert.Equal(expected: "start 1000, upgrade 750, finished 750, migration 750, cancelled 750", actual: board.Trace);
        Assert.Equal(expected: ProductionControlStatus.Idle, actual: board.City.Production.Status);
    }

    [Fact]
    public void EmulatingACancelledMigrationRefundsTheOldUpgradePrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();

        board.Add(new Upgrade());
        board.Finish();
        board.Add(new Migrate(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 750, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void AFinishedUpgradeClearsItsPriceAndKeepsUpkeep()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Settings.GoldUpkeep = 7;
        board.Settings.ManaUpkeep = 3;

        board.Finish();

        Assert.Equal(expected: ProductionControlStatus.Idle, actual: board.City.Production.Status);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 0, actual: board.Settings.Mana);
        Assert.Equal(expected: 7, actual: board.Settings.GoldUpkeep);
        Assert.Equal(expected: 3, actual: board.Settings.ManaUpkeep);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void AFinishedWallClearsItsPrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Fortify());
        Assert.Equal(expected: 960, actual: board.Gold);

        board.Finish();

        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 960, actual: board.Gold);
        Assert.Equal(expected: ProductionControlStatus.Idle, actual: board.City.Production.Status);
    }

    [Fact]
    public void AFinishedTradeAfterAnUpgradeClearsTheOldPrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        board.Add(new Trade(1));

        board.Finish();

        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void TheRepeatBoxOnAFinishedUpgradeLeavesNoPriceForALaterTrade()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.SetRepeat(isOn: true);
        board.Finish();
        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.True(board.City.Production.LoopQueue);
        Assert.Equal(expected: 750, actual: before);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void ALoopedTradeRestartsWithoutARefund()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Trade(1));
        board.SetRepeat(isOn: true);

        board.Finish();

        Assert.Equal(expected: 1_000, actual: board.Gold);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: ProductionControlStatus.Producing, actual: board.City.Production.Status);
        Assert.True(board.City.Production.LoopQueue);
    }

    [Fact]
    public void AFollowerThatCannotStartDropsTheFinishedPrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Add(new Migrate(9));
        board.Finish();
        board.DeleteHead();
        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 750, actual: before);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void AQueuedTradeBehindARunningUpgradePaysNothingBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Add(new Trade(1));

        board.Finish();
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 750, actual: before);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void TheNewOwnerOfAFinishedCityKeepsTheirGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        Player second = board.Map.Players.GetPlayers(PlayerId.Player2);
        second.PlayerType = PlayerType.Human;
        second.SetGems(400);

        board.City.SetPlayer(PlayerId.Player2);
        board.Add(new Trade(1));
        board.DeleteHead();

        Assert.Equal(expected: 750, actual: board.Player.Gems);
        Assert.Equal(expected: 400, actual: second.Gems);
    }

    [Fact]
    public void EmulatingGivesTheNewOwnerTheOldUpgradePrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        Player second = board.Map.Players.GetPlayers(PlayerId.Player2);
        second.PlayerType = PlayerType.Human;
        second.SetGems(400);

        board.City.SetPlayer(PlayerId.Player2);
        board.Add(new Trade(1));
        board.DeleteHead();

        Assert.Equal(expected: 650, actual: second.Gems);
    }

    [Fact]
    public void AComputerPlayersDeleteAfterAFinishedUpgradeKeepsTheGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.Add(new Trade(1));

        board.City.Production.ExecuteDeleteProductions();

        Assert.Equal(expected: 750, actual: board.Gold);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
    }

    [Fact]
    public void EmulatingAComputerPlayersDeleteRefundsTheOldPrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.Add(new Trade(1));

        board.City.Production.ExecuteDeleteProductions();

        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EachKindRefundsItsOwnPriceTheSameTurn()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        int unitIndex = board.EnsureUnit();
        int unitCost = board.City.Production.UnitProductionGold(unitIndex);
        int researchCost = board.City.Production.UnitResearchGold(unitIndex);

        board.PayAndCancel(new Upgrade(), paid: 250);
        board.PayAndCancel(new Fortify(), paid: 40);
        board.PayAndCancel(new Trade(1), paid: 0);
        board.PayAndCancel(new Trade(-1), paid: 0);
        board.PayAndCancel(new Migrate(1), paid: 0);
        board.PayAndCancel(new Loot(), paid: 0);
        board.PayAndCancel(new ProduceUnit(unitIndex, GroupId: 0), paid: unitCost);
        board.PayAndCancel(new ResearchSpell(unitIndex), paid: researchCost);

        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void ARunningUpgradeReplacedTheSameTurnRefundsThenPaysTheWall()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.DeleteAll();
        board.Add(new Fortify());

        Assert.Equal(expected: 960, actual: board.Gold);
        Assert.Equal(expected: 40, actual: board.Settings.Gold);
    }

    [Fact]
    public void AnUpgradeCancelledAfterOneTurnRefundsTheRemainder()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Turn();
        board.DeleteHead();

        Assert.Equal(expected: 1_000 - 250 + DelphiRounding.Round(2.0 * 250 / 3), actual: board.Gold);
    }

    [Fact]
    public void AWallCancelledAfterOneTurnRefundsHalf()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Fortify());
        board.Turn();
        board.DeleteHead();

        Assert.Equal(expected: 1_000 - 40 + DelphiRounding.Round(1.0 * 40 / 2), actual: board.Gold);
    }

    [Fact]
    public void ResearchThatFinishesLeavesNoPrice()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        int unitIndex = board.EnsureUnit();
        int researchCost = board.City.Production.UnitResearchGold(unitIndex);
        board.Add(new ResearchSpell(unitIndex));
        board.Finish();
        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 1_000 - researchCost, actual: before);
        Assert.Equal(expected: before, actual: board.Gold);
        Assert.Equal(expected: 0, actual: board.Settings.Gold);
    }

    [Fact]
    public void AUnitOrderPaysAndACancelReturnsThePayment()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        int unitIndex = board.EnsureUnit();
        int unitCost = board.City.Production.UnitProductionGold(unitIndex);
        board.Add(new ProduceUnit(unitIndex, GroupId: 0));
        Assert.Equal(expected: 1_000 - unitCost, actual: board.Gold);

        board.Finish();
        int afterFinish = board.Gold;
        board.Add(new Trade(1));
        board.DeleteHead();

        Assert.Equal(expected: 1_000 - unitCost, actual: afterFinish);
        Assert.Equal(expected: afterFinish, actual: board.Gold);
    }

    [Fact]
    public void LootWritesNoPriceSoACancelAfterAnUpgradeRefundsNothing()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Add(new Upgrade());
        board.Finish();
        board.Add(new Loot());
        Assert.Equal(expected: 0, actual: board.Settings.Gold);

        board.DeleteHead();

        Assert.Equal(expected: 750, actual: board.Gold);
    }

    // An idle control that still holds 250 gold and a turn total of 3, as a save from before
    // the finish clear loads it. The later order writes no price of its own.
    [Fact]
    public void AnIdlePriceIsNotPaidBackWhenMerchandiseIsDeleted()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAnIdlePriceIsPaidBackWhenMerchandiseIsDeleted()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_250, actual: board.Gold);
    }

    [Fact]
    public void AnIdlePriceIsNotPaidBackWhenTheFirstTradeButtonIsDeleted()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(-1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAnIdlePriceIsADebtWhenTheFirstTradeButtonIsDeleted()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(-1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void AnIdlePriceIsNotPaidBackWhenAMigrationIsCancelled()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Migrate(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 0, actual: board.Settings.Gold);
        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAnIdlePriceIsPaidBackWhenAMigrationIsCancelled()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Migrate(1));
        int before = board.Gold;
        board.DeleteHead();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_250, actual: board.Gold);
    }

    [Fact]
    public void AComputerPlayerDoesNotGetAnIdlePriceBackForMerchandise()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAComputerPlayerGetsAnIdlePriceBackForMerchandise()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_250, actual: board.Gold);
    }

    [Fact]
    public void AComputerPlayerDoesNotGetAnIdlePriceBackForTheFirstTradeButton()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(-1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAComputerPlayerGetsAnIdlePriceAsADebtForTheFirstTradeButton()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Trade(-1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 750, actual: board.Gold);
    }

    [Fact]
    public void AComputerPlayerDoesNotGetAnIdlePriceBackForAMigration()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Migrate(1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_000, actual: board.Gold);
    }

    [Fact]
    public void EmulatingAComputerPlayerGetsAnIdlePriceBackForAMigration()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Board board = Board.Open();
        board.Player.PlayerType = PlayerType.Cpu1;
        board.LeaveIdle(gold: 250, mana: 0);

        board.Add(new Migrate(1));
        int before = board.Gold;
        board.DeleteAll();

        Assert.Equal(expected: 1_000, actual: before);
        Assert.Equal(expected: 1_250, actual: board.Gold);
    }

    [Fact]
    public void AnUpgradeAWallAndLootWriteNoManaOnAnIdleControl()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);

        string upgrade = ManaAfterCancel(new Upgrade());
        string wall = ManaAfterCancel(new Fortify());
        string loot = ManaAfterCancel(new Loot());
        Assert.Equal(expected: "upgrade 100, wall 100, loot 100", actual: $"{upgrade}, {wall}, {loot}");
    }

    [Fact]
    public void EmulatingAnUpgradeAWallAndLootPayTheStoredManaBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);

        string upgrade = ManaAfterCancel(new Upgrade());
        string wall = ManaAfterCancel(new Fortify());
        string loot = ManaAfterCancel(new Loot());
        Assert.Equal(expected: "upgrade 180, wall 180, loot 180", actual: $"{upgrade}, {wall}, {loot}");
    }

    // A running order loaded from an older save. Turns 5 of 5, gold 60 and mana 40.
    // The order already started, so the start write never runs.
    [Fact]
    public void ARunningTradePaysNoStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        (int gold, int mana) = CancelRunning(new Trade(1));
        Assert.Equal(expected: 1_000, actual: gold);
        Assert.Equal(expected: 100, actual: mana);
    }

    [Fact]
    public void EmulatingARunningTradePaysTheStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        (int gold, int mana) = CancelRunning(new Trade(1));
        Assert.Equal(expected: 1_060, actual: gold);
        Assert.Equal(expected: 140, actual: mana);
    }

    [Fact]
    public void ARunningMigrationPaysNoStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        (int gold, int mana) = CancelRunning(new Migrate(1));
        Assert.Equal(expected: 1_000, actual: gold);
        Assert.Equal(expected: 100, actual: mana);
    }

    [Fact]
    public void EmulatingARunningMigrationPaysTheStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        (int gold, int mana) = CancelRunning(new Migrate(1));
        Assert.Equal(expected: 1_060, actual: gold);
        Assert.Equal(expected: 140, actual: mana);
    }

    [Fact]
    public void ARunningLootPaysNoStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        (int gold, int mana) = CancelRunning(new Loot());
        Assert.Equal(expected: 1_000, actual: gold);
        Assert.Equal(expected: 100, actual: mana);
    }

    [Fact]
    public void EmulatingARunningLootPaysTheStoredGoldBack()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        (int gold, int mana) = CancelRunning(new Loot());
        Assert.Equal(expected: 1_060, actual: gold);
        Assert.Equal(expected: 140, actual: mana);
    }

    // A loot that this build started writes gold 0. Cancelling it returns the relation it took
    // and no gold. A cancel after part of the turns returns 20 relation and no gold.
    [Fact]
    public void ACancelledLootReturnsTheSameRelationAndNoGold()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        string full = LootCancel(partial: false);
        string partial = LootCancel(partial: true);
        Assert.Equal(expected: "full gold 1000 mana 100 relation 50, partial gold 1000 mana 100 relation 40", actual: $"{full}, {partial}");
    }

    private static (int Gold, int Mana) CancelRunning(ProductionOrder order)
    {
        using Board board = Board.Open();
        board.Player.MagicControl.SetMana(100);
        board.LeaveRunning(order, gold: 60, mana: 40);
        board.DeleteHead();
        return (board.Gold, board.Player.MagicControl.Mana);
    }

    private static string LootCancel(bool partial)
    {
        using Board board = Board.Open();
        board.Player.MagicControl.SetMana(100);
        board.Add(new Loot());
        if (partial)
        {
            board.Settings.TurnsTotal = 5;
            board.Settings.TurnsLeft = 4;
        }

        board.DeleteHead();
        string name = partial ? "partial" : "full";
        return $"{name} gold {board.Gold} mana {board.Player.MagicControl.Mana} relation {board.Relation}";
    }

    private static string ManaAfterCancel(ProductionOrder order)
    {
        using Board board = Board.Open();
        board.LeaveIdle(gold: 0, mana: 80);
        board.Player.MagicControl.SetMana(100);
        board.Add(order);
        board.DeleteHead();
        string name = order switch
        {
            Upgrade => "upgrade",
            Fortify => "wall",
            _ => "loot",
        };
        return $"{name} {board.Player.MagicControl.Mana}";
    }

    private sealed class Board : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly SoundSystem? _previousSound;
        private readonly List<(int Index, RaceResource Resource)> _addedRaces;
        private readonly List<string> _steps = [];
        private UnitResource? _addedUnit;

        internal StrategicMap Map { get; }

        internal Player Player { get; }

        internal City City { get; }

        internal int Gold => Player.Gems;

        internal int Relation => Map.Races.GetRace(City.Race).GetPlayerRelationValue(PlayerId.Player1);

        internal ProductionSettings Settings => City.Production.Settings;

        internal string Trace => string.Join(", ", values: _steps);

        private Board(StrategicMap map, IDisposable mapScope, Player player, City city, List<(int Index, RaceResource Resource)> addedRaces)
        {
            Map = map;
            _mapScope = mapScope;
            _addedRaces = addedRaces;
            _previousSound = AudioHost.SoundSystem;
            AudioHost.SoundSystem = null;
            Player = player;
            City = city;
        }

        internal static Board Open()
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine);
            IDisposable mapScope = EngineFixture.UseMap(map);
            List<(int Index, RaceResource Resource)> addedRaces = [];
            try
            {
                MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
                MapLevel level = new(container);
                level.CreateMapFieldList(4, 4);
                container.Width = 4;
                container.Height = 4;
                container.LevelCount = 1;
                map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < 4; x++)
                {
                    for (int y = 0; y < 4; y++)
                    {
                        container.GetField(x, y, level: 0).SetTerrain(TerrainType.Grass);
                    }
                }

                _ = new Race(map.Races) { Enabled = true };
                _ = new Race(map.Races) { Enabled = true };
                map.Races.GetRace(0).SetPlayerRelationValue(PlayerId.Player1, value: 50);
                map.Races.GetRace(1).SetPlayerRelationValue(PlayerId.Player1, value: 50);

                Player player = map.Players.GetPlayers(PlayerId.Player1);
                player.PlayerType = PlayerType.Human;
                player.Status = PlayerStatus.Playing;
                Player second = map.Players.GetPlayers(PlayerId.Player2);
                second.PlayerType = PlayerType.Human;
                map.Day = 0;
                map.SynchronizeBegin();

                EnsureRace(addedRaces, index: 0);
                EnsureRace(addedRaces, index: 1);
                City city = Place(container, x: 1, y: 1, player: player, race: 0);
                _ = Place(container, x: 2, y: 1, player: player, race: 1);
                player.SetGems(1_000);
                return new Board(map, mapScope: mapScope, player: player, city: city, addedRaces: addedRaces);
            }
            catch
            {
                ReleaseRaces(addedRaces);
                mapScope.Dispose();
                map.Dispose();
                throw;
            }
        }

        private static void EnsureRace(List<(int Index, RaceResource Resource)> added, int index)
        {
            if (EngineFixture.Engine.GamePack.RaceResources.FindRaceResource(index) is not null)
            {
                return;
            }

            RaceResource raceResource = new(null) { Holder = EngineFixture.Engine };
            CustomImageLibrary library = new(null);
            FieldInfo imageField = typeof(RaceResource).GetField("<ImageLibrary>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The image library field is missing.");
            imageField.SetValue(raceResource, value: library);
            EngineFixture.Engine.GamePack.RaceResources.SetChild(index, child: raceResource);
            added.Add((index, raceResource));
        }

        private static void ReleaseRaces(List<(int Index, RaceResource Resource)> added)
        {
            for (int i = added.Count - 1; i >= 0; i--)
            {
                (int index, RaceResource raceResource) = added[i];
                FieldInfo imageField = typeof(RaceResource).GetField("<ImageLibrary>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                    ?? throw new InvalidOperationException("The image library field is missing.");
                if (imageField.GetValue(raceResource) is CustomImageLibrary library)
                {
                    imageField.SetValue(raceResource, value: null);
                    library.Dispose();
                }

                EngineFixture.Engine.GamePack.RaceResources.SetChild(index, child: null);
                raceResource.Dispose();
            }

            added.Clear();
        }

        internal void Note(string label) => _steps.Add($"{label} {Gold}");

        internal void LeaveIdle(int gold, int mana)
        {
            Settings.Gold = gold;
            Settings.Mana = mana;
            Settings.TurnsTotal = 3;
            Settings.TurnsLeft = 0;
            City.Production.Status = ProductionControlStatus.Idle;
        }

        // An order that is already producing, as a save from before the cancel write loads it.
        internal void LeaveRunning(ProductionOrder order, int gold, int mana)
        {
            Add(order);
            Settings.Gold = gold;
            Settings.Mana = mana;
            Settings.TurnsTotal = 5;
            Settings.TurnsLeft = 5;
            Assert.Equal(expected: ProductionControlStatus.Producing, actual: City.Production.Status);
        }

        internal void Add(ProductionOrder order)
        {
            ProductionItem item = new(null) { Holder = EngineFixture.Engine, Order = order };
            City.Production.ExecuteAddProduction(item);
            item.Dispose();
        }

        internal void DeleteHead() => City.Production.ExecuteDeleteProduction(0);

        internal void DeleteAll() => City.Production.ExecuteDeleteProductions();

        internal void Turn() => City.Production.NewTurn(PlayerId.Player1);

        internal void Finish()
        {
            for (int i = 0; i < 20 && City.Production.Status == ProductionControlStatus.Producing; i++)
            {
                int turnsLeft = Settings.TurnsLeft;
                Turn();
                if (City.Production.Status != ProductionControlStatus.Producing)
                {
                    return;
                }

                if (turnsLeft == 0 && Settings.TurnsLeft == 0)
                {
                    return;
                }
            }
        }

        internal void PayAndCancel(ProductionOrder order, int paid)
        {
            int before = Gold;
            Add(order);
            Assert.Equal(expected: before - paid, actual: Gold);
            DeleteAll();
            Assert.Equal(expected: before, actual: Gold);
        }

        internal void SetRepeat(bool isOn)
        {
            FieldInfo field = typeof(ProductionControl).GetField("<LoopQueue>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The repeat field is missing.");
            field.SetValue(City.Production, value: isOn);
        }

        internal int EnsureUnit()
        {
            int packIndex = CheapUnit();
            int listIndex = City.Production.UnitProductions.IndexOf(packIndex);
            if (listIndex < 0)
            {
                City.Production.UnitProductions.Add(packIndex, researched: true);
                listIndex = City.Production.UnitProductions.IndexOf(packIndex);
            }

            return listIndex;
        }

        public void Dispose()
        {
            try
            {
                Map.Dispose();
            }
            finally
            {
                ReleaseRaces(_addedRaces);
                if (_addedUnit is not null)
                {
                    _ = EngineFixture.Engine.GamePack.UnitResources.RemoveChild(_addedUnit);
                    _addedUnit.Dispose();
                    _addedUnit = null;
                }

                _mapScope.Dispose();
                AudioHost.SoundSystem = _previousSound;
            }
        }

        private static City Place(MapContainer container, int x, int y, Player player, int race)
        {
            Resource resource = new(null) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
            resource.TerrainList.SetTerrain(1, value: (int)TerrainType.Grass);
            ImageSequenceList sequences = new(null, imageLibrary: resource.ImageLibrary) { Count = 5 };
            sequences[0] = new ImageSequence(sequences);
            resource.ImageSequenceList = sequences;
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
            City city = new(null, holder: EngineFixture.Engine);
            city.SetResource(resource);
            MapField field = container.GetField(x, y, level: 0);
            city.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(city, hexNumber: 0);
            field.UpdateMapField();
            SetRace(city, race);
            city.SetPlayer(PlayerId.Player1);
            _ = player.Structures.AddChild(city);
            return city;
        }

        private static void SetRace(City city, int race)
        {
            FieldInfo field = typeof(City).GetField("<Race>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The race field is missing.");
            field.SetValue(city, value: race);
        }

        private int CheapUnit()
        {
            UnitResourceList resources = EngineFixture.Engine.GamePack.UnitResources;
            int cheapest = -1;
            int cheapestCost = int.MaxValue;
            int any = -1;
            for (int i = 0; i < resources.Count; i++)
            {
                UnitResource? resource = resources.GetUnitResourceOrNull(i);
                if (resource is null || resource.Level < 1)
                {
                    continue;
                }

                if (any < 0)
                {
                    any = i;
                }

                if (resource.ObtainValue > 0 && resource.ObtainValue < cheapestCost)
                {
                    cheapest = i;
                    cheapestCost = resource.ObtainValue;
                }
            }

            if (cheapest >= 0)
            {
                return cheapest;
            }

            if (any >= 0)
            {
                return any;
            }

            UnitResource added = new(resources) { Level = 1, ObtainValue = 40 };
            _addedUnit = added;
            return added.UnitResourceIndex();
        }
    }
}
