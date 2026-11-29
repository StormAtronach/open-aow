using Aow.Engine.Collections;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 334: a temporary troop is created, used and discarded inside one scope. It takes no hold.
// After the scope, the troop is discarded and no list still holds it.
[Collection("Engine")]
[EngineState]
public sealed class TemporaryTroopTests
{
    [Fact]
    public void ScopeListDropsItsTroopsAndKeepsATroopAnotherListOwns()
    {
        GameEngine engine = EngineFixture.Engine;
        UnitList stored = new(null) { Holder = engine };
        UnitUserList candidates = new(null) { Holder = engine };
        Unit kept = new(null) { Holder = engine };
        Unit dropped = new(null) { Holder = engine };
        kept.MarkScopeTemporary();
        dropped.MarkScopeTemporary();
        _ = candidates.AddUnit(kept);
        _ = stored.AddUnit(kept);
        _ = candidates.AddUnit(dropped);

        candidates.Clear();

        Assert.False(kept.IsDisposed);
        Assert.True(dropped.IsDisposed);
        Assert.Equal(0, candidates.Count);
        Assert.Equal(-1, candidates.IndexOf(dropped));
        Assert.Same(stored, kept.Owner);
        Assert.Equal(0, stored.IndexOf(kept));

        stored.Clear();

        Assert.True(kept.IsDisposed);
        Assert.Equal(0, stored.Count);
        Assert.Equal(-1, stored.IndexOf(kept));
        candidates.Dispose();
        stored.Dispose();
    }

    [Fact]
    public void ScopeHeroAndLeaderLeaveTheCampaignLists()
    {
        GameEngine engine = EngineFixture.Engine;
        CampaignTransferSettings settings = new(null) { Holder = engine };
        Leader leader = new(null) { Holder = engine };
        Hero hero = new(null) { Holder = engine };
        Unit unit = new(null) { Holder = engine };
        leader.MarkScopeTemporary();
        hero.MarkScopeTemporary();
        unit.MarkScopeTemporary();
        settings.SetLeader(leader);
        hero.SetOwner(settings.Heroes);
        _ = settings.Units.AddUnit(unit);
        Assert.Equal(1, leader.RefCount);
        Assert.False(hero.Registered);
        Assert.Same(leader, settings.Leader);

        settings.Clear();

        Assert.Null(settings.Leader);
        Assert.True(leader.IsDisposed);
        Assert.True(hero.IsDisposed);
        Assert.True(unit.IsDisposed);
        Assert.Equal(0, settings.Heroes.Count);
        Assert.Equal(0, settings.Units.Count);
        Assert.False(hero.Registered);
        settings.Dispose();
    }

    [Fact]
    public void CountedLeaderStaysUntilItsOwnHolderReleasesIt()
    {
        GameEngine engine = EngineFixture.Engine;
        CampaignTransferSettings settings = new(null) { Holder = engine };
        Leader leader = new(null) { Holder = engine };
        settings.SetLeader(leader);
        Assert.Equal(2, leader.RefCount);

        settings.Clear();

        Assert.Null(settings.Leader);
        Assert.False(leader.IsDisposed);
        Assert.Equal(1, leader.RefCount);
        _ = leader.Release();
        Assert.True(leader.IsDisposed);
        settings.Dispose();
    }

    [Fact]
    public void ProductionPrototypeOutlivesEitherHolder()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit prototype = new(null) { Holder = engine };
        prototype.MarkProductionPrototype();
        AIGroupUnitProduction production = new(null) { Holder = engine };
        production.SetU(prototype);
        CombatPredictor predictor = new(production);
        CombatPredictorUnit slot = new();
        slot.Setup(prototype, predictor: predictor, side: 0);
        Assert.False(prototype.IsDisposed);
        Assert.Same(prototype, production.Unit);

        production.SetU(null);

