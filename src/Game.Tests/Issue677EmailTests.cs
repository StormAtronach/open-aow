using Aow.Engine;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 677 points 2 and 3. The last e-mail day is stored with the local game. A failed save
// of an e-mail turn leaves the player playing and asks again. The files stay under the
// fixture root.
[Collection("Engine")]
[EngineState]
public sealed class Issue677EmailTests
{
    [Fact]
    public void AStoredLastDayLoadsWithTheLocalGame()
    {
        string file = Path.Combine(EngineFixture.Root, "last-day-egames.pfs");
        using (EmailGameList saved = new(null) { Holder = EngineFixture.Engine })
        {
            EmailGame game = new(saved) { Holder = EngineFixture.Engine, Name = "Autumn", LastDay = 5, UniqueLocalId = 3, UniqueId = 9 };
            Assert.True(EngineFixture.Engine.WriteToFile(file, objectValue: saved, progress: null));
            _ = game;
        }

        using EmailGameList loaded = new(null) { Holder = EngineFixture.Engine };
        EngineFixture.Engine.ReadFromFile(file, objectValue: loaded, progress: null);

        Assert.Equal(expected: 1, actual: loaded.Count);
        Assert.Equal(expected: 5, actual: loaded.GetEmailGames(0).LastDay);
        Assert.Equal(expected: "Autumn", actual: loaded.GetEmailGames(0).Name);
    }

    [Fact]
    public void AnAbsentLastDayLoadsAsZero()
    {
        string file = Path.Combine(EngineFixture.Root, "old-egames.pfs");
        using (EmailGameList saved = new(null) { Holder = EngineFixture.Engine })
        {
            _ = new EmailGame(saved) { Holder = EngineFixture.Engine, Name = "Winter", LastDay = 0, UniqueLocalId = 4 };
            Assert.True(EngineFixture.Engine.WriteToFile(file, objectValue: saved, progress: null));
        }

        using EmailGameList loaded = new(null) { Holder = EngineFixture.Engine };
        EngineFixture.Engine.ReadFromFile(file, objectValue: loaded, progress: null);

        Assert.Equal(expected: 0, actual: loaded.GetEmailGames(0).LastDay);
    }

    [Fact]
    public void EmulatingASaveLeavesTheDayOut()
    {
        EmailGame game = new(null) { Holder = EngineFixture.Engine, Name = "Autumn", LastDay = 5 };
        EnginePersistableFactory emulating = new(EngineFixture.Engine) { EmulateOriginalBugs = true };
        ObjectNode omitted = TreeWriter.Write(game, factory: emulating);
        Assert.Null(omitted.Find("LastDay"));

        ObjectNode stored = TreeWriter.Write(game, factory: new EnginePersistableFactory(EngineFixture.Engine));
        Assert.NotNull(stored.Find("LastDay"));

        EmailGame loaded = new(null) { Holder = EngineFixture.Engine, LastDay = 5 };
        TreeReader.Read(stored, objectValue: loaded, factory: emulating);
        Assert.Equal(expected: 0, actual: loaded.LastDay);
    }

    [Fact]
    public void AFailedNamedSaveLeavesThePlayerPlayingAndAsksAgain()
    {
        using EmailTurn turn = EmailTurn.Open(fileName: "Valley.hsm");
        string blocked = Path.Combine(EngineFixture.Root, "blocked-email-save");
        _ = Directory.CreateDirectory(blocked);
        int asked = 0;
        turn.Map.TurnEnded += (_, _) => asked++;
        SaveGameEventLog log = new(null, holder: EngineFixture.Engine) { FileName = blocked };

        turn.Control.EndTurnGameSavedCallback(log);

        AssertPlaying(turn.Player.PbemSettings.Status);
        Assert.Equal(expected: 1, actual: asked);
        Assert.False(turn.Map.ExitPending);

        List<SaveGameEventLog> exitAsks = [];
        turn.Map.ExecutingEventLog += (_, e) =>
        {
            if (e.Info.Log is SaveGameEventLog save)
            {
                exitAsks.Add(save);
            }
        };
        turn.Control.ExitGame(ExitGameMode.Exit, done: null);

        _ = Assert.Single(exitAsks);
        Assert.False(turn.Map.ExitPending);
    }

