using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Events;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 677 points 2 and 3. The last e-mail day is stored with the local game. A failed save
// of an e-mail turn leaves the player playing and asks again. A save that completes writes
// the file with turn done, and the player is no longer playing. The files stay under the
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

    // The game writes a file of an original name under a name of its own. The map takes that name
    // when the file stands, so a save that fails keeps the name of the file that was loaded.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedGameFileSaveKeepsTheNameOfTheMap(bool endsTurn)
    {
        string loaded = Path.Combine(EngineFixture.Root, "kept-email-game.asg");
        string written = FileBoundary.WriteName(loaded);
        Assert.NotEqual(loaded, actual: written);
        _ = Directory.CreateDirectory(written);
        using EmailTurn turn = EmailTurn.Open(fileName: loaded);
        List<string> warnings = [];
        turn.Map.ShowingMessage += (_, args) => warnings.Add(args.Info.Text);

        if (endsTurn)
        {
            turn.Control.EndTurn(PlayerId.Player1);
        }
        else
        {
            turn.Control.ExitGame(ExitGameMode.Exit, done: null);
        }

        Assert.Equal(loaded, actual: turn.Map.FileName);
        Assert.False(turn.Map.ExitPending);
        Assert.Contains("kept-email-game", Assert.Single(warnings), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AGameFileEndTurnWritesTurnDone()
    {
        using WrittenTurn turn = WrittenTurn.Open();
        turn.Map.SynchronizeBegin();
        turn.Control.EndTurn(PlayerId.Player1);
        turn.Map.SynchronizeEnd();

        AssertTurnDone(turn, fileName: turn.Map.FileName);
    }

    [Fact]
    public void ANamedEndTurnWritesTurnDone()
    {
        using WrittenTurn turn = WrittenTurn.Open();
        string fileName = Path.Combine(turn.Directory, "email-named-turn.oasg");
        SaveGameEventLog log = new(null, holder: EngineFixture.Engine) { FileName = fileName };

        turn.Control.EndTurnGameSavedCallback(log);

        AssertTurnDone(turn, fileName: fileName);
    }

    private static void AssertTurnDone(WrittenTurn turn, string fileName)
    {
        byte[] bytes = File.ReadAllBytes(fileName);
        Assert.NotEmpty(bytes);
        GameFileResult prepared = GameBoundary.PrepareLoad(bytes, fileName: fileName, use: GameProfile.WorldMap, validators: FormatMapping.Validators);
        Assert.True(prepared.Succeeded, userMessage: prepared.Report.Error?.ToString());
        if (prepared.Document is not JsonObject document)
        {
            throw new InvalidOperationException("The written file has no document.");
        }

        string stored = string.Join(separator: ",", values: StatusOfPlayer(document, playerIndex: 1));
        Assert.Equal(expected: "TurnDone", actual: stored);

        if (turn.Engine.CreatePreviewHsm<StrategicMap>(fileName, profile: GameProfile.WorldMap) is not StrategicMap preview)
        {
            throw new InvalidOperationException(FileBoundary.LastFailure?.ToString() ?? "The written file did not preview.");
        }
        try
        {
            Assert.NotSame(turn.Map, preview);
            PbemPlayerStatuses status = preview.Players.GetPlayers(PlayerId.Player1).PbemSettings.Status;
            Assert.Equal(expected: PbemPlayerStatuses.TurnDone, actual: status & PbemPlayerStatuses.TurnDone);
            Assert.Equal(expected: PbemPlayerStatuses.None, actual: status & PbemPlayerStatuses.Playing);
        }
        finally
        {
            preview.Dispose();
        }
    }

    private static List<string> StatusOfPlayer(JsonObject document, int playerIndex)
    {
        JsonObject root = (JsonObject)(document["root"] ?? throw new InvalidOperationException("The document has no root."));
        JsonArray players = (JsonArray)(root["Players"] ?? throw new InvalidOperationException("The document has no players."));
        foreach (JsonValue child in players.Items)
        {
            // The document leaves out the number of the first player.
            if (child is not JsonObject player || ((player["PlayerIndex"] as JsonInteger)?.Value ?? 0) != playerIndex)
            {
                continue;
            }

            JsonObject settings = (JsonObject)(player["PbemSettings"] ?? throw new InvalidOperationException("The player has no e-mail settings."));
            JsonArray status = (JsonArray)(settings["Status"] ?? throw new InvalidOperationException("The e-mail status is missing."));
            List<string> names = [];
            foreach (JsonValue item in status.Items)
            {
                names.Add(((JsonString)item).Value);
            }

            return names;
        }

        throw new InvalidOperationException($"Player {playerIndex} is missing.");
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

    // A one-field save loads, and the two human players stay in the turn order. The write uses
    // the physical files, because the recording host does not replace a finished save.
    private sealed class WrittenTurn : IDisposable
    {
        private readonly IFileSystem _recordedFiles;
        private readonly bool _previousAutoSave;
        private readonly SoundSystem? _previousSound;
        private readonly GameMap? _previousMap;
        private readonly string _source;

        internal GameEngine Engine { get; }

        internal StrategicMap Map { get; }

        internal PbemPlayerControl Control { get; }

        internal string Directory { get; }

        private WrittenTurn(GameEngine engine, StrategicMap map, PbemPlayerControl control, IFileSystem recordedFiles, bool previousAutoSave, SoundSystem? previousSound, GameMap? previousMap, string directory, string source)
        {
            Engine = engine;
            Map = map;
            Control = control;
            _recordedFiles = recordedFiles;
            _previousAutoSave = previousAutoSave;
            _previousSound = previousSound;
            _previousMap = previousMap;
            Directory = directory;
            _source = source;
        }

        internal static WrittenTurn Open()
        {
            GameEngine engine = EngineFixture.Engine;
            GameMap? previous = engine.HexSpriteMap;
            engine.SetHexSpriteMapWithoutCurrentMap(null);
            string directory = Path.Combine(EngineFixture.Root, "Save");
            _ = System.IO.Directory.CreateDirectory(directory);
            string source = Path.Combine(directory, "email-turn-source.oasg");
            IFileSystem recordedFiles = RtlHost.Files;
            PhysicalFileSystem physical = new();
            _ = physical.SetCurrentDirectory(EngineFixture.Root);
            bool previousAutoSave = engine.Registry.GetAutoSave();
            SoundSystem? previousSound = AudioHost.SoundSystem;
            try
            {
                RtlHost.Files = physical;
                AudioHost.SoundSystem = null;
                engine.Registry.SetAutoSave(false);
                File.WriteAllBytes(source, bytes: GameFiles.Write(Document()));
                engine.LoadHsm(source, edit: false, progress: null, profile: GameProfile.WorldMap);
                StrategicMap map = engine.HexSpriteMap as StrategicMap ?? throw new InvalidOperationException(FileBoundary.LastFailure?.ToString() ?? "The e-mail map did not load.");
                map.Day = 2;
                map.RequestCombatType = false;
                map.CurrentPlayer = PlayerId.Player1;
                Player first = map.Players.GetPlayers(PlayerId.Player1);
                Player second = map.Players.GetPlayers(PlayerId.Player2);
                first.PlayerType = PlayerType.Human;
                first.Status = PlayerStatus.Playing;
                second.PlayerType = PlayerType.Human;
                second.Status = PlayerStatus.Playing;
                map.TurnOrder.Clear();
                map.TurnOrder.Add(1);
                map.TurnOrder.Add(2);
                first.PbemSettings.Status = PbemPlayerStatuses.Playing;
                first.PbemSettings.EmailGame.Name = "Autumn";
                map.ConnectionType = PlayerConnectionType.Email;
                map.FileName = Path.Combine(directory, "email-game-turn.asg");
                PbemPlayerControl control = new(null) { Holder = engine };
                return new WrittenTurn(engine, map: map, control: control, recordedFiles: recordedFiles, previousAutoSave: previousAutoSave, previousSound: previousSound, previousMap: previous, directory: directory, source: source);
            }
            catch
            {
                RtlHost.Files = recordedFiles;
                AudioHost.SoundSystem = previousSound;
                engine.Registry.SetAutoSave(previousAutoSave);
                if (engine.HexSpriteMap is StrategicMap loaded && loaded != previous)
                {
                    EngineFixture.SetMap(loaded);
                }

                if (engine.HexSpriteMap != previous)
                {
                    engine.HexSpriteMap?.Dispose();
                }

                engine.SetHexSpriteMapWithoutCurrentMap(previous);
                EngineFixture.SetMap(previous as StrategicMap);
                if (File.Exists(source))
                {
                    File.Delete(source);
                }

                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                RtlHost.Files = _recordedFiles;
                AudioHost.SoundSystem = _previousSound;
                Engine.Registry.SetAutoSave(_previousAutoSave);
                if (Engine.HexSpriteMap is StrategicMap loaded && loaded != _previousMap)
                {
                    EngineFixture.SetMap(loaded);
                }

                if (Engine.HexSpriteMap != _previousMap)
                {
                    Engine.HexSpriteMap?.Dispose();
                }

                Engine.SetHexSpriteMapWithoutCurrentMap(_previousMap);
                EngineFixture.SetMap(_previousMap as StrategicMap);
            }
            finally
            {
                if (File.Exists(_source))
                {
                    File.Delete(_source);
                }

                string gameRequest = Path.Combine(Directory, "email-game-turn.asg");
                if (File.Exists(gameRequest))
                {
                    File.Delete(gameRequest);
                }

                string gameFile = Path.Combine(Directory, "email-game-turn.oasg");
                if (File.Exists(gameFile))
                {
                    File.Delete(gameFile);
                }

                string namedFile = Path.Combine(Directory, "email-named-turn.oasg");
                if (File.Exists(namedFile))
                {
                    File.Delete(namedFile);
                }
            }
        }

        private static JsonObject Document()
        {
            JsonObject level = new JsonObject()
                .Add("$class", new JsonString("MapLevel"))
                .Add("Width", new JsonInteger(1))
                .Add("Height", new JsonInteger(1))
                .Add("Fields", new JsonArray().Add(new JsonArray().Add(new JsonObject().Add("HexSpriteList", new JsonArray()))));
            JsonObject container = new JsonObject()
                .Add("$class", new JsonString("MapContainer"))
                .Add("Width", new JsonInteger(1))
                .Add("Height", new JsonInteger(1))
                .Add("LevelCount", new JsonInteger(1))
                .Add("Levels", new JsonArray().Add(level));
            JsonArray players = new JsonArray()
                .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("PlayerIndex", new JsonInteger(0)))
                .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("PlayerIndex", new JsonInteger(1)))
                .Add(new JsonObject().Add("$class", new JsonString("Player")).Add("PlayerIndex", new JsonInteger(2)));
            JsonObject root = new JsonObject()
                .Add("$class", new JsonString("StrategicMap"))
                .Add("Day", new JsonInteger(4))
                .Add("Players", players)
                .Add("StructureControl", new JsonObject().Add("CityCount", new JsonInteger(0)))
                .Add("Map", container);
            return new JsonObject()
                .Add("$format", new JsonString(OwnFormat.FormatName))
                .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
                .Add("$kind", new JsonString("save"))
                .Add("$container", new JsonObject().Add("profile", new JsonString("world-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
                .Add("root", root);
        }
    }
}
