#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Invariants;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Recording;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Platform.Logging;
using Aow.Rtl;
using Aow.Rtl.Host;
using Microsoft.Extensions.Logging;

namespace Aow.Headless;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        ProcessSafety.Initialize();
        using ILoggerFactory loggerFactory = HostLogging.Create(LogDirectory(arguments), honorEnvironmentOverrides: false);
        GlobalExceptionHandlers.Install(loggerFactory);
        RtlHost.LoggerFactory = loggerFactory;
        ILogger logger = loggerFactory.CreateLogger("OpenAoW.Headless");
        if (GateSwitches.CultureError("Headless") is { } culture)
        {
            Console.Error.WriteLine(culture);
            return 1;
        }
        GateSwitches.Enter("Headless", arguments);
        string? output = null;
        List<object> saves = [];
        SortedSet<string> todos = [with(StringComparer.Ordinal)];
        HashSet<string> exceptions = [];
        SortedSet<string> runtimeErrors = [with(StringComparer.Ordinal)];
        SortedSet<string> loadWindowExceptions = [with(StringComparer.Ordinal)];
        // The invariant checker's violations and the Debug.Fail calls of the run (issue 404). Each
        // fails the run at its end, after the run record names them all.
        List<string> invariantViolations = [];
        List<string> debugFailures = [];
        bool checksInvariants = true;
        List<DroppedObject> dropped = [];
        bool gameplay = false;
        bool writeManifest = false;
        int turns = 0, seed = HostRequest.ShippedSeed, firstDay = 0, day = 0;
        long frames = 0;
        bool tactical = false, ended = false, complete = false;
        bool exerciseItems = false;
        int tacticalBattles = 0;
        SpellId? globalSpell = null, dispel = null;
        string endEnchantment = null;
        LeaderAttackTarget? leaderAttack = null;
        int captureLocations = 0;
        PlayerType? campaignSeatType = null;
        int campaignSeat = -1;
        bool campaignVictoryRequested = false;
        CampaignVictory? campaignVictory = null;
        DirectedInputs? directed = null;
        bool pbem = false;
        PbemOrder? pbemAttack = null;
        PbemSendChoice? pbemSend = null;
        PbemTurn? pbemTurn = null;
        int viewportWidth = 1600, viewportHeight = 937, animationFps = 30;
        string? error = null, input = null;
        string movementSpeed = "normal";
        bool cpuHumans = false;
        string nextScenario = null;
        string outcome = null;
        bool betweenMaps = false;
        string[] offeredScenarios = [];
        StrategicMap playedMap = null;
        RunEnd end = null;
        StreamWriter? fileLog = null;
        StreamWriter? loadProbeLog = null;
        RandomTrace? randomTrace = null;
        StreamWriter? recordedEvents = null, recordedTrace = null;
        TokenRecorder? recorder = null;
        TokenInjector? injector = null;
        string? replayTokensPath = null;
        TokenReplayMode replayMode = TokenReplayMode.Injected;
        int? replayStep = null;
        SegmentStart? resumeSegment = null;
        List<SegmentStart> recordedSegments = [];
        SegmentStateSnapshot pbemLoadedState = null;
        MoveSfxDrawTracker moveSfxTracker = new();
        List<(long AddIndex, int Seat, int GroupFrames, int StructureFrames, int GroupSeedDraws, int StructureSeedDraws)> aiActionFrames = [];
        List<int[]> heroEmerges = [];
        EventHandler<TokenEventAddedEventArgs>? diagnosticAddHandler = null;
        bool recordDiagnostics = false;
        object? segmentDiagnostics = null;
        string? recordingClose = null;
        try
        {
            // --measure-persistence <map|set|campaign> <file> [--map <file>] --out <dir> (own-formats.md 9.3).
            if (arguments.Length >= 1 && arguments[0] == "--measure-persistence")
            {
                if (arguments.Length < 3)
                {
                    throw new ArgumentException("--measure-persistence <map|set|campaign> <file> [--map <file>] --out <dir> [--game-root <dir>]");
                }

                string? Option(string name) => Array.IndexOf(arguments, value: name) is int at and >= 0 && at + 1 < arguments.Length ? arguments[at + 1] : null;
                string gameRoot = ConfiguredPaths.RequireGameRoot(Option("--game-root"));
                return PersistenceMeasurement.Run(gameRoot, kind: arguments[1], file: arguments[2], map: Option("--map"), output: Option("--out") ?? throw new ArgumentException("--measure-persistence needs --out"), loggerFactory: loggerFactory);
            }

            HostRequest request = HostRequest.Parse(arguments);
            input = request.Input;
            output = request.Output;
            seed = request.Seed;
            turns = request.Turns;
            string root = request.Root;
            string settings = request.Settings;
            movementSpeed = request.MovementSpeed;
            tactical = request.Tactical;
            exerciseItems = request.ExerciseItems;
            tacticalBattles = request.TacticalBattles;
            globalSpell = request.GlobalSpell;
            dispel = request.Dispel;
            endEnchantment = request.EndEnchantment;
            leaderAttack = request.LeaderAttack;
            captureLocations = request.CaptureLocations;
            campaignSeatType = request.CampaignSeatType;
            campaignVictoryRequested = request.CampaignVictory;
            string randomTracePath = request.RandomTracePath;
            string fileLogPath = request.FileLogPath;
            bool traceMovement = request.TraceMovement;
            bool recordTokens = request.RecordTokens, recordSites = request.RecordSites, recordHashSamples = request.RecordHashSamples;
            replayTokensPath = request.ReplayTokensPath;
            replayMode = request.ReplayMode;
            replayStep = request.ReplayStep;
            if (request.ResumeSegmentPath is not null)
            {
                resumeSegment = SegmentStart.LoadFile(request.ResumeSegmentPath);
            }

            if (replayStep is not null && replayTokensPath is null)
            {
                throw new ArgumentException("--replay-step requires --replay-tokens.");
            }

            if (replayMode != TokenReplayMode.Injected && replayTokensPath is null)
            {
                throw new ArgumentException("--replay-mode requires --replay-tokens.");
            }

            animationFps = request.AnimationFps;
            viewportWidth = request.ViewportWidth;
            viewportHeight = request.ViewportHeight;
            cpuHumans = request.CpuHumans;
            nextScenario = request.NextScenario;
            pbem = request.Pbem;
            pbemAttack = request.PbemAttack;
            pbemSend = request.PbemSend;
            checksInvariants = request.ChecksInvariants;
            HeadlessHooks.DriveHumanSeats = cpuHumans;
            HeadlessHooks.SuppressAI = replayTokensPath is not null && replayMode == TokenReplayMode.Injected;

            _ = Directory.CreateDirectory(output);
            if (Directory.EnumerateFiles(output, searchPattern: "day-*.asg", enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).Any())
            {
                throw new IOException("output already contains day saves");
            }

            writeManifest = true;
            AppDomain.CurrentDomain.FirstChanceException += (sender, e) =>
            {
                string detail = (e.Exception.ToString() + (gameplay ? $"\n{new StackTrace(1, fNeedFileInfo: true)}" : "")).Replace("\r\n", "\n");
                if (e.Exception is NotImplementedException)
                {
                    _ = todos.Add(detail);
                }

                if (gameplay)
                {
                    _ = runtimeErrors.Add(detail);
                }

                if (exceptions.Add(detail))
                {
                    HostLog.FirstChanceException(logger, detail: detail);
                }
            };
            InvariantChecks.IsEnabled = checksInvariants;
            InvariantChecks.Violated += (_, e) => invariantViolations.Add(e.Violation.ToString());
            RecordingTraceListener.Install(record: text =>
            {
                // A violation in a Debug build also reaches Debug.Fail, and the record already names it.
                if (invariantViolations.Contains(text))
                {
                    return;
                }

                HostLog.DebugFailure(logger, text: text);
                debugFailures.Add(text);
            });
            HeadlessHost host = new(root, output, settings, movementSpeed, input, loggerFactory: loggerFactory);
            RtlHost.InstallHost(host);
            if (fileLogPath is not null)
            {
                // own-formats.md 4.2: every open and write at the file boundary, refusals included.
                StreamWriter log = fileLog = new StreamWriter(fileLogPath, append: false, encoding: new UTF8Encoding(false)) { NewLine = "\n" };
                FileBoundary.Log = record =>
                {
                    log.WriteLine(record.ToJson());
                    log.Flush();
                };
            }
            if (Environment.GetEnvironmentVariable("AOW_LOAD_PROBE_LOG") is { Length: > 0 } loadProbePath)
            {
                string resolvedLoadProbePath = loadProbePath.Replace("{pid}", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), comparisonType: StringComparison.Ordinal);
                loadProbeLog = new StreamWriter(Path.GetFullPath(resolvedLoadProbePath), append: false, encoding: new UTF8Encoding(false)) { NewLine = "\n" };
                HeadlessHooks.LoadProbe = text =>
                {
                    loadProbeLog.WriteLine(text);
                    loadProbeLog.Flush();
                };
            }
            if (randomTracePath is not null)
            {
                randomTrace = new(randomTracePath, () => frames);
                DelphiRandom.RandomTrace = randomTrace.Record;
                DelphiRounding.TraceRound = randomTrace.Rounding;
                HeadlessHooks.BeforeMove = randomTrace.Path;
                DelphiList<EngineObject>.TraceSort = randomTrace.Sort;
                HeadlessHooks.ProcessCost = randomTrace.Cost;
                if (traceMovement)
                {
                    HeadlessHooks.MoveLine = randomTrace.Line;
                }
            }
            Startup.InitializeAll();
            GameEngine engine = Startup.CreateEngine(request.SpellSweep ? new SpellSweepPlayerInput() : new HeadlessPlayerInput());
            NullSoundSystem.Install();
            CombatClasses.Register(engine);
            // FormCreate loads the release set before any campaign or map load. The transfer list
            // resolves unit indices against that set, and a later map load of the same file keeps it.
            engine.InitializeHexSpriteSet($"{engine.StartupDirectory}RELEASE\\RELEASE.HSS", progress: null);
            gameplay = true;
            void CheckTodos()
            {
                if (todos.Count != 0)
                {
                    throw new InvalidOperationException($"reached TODO: {string.Join("\n", values: todos)}");
                }

                if (runtimeErrors.Count != 0)
                {
                    throw new InvalidOperationException($"gameplay exception: {string.Join("\n", values: runtimeErrors)}");
                }
            }

            // The dropped list is the partial-load evidence. Each entry is one child the loader
            // dropped, with its class, path and message. AcceptLoad copies the first-chance
            // exceptions from the load window into the diagnostic set and clears them, so a
            // handled load exception does not fail the turn loop. That diagnostic set does not
            // decide the outcome. An exception after the load still fails the loop.
            void AcceptLoad()
            {
                foreach (string detail in runtimeErrors)
                {
                    _ = loadWindowExceptions.Add(detail);
                }

                runtimeErrors.Clear();
            }

            SaveKind kind = SaveDocument.Kind(input);
            if (kind == SaveKind.WorldMap && nextScenario is not null)
            {
                throw new ArgumentException("--next-scenario applies to a campaign save.");
            }

            if (campaignSeatType is not null && nextScenario is null && !campaignVictoryRequested)
            {
                throw new ArgumentException("--campaign-seat-type applies to a campaign transfer (--next-scenario) or a campaign victory (--campaign-victory).");
            }

            if (campaignVictoryRequested && (kind != SaveKind.Campaign || nextScenario is not null))
            {
                throw new ArgumentException("--campaign-victory applies to a campaign save of a started map.");
            }

            if (pbem && (kind != SaveKind.WorldMap || cpuHumans))
            {
                throw new ArgumentException("--pbem plays a world map save with its human seats.");
            }

            if (pbemAttack is not null && !pbem)
            {
                throw new ArgumentException("--pbem-attack applies to a PBEM turn (--pbem).");
            }

            bool play = true;
            if (kind == SaveKind.Campaign)
            {
                CampaignPlay.Register(engine);
                engine.LoadCampaign(input, dropped: dropped);
                AcceptLoad();
                if (engine.Campaign is not Campaign campaign)
                {
                    throw new InvalidDataException($"engine load failed{(FileBoundary.LastFailure is { } refused ? $": {refused}" : "")}");
                }

                switch (CampaignPlay.Choose(campaign.ScenarioStarted, nextScenario: nextScenario))
                {
                    case CampaignStep.PlayEmbeddedMap:
                        engine.LoadCampaignMap(null, dropped: dropped);
                        AcceptLoad();
                        if (campaignVictoryRequested)
                        {
                            campaignVictory = new(engine, seatType: campaignSeatType ?? throw new ArgumentException("--campaign-victory needs --campaign-seat-type."), resumedSeat: resumeSegment?.CampaignVictorySeat);
                            HeadlessHooks.BeforeStartLoadedMap = campaignVictory.BeforeStartLoadedMap;
                            HeadlessHooks.BeforeSetGameOverStatus = campaignVictory.BeforeSetGameOverStatus;
                        }

                        break;
                    case CampaignStep.BetweenMaps:
                        play = false;
                        CheckTodos();
                        betweenMaps = true;
                        offeredScenarios = [.. ScenarioOffers.From(campaign).Select(static offer => ScenarioOffers.Label(offer))];
                        complete = true;
                        HostLog.Information(logger, text: $"campaign is between maps. Offered: {string.Join(separator: ", ", values: offeredScenarios)}");
                        break;
                    case CampaignStep.StartNext:
                        _ = CampaignPlay.StartNext(engine, name: nextScenario, dropped: dropped);
                        AcceptLoad();
                        if (campaignSeatType is { } seatType)
                        {
                            campaignSeat = CampaignPlay.SeatAsCpu(engine, seatType: seatType);
                        }

                        break;
                    default:
                        throw new InvalidOperationException("Unknown campaign step.");
                }
            }
            else
            {
                engine.LoadHsm(input, edit: false, progress: null, profile: GameProfile.WorldMap, dropped: dropped);
                AcceptLoad();
            }

            if (play)
            {
                if (engine.HexSpriteMap is not StrategicMap map)
                {
                    throw new InvalidDataException($"engine load failed{(FileBoundary.LastFailure is { } refused ? $": {refused}" : "")}");
                }

                playedMap = map;
                if (recordTokens)
                {
                    // Recordings, step 1 (issue 343): the token stream of the run next to its day saves.
                    recordedEvents = new StreamWriter(Path.Combine(output, "events.jsonl"), append: false, encoding: new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
                    recordedTrace = new StreamWriter(Path.Combine(output, "trace.jsonl"), append: false, encoding: new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
                    recorder = new TokenRecorder(map, events: recordedEvents, trace: recordedTrace, site: recordSites ? TokenSites.Describe : null, recordHashSamples: recordHashSamples);
                }

                _ = map.SetViewPort(map.ViewPixelX, map.ViewPixelY, mapLevel: map.ViewMapLevel, 0, 0);
                DelphiRandom.RandSeed = resumeSegment?.RandSeed ?? seed;
                DelphiRandom.SuppressRandomize = true;
                HeadlessHooks.Tactical = tactical;
                HeadlessHooks.TacticalBattles = tacticalBattles;
                HeadlessHooks.TacticalSelections = resumeSegment?.TacticalSelections ?? 0;
                HeadlessHooks.TacticalExecutions = resumeSegment?.TacticalExecutions ?? 0;
                directed = new(map, items: exerciseItems, spell: globalSpell, dispel: dispel, endEnchantment: endEnchantment, leaderAttack: leaderAttack, captureLocations: captureLocations, recorder: recorder);
                if (replayTokensPath is not null)
                {
                    injector = TokenInjector.FromFile(
                        map,
                        path: replayTokensPath,
                        step: replayStep,
                        runHostAction: directed.TryReplayAction,
                        mode: replayMode,
                        initialAddCount: resumeSegment?.AddIndex ?? 0,
                        endAddIndexExclusive: resumeSegment?.EndAddIndex,
                        startHostActionIndex: resumeSegment?.HostActionIndex ?? 0,
                        endHostActionIndexExclusive: resumeSegment?.EndHostActionIndex);
                }
                else if (directed.HasTurnInputs)
                {
                    HeadlessHooks.BeforeAIPlayerProcess = directed.BeforeFrame;
                }

                if (pbem)
                {
                    // Refused before the activation: any other game never raises the send dialog.
                    if (PbemTurn.Refusal(map.ConnectionType, mode: map.PlayMode, control: map.PlayerControl?.GetType(), current: map.Players.GetPlayers(map.CurrentPlayer)?.PlayerType) is { } refusal)
                    {
                        throw new ArgumentException(refusal);
                    }

                    pbemTurn = new(map, order: pbemAttack, recorder: recorder, replay: injector is not null, sendChoice: pbemSend);
                }

                map.GameEnded += (_, _) =>
                {
                    // The native harness stops at TriggerGameTerminatedEvent and saves once more as
                    // final-day-NN. The port saves at the same event.
                    if (!ended && (saves.Count != 0 || resumeSegment is not null))
                    {
                        FinalSave(map.PlayerControl);
                    }

                    ended = true;
                };
                map.ExecutingEventLog += (_, e) =>
                {
                    ExecuteEventLogInfo info = e.Info;
                    if (pbemTurn?.TryHandOff(info.Log, saveHandoff: () => SaveAs("pbem-handoff.asg", control: map.PlayerControl)) == true)
                    {
                        return;
                    }

                    if (!info.Immediate)
                    {
                        pbemTurn?.EventLogShown(info.Log);
                    }

                    if (info.Log is MessageEventLog message)
                    {
                        bool yes = message.Buttons is MessageEventLogButtons.YesNo or MessageEventLogButtons.YesNoCancel;
                        _ = host.Show(new(message.Message.Text, Caption: message.Title, Flags: (int)message.Buttons, DefaultResult: yes ? 6 : 1));
                        _ = yes ? message.Yes() : message.Ok();
                    }
                    info.Done?.Invoke(info.Log);
                };
                void RecordSegment(string file, string boundary)
                {
                    if (recorder is null)
                    {
                        return;
                    }

                    TokenExecutor executor = map.TokenManager.TokenExecutor;
                    int pendingComplete = executor.Executing ? 1 : 0;
                    recordedSegments.Add(new SegmentStart
                    {
                        File = file,
                        Day = map.Day,
                        Boundary = boundary,
                        RandSeed = DelphiRandom.RandSeed,
                        DefendersSeed = map.DefendersSeed,
                        TokenCounter = executor.TokenCounter + pendingComplete,
                        Round = executor.Round,
                        ExecuteCount = pendingComplete != 0 ? 0 : executor.ExecuteCount,
                        AddIndex = recorder.AddCount,
                        HostActionIndex = recorder.HostActionCount,
                        TraceLine = recorder.ExecutedCount + pendingComplete,
                        TacticalSelections = HeadlessHooks.TacticalSelections,
                        TacticalExecutions = HeadlessHooks.TacticalExecutions,
                        CampaignVictorySeat = CampaignSeatMode.StoredSeat(
                            victorySeat: campaignVictory is { Seat: >= 0 } victory ? victory.Seat : null,
                            transferSeat: campaignSeat),
                        ViewPixel = [map.ViewPixelX, map.ViewPixelY, map.ViewMapLevel],
                        State = SegmentStateSnapshot.Capture(map),
                    });
                }

                void Save(PlayerControl control, string boundary)
                {
                    // An ended campaign opens the next day in the same frame, after the end
                    // event. The native campaign harness stops at that event, so the later day
                    // is not a reference save. A run that is not a campaign still writes the day
                    // and still runs the checks below. The capture flag is not this guard.
                    if (ended && campaignVictoryRequested)
                    {
                        return;
                    }

                    CheckTodos();
                    day = map.Day;
                    if (firstDay == 0)
                    {
                        firstDay = day;
                        if (injector is not null)
                        {
                            directed.PrepareReplay();
                            injector.RunInitialActions();
                        }
                        else
                        {
                            directed.Initial();
                        }
                    }
                    string name = $"day-{day:D2}{DayExtension(map)}";
                    host.FilesForRun.AutoSaveTarget = Path.Combine(output, name);
                    control.AutoSave();
                    randomTrace?.Save(map.Day);
                    if (injector is null)
                    {
                        directed.DaySaved();
                    }
                    host.FilesForRun.AutoSaveTarget = null;
                    CheckTodos();
                    string file = Path.Combine(output, name);
                    if (!File.Exists(file))
                    {
                        throw new IOException($"AutoSave did not write {name}");
                    }

                    RecordSegment(name, boundary: boundary);
                    saves.Add(new { day, file = name, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) });
                    HostLog.Information(logger, text: $"day {day}: {name}, frame {frames}, viewport {map.ViewWidth}x{map.ViewHeight}");
                }
                // A PBEM turn's loaded state and the next seat's turn file, written by AutoSave as the
                // native harness writes them.
                void SaveAs(string name, PlayerControl control)
                {
                    CheckTodos();
                    string file = Path.Combine(output, name);
                    host.FilesForRun.AutoSaveTarget = file;
                    control.AutoSave();
                    host.FilesForRun.AutoSaveTarget = null;
                    if (!File.Exists(file))
                    {
                        throw new IOException($"AutoSave did not write {name}");
                    }

                    if (name == "pbem-loaded.asg")
                    {
                        pbemLoadedState = SegmentStateSnapshot.Capture(map);
                    }

                    RecordSegment(name, boundary: name == "pbem-handoff.asg" ? "pbem-handoff" : "pbem-loaded");
                    saves.Add(new { day = map.Day, file = name, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) });
                    HostLog.Information(logger, text: $"PBEM save on day {map.Day}: {name}, frame {frames}");
                }
                void FinalSave(PlayerControl control)
                {
                    string name = $"final-day-{map.Day:D2}{DayExtension(map)}";
                    string file = Path.Combine(output, name);
                    host.FilesForRun.AutoSaveTarget = file;
                    control.AutoSave();
                    host.FilesForRun.AutoSaveTarget = null;
                    if (!File.Exists(file))
                    {
                        throw new IOException($"AutoSave did not write {name}");
                    }

                    RecordSegment(name, boundary: "game-ended");
                    saves.Add(new { day = map.Day, file = name, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) });
                    HostLog.Information(logger, text: $"game ended on day {map.Day}: {name}, frame {frames}");
                }
                HeadlessHooks.AfterNewDay = control => Save(
                    control,
                    boundary: map.TokenManager.TokenExecutor.Executing ? "after-new-day-turn" : "after-new-day-start");
                // AoWWinMan.StartGame gives the map viewer the map and its scene size before
                // map.Activate (AoWWinMan.pas:587 to 615), on every path that starts play: a map or
                // campaign load (AoWFileDialog.pas:148 and 160), the world map's next scenario
                // (AoWWorldMap.pas:333) and a PBEM turn (AoWPOP3Dlg.pas:162). A seat that the
                // activation seats and whose view it resets centres that viewer
                // (THSMapViewer.CenterScene, HSEngine.pas). A PBEM turn also takes the stored scene
                // position and the frame rate before the activation, as the native game has them
                // before the load. The other runs take them after the first save, as before.
                HexSpriteMapViewer viewer = new(null)
                {
                    HexSpriteMap = map,
                    SceneWidth = pbemTurn is null ? viewportWidth : viewportWidth + SideWindowsLayout.SideWindowsWidth,
                    SceneHeight = viewportHeight
                };
                void PlaceScene()
                {
                    map.UpdateFPS(animationFps);
                    if (resumeSegment?.ViewPixel is { Length: 3 } targetView)
                    {
                        viewer.ChangeScene(targetView[0], targetView[1], mapLevel: targetView[2]);
                    }
                    else
                    {
                        viewer.ChangeScene(map.ViewPixelX, map.ViewPixelY, mapLevel: map.ViewMapLevel);
                    }
                }

                if (pbemTurn is not null || resumeSegment?.Boundary == "after-new-day-turn")
                {
                    PlaceScene();
                }

                string? resumeStall = null;
                int pendingGroupFrames = 0;
                int pendingStructureFrames = 0;
                int pendingGroupSeedDraws = 0;
                int pendingStructureSeedDraws = 0;
                int aiFrameDay = -1;
                int aiFrameCounter = -1;
                int aiFrameRound = -1;
                long aiFrameAddCount = -1;
                bool addOccurredThisFrame = false;
                bool groupActionThisFrame = false;
                bool structureActionThisFrame = false;
                if (recordTokens || resumeSegment is not null)
                {
                    recordDiagnostics = true;
                    HeadlessHooks.HeroEmerged = (seat, heroUnitId, hexX, hexY, hexLevel) =>
                        heroEmerges.Add([recorder?.ExecutedCount ?? 0, PlayerIdExtensions.ToOriginal(seat), heroUnitId, hexX, hexY, hexLevel]);
                    HeadlessHooks.MoveSfxOpportunity = (seatedPlayer, viewHexX, viewHexY, viewWidthHex, viewHeightHex, viewMapLevel) =>
                    {
                        TokenExecutor executor = map.TokenManager.TokenExecutor;
                        if (executor.Executing)
                        {
                            moveSfxTracker.RecordOpportunity(
                                traceLine: recorder?.ExecutedCount ?? 0,
                                counter: executor.TokenCounter,
                                executeCount: executor.ExecuteCount,
                                seatedPlayer: seatedPlayer,
                                viewHexX: viewHexX,
                                viewHexY: viewHexY,
                                viewWidthHex: viewWidthHex,
                                viewHeightHex: viewHeightHex,
                                viewMapLevel: viewMapLevel);
                        }
                    };
                    HeadlessHooks.MoveSfxPlayed = (sfxIndex, childCount) =>
                    {
                        TokenExecutor executor = map.TokenManager.TokenExecutor;
                        if (executor.Executing)
                        {
                            moveSfxTracker.RecordPlay(
                                traceLine: recorder?.ExecutedCount ?? 0,
                                counter: executor.TokenCounter,
                                executeCount: executor.ExecuteCount,
                                sfxIndex: sfxIndex,
                                childCount: childCount);
                        }
                    };
                    DelphiRandom.SeedAssigned = () =>
                    {
                        if (map.TokenManager?.TokenExecutor is not { Executing: true } executor)
                        {
                            return;
                        }

                        moveSfxTracker.OnSeedAssigned(
                            traceLine: recorder?.ExecutedCount ?? 0,
                            counter: executor.TokenCounter);
                    };
                    void SyncAIFrameWindow()
                    {
                        TokenExecutor executor = map.TokenManager.TokenExecutor;
                        long currentAdds = recorder?.AddCount ?? 0;
                        if (map.Day != aiFrameDay || executor.TokenCounter != aiFrameCounter || executor.Round != aiFrameRound || currentAdds != aiFrameAddCount)
                        {
                            aiFrameDay = map.Day;
                            aiFrameCounter = executor.TokenCounter;
                            aiFrameRound = executor.Round;
                            aiFrameAddCount = currentAdds;
                            pendingGroupFrames = 0;
                            pendingStructureFrames = 0;
                            pendingGroupSeedDraws = 0;
                            pendingStructureSeedDraws = 0;
                        }
                    }

                    HeadlessHooks.AIActionProcessed = (_, ranGroupAction, ranStructureAction) =>
                    {
                        if (addOccurredThisFrame)
                        {
                            return;
                        }

                        SyncAIFrameWindow();
                        if (ranGroupAction && !groupActionThisFrame)
                        {
                            groupActionThisFrame = true;
                            pendingGroupFrames += 1;
                        }

                        if (ranStructureAction && !structureActionThisFrame)
                        {
                            structureActionThisFrame = true;
                            pendingStructureFrames += 1;
                        }
                    };
                    HeadlessHooks.AIActionSeedDrawn = (actionKind, draws) =>
                    {
                        SyncAIFrameWindow();
                        if (actionKind == 1)
                        {
                            pendingGroupSeedDraws += draws;
                        }
                        else if (actionKind == 2)
                        {
                            pendingStructureSeedDraws += draws;
                        }
                    };
                    diagnosticAddHandler = (sender, e) =>
                    {
                        TokenExecutor executor = map.TokenManager.TokenExecutor;
                        if (!ReferenceEquals(sender, executor) || executor.Executing)
                        {
                            return;
                        }

                        addOccurredThisFrame = true;
                        if (map.Day != aiFrameDay || executor.TokenCounter != aiFrameCounter || executor.Round != aiFrameRound)
                        {
                            aiFrameDay = map.Day;
                            aiFrameCounter = executor.TokenCounter;
                            aiFrameRound = executor.Round;
                            pendingGroupFrames = 0;
                            pendingStructureFrames = 0;
                            pendingGroupSeedDraws = 0;
                            pendingStructureSeedDraws = 0;
                        }

                        int activeKind = HeadlessHooks.ActiveAIActionKind;
                        if (activeKind is 1 or 2 && map.DefendersSeed != HeadlessHooks.ActiveAIActionSeedBefore)
                        {
                            int midDraws = CountDefendersSeedSteps(HeadlessHooks.ActiveAIActionSeedBefore, afterSeed: map.DefendersSeed);
                            HeadlessHooks.ActiveAIActionSeedBefore = map.DefendersSeed;
                            if (activeKind == 1)
                            {
                                pendingGroupSeedDraws += midDraws;
                            }
                            else
                            {
                                pendingStructureSeedDraws += midDraws;
                            }
                        }

                        long currentAdds = recorder?.AddCount ?? 1;
                        aiFrameAddCount = currentAdds;
                        long addIndex = currentAdds - 1;
                        if (pendingGroupFrames > 0 || pendingStructureFrames > 0 || pendingGroupSeedDraws > 0 || pendingStructureSeedDraws > 0)
                        {
                            aiActionFrames.Add((addIndex, PlayerIdExtensions.ToOriginal(e.Player), pendingGroupFrames, pendingStructureFrames, pendingGroupSeedDraws, pendingStructureSeedDraws));
                            pendingGroupFrames = 0;
                            pendingStructureFrames = 0;
                            pendingGroupSeedDraws = 0;
                            pendingStructureSeedDraws = 0;
                        }
                    };
                    TokenExecutor.TokenEventAdded += diagnosticAddHandler;
                }

                int? liveRestoredRandSeed = null;
                int? liveRestoredDefendersSeed = null;
                SegmentStateSnapshot boundaryState = null;
                void RestoreCampaignSeat(StrategicMap loadedMap)
                {
                    int? seat = resumeSegment?.CampaignVictorySeat;
                    CampaignSeatMode.RestoreLocal(loadedMap, seat: seat);
                    CampaignSeatMode.SeatCheck check = CampaignSeatMode.Check(
                        loadedMap,
                        restoredSeat: seat,
                        recordedLocalSeat: resumeSegment?.RecordedLocalSeat);
                    if (check.Line.Length != 0)
                    {
                        HostLog.Information(logger, text: check.Line);
                    }

                    if (!check.Matches)
                    {
                        throw new InvalidOperationException(check.Line);
                    }
                }

                if (resumeSegment?.Boundary is "after-new-day-start" or "after-new-day-turn")
                {
                    bool isInitialDay = resumeSegment.Boundary == "after-new-day-start";
                    (int X, int Y, int Level)? targetView = resumeSegment.ViewPixel is { Length: 3 } viewPixel
                        ? (viewPixel[0], viewPixel[1], viewPixel[2])
                        : null;
                    HeadlessHooks.TryResumeLoadedMap = loadedMap =>
                    {
                        if (loadedMap.PlayerControl is not TurnPlayerControl turnControl)
                        {
                            return false;
                        }

                        // The campaign seat is local in continuous play. Setup has already marked the
                        // loaded CPU type global. Put the mode back and check the recorded seat
                        // before the boundary snapshot.
                        RestoreCampaignSeat(loadedMap);
                        // A continued day observes the seat the previous seating left. The save does
                        // not store that seat. FirstLocalHuman is that rule: the first local human,
                        // Independent under the switch when the list is empty, and no write when the
                        // port has no local human. Write the property directly so the view PlaceScene
                        // already set stays put. Day 1 still has the constructor seat, because seating
                        // runs after NewDay.
                        if (!isInitialDay)
                        {
                            PlayerId? seated = loadedMap.Players.FirstLocalHuman();
                            if (seated is not null)
                            {
                                loadedMap.SeatedPlayer = seated;
                            }
                        }

                        // The seat is final, including day 1 where it is still the constructor seat.
                        // Rebuild before the snapshot so the boundary records this seat's fog.
                        loadedMap.RebuildSeatedFog();

                        // Sample live seeds and the boundary snapshot before ResumeAfterNewDay runs
                        // NewTurn, which clears Done and Split and can draw from StrategicMap.Random.
                        // seatedPlayer and viewRect are part of this same NewDay moment.
                        liveRestoredRandSeed = DelphiRandom.RandSeed;
                        liveRestoredDefendersSeed = loadedMap.DefendersSeed;
                        boundaryState = SegmentStateSnapshot.Capture(loadedMap);
                        (bool resumed, string? stallReason) = turnControl.ResumeAfterNewDay(isInitialDay: isInitialDay, viewPixel: targetView);
                        if (!resumed)
                        {
                            resumeStall = stallReason ?? "cannot resume after NewDay";
                        }

                        return true;
                    };
                }

                HostLog.Information(logger, text: "activating map");
                if (request.SpellSweep)
                {
                    // Every player past seat 0 becomes CPU type 1. Play becomes turn based when it is not already. NewDay on the
                    // first day copies RandSeed into InitialRandomSeed and DefendersSeed.
                    // Randomize is suppressed, so the copy is whatever RandSeed holds at activation.
                    // Writes between the host seed and this point move it. The requested seed is written again here.
                    SpellSweep.ApplyPreparedStart(map);
                    DelphiRandom.RandSeed = seed;
                }

                map.Activate();
                HeadlessHooks.TryResumeLoadedMap = null;
                if (resumeStall is not null)
                {
                    if (injector is not null)
                    {
                        injector.Stall(resumeStall);
                    }
                    else
                    {
                        error = resumeStall;
                    }
                }

                if (cpuHumans && !HeadlessHooks.SuppressAI)
                {
                    CpuSeats.Apply(map);
                }

                HostLog.Information(logger, text: "map activated");
                CheckTodos();
                // The spell sweep casts on the loaded map and stops. It writes no day save and plays no turn.
                if (request.SpellSweep)
                {
                    HeadlessHooks.SuppressAI = true;
                    SpellSweep.Run(map, fromIndex: request.SpellFrom);
                    complete = true;
                }
                else
                {
                    if (resumeSegment is not null)
                    {
                        TokenExecutor restoredExecutor = map.TokenManager.TokenExecutor;
                        restoredExecutor.RestoreCounters(
                            tokenCounter: resumeSegment.TokenCounter,
                            round: resumeSegment.Round,
                            executeCount: resumeSegment.ExecuteCount);
                        recorder?.RestoreAddCount(resumeSegment.AddIndex);
                        directed.PrepareReplay(isSegmentResume: true);
                        firstDay = map.Day;
                        day = map.Day;
                    }
                    // A PBEM turn saves at its own points. The loaded state is the first one.
                    else if (saves.Count == 0 && pbemTurn is null)
                    {
                        Save(map.PlayerControl, boundary: "loaded-map");
                    }

                    if (pbemTurn is null && resumeSegment?.Boundary != "after-new-day-turn")
                    {
                        PlaceScene();
                        // The day-1 pixel viewport is the scene PlaceScene just set. The snapshot stays
                        // the NewDay capture. Seating and the scene size are later than that moment.
                        if (resumeSegment is null && recordedSegments.Count == 1)
                        {
                            recordedSegments[0].ViewPixel = [map.ViewPixelX, map.ViewPixelY, map.ViewMapLevel];
                        }
                    }

                    if (resumeSegment is not null)
                    {
                        TokenExecutor restoredExecutor = map.TokenManager.TokenExecutor;
                        // A loaded-map campaign resume never enters the after-new-day hook. Setup
                        // has returned, so the seat goes back to local before this snapshot.
                        if (boundaryState is null)
                        {
                            RestoreCampaignSeat(map);
                        }

                        SegmentStateSnapshot resumedState = boundaryState ?? SegmentStateSnapshot.Capture(map);
                        // Measure live post-restore game state rather than echoing resumeSegment fields.
                        segmentDiagnostics = new
                        {
                            restored_rand_seed = liveRestoredRandSeed ?? DelphiRandom.RandSeed,
                            restored_defenders_seed = liveRestoredDefendersSeed ?? map.DefendersSeed,
                            restored_token_counter = restoredExecutor.TokenCounter,
                            restored_round = restoredExecutor.Round,
                            restored_execute_count = restoredExecutor.ExecuteCount,
                            restored_add_index = recorder?.AddCount ?? injector?.AddCount,
                            restored_host_action_index = injector?.StartHostActionIndex,
                            restored_tactical_selections = HeadlessHooks.TacticalSelections,
                            restored_tactical_executions = HeadlessHooks.TacticalExecutions,
                            restored_campaign_victory_seat = CampaignSeatMode.RestoredSeat(
                                storedSeat: resumeSegment.CampaignVictorySeat,
                                victorySeat: campaignVictory?.Seat),
                            restored_seated_player = resumedState.SeatedPlayer,
                            restored_view_rect = resumedState.ViewRect,
                            restored_view_pixel = new[] { map.ViewPixelX, map.ViewPixelY, map.ViewMapLevel },
                            resumed_state = resumedState.ToDiagnosticsObject(),
                        };
                    }

                    TacticalInput.Install(map, viewer);
                    Stopwatch watchdog = Stopwatch.StartNew();
                    int previous = day;
                    while (!ended && (injector is null || !injector.IsStalled) && (pbemTurn is null ? map.Day < firstDay + turns : !pbemTurn.IsHandedOff))
                    {
                        frames++;
                        addOccurredThisFrame = false;
                        groupActionThisFrame = false;
                        structureActionThisFrame = false;
                        if (frames <= 3 || frames % 1000000 == 0)
                        {
                            Player player = map.Players.GetPlayers(map.CurrentPlayer);
                            HostLog.Information(logger, text: $"frame {frames}, map {(ulong)map.Status:X}, player {PlayerIdExtensions.ToOriginal(map.CurrentPlayer)}, busy {player.GetBusy()}, ready {map.TokenManager.PlayerReady(map.CurrentPlayer)}, AI locks {map.AILockCount}/{map.AIExecutor.LockCount}, AI {(ulong)map.AIExecutor.Status:X}, phase {player.AIControl.Phase}, actions {player.AIControl.Actions.Count}");
                        }
                        if (randomTrace is not null && frames % 100000 == 0 && map.CombatMap is CombatMap tacticalMap)
                        {
                            HostLog.Information(logger, text: $"combat frame {tacticalMap.Frame}, status {(ulong)tacticalMap.Status:X}, player {tacticalMap.CurrentCombatPlayer}, end pending {tacticalMap.EndTurnPending}, AI {tacticalMap.AI.Status}, effects {tacticalMap.Effects.Count}, result {tacticalMap.Combat.CombatResult}");
                        }

                        // The native frame draws the scene (THSMapViewer.ShowScene), which hands the map the
                        // viewer's size. The headless host draws nothing, so a new width goes to the map here.
                        pbemTurn?.Layout.Observe(frames, isHumanSeated: map.SeatedPlayer is { } seated && map.Players.GetPlayers(seated)?.PlayerType == PlayerType.Human);
                        if (pbemTurn?.Layout.Width(viewportWidth) is int width && width != viewer.SceneWidth)
                        {
                            viewer.SceneWidth = width;
                            viewer.ChangeScene(map.ViewPixelX, map.ViewPixelY, mapLevel: map.ViewMapLevel);
                        }

                        pbemTurn?.BeforeFrame(frames, saveLoaded: () => SaveAs("pbem-loaded.asg", control: map.PlayerControl));
                        injector?.Step();
                        if (injector?.IsStalled == true)
                        {
                            HostLog.Information(logger, text: $"replay stalled: {injector.StallReason}");
                            break;
                        }

                        map.NewFrame();
                        if (injector?.IsStalled == true)
                        {
                            HostLog.Information(logger, text: $"replay stalled: {injector.StallReason}");
                            break;
                        }

                        CheckTodos();
                        if (day != previous)
                        {
                            previous = day;
                            watchdog.Restart();
                        }
                        if (watchdog.Elapsed > TimeSpan.FromMinutes(5))
                        {
                            string waiting = injector is not null ? $", replay {injector.DescribeWaitingStep()}" : "";
                            throw new TimeoutException($"no day transition for five minutes at day {map.Day}, frame {frames}{waiting}");
                        }
                    }
                    if (injector is not null)
                    {
                        injector.VerifyComplete();
                        if (injector.IsStalled)
                        {
                            HostLog.Information(logger, text: $"replay stalled: {injector.StallReason}");
                        }
                    }
                    else
                    {
                        directed?.AssertKnownResults(turns);
                    }
                    campaignVictory?.Finish();
                    if (campaignVictory?.FinishedName is { } finishedName)
                    {
                        // FinishScenario saved the campaign in the run's Save folder. The native harness
                        // copies the same file as finished-day-NN.acg.
                        string name = $"finished-day-{campaignVictory.Day:D2}.acg";
                        string file = Path.Combine(output, name);
                        using (Stream source = RtlHost.Files.Open($"{engine.StartupDirectory}Save\\{finishedName}", mode: FileOpenMode.Read))
                        using (FileStream target = File.Create(file))
                        {
                            source.CopyTo(target);
                        }

                        saves.Add(new { day = campaignVictory.Day, file = name, saved_as = finishedName, sha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) });
                        HostLog.Information(logger, text: $"campaign seat {campaignVictory.Seat} won on day {campaignVictory.Day}: {finishedName} as {name}");
                    }

                    complete = pbemTurn is null
                        ? ended || saves.Count >= (resumeSegment is not null ? turns : turns + 1)
                        : pbemTurn.IsHandedOff;

                }

                HostLog.Information(logger, text: $"complete: {complete}, day {day}, turns {day - firstDay}, frames {frames}, TODOs reached {todos.Count}, dialogs {host.DialogCount}, game ended {ended}, invariant checks {InvariantChecks.CheckCount} in {InvariantChecks.CheckTime.TotalMilliseconds:F1} ms, violations {invariantViolations.Count}");
            }
        }
        catch (Exception e)
        {
            error = e.ToString();
            HostLog.HostError(logger, error: e, location: "Headless.Program.Main");
        }
        finally
        {
            outcome = RunOutcome.Name(complete, droppedChildren: dropped.Count != 0, betweenMaps: betweenMaps);

            if (playedMap is not null)
            {
                end = RunEnd.Capture(playedMap, ended);
            }

            // A recording fault never keeps run.json from being written.
            try
            {
                injector?.Dispose();
                recorder?.Dispose();
                recordedEvents?.Dispose();
                recordedTrace?.Dispose();
                if (recorder is not null && output is not null && Directory.Exists(output))
                {
                    SegmentStart.WriteAll(Path.Combine(output, "segments.jsonl"), entries: recordedSegments);
                }
            }
            catch (Exception recordingError)
            {
                recordingClose = recordingError.ToString();
            }

            if (writeManifest && output is not null && Directory.Exists(output))
            {
                int globalSpellValue = SpellIdExtensions.ToOriginal(globalSpell);
                int dispelSpellValue = SpellIdExtensions.ToOriginal(dispel);
                File.WriteAllText(Path.Combine(output, "run.json"), contents: JsonSerializer.Serialize(new
                {
                    input,
                    input_sha256 = input is not null && File.Exists(input) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(input))) : null,
                    seed,
                    requested_turns = turns,
                    movement_speed = movementSpeed,
                    animation_fps = animationFps,
                    viewport_width = viewportWidth,
                    viewport_height = viewportHeight,
                    tactical,
                    tactical_battles = tacticalBattles,
                    exercise_items = exerciseItems,
                    global_spell = globalSpellValue,
                    dispel_spell = dispelSpellValue,
                    end_enchantment_mode = endEnchantment,
                    leader_attack_target = leaderAttack is { } attack ? $"{attack.Player}:{attack.UnitId}{(attack.WholeArmy ? ":army" : "")}" : null,
                    campaign_seat_type = campaignSeatType is { } seat ? (int?)(byte)seat : null,
                    campaign_seat = campaignSeat,
                    campaign_victory = campaignVictory is { } victory ? new
                    {
                        seat = victory.Seat,
                        seat_type = (int)(byte)victory.SeatType,
                        day = victory.Day,
                        finished = victory.FinishedName,
                        finish = victory.Finished,
                    } : null,
                    cpu_humans = cpuHumans,
                    next_scenario = nextScenario,
                    pbem = pbemTurn?.Record,
                    pbem_loaded_state = pbemLoadedState?.ToDiagnosticsObject(),
                    outcome,
                    between_maps = betweenMaps,
                    game_result = end?.GameResult,
                    active_players = end?.ActivePlayers,
                    players = end?.Players.Select(static player => new
                    {
                        id = player.Id,
                        type = player.Type,
                        status = player.Status,
                        game_over = player.GameOver,
                    }),
                    end_how = end?.How,
                    offered_scenarios = offeredScenarios,
                    item_exercise = directed?.ItemActions,
                    global_requests = directed?.GlobalRequests,
                    dispel = directed?.DispelRecord,
                    end_enchantment = directed?.EndRecord,
                    leader_attack = directed?.AttackRecord,
                    capture_locations = directed?.CaptureRecord,
                    tactical_selections = HeadlessHooks.TacticalSelections,
                    tactical_executions = HeadlessHooks.TacticalExecutions,
                    token_recording = recorder is null ? null : new
                    {
                        inputs = recorder.InputCount,
                        unexecuted_inputs = recorder.UnexecutedInputCount,
                        executed = recorder.ExecutedCount,
                        derived = recorder.DerivedCount,
                        nested = recorder.NestedCount,
                        faults = recorder.FaultCount,
                        fault = recorder.Fault,
                        close_error = recordingClose,
                    },
                    token_replay = injector is null ? null : new
                    {
                        source = replayTokensPath,
                        mode = replayMode == TokenReplayMode.LiveAI ? "live-ai" : "injected",
                        step = replayStep,
                        inputs_total = injector.TotalScheduledInputs,
                        inputs_injected = injector.InjectedCount,
                        host_actions_total = injector.TotalScheduledHostActions,
                        host_actions_run = injector.HostActionsRun,
                        ai_inputs_kept = injector.KeptAICount,
                        ai_inputs_seen = injector.SeenAICount,
                        max_no_progress_frames = injector.MaxNoProgressFrames,
                        max_active_no_progress_frames = injector.MaxActiveNoProgressFrames,
                        exhausted = injector.IsExhausted,
                        stalled = injector.IsStalled,
                        stall_reason = injector.StallReason,
                    },
                    segment_diagnostics = segmentDiagnostics,
                    move_sfx_post_reseed_draws = recordDiagnostics ? moveSfxTracker.ExportPostReseedDraws() : null,
                    move_sfx_opportunities = recordDiagnostics ? moveSfxTracker.ExportOpportunities() : null,
                    ai_action_frames = recordDiagnostics ? aiActionFrames.Select(static item => new long[] { item.AddIndex, item.Seat, item.GroupFrames, item.StructureFrames, item.GroupSeedDraws, item.StructureSeedDraws }).ToArray() : null,
                    hero_emerges = recordDiagnostics ? heroEmerges.ToArray() : null,
                    complete,
                    game_ended = ended,
                    first_day = firstDay,
                    last_day = day,
                    frames,
                    saves,
                    reached_todos = todos,
                    dropped_objects = DroppedObjects.Record(dropped),
                    load_window_exceptions = loadWindowExceptions,
                    gameplay_exceptions = runtimeErrors,
                    invariant_checks = new
                    {
                        enabled = checksInvariants,
                        count = InvariantChecks.CheckCount,
                        milliseconds = InvariantChecks.CheckTime.TotalMilliseconds,
                    },
                    invariant_violations = invariantViolations,
                    debug_failures = debugFailures,
                    error
                }, options: new JsonSerializerOptions { WriteIndented = true }) + "\n");
            }

            FileBoundary.Log = null;
            fileLog?.Dispose();
            HeadlessHooks.LoadProbe = null;
            loadProbeLog?.Dispose();
            DelphiRandom.RandomTrace = null;
            DelphiRandom.SeedAssigned = null;
            DelphiRounding.TraceRound = null;
            HeadlessHooks.DriveHumanSeats = false;
            HeadlessHooks.SuppressAI = false;
            HeadlessHooks.BeforeMove = null;
            HeadlessHooks.BeforeAIPlayerProcess = null;
            HeadlessHooks.BeforeSetGameOverStatus = null;
            HeadlessHooks.BeforeStartLoadedMap = null;
            HeadlessHooks.TryResumeLoadedMap = null;
            HeadlessHooks.TacticalSelections = 0;
            HeadlessHooks.TacticalExecutions = 0;
            DelphiList<EngineObject>.TraceSort = null;
            HeadlessHooks.ProcessCost = null;
            HeadlessHooks.MoveLine = null;
            HeadlessHooks.MoveSfxOpportunity = null;
            HeadlessHooks.MoveSfxPlayed = null;
            HeadlessHooks.AIActionProcessed = null;
            HeadlessHooks.AIActionSeedDrawn = null;
            HeadlessHooks.ActiveAIActionKind = 0;
            HeadlessHooks.ActiveAIActionSeedBefore = 0;
            HeadlessHooks.HeroEmerged = null;
            if (diagnosticAddHandler is not null)
            {
                TokenExecutor.TokenEventAdded -= diagnosticAddHandler;
            }

            randomTrace?.Dispose();
        }
        return RunOutcome.Succeeds(complete, failed: error is not null || invariantViolations.Count != 0 || debugFailures.Count != 0, transfer: nextScenario is not null, droppedChildren: dropped.Count != 0) ? 0 : 1;
    }

    private static int CountDefendersSeedSteps(int beforeSeed, int afterSeed)
    {
        if (beforeSeed == afterSeed)
        {
            return 0;
        }

        uint current = unchecked((uint)beforeSeed);
        uint target = unchecked((uint)afterSeed);
        for (int step = 1; step <= 1_024; step++)
        {
            current = unchecked((current * 0x0808_8405u) + 1u);
            if (current == target)
            {
                return step;
            }
        }

        return 0;
    }

    // A campaign map's AutoSave writes the campaign (PlayerC.PAS:133), and the native harness
    // names those days .acg.
    private static string DayExtension(StrategicMap map) => map.GameType == GameType.Campaign ? ".acg" : ".asg";

    private static string LogDirectory(string[] arguments)
    {
        try
        {
            int output = Array.IndexOf(arguments, value: "--out");
            return output >= 0 && output + 1 < arguments.Length
                ? Path.GetFullPath(arguments[output + 1])
                : Path.Combine(Environment.CurrentDirectory, "logs");
        }
        catch
        {
            return Path.Combine(Environment.CurrentDirectory, "logs");
        }
    }
}
