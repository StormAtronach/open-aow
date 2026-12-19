using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.UI.Grids;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// Issue 534. A ranged token whose spell id is past SpellTypes throws in state 0. The original
// catch shows one dialog and returns Retry, so the executor runs the same state again.
[Collection("Engine")]
[EngineState]
public sealed class TokenEventFailureTests
{
    [Fact]
    public void ASpellPastTheTableLeavesTheQueueAfterOneDialog()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 3, y: 4);
        unit.MovePoints = 3;
        CombatAbilityRangedTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.SpellCasting,
            SpellId = 10_000,
            SourceX = 3,
            SourceY = 4,
        };
        TokenExecutor executor = new(null);
        executor.Events.Add(token);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            int passes = 0;
            for (int i = 0; i < 4 && executor.Events.Count > 0; i++)
            {
                passes++;
                ExecuteResult step = executor.ExecuteTokenEvent(executor.Events[0]);
                if (step is ExecuteResult.Done or ExecuteResult.DoneHalt)
                {
                    executor.Events.Delete(0);
                }
            }

            Assert.Equal(0, executor.Events.Count);
            Assert.Equal(1, passes);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token Start", shown.Text);
            Assert.Contains("10000", shown.Caption, comparisonType: StringComparison.Ordinal);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is IndexOutOfRangeException);
            Assert.Equal(0, unit.MovePoints);
            Assert.Empty(arena.Map.Effects);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    [Fact]
    public void AThrowingExecuteLeavesTheQueueAndKeepsTheException()
    {
        HostLog.ResetCaughtFailureSites();
        TokenExecutor executor = new(null);
        executor.Events.Add(new ThrowingToken());
        string shown = "";
        Action<string> saved = LegacyApplication.MessageHandler;
        ErrorList errors = new(minimum: LogLevel.Warning);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            LegacyApplication.MessageHandler = message => shown = message;
            int passes = 0;
            for (int i = 0; i < 4 && executor.Events.Count > 0; i++)
            {
                passes++;
                ExecuteResult step = executor.ExecuteTokenEvent(executor.Events[0]);
                if (step is ExecuteResult.Done or ExecuteResult.DoneHalt)
                {
                    executor.Events.Delete(0);
                }
            }

            Assert.Equal(0, executor.Events.Count);
            Assert.Equal(1, passes);
            Assert.Contains("ThrowingToken", shown, comparisonType: StringComparison.Ordinal);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException);
        }
        finally
        {
            LegacyApplication.MessageHandler = saved;
        }
    }

    [Fact]
    public void AThrowingMapChangedSubscriberIsLoggedWithTheDialog()
    {
        HostLog.ResetCaughtFailureSites();
        MapControl control = new(null!);
        control.MapChanged += ThrowOnMapChanged;
        string shown = "";
        Action<string> saved = LegacyApplication.MessageHandler;
        ErrorList errors = new(minimum: LogLevel.Warning);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            LegacyApplication.MessageHandler = message => shown = message;
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            Assert.Equal("Exception occurred during MapChanged event (TAoWMapControl)", shown);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException && entry.Message.Contains("MapChanged", comparisonType: StringComparison.Ordinal));
        }
        finally
        {
            LegacyApplication.MessageHandler = saved;
            control.Dispose();
        }
    }

    // ExecuteStrike runs from FirstStrike with no inner try. A throw there is the outer catch.
    // The strike is stored before damage generation, and the failure end releases it.
    [Fact]
    public void AMeleeOuterCatchSpendsTheActivationAndReleasesTheStrike()
    {
        using MeleeArena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        GuardedTroop attackerTroop = new() { Holder = EngineFixture.Engine };
        TacticalBattleUnit attacker = arena.Place(attackerTroop, x: 8, y: 8, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        attacker.MovePoints = 5;
        int defenderX = 0;
        int defenderY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref defenderX, ref defenderY);
        GuardedTroop defenderTroop = new() { Holder = EngineFixture.Engine };
        _ = arena.Place(defenderTroop, x: defenderX, y: defenderY, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        ReadableMelee token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)defenderX, Y: (sbyte)defenderY, MapLevel: 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(8, 8, 0), MoveCost: 0));
        TokenExecutor executor = new(null);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            _ = token.Execute(executor);
            SetActionDone(attacker.UnitHexSprite);
            attackerTroop.ThrowOnDamage = true;
            ExecuteResult step = token.Execute(executor);

            Assert.Equal(ExecuteResult.Done, actual: step);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token", shown.Text);
            Assert.Contains("TCMelMoveToken", actualString: shown.Caption, comparisonType: StringComparison.Ordinal);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException);
            Assert.Equal(0, attacker.MovePoints);
            Assert.Null(token.Held);
            Assert.NotNull(token.Recorded);
            Assert.Equal(0, token.Recorded.RefCount);
            MeleeRound round = (MeleeRound)RequireField(typeof(TacticalBattleMeleeMoveTokenEvent), name: "_meleeRound").GetValue(token)!;
            Assert.Equal(0, round.Count);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // The second pass is already Moving and MoveNext asks for the step count. That throw is mid-step.
    [Fact]
    public void ACombatMoveThrowMidStepClearsMoving()
    {
        using Arena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(strategicMap);
        int middleX = 0;
        int middleY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref middleX, ref middleY);
        int endX = 0;
        int endY = 0;
        HexGeometry.CenterHexNumberToHex(middleX, middleY, hexNumber: 1, ref endX, ref endY);
        TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = arena.PlaceUnit(x: endX, y: endY, sprite: sprite);
        unit.MovePoints = 4;
        CombatMoveTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(8, 8, 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)middleX, Y: (sbyte)middleY, MapLevel: 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)endX, Y: (sbyte)endY, MapLevel: 0), MoveCost: 0));
        TokenExecutor executor = new(null);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            _ = token.Execute(executor);
            Assert.True(sprite.Moving());
            ExecuteResult step = token.Execute(executor);
            Assert.Equal(ExecuteResult.Done, actual: step);
            Assert.False(sprite.Moving());
            Assert.Equal(0, unit.MovePoints);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token", shown.Text);
            Assert.Contains("TCMoveToken", actualString: shown.Caption, comparisonType: StringComparison.Ordinal);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is NullReferenceException);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // State 0 throws, then the shared cleanup's enabled read throws. One dialog, one error, one debug repeat.
    [Fact]
    public void ACleanupThrowLogsOnceAndSpendsTheActivation()
    {
        using Arena arena = new();
        SecondEnabledThrows unit = new(null) { Holder = EngineFixture.Engine };
        unit.SetUnit(new Troop(null) { Holder = EngineFixture.Engine });
        unit.SetCombatPlayer(0);
        arena.PlaceExisting(unit, x: 3, y: 4);
        unit.MovePoints = 4;
        CombatAbilityRangedTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.SpellCasting,
            SpellId = 10_000,
            SourceX = 3,
            SourceY = 4,
        };
        TokenExecutor executor = new(null);
        executor.Events.Add(token);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            ExecuteResult step = executor.ExecuteTokenEvent(executor.Events[0]);
            Assert.Equal(ExecuteResult.Done, step);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token Start", shown.Text);
            Assert.Equal(1, errors.Entries.Count(entry => entry.Level == LogLevel.Error && entry.EventId == 35_521));
            Assert.Equal(1, errors.Entries.Count(entry => entry.Level == LogLevel.Debug && entry.EventId == 35_522 && entry.Error is InvalidOperationException));
            Assert.Equal(0, unit.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // The same dialog site and the same exception type. The first log is an error and the repeat is debug.
    [Fact]
    public void ARepeatedDialogSiteLogsTheFirstErrorAndTheRepeatAtDebug()
    {
        MapControl control = new(null!);
        control.MapChanged += ThrowSiteRepeat;
        string shown = "";
        Action<string> saved = LegacyApplication.MessageHandler;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            LegacyApplication.MessageHandler = message => shown = message;
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            Assert.Equal("Exception occurred during MapChanged event (TAoWMapControl)", shown);
            ErrorList.Entry[] hits = [.. errors.Entries.Where(entry => entry.Error is SiteRepeat)];
            Assert.Equal(2, hits.Length);
            Assert.Equal(LogLevel.Error, hits[0].Level);
            Assert.Equal(35_521, hits[0].EventId);
            Assert.Equal(LogLevel.Debug, hits[1].Level);
            Assert.Equal(35_522, hits[1].EventId);
        }
        finally
        {
            LegacyApplication.MessageHandler = saved;
            control.Dispose();
        }
    }

    // The strike is executed and the combat logbook takes a reference. GetEnabled then throws.
    // One logbook reference remains, so the logged action is still live.
    [Fact]
    public void AnExecutedMeleeStrikeStaysInTheLogbookWhenALaterCallThrows()
    {
        using MeleeArena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        arena.Combat.SetLogCombatActions(1);
        GuardedTroop attackerTroop = new() { Holder = EngineFixture.Engine };
        TacticalBattleUnit attacker = arena.Place(attackerTroop, x: 8, y: 8, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        attacker.MovePoints = 5;
        attacker.Id = 1;
        attacker.Position = 1;
        attacker.SetHitPoints(255);
        int defenderX = 0;
        int defenderY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref defenderX, ref defenderY);
        GuardedTroop defenderTroop = new() { Holder = EngineFixture.Engine };
        ThrowsAfterDamage defender = new(null) { Holder = EngineFixture.Engine, Combat = arena.Combat };
        defender.SetUnit(defenderTroop);
        defender.SetCombatPlayer(0);
        defender.Id = 2;
        defender.Position = 2;
        defender.SetHitPoints(255);
        _ = arena.PlaceExisting(defender, x: defenderX, y: defenderY, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        arena.Combat.CombatData.AddObject(attacker);
        arena.Combat.CombatData.AddObject(defender);
        ReadableMelee token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)defenderX, Y: (sbyte)defenderY, MapLevel: 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(8, 8, 0), MoveCost: 0));
        TokenExecutor executor = new(null);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            StrikeCombatAction? strike = null;
            ExecuteResult step = ExecuteResult.Retry;
            for (int attempt = 0; attempt < 48 && step != ExecuteResult.Done; attempt++)
            {
                SetActionDone(attacker.UnitHexSprite);
                SetActionDone(defender.UnitHexSprite);
                if (token.Held is not null)
                {
                    strike = token.Held;
                }

                step = token.Execute(executor);
            }

            Assert.NotNull(strike);
            Assert.True(strike.Damage > 0);
            Assert.Equal(ExecuteResult.Done, actual: step);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token ExeStrike", shown.Text);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException);
            Assert.True(LogbookHolds(arena.Combat, action: strike), userMessage: $"log {arena.Combat.Logbook!.Actions.GetCount()} flag {arena.Combat.LogCombatActions} ref {strike.RefCount}");
            Assert.Equal(1, strike.RefCount);
            Assert.Equal(0, attacker.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // The same executed strike reaches the normal end. FinishDone releases it, then Unselect throws.
    [Fact]
    public void AnExecutedMeleeStrikeStaysInTheLogbookWhenUnselectThrows()
    {
        RegisterUnselectThrows();
        using MeleeArena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        arena.Combat.SetLogCombatActions(1);
        UnselectThrows sprite = new(null) { Holder = EngineFixture.Engine };
        GuardedTroop attackerTroop = new() { Holder = EngineFixture.Engine };
        TacticalBattleUnit attacker = arena.Place(attackerTroop, x: 8, y: 8, sprite: sprite);
        attacker.MovePoints = 5;
        attacker.Id = 1;
        attacker.Position = 1;
        attacker.SetHitPoints(255);
        int defenderX = 0;
        int defenderY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref defenderX, ref defenderY);
        GuardedTroop defenderTroop = new() { Holder = EngineFixture.Engine };
        AlwaysHits defender = new(null) { Holder = EngineFixture.Engine, Combat = arena.Combat };
        defender.SetUnit(defenderTroop);
        defender.SetCombatPlayer(0);
        defender.Id = 2;
        defender.Position = 2;
        defender.SetHitPoints(255);
        _ = arena.PlaceExisting(defender, x: defenderX, y: defenderY, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        arena.Combat.CombatData.AddObject(attacker);
        arena.Combat.CombatData.AddObject(defender);
        ReadableMelee token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)defenderX, Y: (sbyte)defenderY, MapLevel: 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(8, 8, 0), MoveCost: 0));
        TokenExecutor executor = new(null);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            for (int attempt = 0; attempt < 48 && token.Held is not { RefCount: 2 }; attempt++)
            {
                SetActionDone(attacker.UnitHexSprite);
                SetActionDone(defender.UnitHexSprite);
                _ = token.Execute(executor);
            }

            StrikeCombatAction strike = token.Held!;
            Assert.True(strike.Damage > 0);
            Assert.True(strike.RefCount == 2, userMessage: $"ref {strike.RefCount} damage {strike.Damage} log {arena.Combat.Logbook!.Actions.GetCount()} flag {arena.Combat.LogCombatActions} points {attacker.MovePoints}");
            token.JumpTo(CombatMoveTokenEvent.TokenStep.End);
            sprite.Arm = true;
            SetActionDone(attacker.UnitHexSprite);
            ExecuteResult step = token.Execute(executor);

            Assert.Equal(ExecuteResult.Done, actual: step);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token", shown.Text);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException);
            Assert.Equal(1, strike.RefCount);
            Assert.True(LogbookHolds(arena.Combat, action: strike));
            Assert.Equal(0, attacker.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // The touch action exists, then TouchSucceeded throws. The failure end releases that action.
    [Fact]
    public void ATouchFailureAfterTheActionIsCreatedReleasesIt()
    {
        using MeleeArena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        ThrowingTouchAbility ability = new();
        EngineFixture.Engine.GamePack.AbilityControl.RegisterAbility(ability);
        GuardedTroop attackerTroop = new() { Holder = EngineFixture.Engine };
        TacticalBattleUnit attacker = arena.Place(attackerTroop, x: 8, y: 8, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        attacker.MovePoints = 4;
        int defenderX = 0;
        int defenderY = 0;
        HexGeometry.CenterHexNumberToHex(8, 8, hexNumber: 1, ref defenderX, ref defenderY);
        GuardedTroop defenderTroop = new() { Holder = EngineFixture.Engine };
        _ = arena.Place(defenderTroop, x: defenderX, y: defenderY, sprite: new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine });
        CombatAbilityTouchMoveTokenEvent token = new(null) { Holder = EngineFixture.Engine, AbilityId = AbilityId.Healing };
        _ = token.Path.Add(new PathStep(new MapCoordinate(X: (sbyte)defenderX, Y: (sbyte)defenderY, MapLevel: 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(8, 8, 0), MoveCost: 0));
        TokenExecutor executor = new(null);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            ExecuteResult step = ExecuteResult.Retry;
            for (int attempt = 0; attempt < 8 && ability.Created is null && step != ExecuteResult.Done; attempt++)
            {
                SetActionDone(attacker.UnitHexSprite);
                if (arena.Map.Effects.Count > 0)
                {
                    arena.Map.Effects[0].Done = true;
                }

                step = token.Execute(executor);
            }

            Assert.NotNull(ability.Created);
            Assert.Equal(ExecuteResult.Done, actual: step);
            DialogRequest shown = Assert.Single(dialogs.Requests);
            Assert.Equal("Error during Token ExeStrike", shown.Text);
            Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is InvalidOperationException);
            Assert.Equal(0, ability.Created.RefCount);
            Assert.Equal(0, attacker.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // Source and target are the same hex. NextStrike advances the strike and builds no effect.
    // The strike stays in progress.
    [Fact]
    public void ABreathOnTheSourceHexSkipsTheConeAndKeepsTheStrike()
    {
        using Arena arena = new();
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        TacticalBattleUnit unit = arena.PlaceUnit(x: 3, y: 4);
        unit.MovePoints = 3;
        CombatAbilityRangedTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.FireBreath,
            SourceX = 3,
            SourceY = 4,
            TargetX = 3,
            TargetY = 4,
        };
        TokenExecutor executor = new(null);
        executor.Events.Add(token);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            ExecuteResult step = executor.ExecuteTokenEvent(executor.Events[0]);
            Assert.Equal(ExecuteResult.Retry, actual: step);
            Assert.Empty(dialogs.Requests);
            Assert.DoesNotContain(errors.Entries, entry => entry.Level == LogLevel.Error);
            Assert.Empty(arena.Map.Effects);
            Assert.Equal(0, unit.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // Strike count 20. Each failed aim used to leave an effect with an empty path. The first frame
    // and the next executor pass both read path index -1. The token now reaches Done with no effect,
    // no dialog and no error log.
    [Fact]
    [Trait("Issue", "564")]
    public void ABreathOnTheUnitsHexFinishesWithNoCone()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 2, y: 2);
        unit.MovePoints = 3;
        CombatAbilityRangedTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.FireBreath,
            SourceX = 2,
            SourceY = 2,
            TargetX = 2,
            TargetY = 2,
        };
        // Completion records the current combat player's last hex. This unit is not that player.
        unit.SetCombatPlayer(1);
        FinishBreath(arena, token);
        Assert.Equal(0, unit.MovePoints);
    }

    // Shipped Fire Breath stores range 4, which ends at hex number 60. Range 8 is a mod. Hex number
    // 61 is the first row the direction table does not hold.
    [Fact]
    [Trait("Issue", "564")]
    public void AModBreathPastHex60FinishesWithNoCone()
    {
        using Arena arena = new();
        TacticalBattleUnit unit = arena.PlaceUnit(x: 10, y: 10);
        unit.MovePoints = 3;
        int targetX = 0;
        int targetY = 0;
        HexGeometry.CenterHexNumberToHex(10, 10, hexNumber: 61, ref targetX, ref targetY);
        Assert.Equal(61, HexGeometry.DeltaHexToHexNumber(10, 10, targetX, targetY));
        Assert.InRange(targetX, low: 0, high: 19);
        Assert.InRange(targetY, low: 0, high: 19);
        LongFireBreath spell = new(EngineFixture.Engine);
        EngineFixture.Engine.GamePack.SpellControl.RegisterSpell(spell);
        try
        {
            Assert.Equal(8, spell.CombatInfo.Range);
            CombatAbilityRangedTokenEvent token = new(null)
            {
                Holder = EngineFixture.Engine,
                AbilityId = AbilityId.SpellCasting,
                SpellId = spell.SpellId.Value,
                SourceX = 10,
                SourceY = 10,
                TargetX = targetX,
                TargetY = targetY,
            };
            // Completion records the current combat player's last hex. This unit is not that player.
            unit.SetCombatPlayer(1);
            FinishBreath(arena, token);
            Assert.Equal(0, unit.MovePoints);
        }
        finally
        {
            EngineFixture.Engine.GamePack.SpellControl.UnregisterSpell(spell);
        }
    }

    // Two tokens fail one after another. Each failure is an error.
    [Fact]
    public void TwoFailedTokensEachLogAtError()
    {
        using Arena arena = new();
        TacticalBattleUnit first = arena.PlaceUnit(x: 3, y: 4);
        TacticalBattleUnit second = arena.PlaceUnit(x: 5, y: 6);
        first.MovePoints = 3;
        second.MovePoints = 4;
        TokenExecutor executor = new(null);
        executor.Events.Add(RangedPastTheTable(x: 3, y: 4));
        executor.Events.Add(RangedPastTheTable(x: 5, y: 6));
        // The failure end stores the last hex when the unit is the current player. An empty
        // player list throws there, and that throw is a debug entry. One player keeps the count at zero.
        _ = new TacticalBattlePlayer(arena.Map.Combat!.CombatData.Players);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            ExecuteResult firstStep = executor.ExecuteTokenEvent(executor.Events[0]);
            if (firstStep is ExecuteResult.Done or ExecuteResult.DoneHalt)
            {
                executor.Events.Delete(0);
            }

            ExecuteResult secondStep = executor.ExecuteTokenEvent(executor.Events[0]);
            Assert.Equal(ExecuteResult.Done, actual: firstStep);
            Assert.Equal(ExecuteResult.Done, actual: secondStep);
            Assert.Equal(2, dialogs.Requests.Count);
            Assert.Equal(2, errors.Entries.Count(entry => entry.Level == LogLevel.Error && entry.EventId == 35_521 && entry.Error is IndexOutOfRangeException));
            Assert.Equal(0, errors.Entries.Count(entry => entry.Level == LogLevel.Debug && entry.EventId == 35_522));
            Assert.Equal(0, first.MovePoints);
            Assert.Equal(0, second.MovePoints);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // Assigning the map does not clear the site guard. A game load does, and the next failure
    // of the same site is an error again.
    [Fact]
    public void AGameLoadLogsTheFirstFailureOfASiteAtErrorAgain()
    {
        HostLog.ResetCaughtFailureSites();
        MapControl control = new(null!);
        control.MapChanged += ThrowSiteReset;
        string shown = "";
        Action<string> saved = LegacyApplication.MessageHandler;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        GameMap? previousMap = EngineFixture.Engine.HexSpriteMap;
        StrategicMap? previousStrategic = EngineFixture.Engine.StrategicMap;
        StrategicMap? previousCurrent = StrategicMap.Current;
        using StrategicMap created = new(null, holder: EngineFixture.Engine);
        try
        {
            LegacyApplication.MessageHandler = message => shown = message;
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            EngineFixture.Engine.SetHexSpriteMap(created);
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            EngineFixture.Engine.NoteInstalledGame();
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            Assert.Equal("Exception occurred during MapChanged event (TAoWMapControl)", shown);
            ErrorList.Entry[] hits = [.. errors.Entries.Where(entry => entry.Error is SiteReset)];
            Assert.Equal(4, hits.Length);
            Assert.Equal(LogLevel.Error, hits[0].Level);
            Assert.Equal(35_521, hits[0].EventId);
            Assert.Equal(LogLevel.Debug, hits[1].Level);
            Assert.Equal(35_522, hits[1].EventId);
            Assert.Equal(LogLevel.Debug, hits[2].Level);
            Assert.Equal(35_522, hits[2].EventId);
            Assert.Equal(LogLevel.Error, hits[3].Level);
            Assert.Equal(35_521, hits[3].EventId);
        }
        finally
        {
            EngineFixture.Engine.SetHexSpriteMap(previousMap);
            EngineFixture.Engine.StrategicMap = previousStrategic;
            StrategicMap.Current = previousCurrent;
            LegacyApplication.MessageHandler = saved;
            control.Dispose();
        }
    }

    // A detached read swaps the current map and then restores it. The running game keeps the guard.
    [Fact]
    public void ARunningGameKeepsTheSiteGuardAcrossADetachedRead()
    {
        HostLog.ResetCaughtFailureSites();
        MapControl control = new(null!);
        control.MapChanged += ThrowSiteReset;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        GameEngine engine = EngineFixture.Engine;
        GameMap? previousMap = engine.HexSpriteMap;
        StrategicMap? previousStrategic = engine.StrategicMap;
        StrategicMap? previousCurrent = StrategicMap.Current;
        using StrategicMap running = new(null, holder: engine);
        engine.SetHexSpriteMap(running);
        try
        {
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            byte[] bytes = GameFiles.Write(PreviewDocument());
            using MemoryStream stream = new(bytes);
            List<DroppedObject> dropped = [];
            GameMap? preview = engine.ReadDetachedMap(stream, dropped: dropped, fileName: "preview.oasg");
            preview?.Dispose();
            Assert.Same(running, engine.HexSpriteMap);
            control.StrategicMap_MapChanged(sender: null, e: new MapChangedEventArgs(default));
            ErrorList.Entry[] hits = [.. errors.Entries.Where(entry => entry.Error is SiteReset)];
            Assert.Equal(3, hits.Length);
            Assert.Equal(LogLevel.Error, hits[0].Level);
            Assert.Equal(35_521, hits[0].EventId);
            Assert.Equal(LogLevel.Debug, hits[1].Level);
            Assert.Equal(35_522, hits[1].EventId);
            Assert.Equal(LogLevel.Debug, hits[2].Level);
            Assert.Equal(35_522, hits[2].EventId);
        }
        finally
        {
            engine.SetHexSpriteMap(previousMap);
            engine.StrategicMap = previousStrategic;
            StrategicMap.Current = previousCurrent;
            control.Dispose();
        }
    }

    private static JsonObject PreviewDocument()
    {
        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("MapLevel"))
            .Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(1))
            .Add("Height", new JsonInteger(1))
            .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer"))
            .Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(48))
            .Add("Height", new JsonInteger(1))
            .Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject players = new JsonObject().Add("Children", new JsonArray()
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(0)).Add("PlayerIndex", new JsonInteger(0)))
            .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("$slot", new JsonInteger(1)).Add("PlayerIndex", new JsonInteger(1))));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("StrategicMap"))
            .Add("Day", new JsonInteger(4))
            .Add("Players", players)
            .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(2)))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("save"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }

    // GetEnabled throws after the unit is bound. The failure end still unselects, clears both
    // selection fields, stores the last hex and logs the throw at debug.
    [Fact]
    public void AMeleeGetEnabledThrowClearsTheSelection()
    {
        using Arena arena = new();
        arena.Map.ExplorationEnabled = false;
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        (SecondEnabledThrows unit, CountingSprite sprite, TacticalBattlePlayer player) = PlaceThrowingUnit(arena);
        unit.SetUnit(new GuardedTroop { Holder = EngineFixture.Engine, ThrowOnDamage = true });
        _ = arena.PlaceUnit(x: 4, y: 4);
        TacticalBattleMeleeMoveTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(4, 4, 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(3, 4, 0), MoveCost: 0));
        RunLogged(errors =>
        {
            TokenExecutor executor = new(null);
            _ = token.Execute(executor);
            AssertSelectionCleared(sprite, player: player, unselectCount: 1, errors: errors);
        });
    }

    [Fact]
    public void ATouchGetEnabledThrowClearsTheSelection()
    {
        using Arena arena = new();
        arena.Map.ExplorationEnabled = false;
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        (_, CountingSprite sprite, TacticalBattlePlayer player) = PlaceThrowingUnit(arena);
        CombatAbilityTouchMoveTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.FromInt32(10_000),
        };
        _ = token.Path.Add(new PathStep(new MapCoordinate(4, 4, 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(3, 4, 0), MoveCost: 0));
        RunLogged(errors =>
        {
            TokenExecutor executor = new(null);
            _ = token.Execute(executor);
            AssertSelectionCleared(sprite, player: player, unselectCount: 1, errors: errors);
        });
    }

    [Fact]
    public void ARangedGetEnabledThrowClearsTheSelection()
    {
        using Arena arena = new();
        arena.Map.ExplorationEnabled = false;
        (_, CountingSprite sprite, TacticalBattlePlayer player) = PlaceThrowingUnit(arena);
        CombatAbilityRangedTokenEvent token = new(null)
        {
            Holder = EngineFixture.Engine,
            AbilityId = AbilityId.SpellCasting,
            SpellId = 10_000,
            SourceX = 3,
            SourceY = 4,
        };
        RunLogged(errors =>
        {
            TokenExecutor executor = new(null);
            executor.Events.Add(token);
            _ = executor.ExecuteTokenEvent(executor.Events[0]);
            AssertSelectionCleared(sprite, player: player, unselectCount: 2, errors: errors);
        });
    }

    [Fact]
    public void ACombatMoveGetEnabledThrowClearsTheSelection()
    {
        using Arena arena = new();
        arena.Map.ExplorationEnabled = false;
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        (_, CountingSprite sprite, TacticalBattlePlayer player) = PlaceThrowingUnit(arena);
        CombatMoveTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        _ = token.Path.Add(new PathStep(new MapCoordinate(4, 4, 0), MoveCost: 0));
        _ = token.Path.Add(new PathStep(new MapCoordinate(3, 4, 0), MoveCost: 0));
        RunLogged(errors =>
        {
            TokenExecutor executor = new(null);
            _ = token.Execute(executor);
            AssertSelectionCleared(sprite, player: player, unselectCount: 1, errors: errors);
        });
    }

    private static (SecondEnabledThrows Unit, CountingSprite Sprite, TacticalBattlePlayer Player) PlaceThrowingUnit(Arena arena)
    {
        RegisterCountingSprite();
        HostLog.ResetCaughtFailureSites();
        SecondEnabledThrows unit = new(null) { Holder = EngineFixture.Engine };
        unit.SetUnit(new Troop(null) { Holder = EngineFixture.Engine });
        unit.SetCombatPlayer(0);
        CountingSprite sprite = new(null) { Holder = EngineFixture.Engine };
        arena.PlaceExisting(unit, x: 3, y: 4, sprite: sprite);
        sprite.SelectedAbility = 7;
        sprite.SelectedSpell = 9;
        TacticalBattlePlayer player = new(arena.Map.Combat!.CombatData.Players)
        {
            LastX = 99,
            LastY = 99,
        };
        return (unit, sprite, player);
    }

    private static void RunLogged(Action<ErrorList> body)
    {
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new(minimum: LogLevel.Debug);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            body(errors);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    private static void AssertSelectionCleared(CountingSprite sprite, TacticalBattlePlayer player, int unselectCount, ErrorList errors)
    {
        Assert.Equal(-1, sprite.SelectedAbility);
        Assert.Equal(-1, sprite.SelectedSpell);
        Assert.Equal(unselectCount, sprite.UnselectCount);
        Assert.Equal(sprite.HexX, player.LastX);
        Assert.Equal(sprite.HexY, player.LastY);
        Assert.NotEqual(99, player.LastX);
        Assert.Contains(errors.Entries, filter: entry => entry.Level == LogLevel.Debug && entry.EventId == 35_522 && entry.Error is InvalidOperationException);
    }

    private static bool s_unselectThrowsRegistered;

    private static bool s_countingSpriteRegistered;

    // FindOwnedChild reads every child's engine class. The counting sprite shares the tactical
    // unit sprite class id, so that walk still returns it.
    private static void RegisterCountingSprite()
    {
        if (s_countingSpriteRegistered)
        {
            return;
        }

        _ = EngineClass.Register(TacticalBattleUnitHexSprite.ClassId, static owner => new CountingSprite(owner));
        s_countingSpriteRegistered = true;
    }

    // FindOwnedChild reads every child's engine class. The throwing sprite shares the tactical
    // unit sprite class id, so that walk still returns it.
    private static void RegisterUnselectThrows()
    {
        if (s_unselectThrowsRegistered)
        {
            return;
        }

        _ = EngineClass.Register(TacticalBattleUnitHexSprite.ClassId, static owner => new UnselectThrows(owner));
        s_unselectThrowsRegistered = true;
    }

    private static void SetActionDone(TacticalBattleUnitHexSprite? sprite)
    {
        Assert.NotNull(sprite);
        MethodInfo? setter = typeof(TacticalBattleUnitHexSprite).GetProperty(nameof(TacticalBattleUnitHexSprite.ActionDone))!.GetSetMethod(nonPublic: true);
        Assert.NotNull(setter);
        _ = setter.Invoke(sprite, parameters: [true]);
    }

    private static bool LogbookHolds(TacticalBattle combat, CombatAction action)
    {
        CombatActionList actions = combat.Logbook!.Actions;
        for (int i = 0; i < actions.GetCount(); i++)
        {
            if (ReferenceEquals(actions.GetChild(i), action))
            {
                return true;
            }
        }

        return false;
    }

    private static CombatAbilityRangedTokenEvent RangedPastTheTable(int x, int y) => new(null)
    {
        Holder = EngineFixture.Engine,
        AbilityId = AbilityId.SpellCasting,
        SpellId = 10_000,
        SourceX = x,
        SourceY = y,
    };

    private static void ThrowOnMapChanged(ref readonly MapChangedInfo info)
    {
        _ = info.Level;
        throw new InvalidOperationException("subscriber");
    }

    private static void ThrowSiteRepeat(ref readonly MapChangedInfo info)
    {
        _ = info.Level;
        throw new SiteRepeat();
    }

    private static void ThrowSiteReset(ref readonly MapChangedInfo info)
    {
        _ = info.Level;
        throw new SiteReset();
    }

    private static FieldInfo RequireField(Type type, string name)
    {
        FieldInfo? field = type.GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.True(field is not null, userMessage: name);
        return field;
    }

    private sealed class ThrowingToken() : TokenEvent(null!)
    {
        public override ExecuteResult Execute(TokenExecutor tokenEvent)
        {
            _ = tokenEvent;
            throw new InvalidOperationException("token failed");
        }
    }

    private static void FinishBreath(Arena arena, CombatAbilityRangedTokenEvent token)
    {
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable worldScope = EngineFixture.UseMap(strategicMap);
        TokenExecutor executor = new(null);
        executor.Events.Add(token);
        RecordingDialogs dialogs = new();
        IDialogService? previous = RtlHost.Dialogs;
        RtlHost.Dialogs = dialogs;
        ErrorList errors = new();
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);
        try
        {
            ExecuteResult last = ExecuteResult.Retry;
            int passes = 0;
            while (passes < 40 && executor.Events.Count > 0)
            {
                passes++;
                last = executor.ExecuteTokenEvent(executor.Events[0]);
                BattleEffectSprite[] pumping = [.. arena.Map.Effects];
                foreach (BattleEffectSprite effect in pumping)
                {
                    effect.NewFrame(sender: null, e: EventArgs.Empty);
                }

                if (last is ExecuteResult.Done or ExecuteResult.DoneHalt)
                {
                    executor.Events.Delete(0);
                }
            }

            Assert.Equal(ExecuteResult.Done, actual: last);
            Assert.Equal(0, executor.Events.Count);
            Assert.Empty(dialogs.Requests);
            Assert.DoesNotContain(errors.Entries, filter: entry => entry.Level == LogLevel.Error);
            Assert.Empty(arena.Map.Effects);
            // Twenty failed strikes advance the index once each. State 0 takes the first advance.
            // Each later pass takes one more while the index is below the count. The pass that
            // finds the index at the count sets Done, so the pass count is the strike count plus one.
            int strikeCount = (int)RequireField(typeof(CombatAbilityRangedTokenEvent), name: "_strikeCount").GetValue(token)!;
            int strikeIndex = (int)RequireField(typeof(CombatAbilityRangedTokenEvent), name: "_strikeIndex").GetValue(token)!;
            Assert.Equal(20, actual: strikeCount);
            Assert.Equal(strikeCount, actual: strikeIndex);
            Assert.Equal(strikeCount + 1, actual: passes);
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    // Range 8 reaches hex numbers past 60. Shipped Fire Breath stores range 4.
    private sealed class LongFireBreath : FireBreath
    {
        public LongFireBreath(EngineObject holder) : base(owner: null!, holder: holder)
        {
            SpellCombatInfo info = CombatInfo;
            info.Range = 8;
            CombatInfo = info;
        }
    }

    private sealed class Arena : IDisposable
    {
        private readonly IDisposable _combatScope;
        private readonly MapContainer _container;

        public Arena()
        {
            Map = new CombatMap(null, holder: EngineFixture.Engine);
            _combatScope = EngineFixture.UseCombatMap(Map);
            _container = new MapContainer(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(_container);
            level.CreateMapFieldList(20, 20);
            _container.Map = Map;
            Map.MapContainer = _container;
            // Unselect reads the level's map. Attach stores it. Without that read the state throws
            // before SpellTypes, and the traced index is never reached.
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            _container.Width = 20;
            _container.Height = 20;
            _container.LevelCount = 1;
            for (int x = 0; x < 20; x++)
            {
                for (int y = 0; y < 20; y++)
                {
                    MapField field = level.Field[x, y];
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)TerrainType.Grass));
                    field.OverlayType = null;
                }
            }

            TacticalBattle combat = new(null) { Holder = EngineFixture.Engine };
            Map.SetCombat(combat);
        }

        public CombatMap Map { get; }

        public TacticalBattleUnit PlaceUnit(int x, int y, TacticalBattleUnitHexSprite? sprite = null)
        {
            Troop troop = new(null) { Holder = EngineFixture.Engine };
            TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine };
            unit.SetUnit(troop);
            unit.SetCombatPlayer(0);
            PlaceExisting(unit, x, y, sprite);
            return unit;
        }

        public void PlaceExisting(TacticalBattleUnit unit, int x, int y, TacticalBattleUnitHexSprite? sprite = null)
        {
            TacticalBattleUnitHexSprite placed = sprite ?? new TacticalBattleUnitHexSprite(null) { Holder = EngineFixture.Engine };
            placed.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            placed.SetOwner(field);
        }

        public void Dispose() => _combatScope.Dispose();
    }

    private sealed class RecordingDialogs : IDialogService
    {
        public List<DialogRequest> Requests { get; } = [];

        public int Show(DialogRequest request)
        {
            Requests.Add(request);
            return request.DefaultResult;
        }
    }

    private sealed class ErrorList(LogLevel minimum = LogLevel.Error) : ILoggerProvider
    {
        public List<Entry> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Logger(Entries, minimum: minimum);

        public void Dispose()
        {
        }

        public sealed record Entry(LogLevel Level, string Message, Exception? Error, int EventId);

        private sealed class Logger(List<Entry> entries, LogLevel minimum) : ILogger
        {
            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => Empty.Instance;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= minimum)
                {
                    entries.Add(new Entry(logLevel, Message: formatter(state, exception), Error: exception, EventId: eventId.Id));
                }
            }

            private sealed class Empty : IDisposable
            {
                public static Empty Instance { get; } = new();

                public void Dispose()
                {
                }
            }
        }
    }

    private sealed class SiteRepeat : Exception
    {
        public SiteRepeat()
            : base("repeat")
        {
        }
    }

    private sealed class SiteReset : Exception
    {
        public SiteReset()
            : base("map reset")
        {
        }
    }

    private sealed class ReadableMelee(CustomNode? owner) : TacticalBattleMeleeMoveTokenEvent(owner), IMeleeStrikeHolder
    {
        public StrikeCombatAction? Held => Strike;

        public StrikeCombatAction? Recorded { get; private set; }

        public void JumpTo(TokenStep step) => Step = step;

        // The failure end clears Strike. This copy stays so the test can read the released action.
        void IMeleeStrikeHolder.HoldStrike(StrikeCombatAction action)
        {
            Recorded = action;
            Strike = action;
        }
    }

    // The damage role always hits. ExecuteDamage marks the unit, and the next enabled read throws.
    // That read is the token's check after ExecuteCombatAction returns.
    private sealed class ThrowsAfterDamage(CustomNode? owner) : TacticalBattleUnit(owner)
    {
        private bool _applied;

        public override int ExecuteDamageRole(int attack, int damage, DamageTypes damageTypes)
        {
            _ = attack;
            _ = damageTypes;
            return damage;
        }

        public override int ExecuteDamage(int damage)
        {
            _ = damage;
            _applied = true;
            SetHitPoints(10);
            return 1;
        }

        public override bool GetEnabled() => _applied ? throw new InvalidOperationException("after execute") : base.GetEnabled();
    }

    // A constant hit. ExecuteDamage skips the death animation so the logged strike stays held.
    private sealed class AlwaysHits(CustomNode? owner) : TacticalBattleUnit(owner)
    {
        public override int ExecuteDamageRole(int attack, int damage, DamageTypes damageTypes)
        {
            _ = attack;
            _ = damageTypes;
            return damage;
        }

        public override int ExecuteDamage(int damage)
        {
            _ = damage;
            SetHitPoints(10);
            return 1;
        }
    }

    private sealed class UnselectThrows(CustomNode? owner) : TacticalBattleUnitHexSprite(owner)
    {
        public bool Arm { get; set; }

        public override void Unselect()
        {
            if (Arm)
            {
                throw new InvalidOperationException("unselect");
            }

            base.Unselect();
        }
    }

    private sealed class ReleasedTouchAction(CustomNode? owner) : CombatAction(owner!)
    {
        public override bool TouchSucceeded => throw new InvalidOperationException("touch");
    }

    private sealed class ThrowingTouchAbility : Ability
    {
        public ThrowingTouchAbility()
            : base(owner: null, holder: EngineFixture.Engine, abilityId: AbilityId.Healing)
        {
        }

        public ReleasedTouchAction? Created { get; private set; }

        public override CombatAction? CreateTouchMoveCombatAction(CombatUnit source, CombatUnit? target)
        {
            _ = source;
            _ = target;
            ReleasedTouchAction created = new(null) { Holder = CreationHolder() };
            Created = created;
            return created;
        }
    }

    private sealed class SecondEnabledThrows(CustomNode? owner) : TacticalBattleUnit(owner)
    {
        public override bool GetEnabled() => throw new InvalidOperationException("enabled");
    }

    private sealed class CountingSprite(CustomNode? owner) : TacticalBattleUnitHexSprite(owner)
    {
        public int UnselectCount { get; private set; }

        public override void Unselect() => UnselectCount += 1;
    }

    private sealed class GuardedTroop : Troop
    {
        public GuardedTroop()
            : base(null)
        {
        }

        public bool ThrowOnDamage { get; set; }

        public override int GetAttack() => 4;

        public override int GetDamage() => ThrowOnDamage ? throw new InvalidOperationException("damage") : 4;

        public override int GetDefense() => 0;

        public override int GetResistance() => 0;

        public override int GetHitPoints() => 10;

        public override int GetHits() => 10;

        public override DamageTypes GetImmunityTypes() => DamageTypes.None;

        public override DamageTypes GetProtectionTypes() => DamageTypes.None;

        public override bool GetAbilityEnabled(AbilityId abilityId) => abilityId == AbilityId.Strike;
    }

    private sealed class MeleeArena : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _combatScope;
        private readonly MapContainer _container;

        public MeleeArena()
        {
            GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
            pack.AbilityControl.RegisterAbility(new StrikeAbility(null, holder: EngineFixture.Engine));
            _packScope = EngineFixture.UsePack(pack);
            Map = new CombatMap(null, holder: EngineFixture.Engine);
            _combatScope = EngineFixture.UseCombatMap(Map);
            _container = new MapContainer(null) { Holder = EngineFixture.Engine };
            MapLevel level = new(_container);
            level.CreateMapFieldList(20, 20);
            _container.Map = Map;
            Map.MapContainer = _container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            _container.Width = 20;
            _container.Height = 20;
            _container.LevelCount = 1;
            for (int x = 0; x < 20; x++)
            {
                for (int y = 0; y < 20; y++)
                {
                    MapField field = level.Field[x, y];
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)TerrainType.Grass));
                    field.OverlayType = null;
                }
            }

            Combat = new TacticalBattle(null) { Holder = EngineFixture.Engine };
            Map.SetCombat(Combat);
        }

        public CombatMap Map { get; }

        public TacticalBattle Combat { get; }

        public TacticalBattleUnit Place(Troop troop, int x, int y, TacticalBattleUnitHexSprite sprite)
        {
            TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = Combat };
            unit.SetUnit(troop);
            unit.SetCombatPlayer(0);
            sprite.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwner(field);
            return unit;
        }

        public TacticalBattleUnit PlaceExisting(TacticalBattleUnit unit, int x, int y, TacticalBattleUnitHexSprite sprite)
        {
            sprite.Initialize(unit);
            MapField field = _container.MapLevels[0].Field[x, y];
            sprite.SetOwner(field);
            return unit;
        }

        public void Dispose()
        {
            _combatScope.Dispose();
            _packScope.Dispose();
        }
    }
}
