using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// Headless tests of network-only branches for troop holds (issue 334 package c).
/// Covers TerminatePlayerTokenEvent with armies on the open map, on a city field and on a mine field,
/// ArmyCombatMoveTokenEvent.SetupCombat under ConnectionType == Network,
/// validated UnitSpellTokenEvent target release on clear,
/// TokenPackageDistributor and PlayerCommunicator receive through execution of a delivered terminate event,
/// the turn timer, and remote SetupControl lobby and game-start SetupMap handling.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class NetworkTroopHoldTests
{
    [Theory]
    [InlineData(PlayMode.Turn, false)]
    [InlineData(PlayMode.Turn, true)]
    [InlineData(PlayMode.Simultaneous, false)]
    [InlineData(PlayMode.Simultaneous, true)]
    public void TerminatePlayerLeavesArmiesInMapCitiesAndSitesIntact(PlayMode playMode, bool leavingIsSeated)
    {
        PlayerId leaving = PlayerId.Player2;
        using NetworkWorld world = new(
            playMode: playMode,
            seatedPlayer: leavingIsSeated ? leaving : PlayerId.Player1,
            currentPlayer: playMode == PlayMode.Turn ? leaving : PlayerId.Independent);

        // Open-map army with a regular unit, a registered hero and the leaving player's leader.
        (Army mapArmy, Unit mapUnit) = world.PlaceArmy(x: 1, y: 1, player: leaving);
        Hero mapHero = world.AddHero(mapArmy, player: leaving);
        Leader mapLeader = world.AttachLeader(mapArmy, player: leaving);

        // City owned by the leaving player with a garrison army on the city field.
        City city = world.PlaceCity(x: 2, y: 1, player: leaving);
        (Army cityArmy, Unit cityUnit) = world.PlaceArmy(x: 2, y: 1, player: leaving);

        // Player-owned site with a garrison army on the site field.
        Mine mine = world.PlaceMine(x: 3, y: 1, player: leaving);
        (Army mineArmy, Unit mineUnit) = world.PlaceArmy(x: 3, y: 1, player: leaving);

        // Exploration site (dungeon) with independent defenders and prisoners armies.
        (Dungeon dungeon, Unit defenderUnit, Unit prisonerUnit) = world.PlaceDungeonWithSiteArmies(x: 3, y: 3);

        // Remaining human player's army so the map has another active participant.
        (Army otherArmy, Unit otherUnit) = world.PlaceArmy(x: 1, y: 3, player: PlayerId.Player1);

        Assert.Empty(InvariantChecks.Check(world.Invariants));

        List<TroopSnapshot> before = Snapshot(
            mapUnit,
            mapHero,
            mapLeader,
            cityUnit,
            mineUnit,
            defenderUnit,
            prisonerUnit,
            otherUnit);

        bool exitCallbackCalled = false;
        ExitGameMode callbackMode = ExitGameMode.Load;
        bool callbackExited = false;
        List<MessageEventLog> messageLogs = [];
        void RecordLog(object? sender, ExecuteEventLogEventArgs e)
        {
            if (e.Info.Log is MessageEventLog message)
            {
                messageLogs.Add(message);
            }
        }

        world.Map.ExecutingEventLog += RecordLog;
        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            TerminatePlayerTokenEvent terminate = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = leaving,
                ExitMode = ExitGameMode.Exit,
                ExitCallback = (mode, exited) =>
                {
                    exitCallbackCalled = true;
                    callbackMode = mode;
                    callbackExited = exited;
                }
            };

            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(terminate);
            Assert.Equal(ExecuteResult.Done, result);
            _ = terminate.Release();
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
            world.Map.ExecutingEventLog -= RecordLog;
        }

        // The original turns the leaving human into Cpu3, switches RemotePCC to Global/0 and leaves
        // every army, city, site and troop intact under that player (MoveT.PAS:3255-3284).
        Player leavingPlayer = world.Map.Players[leaving];
        Assert.Equal(PlayerType.Cpu3, leavingPlayer.PlayerType);
        Assert.Equal(PlayerStatus.Playing, leavingPlayer.Status);
        PlayerCommunicationSettings slot = world.Remote.GetPlayers(PlayerIdExtensions.ToOriginal(leaving));
        Assert.Equal(ConnectionMode.Global, slot.ConnectionMode);
        Assert.Equal(0, slot.SystemId);
        Assert.Equal(-1, world.Map.Players.HumanPlayers.IndexOf((byte)PlayerIdExtensions.ToOriginal(leaving)));
        Assert.Equal(-1, world.Map.Players.LocalHumanPlayers.IndexOf((byte)PlayerIdExtensions.ToOriginal(leaving)));
        Assert.NotEqual(-1, world.Map.Players.ActivePlayers.IndexOf((byte)PlayerIdExtensions.ToOriginal(leaving)));

        if (playMode == PlayMode.Turn)
        {
            Assert.NotEqual(leaving, world.Map.CurrentPlayer);
        }

        if (leavingIsSeated)
        {
            Assert.True(world.Map.ExitPending);
            Assert.True(exitCallbackCalled);
            Assert.Equal(ExitGameMode.Exit, callbackMode);
            Assert.True(callbackExited);
        }
        else
        {
            Assert.False(world.Map.ExitPending);
            Assert.False(exitCallbackCalled);
            Assert.Contains(messageLogs, log => log.Message.Count > 0 && log.Message[0].Contains("left the game", comparisonType: StringComparison.Ordinal));
        }

        // Armies on the open map, on the city field and on the mine field stay owned by the leaving player,
        // and the leaving player keeps its army list, structure list and leader pointer (MoveT.PAS:3255-3284).
        Assert.False(mapArmy.IsDisposed);
        Assert.False(cityArmy.IsDisposed);
        Assert.False(mineArmy.IsDisposed);
        Assert.False(otherArmy.IsDisposed);
        Assert.Equal(leaving, mapArmy.Player);
        Assert.Equal(leaving, cityArmy.Player);
        Assert.Equal(leaving, mineArmy.Player);
        Assert.Equal(leaving, city.Player);
        Assert.Equal(leaving, mine.Player);
        Assert.Same(mapArmy, world.Field(1, 1).GetArmyHexSprite()?.Army);
        Assert.Same(cityArmy, world.Field(2, 1).GetArmyHexSprite()?.Army);
        Assert.Same(mineArmy, world.Field(3, 1).GetArmyHexSprite()?.Army);
        Assert.Equal(3, leavingPlayer.Armies.GetCount());
        Assert.NotEqual(-1, leavingPlayer.Armies.Holder.FindChildIndex(mapArmy));
        Assert.NotEqual(-1, leavingPlayer.Armies.Holder.FindChildIndex(cityArmy));
        Assert.NotEqual(-1, leavingPlayer.Armies.Holder.FindChildIndex(mineArmy));
        Assert.Equal(2, leavingPlayer.Structures.GetCount());
        Assert.NotEqual(-1, leavingPlayer.Structures.FindChildIndex(city));
        Assert.NotEqual(-1, leavingPlayer.Structures.FindChildIndex(mine));
        Assert.Same(mapLeader, leavingPlayer.Leader);
        Assert.False(dungeon.GetDefenders().IsDisposed);
        Assert.False(dungeon.Prisoners.IsDisposed);

        // No troop is removed, transferred, disposed or held by a dead holder.
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.True(EngineFixture.Engine.Hooks.Invariants.CheckCount > checksBefore);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void TerminatePlayerHandedToAICompletesFirstAITurnWithoutLeakingTroops()
    {
        PlayerId leaving = PlayerId.Player2;
        using NetworkWorld world = new(
            playMode: PlayMode.Turn,
            seatedPlayer: PlayerId.Player1,
            currentPlayer: leaving);
        world.Map.AIGroupManager.RegisterAIGroupClasses(
        [
            AIGroupClass.Of<DefenderAIGroup>(),
            AIGroupClass.Of<AggressorAIGroup>(),
            AIGroupClass.Of<ExpanderAIGroup>(),
            AIGroupClass.Of<ScorcherAIGroup>(),
            AIGroupClass.Of<NormalAIGroup>(),
            AIGroupClass.Of<SkirmishAIGroup>(),
            AIGroupClass.Of<PassiveAIGroup>(),
            AIGroupClass.Of<SuicidalAIGroup>(),
            AIGroupClass.Of<FortifyAIGroup>(),
            AIGroupClass.Of<TransportAIGroup>(),
            AIGroupClass.Of<HuntAIGroup>(),
        ]);

        // Human Player 2 owns an open-map army (unit, hero, leader), a city garrison and a mine garrison.
        (Army mapArmy, Unit mapUnit) = world.PlaceArmy(x: 1, y: 1, player: leaving);
        Hero mapHero = world.AddHero(mapArmy, player: leaving);
        Leader mapLeader = world.AttachLeader(mapArmy, player: leaving);
        _ = world.PlaceCity(x: 2, y: 1, player: leaving);
        (_, Unit cityUnit) = world.PlaceArmy(x: 2, y: 1, player: leaving);
        _ = world.PlaceMine(x: 3, y: 1, player: leaving);
        (_, Unit mineUnit) = world.PlaceArmy(x: 3, y: 1, player: leaving);
        (_, Unit otherUnit) = world.PlaceArmy(x: 1, y: 3, player: PlayerId.Player1);
        world.Map.Players[leaving].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.Peace);
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(leaving, value: DiplomaticRelation.Peace);

        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(mapUnit, mapHero, mapLeader, cityUnit, mineUnit, otherUnit);

        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            TerminatePlayerTokenEvent terminate = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = leaving,
                ExitMode = ExitGameMode.Exit,
            };
            Assert.Equal(ExecuteResult.Done, world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(terminate));
            _ = terminate.Release();

            // Handing the seat to AI ended leaving's Turn-mode turn. Advance naturally through the
            // remaining seats so leaving enters its first full AI turn cleanly.
            Player leavingPlayer = world.Map.Players[leaving];
            Assert.Equal(PlayerType.Cpu3, leavingPlayer.PlayerType);
            Assert.NotEqual(leaving, world.Map.CurrentPlayer);

            int turnAdvanceGuard = 0;
            while (world.Map.CurrentPlayer != leaving && turnAdvanceGuard < 10)
            {
                EndTurnTokenEvent endTurn = new(null)
                {
                    Holder = EngineFixture.Engine,
                    Player = world.Map.CurrentPlayer,
                    Day = world.Map.Day,
                };
                Assert.Equal(ExecuteResult.Done, world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(endTurn));
                _ = endTurn.Release();
                for (int drain = 0; drain < 10; drain++)
                {
                    world.Map.TokenManager.Process();
                }

                turnAdvanceGuard += 1;
            }

            Assert.Equal(leaving, world.Map.CurrentPlayer);
            Assert.Equal(leaving, world.Map.AIExecutor.Player);
            Assert.True(world.Map.AIExecutor.Drives(leaving));

            int cyclesBefore = world.Map.AIExecutor.ProcessCycles;
            int steps = 0;
            while (world.Map.CurrentPlayer == leaving && steps < 200)
            {
                world.Map.AIExecutor.Process();
                world.Map.TokenManager.Process();
                steps += 1;
            }

            Assert.True(world.Map.AIExecutor.ProcessCycles > cyclesBefore);
            Assert.NotEqual(leaving, world.Map.CurrentPlayer);
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
        }

        // At least one handed-over troop ends the turn adopted into an AI group (not a vacuous pass).
        Assert.Contains(before, snapshot => snapshot.Player == leaving && snapshot.Troop.Group is not null);

        // A troop adopted into an AI group stays in that group and stays alive.
        foreach (TroopSnapshot snapshot in before)
        {
            Troop troop = snapshot.Troop;
            Assert.False(troop.IsDisposed);
            Assert.False(troop.IsRetired);
            Assert.NotNull(troop.Owner);
            Assert.Equal(snapshot.Player, troop.Player);
            if (troop.Group is not null)
            {
                bool inGroup = troop.Group.Units.IndexOf(troop) != -1 || ReferenceEquals(troop.Group.Transporter, troop);
                Assert.True(inGroup);
            }
        }

        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Theory]
    [InlineData(GameSettings.CombatResolveMode.AlwaysFastBattle, CombatType.Fast, false)]
    [InlineData(GameSettings.CombatResolveMode.AlwaysTacticalBattle, CombatType.Tactical, true)]
    [InlineData(GameSettings.CombatResolveMode.Choose, CombatType.Tactical, true)]
    public void NetworkSetupCombatDefenderChoosesWhenAttackerIsAI(
        GameSettings.CombatResolveMode resolveMode,
        CombatType expectedCombatType,
        bool splitSelection)
    {
        // Attacker Player 1 is AI (Cpu3 on Global/0), defender Player 2 is the seated local human.
        // SetupCombat picks the human defender as chooser, clears defender's local queue, finishes the
        // attacker's split move, and recreates the move on the defender's TokenControl (watch list items 4 and 5).
        using NetworkWorld world = new(
            playMode: PlayMode.Turn,
            seatedPlayer: PlayerId.Player2,
            currentPlayer: PlayerId.Player1);
        world.SetCombatResolveMode(resolveMode);
        world.Map.VictoryMode = 2;
        world.Map.Players[PlayerId.Player1].PlayerType = PlayerType.Cpu3;
        world.Remote.SetConnectionMode(1, mode: ConnectionMode.Global);
        world.Remote.SetSystemId(1, systemId: 0);
        world.Map.Players.Update();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        (Army attackerArmy, Unit attackerFirst) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit attackerSecond = world.NewWalkingUnit(PlayerId.Player1);
        world.Join(attackerArmy, troop: attackerSecond);
        (Army defenderArmy, Unit defenderUnit) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);

        TokenControl defenderControl = world.Map.TokenManager!.GetTokenControl(PlayerId.Player2)!;
        UnitSpellTokenEvent queuedSpell = new(null) { Holder = EngineFixture.Engine };
        queuedSpell.TargetUnitIds.Add(attackerFirst.UnitId);
        defenderControl.AddEvent(queuedSpell);
        _ = queuedSpell.Release();
        Assert.Equal(1, defenderControl.GetCount());

        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(attackerFirst, attackerSecond, defenderUnit);

        CombatTypeRequestEventLog? capturedRequest = null;
        ExecuteDoneEvent? capturedDone = null;
        void CaptureLog(object? sender, ExecuteEventLogEventArgs e)
        {
            if (e.Info.Log is CombatTypeRequestEventLog request)
            {
                capturedRequest = request;
                capturedDone = e.Info.Done;
            }
        }

        world.Map.ExecutingEventLog += CaptureLog;
        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            ArmyHexSprite attackerSprite = world.Field(2, 2).GetArmyHexSprite()!;
            MovePath path = [];
            _ = path.AddMapCoordinate(3, 2, mapLevel: 0);
            _ = path.AddMapCoordinate(2, 2, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
            int selection = splitSelection ? 1 : 0b11;
            Assert.True(move.Setup(attackerSprite, selection: selection, path: path, mode: ArmyMoveModes.None));

            ExecuteResult result = ExecuteResult.Retry;
            for (int step = 0; step < 8 && result == ExecuteResult.Retry; step++)
            {
                result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(move);
            }

            Assert.Equal(ExecuteResult.Done, result);

            // Release the old move before driving Choose callback to prove request and recreated move stay valid (item 4).
            _ = move.Release();

            if (resolveMode == GameSettings.CombatResolveMode.Choose)
            {
                Assert.NotNull(capturedRequest);
                Assert.NotNull(capturedDone);
                Assert.Equal(1, capturedRequest.AttackerPlayer);
                Assert.Equal(2, capturedRequest.DefenderPlayer);
                capturedRequest.Select(expectedCombatType);
                capturedDone(capturedRequest);
            }
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
            world.Map.ExecutingEventLog -= CaptureLog;
        }

        Assert.Equal(2, defenderControl.GetCount());
        _ = Assert.IsType<CombatFlowControlTokenEvent>(defenderControl[0]);
        ArmyCombatMoveTokenEvent recreated = Assert.IsType<ArmyCombatMoveTokenEvent>(defenderControl[1]);
        Assert.Equal(expectedCombatType, (CombatType)MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.GetValue(recreated)!);
        Assert.Same(world.Field(2, 2).GetArmyHexSprite(), recreated.ArmyHexSprite);

        Assert.False(attackerArmy.IsDisposed);
        Assert.False(defenderArmy.IsDisposed);
        Assert.Same(attackerArmy, world.Field(2, 2).GetArmyHexSprite()?.Army);
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Theory]
    [InlineData(GameSettings.CombatResolveMode.AlwaysFastBattle, CombatType.Fast, false)]
    [InlineData(GameSettings.CombatResolveMode.AlwaysTacticalBattle, CombatType.Tactical, true)]
    [InlineData(GameSettings.CombatResolveMode.Choose, CombatType.Fast, true)]
    public void NetworkSetupCombatClearsEventsRetrievesArmyAndRecreatesMoveWithoutLeakingTroops(
        GameSettings.CombatResolveMode resolveMode,
        CombatType expectedCombatType,
        bool splitSelection)
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        world.SetCombatResolveMode(resolveMode);
        world.Map.VictoryMode = 2;
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        (Army attackerArmy, Unit attackerFirst) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit attackerSecond = world.NewWalkingUnit(PlayerId.Player1);
        world.Join(attackerArmy, troop: attackerSecond);
        (Army defenderArmy, Unit defenderUnit) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);

        // Queue an unvalidated UnitSpellTokenEvent carrying only the integer TargetUnitIds list so
        // the network branch exercises TokenControl.ClearEvents before recreating the combat move.
        // The internal UnitUserList populates only during TokenExecutor Validate.
        TokenControl control = world.Map.TokenManager!.GetTokenControl(PlayerId.Player1)!;
        UnitSpellTokenEvent queuedSpell = new(null) { Holder = EngineFixture.Engine };
        queuedSpell.TargetUnitIds.Add(defenderUnit.UnitId);
        control.AddEvent(queuedSpell);
        _ = queuedSpell.Release();
        Assert.Equal(1, control.GetCount());

        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(attackerFirst, attackerSecond, defenderUnit);

        CombatTypeRequestEventLog? capturedRequest = null;
        ExecuteDoneEvent? capturedDone = null;
        void CaptureLog(object? sender, ExecuteEventLogEventArgs e)
        {
            if (e.Info.Log is CombatTypeRequestEventLog request)
            {
                capturedRequest = request;
                capturedDone = e.Info.Done;
            }
        }

        world.Map.ExecutingEventLog += CaptureLog;
        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            ArmyHexSprite attackerSprite = world.Field(2, 2).GetArmyHexSprite()!;
            MovePath path = [];
            _ = path.AddMapCoordinate(3, 2, mapLevel: 0);
            _ = path.AddMapCoordinate(2, 2, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
            int selection = splitSelection ? 1 : 0b11;
            Assert.True(move.Setup(attackerSprite, selection: selection, path: path, mode: ArmyMoveModes.None));

            // Execute through TokenExecutor so Validate, InitializeMove (splitting when partial),
            // SetupCombat (ProbeCombatParties, ClearEvents, CreateId, FinishMove, RequestCombatTypeCallback,
            // RetrieveArmy, recreated ArmyCombatMoveTokenEvent) and InvariantChecks all run.
            ExecuteResult result = ExecuteResult.Retry;
            for (int step = 0; step < 8 && result == ExecuteResult.Retry; step++)
            {
                result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(move);
            }

            Assert.Equal(ExecuteResult.Done, result);

            if (resolveMode == GameSettings.CombatResolveMode.Choose)
            {
                Assert.NotNull(capturedRequest);
                Assert.NotNull(capturedDone);
                capturedRequest.Select(expectedCombatType);
                capturedDone(capturedRequest);
            }

            _ = move.Release();
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
            world.Map.ExecutingEventLog -= CaptureLog;
        }

        // The prior UnitSpellTokenEvent was cleared, and the callback queued CombatFlowControlTokenEvent
        // and the recreated ArmyCombatMoveTokenEvent.
        Assert.Equal(2, control.GetCount());
        _ = Assert.IsType<CombatFlowControlTokenEvent>(control[0]);
        ArmyCombatMoveTokenEvent recreated = Assert.IsType<ArmyCombatMoveTokenEvent>(control[1]);
        Assert.Equal(expectedCombatType, (CombatType)MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.GetValue(recreated)!);
        Assert.Same(world.Field(2, 2).GetArmyHexSprite(), recreated.ArmyHexSprite);

        // Both split and full selections leave every troop on its live army with its original ref count.
        Assert.False(attackerArmy.IsDisposed);
        Assert.False(defenderArmy.IsDisposed);
        Assert.Same(attackerArmy, world.Field(2, 2).GetArmyHexSprite()?.Army);
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.True(EngineFixture.Engine.Hooks.Invariants.CheckCount > checksBefore);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void NetworkSetupCombatRemoteClientFinishesSplitMoveWithoutLeakingTroops()
    {
        // On a remote peer whose SeatedPlayer is not the attacking human, SetupCombat takes the
        // non-seated branch (FinishMove and ArmyHexSprite = null) without clearing remote queues
        // or creating a CombatTypeRequestEventLog.
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player2);
        world.Map.VictoryMode = 2;
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        (Army attackerArmy, Unit attackerFirst) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit attackerSecond = world.NewWalkingUnit(PlayerId.Player1);
        world.Join(attackerArmy, troop: attackerSecond);
        (Army defenderArmy, Unit defenderUnit) = world.PlaceArmy(x: 3, y: 2, player: PlayerId.Player2);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(attackerFirst, attackerSecond, defenderUnit);

        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            ArmyHexSprite attackerSprite = world.Field(2, 2).GetArmyHexSprite()!;
            MovePath path = [];
            _ = path.AddMapCoordinate(3, 2, mapLevel: 0);
            _ = path.AddMapCoordinate(2, 2, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(null) { Holder = EngineFixture.Engine };
            Assert.True(move.Setup(attackerSprite, selection: 1, path: path, mode: ArmyMoveModes.None));

            ExecuteResult result = ExecuteResult.Retry;
            for (int step = 0; step < 8 && result == ExecuteResult.Retry; step++)
            {
                result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(move);
            }

            Assert.Equal(ExecuteResult.Done, result);
            _ = move.Release();
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
        }

        Assert.Equal(0, world.Map.TokenManager.GetTokenControl(PlayerId.Player2).GetCount());
        Assert.False(attackerArmy.IsDisposed);
        Assert.False(defenderArmy.IsDisposed);
        Assert.Same(attackerArmy, world.Field(2, 2).GetArmyHexSprite()?.Army);
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.True(EngineFixture.Engine.Hooks.Invariants.CheckCount > checksBefore);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void TokenPackageDistributorReceiveAndDiscardLeaveTroopsUntouched()
    {
        using NetworkWorld world = new(playMode: PlayMode.Simultaneous, seatedPlayer: PlayerId.Player1);
        (Army firstArmy, Unit firstUnit) = world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army secondArmy, Unit secondUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player2);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(firstUnit, secondUnit);

        // Advance TokenCounter to 1 so a package with TokenCounter 0 exercises the stale-discard branch.
        TokenEvent advance = new(null) { Holder = EngineFixture.Engine };
        world.Map.TokenManager.TokenExecutor.AddSystemEvent(advance);
        _ = advance.Release();
        _ = world.Map.TokenManager.TokenExecutor.ProcessSystemTokenEvents();
        Assert.Equal(1, world.Map.TokenManager.TokenExecutor.TokenCounter);

        // Build a serialized TokenPackage from remote Player 2 holding one stale event (counter 0)
        // and three current troop-referencing events (counters 1, 2 and 3).
        using TokenPackage outgoing = new(null) { Holder = EngineFixture.Engine };
        outgoing.Sender = PlayerIdExtensions.ToOriginal(PlayerId.Player2);
        outgoing.Receiver = NetworkSession.AllPlayers;

        DisbandUnitTokenEvent staleDisband = new(null) { Holder = EngineFixture.Engine, UnitId = secondUnit.UnitId, TokenCounter = 0 };
        outgoing.TokenEvents.Add(staleDisband);
        _ = staleDisband.Release();

        DisbandUnitTokenEvent disband = new(null) { Holder = EngineFixture.Engine, UnitId = secondUnit.UnitId, TokenCounter = 1 };
        outgoing.TokenEvents.Add(disband);
        _ = disband.Release();

        UnitSpellTokenEvent spell = new(null) { Holder = EngineFixture.Engine, TokenCounter = 2 };
        spell.TargetUnitIds.Add(firstUnit.UnitId);
        outgoing.TokenEvents.Add(spell);
        _ = spell.Release();

        TerminatePlayerTokenEvent terminate = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player2, TokenCounter = 3 };
        outgoing.TokenEvents.Add(terminate);
        _ = terminate.Release();

        using MemoryStream wire = new();
        _ = EngineFixture.Engine.StoreEngineObject(wire, objectValue: outgoing, progress: null);
        byte[] bytes = wire.ToArray();

        // Deliver the packet once (counter 0 discarded as already executed, counters 1..3 accepted)
        // and a second time (counters 1..3 discarded as duplicates by TokenPackageDistributor).
        world.Remote.DataReceived(bytes, size: bytes.Length, systemId: NetworkWorld.RemoteSystemId);
        world.Remote.DataReceived(bytes, size: bytes.Length, systemId: NetworkWorld.RemoteSystemId);
        world.Map.PlayerCommunicator.Process();

        TokenControl remoteControl = world.Map.TokenManager.GetTokenControl(PlayerId.Player2);
        Assert.Equal(3, remoteControl.GetCount());
        _ = Assert.IsType<DisbandUnitTokenEvent>(remoteControl[0]);
        _ = Assert.IsType<UnitSpellTokenEvent>(remoteControl[1]);
        TerminatePlayerTokenEvent deliveredTerminate = Assert.IsType<TerminatePlayerTokenEvent>(remoteControl[2]);

        // Execute the delivered TerminatePlayerTokenEvent from the remote token control so network
        // delivery and player termination meet in one test, then clear the remaining two events.
        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(deliveredTerminate);
            Assert.Equal(ExecuteResult.Done, result);
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
        }

        Player leavingPlayer = world.Map.Players[PlayerId.Player2];
        Assert.Equal(PlayerType.Cpu3, leavingPlayer.PlayerType);
        Assert.Equal(PlayerStatus.Playing, leavingPlayer.Status);
        PlayerCommunicationSettings slot = world.Remote.GetPlayers(PlayerIdExtensions.ToOriginal(PlayerId.Player2));
        Assert.Equal(ConnectionMode.Global, slot.ConnectionMode);
        Assert.Equal(0, slot.SystemId);
        Assert.NotEqual(-1, leavingPlayer.Armies.Holder.FindChildIndex(secondArmy));

        // Clear the remaining queued events (disband and unvalidated spell) without executing them.
        remoteControl.ClearEvents();
        Assert.Equal(0, remoteControl.GetCount());

        Assert.False(firstArmy.IsDisposed);
        Assert.False(secondArmy.IsDisposed);
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.True(EngineFixture.Engine.Hooks.Invariants.CheckCount > checksBefore);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ValidatedUnitSpellClearReleasesTargetUnitHold()
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        (Army casterArmy, _) = world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1);
        Hero caster = world.AddHero(casterArmy, player: PlayerId.Player1);
        (_, Unit targetUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player2);
        world.Map.Players[PlayerId.Player1].MagicControl.CheatEnabled = true;

        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(caster, targetUnit);
        int pinsBefore = HolderPins(targetUnit);

        SpellControl spellControl = EngineFixture.GamePack.SpellControl;
        int spellId = spellControl.RegisteredSpells.Count;
        using RangeFreeUnitSpell unitSpell = new(null, holder: EngineFixture.Engine, spellId: SpellId.FromInt32(spellId));
        spellControl.RegisteredSpells.Add(unitSpell);
        try
        {
            using UnitUserList targets = new(null) { Holder = EngineFixture.Engine };
            _ = targets.AddUnit(targetUnit);

            UnitSpellTokenEvent validatedSpell = new(null) { Holder = EngineFixture.Engine };
            validatedSpell.Initialize(spellId: SpellId.FromInt32(spellId), source: caster, targets: targets, mana: 0);
            targets.Clear();
            Assert.Equal(pinsBefore, HolderPins(targetUnit));

            // Validate fills the spell's internal UnitUserList and takes a holder pin on targetUnit.
            Assert.True(validatedSpell.Validate(caster));
            Assert.Equal(pinsBefore + 1, HolderPins(targetUnit));

            // Queueing and clearing disposes the event and releases the UnitUserList target hold.
            TokenControl control = world.Map.TokenManager.GetTokenControl(PlayerId.Player1);
            control.AddEvent(validatedSpell);
            _ = validatedSpell.Release();
            Assert.Equal(1, control.GetCount());
            Assert.Equal(pinsBefore + 1, HolderPins(targetUnit));

            control.ClearEvents();
            Assert.Equal(0, control.GetCount());
            Assert.Equal(pinsBefore, HolderPins(targetUnit));
        }
        finally
        {
            spellControl.RegisteredSpells.RemoveAt(spellId);
        }

        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Theory]
    [InlineData(PlayMode.Turn)]
    [InlineData(PlayMode.Simultaneous)]
    public void TurnTimerExpiryEndsTurnCleanlyWithoutBreakingTroopHolders(PlayMode playMode)
    {
        using NetworkWorld world = new(playMode: playMode, seatedPlayer: PlayerId.Player1);
        (Army firstArmy, Unit firstUnit) = world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army secondArmy, Unit secondUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player2);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
        List<TroopSnapshot> before = Snapshot(firstUnit, secondUnit);

        world.Map.TurnTime = 1;
        world.Map.ResetTurnTimer();
        world.Map.EnableTurnTimer();
        world.Map.ZeroTurnTimer();
        Assert.True(world.Map.TurnTimerEnabled);
        Assert.Equal(0, world.Map.TurnTimeLeft);

        List<InvariantViolation> violations = [];
        void RecordViolation(object? sender, InvariantViolationEventArgs e) => violations.Add(e.Violation);
        long checksBefore = EngineFixture.Engine.Hooks.Invariants.CheckCount;
        EngineFixture.Engine.Hooks.Invariants.Violated += RecordViolation;
        try
        {
            world.Map.PlayerControl.ValidateTurnTiming();
            TokenControl control = world.Map.TokenManager.GetTokenControl(PlayerId.Player1);
            Assert.Equal(1, control.GetCount());
            EndTurnTokenEvent queued = Assert.IsType<EndTurnTokenEvent>(control[0]);
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(queued);
            Assert.Equal(ExecuteResult.Done, result);
            control.ClearEvents();
        }
        finally
        {
            EngineFixture.Engine.Hooks.Invariants.Violated -= RecordViolation;
        }

        Assert.False(firstArmy.IsDisposed);
        Assert.False(secondArmy.IsDisposed);
        AssertTroopsIntact(world.Map, snapshots: before);
        Assert.True(EngineFixture.Engine.Hooks.Invariants.CheckCount > checksBefore);
        Assert.Empty(violations);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void RemoteSetupPackageLeaderTransferDisposesTemporaryCopiesWithoutTouchingMapTroops()
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        (_, Unit liveUnit) = world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1);
        List<TroopSnapshot> before = Snapshot(liveUnit);
        int registeredHeroesBefore = world.Map.HeroControl.GetCount();
        int registeredUnitsBefore = world.Map.UnitControl.Units.Count;

        EngineClass[] setupClasses =
        [
            EngineClass.Of<SetupPackage>(),
            EngineClass.Of<SetupSettings>(),
            EngineClass.Of<PlayerSetupSettings>(),
            EngineClass.Of<RemotePlayer>(),
        ];
        EngineClass[] registered = [.. setupClasses.Where(engineClass => !EngineFixture.Engine.ClassTable.ContainsKey(engineClass.ClassId))];
        EngineFixture.Engine.RegisterEngineClasses(registered);
        try
        {
            SetupEvents events = new(new UIContext(EngineFixture.Engine));
            using SetupControl host = new(events, host: new NullSetupHost(), transport: new NullSetupTransport());
            _ = host.BeginHosting(name: "Host", mode: 1, remoteId: 10);
            _ = new PlayerSetupSettings(host.Settings) { PlayerId = PlayerId.Player1 };

            // Serialize a message 8 SetupPackage carrying a customized Leader over the wire.
            using Leader customized = new(null) { Holder = EngineFixture.Engine, HeroName = "NetLeader" };
            using SetupPackage outgoing = new(null) { Holder = EngineFixture.Engine, MessageId = 8, Param2 = 0, Data = customized.Copy(EngineFixture.Engine) };
            using MemoryStream wire = new();
            _ = EngineFixture.Engine.StoreEngineObject(wire, objectValue: outgoing, progress: null);
            byte[] bytes = wire.ToArray();

            host.DataReceived(bytes, size: bytes.Length, senderId: 20);

            Assert.Equal("NetLeader", host.Settings.GetSettings(0).Leader.HeroName);
            Assert.Equal(registeredHeroesBefore, world.Map.HeroControl.GetCount());
            Assert.Equal(registeredUnitsBefore, world.Map.UnitControl.Units.Count);
            AssertTroopsIntact(world.Map, snapshots: before);
            Assert.Empty(InvariantChecks.Check(world.Invariants));
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(registered);
        }
    }

    [Fact]
    public void RemoteSetupMapAppliesReceivedLeaderAndRemovesIndependentPlayerLeader()
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1, day: 0);

        // Player 1 starts with a named map leader that message 6 updates via Leader.Assign.
        (Army player1Army, Unit player1Unit) = world.PlaceArmy(x: 1, y: 1, player: PlayerId.Player1);
        Leader player1Leader = world.AttachLeader(player1Army, player: PlayerId.Player1, name: "InitialLeader");

        // Player 2 has a leader, two armies, a city and a mine, and message 6 marks Player 2 as Independent.
        (Army indepLeaderArmy, Unit indepUnit) = world.PlaceArmy(x: 2, y: 1, player: PlayerId.Player2);
        Leader indepLeader = world.AttachLeader(indepLeaderArmy, player: PlayerId.Player2, name: "IndepLeader");
        (Army indepGuardArmy, Unit indepGuardUnit) = world.PlaceArmy(x: 2, y: 2, player: PlayerId.Player2);
        City indepCity = world.PlaceCity(x: 3, y: 1, player: PlayerId.Player2);
        Mine indepMine = world.PlaceMine(x: 3, y: 2, player: PlayerId.Player2);

        Assert.Empty(InvariantChecks.Check(world.Invariants));

        EngineClass[] setupClasses =
        [
            EngineClass.Of<SetupPackage>(),
            EngineClass.Of<SetupSettings>(),
            EngineClass.Of<PlayerSetupSettings>(),
            EngineClass.Of<RemotePlayer>(),
        ];
        EngineClass[] registered = [.. setupClasses.Where(engineClass => !EngineFixture.Engine.ClassTable.ContainsKey(engineClass.ClassId))];
        EngineFixture.Engine.RegisterEngineClasses(registered);
        try
        {
            SetupEvents events = new(new UIContext(EngineFixture.Engine));
            using SetupControl client = new(events, host: new NullSetupHost(), transport: new NullSetupTransport());
            _ = client.SetupUser(name: "ClientPeer", remoteId: 20);

            using SetupSettings hostSettings = new(null)
            {
                Holder = EngineFixture.Engine,
                HostRemoteId = 10,
                MapDay = 0,
                ConnectionType = (byte)PlayerConnectionType.Network,
                PlayMode = (byte)PlayMode.Turn,
                CustomizeLeaders = true,
                LeadersOnMap = true,
                TacticalBattleAvailability = 2,
            };
            _ = new RemotePlayer(hostSettings.RemotePlayers) { RemoteId = 20, Name = "ClientPeer" };

            PlayerSetupSettings player1Setting = new(hostSettings)
            {
                PlayerId = PlayerId.Player1,
                Behavior = new SetupPlayerBehavior(PlayerType: (byte)PlayerType.Human, Flags: 20),
            };
            player1Setting.Leader.SetHeroResourceIndex(world.HeroResourceIndex);
            player1Setting.Leader.HeroName = "CustomNetLeader";
            player1Setting.Leader.UnitId = player1Leader.UnitId;
            player1Setting.Leader.SetHitPoints(1);
            player1Setting.Leader.SetMovePoints(1);

            PlayerSetupSettings player2Setting = new(hostSettings)
            {
                PlayerId = PlayerId.Player2,
                Behavior = new SetupPlayerBehavior(PlayerType: (byte)PlayerType.Independent, Flags: 0),
            };
            player2Setting.Leader.SetHeroResourceIndex(world.HeroResourceIndex);
            player2Setting.Leader.HeroName = "IndepCustomLeader";
            player2Setting.Leader.UnitId = indepLeader.UnitId;
            player2Setting.Leader.SetHitPoints(1);
            player2Setting.Leader.SetMovePoints(1);

            // Message 6 carries the finalized SetupSettings to a non-host client and runs SetupMap.
            using SetupPackage outgoing = new(null)
            {
                Holder = EngineFixture.Engine,
                MessageId = 6,
                Data = hostSettings.Copy(EngineFixture.Engine),
            };
            using MemoryStream wire = new();
            _ = EngineFixture.Engine.StoreEngineObject(wire, objectValue: outgoing, progress: null);
            byte[] bytes = wire.ToArray();

            bool mapSetUpCalled = false;
            client.MapSetUp += (_, _) => mapSetUpCalled = true;
            client.DataReceived(bytes, size: bytes.Length, senderId: 10);
            Assert.True(mapSetUpCalled);

            // 1. Started leader keeps its object identity and receives the customized values.
            Assert.Same(player1Leader, world.Map.Players[PlayerId.Player1].Leader);
            Assert.Equal("CustomNetLeader", player1Leader.HeroName);
            Assert.Same(player1Army, player1Leader.Owner);
            Assert.False(player1Leader.IsDisposed);
            Assert.False(player1Leader.IsRetired);
            Assert.NotEqual(-1, world.Map.Players[PlayerId.Player1].Heroes.FindChildIndex(player1Leader));
            Assert.NotEqual(-1, world.Map.HeroControl.IndexOf(player1Leader));
            Assert.Same(player1Army, player1Unit.Owner);

            // 2. Independent-type player's armies and structures now belong to PlayerId.Independent.
            Player independents = world.Map.Players[PlayerId.Independent];
            Player removedPlayer = world.Map.Players[PlayerId.Player2];
            Assert.Equal(PlayerType.Independent, removedPlayer.PlayerType);
            Assert.Equal(PlayerStatus.Terminated, removedPlayer.Status);
            Assert.Equal(PlayerId.Independent, indepLeaderArmy.Player);
            Assert.Equal(PlayerId.Independent, indepGuardArmy.Player);
            Assert.Equal(PlayerId.Independent, indepUnit.Player);
            Assert.Equal(PlayerId.Independent, indepGuardUnit.Player);
            Assert.Equal(PlayerId.Independent, indepCity.Player);
            Assert.Equal(PlayerId.Independent, indepMine.Player);
            Assert.NotEqual(-1, independents.Armies.Holder.FindChildIndex(indepLeaderArmy));
            Assert.NotEqual(-1, independents.Armies.Holder.FindChildIndex(indepGuardArmy));
            Assert.NotEqual(-1, independents.Structures.FindChildIndex(indepCity));
            Assert.NotEqual(-1, independents.Structures.FindChildIndex(indepMine));
            Assert.Equal(0, removedPlayer.Armies.GetCount());
            Assert.Equal(0, removedPlayer.Structures.GetCount());

            // 3. Removed leader is detached from its army through Troop.SetOwner, and sits in no
            // active army or independent hero list.
            Assert.Null(indepLeader.Owner);
            Assert.Equal(-1, indepLeaderArmy.FindChildIndex(indepLeader));
            Assert.False(indepLeader.IsDisposed);
            Assert.False(indepLeader.IsRetired);
            Assert.Equal(-1, independents.Heroes.FindChildIndex(indepLeader));

            // 4. The invariant checker reports nothing after SetupMap.
            Assert.Empty(InvariantChecks.Check(world.Invariants));
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(registered);
        }
    }

    // Issue 559: the token control of the sending player is remote, so TokenControl.AddEvent throws
    // before it stores the event. The handoff then ends the creator reference and the built event
    // is back at refcount 0. The map's own communicator keeps the sender local, so GetBusy lets
    // Send build the event, and only the token distributor's communicator names the sender remote.
    [Fact]
    public void Fold559DiplomaticSendToARemoteControlReleasesTheEvent()
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        TokenPackageDistributor distributor = world.Map.TokenManager.TokenPackageDistributor;
        PlayerCommunicator previous = distributor.Pc;
        PlayerCommunicator remoteCommunicator = new(null) { Holder = EngineFixture.Engine };
        RemotePlayerCommunicationControl remoteControl = new(EngineFixture.Engine, sendData: (_, _) => true);
        remoteControl.Setup(world.Map.Players.Count, localSystemId: NetworkWorld.LocalSystemId);
        for (int slot = 0; slot < world.Map.Players.Count; slot++)
        {
            remoteControl.SetConnectionMode(slot, mode: ConnectionMode.Remote);
            remoteControl.SetSystemId(slot, systemId: NetworkWorld.RemoteSystemId);
        }

        _ = remoteCommunicator.ActivatePlayerCommunicationControl(remoteControl);
        remoteControl.Release();
        distributor.SetPC(remoteCommunicator);
        DiplomaticAction action = new(null)
        {
            Holder = EngineFixture.Engine,
            Source = PlayerId.Player1,
            Target = PlayerId.Player2,
            Proposal = new SendMessage(),
        };
        DiplomaticActionTokenEvent? built = null;
        try
        {
            using (RefCountedInitialization.Observe(value => built ??= value as DiplomaticActionTokenEvent))
            {
                string errorText = "";
                _ = Assert.Throws<InvalidOperationException>(() => action.Send(ref errorText));
            }
        }
        finally
        {
            distributor.SetPC(previous);
        }

        Assert.NotNull(built);
        Assert.Equal(0, built.RefCount);
        Assert.Equal(0, world.Map.TokenManager.TokenControls[PlayerId.Player1].GetCount());
    }

    // Issue 559: EventLogbook.AddEvent asserts that the map is synchronized before it stores the
    // event (EventLogbook.cs:126). NewDay outside a synchronized step makes that assert throw, and the
    // handoff then ends the creator reference of the built day event, which is back at refcount 0.
    [Fact]
    public void Fold559NewDayLogbookAddThatThrowsReleasesTheEvent()
    {
        using NetworkWorld world = new(playMode: PlayMode.Turn, seatedPlayer: PlayerId.Player1, currentPlayer: PlayerId.Player1);
        Assert.False(world.Map.Synchronized);
        NewDayEventLog? built = null;
        using (RefCountedInitialization.Observe(value => built ??= value as NewDayEventLog))
        {
            _ = Assert.Throws<AssertionFailedException>(world.Map.PlayerControl.NewDay);
        }

        Assert.NotNull(built);
        Assert.Equal(0, built.RefCount);
        Assert.Equal(0, world.Map.Players[1].EventLogbook.GetCount());
    }

    private readonly struct TroopSnapshot(Troop troop, Army holder, PlayerId? player, int unitId)
    {
        internal Troop Troop { get; } = troop;

        internal Army Holder { get; } = holder;

        internal PlayerId? Player { get; } = player;

        internal int UnitId { get; } = unitId;

        public override bool Equals(object? obj)
            => throw new NotSupportedException("TroopSnapshot does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("TroopSnapshot does not support identity hashing on the game thread (issue 417).");
    }

    private static int HolderPins(Troop troop)
    {
        FieldInfo? field = typeof(Troop).GetField("_holderPins", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return (int)field.GetValue(troop)!;
    }

    private static List<TroopSnapshot> Snapshot(params Troop[] troops)
    {
        List<TroopSnapshot> result = [];
        foreach (Troop troop in troops)
        {
            result.Add(new TroopSnapshot(
                troop: troop,
                holder: Assert.IsAssignableFrom<Army>(troop.Owner),
                player: troop.Player,
                unitId: troop.UnitId));
        }

        return result;
    }

    private static void AssertTroopsIntact(StrategicMap map, List<TroopSnapshot> snapshots)
    {
        foreach (TroopSnapshot entry in snapshots)
        {
            // Package 4: the probe battle and the battle units of any combat setup let these troops
            // go through CombatUnit.SetUnit with their map army still counting them, so none retired.
            Assert.False(entry.Troop.IsRetired);
            Assert.False(entry.Troop.IsDisposed);
            Assert.False(entry.Troop.IsHeldByBattle);
            Assert.False(entry.Holder.IsDisposed);
            Assert.Same(entry.Holder, entry.Troop.Owner);
            Assert.NotEqual(-1, entry.Holder.FindChildIndex(entry.Troop));
            Assert.Equal(entry.Player, entry.Troop.Player);
            Assert.True(entry.Troop.UnitStatus.Contains(UnitStatuses.Registered));
            Assert.True(entry.Troop.UnitStatus.Contains(UnitStatuses.Activated));
            Assert.Same(entry.Troop, map.UnitControl.FindUnit(entry.UnitId));
            if (entry.Troop is Hero hero)
            {
                Assert.True(hero.Registered);
                Assert.NotEqual(-1, map.HeroControl.IndexOf(hero));
                if (entry.Player is PlayerId player && player != PlayerId.Independent)
                {
                    Assert.NotEqual(-1, map.Players[player].Heroes.FindChildIndex(hero));
                }
            }
        }
    }

    private sealed class RangeFreeUnitSpell : UnitSpell
    {
        internal RangeFreeUnitSpell(CustomNode? owner, EngineObject holder, SpellId spellId) : base(owner, holder: holder, spellId: spellId) => TargetRange = -1;
    }

    internal sealed class WalkingTestUnit(CustomNode? owner) : Unit(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 16;

        public override int GetHits() => 16;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetRace() => -1;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 50;
    }

    private sealed class NullSetupHost : ISetupHost
    {
        public void LoadMap(string fileName)
        {
        }

        public void CustomizeLeader(CustomizeLeaderControl control)
        {
        }

        public void CloseIncompatibleSession(int majorVersion, int minorVersion)
        {
        }

        public void StartGame()
        {
        }

        public void Synchronize()
        {
        }

        public void EjectPlayer(int remoteId)
        {
        }

        public void SendFailed()
        {
        }
    }

    private sealed class NullSetupTransport : ISetupTransport
    {
        public void SendMap(ReadOnlyMemory<byte> image, PlayerId recipient)
        {
        }

        public bool SendData(ReadOnlyMemory<byte> data, PlayerId recipient) => true;
    }

    internal sealed class NetworkWorld : IDisposable
    {
        internal const int LocalSystemId = 10;
        internal const int RemoteSystemId = 20;

        private readonly IDisposable? _mapScope;
        private readonly SoundSystem? _previousSound;
        private readonly ISettingsStore? _previousSettings;
        private readonly GameSettings _previousRegistry;
        private readonly UnitGFXResourceList _previousUnitGraphics;
        private readonly UnitGFXResourceList _unitGraphicsResources;
        private readonly bool _raceResourcesStartedEmpty;
        private readonly List<(int Index, RaceResource Resource)> _addedRaceResources = [];
        private readonly UnitResource _unitResource = new(null) { Holder = EngineFixture.Engine };
        private readonly Resource _cityResource = new(null) { Holder = EngineFixture.Engine };
        private readonly PlayerStructureResource _mineResource = new(null) { Holder = EngineFixture.Engine };
        private readonly ExplorationSiteResource _dungeonResource = new(null) { Holder = EngineFixture.Engine };
        private int _nextUnitId = 1;

        internal StrategicMap Map { get; }

        internal RemotePlayerCommunicationControl Remote { get; }

        internal HeroResource HeroResource { get; } = new(null) { Holder = EngineFixture.Engine };

        internal int HeroResourceIndex { get; }

        internal InvariantWorld Invariants => InvariantWorld.Of(Map);

        internal NetworkWorld(PlayMode playMode, PlayerId seatedPlayer, int day = 3, PlayerId? currentPlayer = null)
        {
            _previousSound = AudioHost.SoundSystem;
            _previousSettings = RtlHost.Settings;
            _previousRegistry = EngineFixture.Engine.Registry;
            _previousUnitGraphics = EngineFixture.GamePack.UnitGraphicsResources;
            _raceResourcesStartedEmpty = EngineFixture.GamePack.RaceResources.Count == 0;
            try
            {
                AudioHost.SoundSystem = null;
                RtlHost.Settings = new MemorySettingsStore();
                EngineFixture.Engine.Registry = new GameSettings();
                EngineFixture.Engine.Registry.SetAutoSave(false);
                _unitGraphicsResources = new UnitGFXResourceList(null) { Holder = EngineFixture.Engine };
                UnitGraphicsResource unitGraphics = new(null) { Holder = EngineFixture.Engine, Name = "TestUnit" };
                _ = _unitGraphicsResources.AddChild(unitGraphics);
                EngineFixture.GamePack.UnitGraphicsResources = _unitGraphicsResources;
                for (int raceIndex = 0; raceIndex < 2; raceIndex++)
                {
                    if (EngineFixture.GamePack.RaceResources.GetRaceResource(raceIndex) is null)
                    {
                        RaceResource raceResource = new(null) { Holder = EngineFixture.Engine };
                        EngineFixture.GamePack.RaceResources.SetChild(raceIndex, child: raceResource);
                        _addedRaceResources.Add((raceIndex, raceResource));
                    }
                }

                HeroResourceIndex = EngineFixture.GamePack.HeroResources.AddChild(HeroResource);

                Map = new StrategicMap(null, holder: EngineFixture.Engine)
                {
                    Day = day,
                    ConnectionType = PlayerConnectionType.Network,
                };
                _mapScope = EngineFixture.UseMap(Map);
                while (Map.Races.Count < 2)
                {
                    _ = new Race(Map.Races);
                }

                MapContainer container = new(Map) { Holder = EngineFixture.Engine, Map = Map };
                MapLevel level = new(container);
                level.CreateMapFieldList(5, 5);
                container.Width = 5;
                container.Height = 5;
                container.LevelCount = 1;
                Map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < 5; x++)
                {
                    for (int y = 0; y < 5; y++)
                    {
                        bool isBorder = x is 0 or 4 || y is 0 or 4;
                        container.GetField(x, y, level: 0).SetTerrain(isBorder ? TerrainType.Border : TerrainType.Grass);
                    }
                }

                InitializeResource(_cityResource);
                InitializeResource(_mineResource);
                InitializeResource(_dungeonResource);

                // Configure Independent (0), Player 1 (human on local system), Player 2 (human on remote system).
                while (Map.Players.Count < 3)
                {
                    Player added = new(null) { Holder = EngineFixture.Engine };
                    added.SetOwner(Map.Players);
                }

                for (int slot = 0; slot < Map.Players.Count; slot++)
                {
                    Player player = Map.Players[slot];
                    player.PlayerIndex = PlayerId.FromInt32(slot);
                    player.SetGems(1_000);
                    player.Status = slot <= 2 ? PlayerStatus.Playing : PlayerStatus.Terminated;
                    player.PlayerType = slot switch
                    {
                        0 => PlayerType.Independent,
                        1 or 2 => PlayerType.Human,
                        _ => PlayerType.Cpu3,
                    };
                    if (slot is 1 or 2)
                    {
                        player.PlayerRace = (sbyte)(slot - 1);
                    }

                    if (slot >= 1)
                    {
                        player.DiplomaticRelations.ValidateHistory();
                    }
                }

                for (int raceIndex = 0; raceIndex < Map.Races.Count; raceIndex++)
                {
                    Race race = Map.Races[raceIndex];
                    race.SetRace(raceIndex);
                    race.ResetPlayerRelations();
                }

                Map.TurnOrder.Clear();
                Map.TurnOrder.Add(0);
                Map.TurnOrder.Add(1);
                Map.TurnOrder.Add(2);

                Remote = new RemotePlayerCommunicationControl(EngineFixture.Engine, sendData: (_, _) => true);
                Remote.Setup(Map.Players.Count, localSystemId: LocalSystemId);
                Remote.SetConnectionMode(0, mode: ConnectionMode.Global);
                Remote.SetSystemId(0, systemId: 0);
                for (int slot = 1; slot < Map.Players.Count; slot++)
                {
                    bool isLocal = PlayerId.FromInt32(slot) == seatedPlayer;
                    Remote.SetConnectionMode(slot, mode: slot <= 2 ? (isLocal ? ConnectionMode.Local : ConnectionMode.Remote) : ConnectionMode.Global);
                    Remote.SetSystemId(slot, systemId: slot <= 2 ? (isLocal ? LocalSystemId : RemoteSystemId) : 0);
                }

                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(Remote);
                Remote.Release();
                Map.TokenManager.Initialize(Map.PlayerCommunicator);
                Map.SetupPlayerControl(playMode, connection: PlayerConnectionType.Network);
                Map.Players.Update();
                Map.CurrentPlayer = currentPlayer ?? (playMode == PlayMode.Simultaneous ? PlayerId.Independent : seatedPlayer);
                Map.SeatedPlayer = seatedPlayer;
                Map.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(Map.CurrentPlayer));
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        internal void SetCombatResolveMode(GameSettings.CombatResolveMode mode) => EngineFixture.Engine.Registry.SetCombatResolveMode(mode);

        internal MapField Field(int x, int y) => Map.MapContainer.GetField(x, y, level: 0);

        internal Unit NewWalkingUnit(PlayerId player)
        {
            Unit unit = new WalkingTestUnit(null) { Holder = EngineFixture.Engine, UnitResource = _unitResource, Player = player, UnitId = _nextUnitId++, MoraleValue = 50 };
            unit.SetHitPoints(16);
            unit.SetMovePoints(40);
            return unit;
        }

        internal void Join(Army army, Troop troop)
        {
            ArmyStatuses previous = army.Status;
            army.Status = previous & ~ArmyStatuses.Activated;
            _ = army.AddChild(troop);
            troop.SetOwnerWithoutNotify(army);
            army.Status = previous;
            Register(troop);
        }

        internal (Army Army, Unit Unit) PlaceArmy(int x, int y, PlayerId player)
        {
            MapField field = Field(x, y);
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.SetOwner(field);
            sprite.Connect();
            Army army = sprite.Army;
            army.Player = player;
            army.Location = field.Location;
            army.Status |= ArmyStatuses.Activated;
            Unit unit = NewWalkingUnit(player);
            Join(army, troop: unit);
            _ = Map.Players[player].Armies.AddChild(army);
            field.UpdateMapField();
            return (army, unit);
        }

        internal Hero AddHero(Army army, PlayerId player)
        {
            Hero hero = new(null) { Holder = EngineFixture.Engine, Player = player, UnitId = _nextUnitId++, HeroName = "TestHero", MoraleValue = 50 };
            hero.SetHeroResourceIndex(HeroResourceIndex);
            hero.SetLevel(1);
            hero.SetHitPoints(1);
            hero.SetMovePoints(1);
            Join(army, troop: hero);
            _ = Map.HeroControl.RegisterHero(hero);
            _ = Map.Players[player].Heroes.AddChild(hero);
            return hero;
        }

        internal Leader AttachLeader(Army army, PlayerId player, string name = "LeavingLeader")
        {
            Leader leader = new(null) { Holder = EngineFixture.Engine, Player = player, UnitId = _nextUnitId++, HeroName = name, MoraleValue = 50 };
            leader.SetHeroResourceIndex(HeroResourceIndex);
            leader.SetLevel(1);
            leader.SetHitPoints(1);
            leader.SetMovePoints(1);
            Join(army, troop: leader);
            _ = Map.HeroControl.RegisterHero(leader);
            _ = Map.Players[player].Heroes.AddChild(leader);
            Map.Players[player].SetLeader(leader);
            return leader;
        }

        internal City PlaceCity(int x, int y, PlayerId player)
        {
            City city = new(null!, holder: EngineFixture.Engine);
            city.SetResource(_cityResource);
            PlaceOwnedStructure(city, x, y, player: player);
            int cityRace = Map.Players[player].PlayerRace;
            typeof(City).GetProperty(nameof(City.Race), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(city, value: cityRace >= 0 ? cityRace : 0);
            return city;
        }

        internal Mine PlaceMine(int x, int y, PlayerId player)
        {
            Mine mine = new(null) { Holder = EngineFixture.Engine };
            mine.SetResource(_mineResource);
            PlaceOwnedStructure(mine, x, y, player: player);
            return mine;
        }

        internal (Dungeon Dungeon, Unit Defender, Unit Prisoner) PlaceDungeonWithSiteArmies(int x, int y)
        {
            Dungeon dungeon = new(null!) { Holder = EngineFixture.Engine };
            dungeon.SetResource(_dungeonResource);
            MapField field = Field(x, y);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(dungeon, value: x);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(dungeon, value: y);
            dungeon.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(dungeon, hexNumber: 0);
            field.UpdateMapField();
            SetActivated(dungeon);
            Map.StructureControl!.Register(dungeon);

            DefendersArmy defenders = dungeon.GetDefenders();
            defenders.Player = PlayerId.Independent;
            defenders.Status |= ArmyStatuses.Activated;
            Unit defender = NewWalkingUnit(PlayerId.Independent);
            Join(defenders, troop: defender);
            _ = Map.Players[PlayerId.Independent].Armies.AddChild(defenders);

            dungeon.Prisoners.Player = PlayerId.Independent;
            dungeon.Prisoners.Status |= ArmyStatuses.Activated;
            Unit prisoner = NewWalkingUnit(PlayerId.Independent);
            Join(dungeon.Prisoners, troop: prisoner);
            _ = Map.Players[PlayerId.Independent].Armies.AddChild(dungeon.Prisoners);

            return (dungeon, defender, prisoner);
        }

        public void Dispose()
        {
            try
            {
                Map?.Dispose();

                _cityResource.Dispose();
                _mineResource.Dispose();
                _dungeonResource.Dispose();
                _ = EngineFixture.GamePack.HeroResources.RemoveChild(HeroResource);
                HeroResource.Dispose();
                for (int i = _addedRaceResources.Count - 1; i >= 0; i--)
                {
                    (int raceIndex, RaceResource raceResource) = _addedRaceResources[i];
                    EngineFixture.GamePack.RaceResources.SetChild(raceIndex, child: null);
                    raceResource.Dispose();
                }

                if (_raceResourcesStartedEmpty)
                {
                    EngineFixture.GamePack.RaceResources.Clear();
                }

                _unitResource.Dispose();
                _unitGraphicsResources?.Dispose();
            }
            finally
            {
                EngineFixture.GamePack.UnitGraphicsResources = _previousUnitGraphics;
                EngineFixture.Engine.Registry = _previousRegistry;
                RtlHost.Settings = _previousSettings;
                AudioHost.SoundSystem = _previousSound;
                _mapScope?.Dispose();
            }
        }

        private void Register(Troop troop)
        {
            troop.UnitStatus |= UnitStatuses.Registered | UnitStatuses.Activated;
            Map.UnitControl.UnitTable.Add(troop.UnitId, value: troop);
            Map.UnitControl.Units.Add(troop);
        }

        private void PlaceOwnedStructure(PlayerStructure structure, int x, int y, PlayerId player)
        {
            MapField field = Field(x, y);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(structure, value: x);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(structure, value: y);
            structure.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(structure, hexNumber: 0);
            field.UpdateMapField();
            structure.Player = player;
            SetActivated(structure);
            Map.StructureControl!.Register(structure);
            _ = Map.Players[player].Structures.AddChild(structure);
        }

        private static void SetActivated(MapObject mapObject)
            => typeof(MapObject).GetProperty(nameof(MapObject.Status), bindingAttr: BindingFlags.Public | BindingFlags.Instance)!
                .SetValue(mapObject, value: MapObjectStatuses.Activated);

        private static void InitializeResource(StructureResource resource)
        {
            resource.TerrainList.SetTerrain(0, value: 1);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
        }
    }
}
