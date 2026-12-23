using System.Reflection;
using Aow.Game.Commands;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 524 and deviations.md sections 98, 99, 102, 103, 104, 105, and 113.
[Collection("Engine")]
[EngineState]
public sealed class SessionOriginalBug524Tests
{
    private sealed class RecordingDiplomaticAction() : DiplomaticAction(null)
    {
        public bool Accepted { get; private set; }
        public bool Rejected { get; private set; }

        public override bool Accept(string errorText)
        {
            Accepted = true;
            return true;
        }

        public override bool Reject(string errorText)
        {
            Rejected = true;
            return true;
        }
    }

    private sealed class ThrowingCreateFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        public override Stream Open(string path, FileOpenMode mode) => mode == FileOpenMode.Create
            ? throw new IOException("The test refuses the save write.")
            : Inner.Open(path, mode);
    }

    [InstalledManifestFact(playedSave: true)]
    public void PeaceAnswerCountsEscrowMana() => AssertPeaceAnswerCountsEscrowMana(emulate: false);

    [InstalledManifestFact(playedSave: true)]
    public void PeaceAnswerKeepsDoubledGoldUnderEmulation() => AssertPeaceAnswerCountsEscrowMana(emulate: true);

    private static void AssertPeaceAnswerCountsEscrowMana(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        map.Day = 0;
        Player source = map.Players[PlayerId.Player1];
        Player target = map.Players[PlayerId.Player2];
        source.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        source.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player3, value: DiplomaticRelation.War);
        target.DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.Unknown);
        target.PlayerType = PlayerType.Cpu1;
        for (int index = 1; index < map.Players.Count; index++)
        {
            map.Players.GetPlayers(index)!.Status = index is 1 or 2 or 3 ? PlayerStatus.Playing : PlayerStatus.Terminated;
        }

        source.DiplomaticActions!.Clear();
        target.DiplomaticActions!.Clear();
        map.Day = 20;
        Assert.True(target.AIControl.CanOfferPeace(PlayerId.Player1));
        Assert.True(map.Players.GetDiplomaticRelationCount(PlayerId.Player1, relations: DiplomaticRelations.Peace | DiplomaticRelations.Alliance) + 1 < map.Players.GetDiplomaticRelationCount(PlayerId.Player1, relations: DiplomaticRelations.War));
        RecordingDiplomaticAction action = new()
        {
            Holder = session.Engine,
            Source = PlayerId.Player1,
            Target = PlayerId.Player2,
            Proposal = new OfferPeace(),
            EscrowGold = 0,
            EscrowMana = 350,
        };
        map.SynchronizeBegin();
        try
        {
            map.DefendersSeed = 0;
            int seed = 0;
            while (map.Random(3) != 1)
            {
                seed++;
                map.DefendersSeed = seed;
                Assert.True(seed < 100);
            }

            map.DefendersSeed = seed;
            Assert.Equal(1, map.Random(3));
            Assert.True(map.Random(250) + 100 < action.EscrowGold + action.EscrowMana);
            map.DefendersSeed = seed;
            action.Proposal.AnswerAI(action, player: PlayerId.Player2, relation: DiplomaticRelation.Unknown, idealPeace: [], idealWar: []);
        }
        finally
        {
            map.SynchronizeEnd();
        }

        Assert.Equal(!emulate, actual: action.Accepted);
        Assert.Equal(emulate, actual: action.Rejected);
    }

    [Fact]
    public void FailedSaveRestoresTheTurnTimer()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        using IDisposable inputFault = InputFault.IsolateForTests();
        IFileSystem previousFiles = RtlHost.Files;
        RtlHost.Files = new ThrowingCreateFiles(previousFiles);
        try
        {
            map.TurnTime = 1;
            map.EnableTurnTimer();
            SaveGameTokenEvent token = new(null) { Holder = map, FileName = "timer.oasg" };
            TokenExecutor executor = new(null) { ExecuteCount = 1 };

            Assert.Equal(ExecuteResult.Done, token.Execute(executor));
            Assert.True(map.TurnTimerEnabled);
        }
        finally
        {
            RtlHost.Files = previousFiles;
        }
    }

    [InstalledManifestFact(playedSave: true)]
    public void UnassignedLeaderSkillPointsFailMapValidation() => AssertUnassignedLeaderSkillPoints(emulate: false, expected: false);

    [InstalledManifestFact(playedSave: true)]
    public void UnassignedLeaderSkillPointsPassMapValidationUnderEmulation() => AssertUnassignedLeaderSkillPoints(emulate: true, expected: true);

    private static void AssertUnassignedLeaderSkillPoints(bool emulate, bool expected)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using InvariantFlowTests.InstalledSession session = new();
        Player player = session.Map.Players[PlayerId.Player1];
        Leader leader = player.Leader ?? throw new InvalidOperationException("The played save has no leader for player 1.");
        Assert.NotNull(leader.Owner);
        if (leader.GetSkillPoints() == 0)
        {
            leader.SetLevel(leader.Level + 1);
        }

        Assert.NotEqual(0, leader.GetSkillPoints());
        DelphiStringList errors = [];

        bool valid = player.Validate(errors);

        Assert.Equal(expected, actual: valid);
        Assert.Contains(errors, text => text.Contains("skill", comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SettledDiplomaticActionCannotBeAcceptedOrRejectedAgain()
    {
        DiplomaticAction action = new(null) { Reaction = DiplomaticActionReaction.Accept };

        Assert.False(action.CanAccept(""));
        Assert.False(action.CanReject(""));
    }

    [Fact]
    public void DuplicateDiplomaticSendDoesNotChargeEscrowTwice()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        map.Players.SetNumberOfPlayers(2);
        Player source = map.Players[PlayerId.Player1];
        Player target = map.Players[PlayerId.Player2];
        source.Status = PlayerStatus.Playing;
        target.Status = PlayerStatus.Playing;
        source.SetGems(100);
        source.MagicControl.SetMana(100);
        DiplomaticAction action = new(null)
        {
            Holder = EngineFixture.Engine,
            Source = PlayerId.Player1,
            Target = PlayerId.Player2,
            Proposal = new OfferPeace(Gold: 40, Mana: 10),
        };
        DiplomaticActionTokenEvent token = new(null) { Holder = EngineFixture.Engine };
        string errorText = "";
        map.SynchronizeBegin();
        bool secondCanSend;
        try
        {
            Assert.True(action.CanSend(ref errorText));
            action.ExecuteSend(token);
            secondCanSend = action.CanSend(ref errorText);
            if (secondCanSend)
            {
                action.ExecuteSend(token);
            }
        }
        finally
        {
            map.SynchronizeEnd();
        }

        Assert.False(secondCanSend);
        Assert.Equal(60, source.Gems);
        Assert.Equal(90, source.MagicControl.Mana);
    }

    [Fact]
    public void CancelingAConnectionSaveExitsOnce()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        int exits = 0;
        map.ExitingGame += (_, _) => exits++;
        PlayerConnectionEventLog connection = new(null, holder: map);
        SaveGameEventLog save = new(null!, holder: map) { FileName = "" };

        connection.ExitSaveGameCallback(save);

        Assert.Equal(1, exits);
    }

    [Fact]
    public void PbemEndTurnUsesItsPlayerArgumentOutsideThePlayingHumanArm()
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable scope = EngineFixture.UseMap(map);
        Player current = map.Players[PlayerId.Player1];
        Player passed = map.Players[PlayerId.Player2];
        current.Status = PlayerStatus.Playing;
        passed.Status = PlayerStatus.Terminated;
        map.SetCurrentPlayer(PlayerId.Player1);
        map.ConnectionType = PlayerConnectionType.Email;
        map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Email);
        typeof(StrategicMap).GetProperty(nameof(StrategicMap.SeatedPlayer))!.SetValue(map, value: PlayerId.Player2);
        PbemPlayerControl control = (PbemPlayerControl)map.PlayerControl;
        map.TurnOrder.Add(1);

        map.SynchronizeBegin();
        try
        {
            control.EndTurn(PlayerId.Player2);
        }
        finally
        {
            map.SynchronizeEnd();
        }

        Assert.True(passed.SingleProcessCycle);
        Assert.Equal(PlayerId.Player1, map.CurrentPlayer);
    }

    [Fact]
    public void CampaignExitSaveChecksTheCampaignFileNameAtBothDecisions()
    {
        GameEngine engine = EngineFixture.Engine;
        WorldMapCampaign? previousCampaign = engine.Campaign;
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { FileName = "scenario.csm" };
        using IDisposable scope = EngineFixture.UseMap(map);
        using WorldMapCampaign campaign = new(null!) { Holder = engine, FileName = "named-campaign.acg" };
        SetCampaign(engine, campaign);
        map.SetModified();
        PlayerControl control = new(null) { Holder = map };
        List<EventLog> logs = [];
        map.ExecutingEventLog += (_, args) => logs.Add(args.Info.Log);
        try
        {
            control.ExitGame(ExitGameMode.Exit, done: null);
            MessageEventLog prompt = Assert.IsType<MessageEventLog>(Assert.Single(logs));
            Assert.Contains("named-campaign.oacg", string.Join(separator: "\n", values: prompt.Message), comparisonType: StringComparison.Ordinal);

            logs.Clear();
            _ = prompt.Yes();
            IFileSystem previousFiles = RtlHost.Files;
            RtlHost.Files = new ThrowingCreateFiles(previousFiles);
            try
            {
                control.SaveGameOnExitCallback(prompt);
            }
            finally
            {
                RtlHost.Files = previousFiles;
            }

            Assert.DoesNotContain(logs, log => log is SaveGameEventLog);
        }
        finally
        {
            SetCampaign(engine, campaign: previousCampaign);
        }
    }

    private static void SetCampaign(GameEngine engine, WorldMapCampaign? campaign)
    {
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.Campaign))
            ?? throw new InvalidOperationException(nameof(GameEngine.Campaign));
        property.SetValue(engine, value: campaign);
    }
}