    [Fact]
    public void AnEmptySaveNameAsksAgainAndLeavesThePlayerPlaying()
    {
        using EmailTurn turn = EmailTurn.Open(fileName: "Valley.hsm");
        int asked = 0;
        turn.Map.TurnEnded += (_, _) => asked++;
        SaveGameEventLog log = new(null, holder: EngineFixture.Engine) { FileName = "" };

        turn.Control.EndTurnGameSavedCallback(log);

        AssertPlaying(turn.Player.PbemSettings.Status);
        Assert.Equal(expected: 1, actual: asked);
        Assert.False(turn.Map.ExitPending);
    }

    [Fact]
    public void AFailedGameFileSaveLeavesThePlayerPlaying()
    {
        string blocked = Path.Combine(EngineFixture.Root, "blocked-email-game");
        _ = Directory.CreateDirectory(blocked);
        using EmailTurn turn = EmailTurn.Open(fileName: blocked);
        int warnings = 0;
        turn.Map.ShowingMessage += (_, _) => warnings++;

        turn.Control.EndTurn(PlayerId.Player1);

        AssertPlaying(turn.Player.PbemSettings.Status);
        Assert.False(turn.Map.ExitPending);
        Assert.True(warnings >= 1);

        turn.Control.EndTurn(PlayerId.Player1);

        AssertPlaying(turn.Player.PbemSettings.Status);
        Assert.False(turn.Map.ExitPending);
    }

    private static void AssertPlaying(PbemPlayerStatuses status)
    {
        Assert.Equal(expected: PbemPlayerStatuses.Playing, actual: status & PbemPlayerStatuses.Playing);
        Assert.Equal(expected: PbemPlayerStatuses.None, actual: status & PbemPlayerStatuses.TurnDone);
    }

    private sealed class EmailTurn : IDisposable
    {
        private readonly IDisposable _scope;
        private readonly GameMap? _previousMap;
        private readonly SoundSystem? _previousSound;

        internal StrategicMap Map { get; }

        internal Player Player { get; }

        internal PbemPlayerControl Control { get; }

        private EmailTurn(StrategicMap map, IDisposable scope, GameMap? previousMap, Player player, PbemPlayerControl control)
        {
            Map = map;
            _scope = scope;
            _previousMap = previousMap;
            _previousSound = AudioHost.SoundSystem;
            AudioHost.SoundSystem = null;
            Player = player;
            Control = control;
        }

        internal static EmailTurn Open(string fileName)
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine) { FileName = fileName };
            IDisposable scope = EngineFixture.UseMap(map);
            GameMap? previous = (GameMap?)MemberNames.Field(EngineFixture.Engine.GetType(), name: "_hexSpriteMap")!.GetValue(EngineFixture.Engine);
            EngineFixture.Engine.SetHexSpriteMap(map);
            try
            {
                Player player = map.Players.GetPlayers(PlayerId.Player1);
                player.Status = PlayerStatus.Playing;
                player.PlayerType = PlayerType.Human;
                player.PbemSettings.Status = PbemPlayerStatuses.Playing;
                player.PbemSettings.EmailGame.Name = "Autumn";
                map.CurrentPlayer = PlayerId.Player1;
                PbemPlayerControl control = new(null) { Holder = EngineFixture.Engine };
                return new EmailTurn(map, scope: scope, previousMap: previous, player: player, control: control);
            }
            catch
            {
                EngineFixture.Engine.SetHexSpriteMap(previous);
                scope.Dispose();
                map.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                EngineFixture.Engine.SetHexSpriteMap(_previousMap);
                Map.Dispose();
            }
            finally
            {
                _scope.Dispose();
                AudioHost.SoundSystem = _previousSound;
            }
        }
    }
}