        Assert.False(prototype.IsDisposed);
        Assert.Null(production.Unit);
        slot.Dispose();
        Assert.True(prototype.IsDisposed);
        predictor.Dispose();
        production.Dispose();
    }

    [Fact]
    public void ProductionPrototypeOutlivesThePredictor()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit prototype = new(null) { Holder = engine };
        prototype.MarkProductionPrototype();
        AIGroupUnitProduction production = new(null) { Holder = engine };
        production.SetU(prototype);
        CombatPredictor predictor = new(production);
        CombatPredictorUnit slot = new();
        slot.Setup(prototype, predictor: predictor, side: 0);

        slot.Dispose();

        Assert.False(prototype.IsDisposed);
        Assert.Same(prototype, production.Unit);
        production.Dispose();
        Assert.True(prototype.IsDisposed);
        Assert.Null(production.Unit);
        predictor.Dispose();
    }

    [Fact]
    public void RealProductionUnitStaysCounted()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit unit = new(null) { Holder = engine };
        AIGroupUnitProduction production = new(null) { Holder = engine };
        production.SetU(unit);
        Assert.Equal(2, unit.RefCount);
        Assert.False(unit.IsProductionPrototype);

        production.SetU(null);

        Assert.Equal(1, unit.RefCount);
        Assert.False(unit.IsDisposed);
        production.Dispose();
        unit.Dispose();
        Assert.True(unit.IsDisposed);
        unit.Dispose();
    }

    [Fact]
    public void ProductionPrototypeJoinsOnePredictorSlot()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit prototype = new(null) { Holder = engine };
        prototype.MarkProductionPrototype();
        AIGroupUnitProduction production = new(null) { Holder = engine };
        production.SetU(prototype);
        CombatPredictor predictor = new(production);
        CombatPredictorUnit slot = new();
        slot.Setup(prototype, predictor: predictor, side: 0);
        CombatPredictorUnit second = new();

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => second.Setup(prototype, predictor: predictor, side: 0));

        Assert.Equal("A production prototype joins one predictor slot.", error.Message);
        Assert.False(prototype.IsDisposed);
        Assert.Same(prototype, production.Unit);
        Assert.Same(prototype, slot.Troop);
        Assert.Null(second.Troop);
        slot.Dispose();
        production.Dispose();
        Assert.True(prototype.IsDisposed);
        predictor.Dispose();
    }

    [Fact]
    public void PredictorOwnedTroopDiesWithTheSlotAndABorrowedTroopDoesNot()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit wall = new(null) { Holder = engine };
        Unit borrowed = new(null) { Holder = engine };
        wall.MarkPredictorOwned();
        CombatPredictor predictor = new(wall);
        CombatPredictorUnit wallSlot = new();
        CombatPredictorUnit borrowedSlot = new();
        wallSlot.Setup(wall, predictor: predictor, side: 1);
        borrowedSlot.Setup(borrowed, predictor: predictor, side: 0);
        Assert.Equal(1, wall.RefCount);
        Assert.Equal(2, borrowed.RefCount);

        wallSlot.Dispose();
        borrowedSlot.Dispose();

        Assert.True(wall.IsDisposed);
        Assert.False(borrowed.IsDisposed);
        Assert.Equal(1, borrowed.RefCount);
        predictor.Dispose();
        borrowed.Dispose();
    }

    [Fact]
    public void RosterScratchIsDisposedAndAKeptUnitStaysInTheList()
    {
        GameEngine engine = EngineFixture.Engine;
        UnitList list = new(null) { Holder = engine };
        Unit kept = new(null) { Holder = engine };
        _ = list.AddUnit(kept);
        _ = kept.Release();
        Unit? scratch = null;
        Int32List indexes = [];
        int filled = RandomUnits.FillWithRandomUnits(indexes, units: list.Units, level: 1, value: 0, types: UnitTypes.None, scratchEnded: unit => scratch = unit);

        Assert.Equal(0, filled);
        Assert.NotNull(scratch);
        Assert.True(scratch.IsDisposed);
        Assert.False(kept.IsDisposed);
        Assert.Equal(0, list.IndexOf(kept));
        Assert.Equal(-1, list.IndexOf(scratch));

        Unit extra = new(null) { Holder = engine };
        _ = list.AddUnit(extra);
        _ = extra.Release();
        extra.MarkScopeTemporary();
        Assert.True(list.DeleteUnit(extra));

        Assert.True(extra.IsDisposed);
        Assert.False(kept.IsDisposed);
        Assert.Equal(-1, list.IndexOf(extra));
        Assert.Equal(0, list.IndexOf(kept));
        list.Dispose();
    }

    [Fact]
    public void DisposeOfADiscardedTroopReturns()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit unit = new(null) { Holder = engine };
        unit.Dispose();
        unit.Dispose();
        Hero hero = new(null) { Holder = engine };
        hero.Dispose();
        hero.Dispose();
        Leader leader = new(null) { Holder = engine };
        leader.Dispose();
        leader.Dispose();
        Assert.True(unit.IsDisposed);
        Assert.True(hero.IsDisposed);
        Assert.True(leader.IsDisposed);
    }

    [Fact]
    public void CountedTroopStillDiesAtTheLastRelease()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit unit = new(null) { Holder = engine };
        Assert.Equal(2, unit.AddRef());
        Assert.Equal(1, unit.Release());
        Assert.False(unit.IsDisposed);
        Assert.Equal(0, unit.Release());
        Assert.True(unit.IsDisposed);
        _ = Assert.Throws<InvalidOperationException>(unit.MarkScopeTemporary);
    }

    [Fact]
    public void SecondAttachLeavesTheEarlierUnitWhole()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit prototype = new(null) { Holder = engine };
        prototype.MarkProductionPrototype();
        AIGroupUnitProduction production = new(null) { Holder = engine };
        production.SetU(prototype);
        AIGroupUnitProduction second = new(null) { Holder = engine };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => second.SetU(prototype));

        Assert.Equal("A production prototype is stored once.", error.Message);
        Assert.False(prototype.IsDisposed);
        Assert.Same(prototype, production.Unit);
        Assert.Null(second.Unit);
        production.Dispose();
        Assert.True(prototype.IsDisposed);
        second.Dispose();
    }

    [Fact]
    public void DrawUnitFromCreateUnitProductionEndsOnDispose()
    {
        GameEngine engine = EngineFixture.Engine;
        ProductionControl control = new(null) { Holder = engine };
        control.UnitProductions.Add(unitIndex: 0, researched: true);
        Unit? drawn = control.CreateUnitProduction(0);

        Assert.NotNull(drawn);
        Assert.False(drawn.IsDisposed);
        drawn.Dispose();
        Assert.True(drawn.IsDisposed);
        drawn.Dispose();
        control.Dispose();
    }

    [Fact]
    public void ScopeRebelAddedToAPredictorTwiceEndsAfterThePredictorLetsGo()
    {
        GameEngine engine = EngineFixture.Engine;
        Unit rebel = new(null) { Holder = engine };
        UnitResource resource = new(null) { Holder = engine };
        rebel.UnitResource = resource;
        rebel.MarkScopeTemporary();
        UnitList rebels = new(null) { Holder = engine };
        _ = rebels.AddUnit(rebel);
        CombatPredictor predictor = new(engine);
        predictor.AddOpponent(rebel, behindWall: 0);
        predictor.AddOpponent(rebel, behindWall: 0);
        Assert.Equal(2, predictor.Sides[1].Count);
        Assert.False(rebel.IsDisposed);

        predictor.Dispose();

        Assert.False(rebel.IsDisposed);
        Assert.Same(rebels, rebel.Owner);
        rebels.Dispose();
        Assert.True(rebel.IsDisposed);
        resource.Dispose();
    }

    [Fact]
    public void PredictorWallFromAddWallEndsWithThePredictor()
    {
        GameEngine engine = EngineFixture.Engine;
        CombatPredictor predictor = new(engine);
        predictor.AddWall(WallType.Wood);
        CombatPredictorUnit? slot = predictor.Sides[1].GetUnits(0);
        Assert.NotNull(slot);
        Assert.NotNull(slot.Troop);
        WallCombatant wall = Assert.IsType<WallCombatant>(slot.Troop);
        Assert.False(wall.IsDisposed);

        predictor.Dispose();

        Assert.True(wall.IsDisposed);
        Assert.Null(slot.Troop);
    }

    [Fact]
    public void UserListDeleteAndSetUnitKeepATroopAnotherListOwns()
    {
        GameEngine engine = EngineFixture.Engine;
        UnitList stored = new(null) { Holder = engine };
        UnitUserList candidates = new(null) { Holder = engine };
        Unit kept = new(null) { Holder = engine };
        Unit dropped = new(null) { Holder = engine };
        kept.MarkScopeTemporary();
        dropped.MarkScopeTemporary();
        _ = stored.AddUnit(kept);
        _ = candidates.AddUnit(kept);
        _ = candidates.AddUnit(dropped);

        Assert.True(candidates.DeleteUnit(dropped));
        Assert.True(dropped.IsDisposed);
        Assert.False(kept.IsDisposed);

        candidates.SetUnit(index: 0, troop: kept);
        Assert.False(kept.IsDisposed);
        Assert.Same(stored, kept.Owner);

        Unit replacement = new(null) { Holder = engine };
        replacement.MarkScopeTemporary();
        candidates.SetUnit(index: 0, troop: replacement);
        Assert.False(kept.IsDisposed);
        Assert.Same(replacement, candidates.GetUnit(0));
        Assert.True(candidates.DeleteUnit(replacement));
        Assert.True(replacement.IsDisposed);

        stored.Clear();
        Assert.True(kept.IsDisposed);
        candidates.Dispose();
        stored.Dispose();
    }

    [Fact]
    public void ScopeTroopOwnedByUserListSurvivesMoveToAnotherList()
    {
        GameEngine engine = EngineFixture.Engine;
        UnitUserList candidates = new(null) { Holder = engine };
        UnitList stored = new(null) { Holder = engine };
        Unit moved = new(null) { Holder = engine };
        moved.MarkScopeTemporary();
        moved.SetOwner(candidates);

        moved.SetOwner(stored);

        Assert.False(moved.IsDisposed);
        Assert.Same(stored, moved.Owner);
        Assert.Equal(0, stored.IndexOf(moved));
        Assert.Equal(-1, candidates.IndexOf(moved));

        stored.Clear();
        Assert.True(moved.IsDisposed);
        candidates.Dispose();
        stored.Dispose();
    }

    [Fact]
    public void ScopeTroopOwnedByUserListEndsOnDeleteUnit()
    {
        GameEngine engine = EngineFixture.Engine;
        UnitUserList candidates = new(null) { Holder = engine };
        Unit ended = new(null) { Holder = engine };
        ended.MarkScopeTemporary();
        ended.SetOwner(candidates);

        Assert.True(candidates.DeleteUnit(ended));

        Assert.True(ended.IsDisposed);
        Assert.Null(ended.Owner);
        Assert.Equal(-1, candidates.IndexOf(ended));
        candidates.Dispose();
    }
}
