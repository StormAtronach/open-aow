#nullable disable warnings
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game;
using Aow.Game.Audio;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Platform;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow;

internal static class FrameFixtureChecks
{
    public static int Run(string gameRoot)
    {
        using StartupScope startup = new(gameRoot);
        int checks = 0;
        void Check(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(label);
            }

            checks++;
        }
        // The fixture host replays native scripts, so the game writes original names under it.
        Check(!RtlHost.WritesOwnExtensions && FileBoundary.WriteName("roundtrip.asg") == "roundtrip.asg"
            && FileBoundary.WriteExtension(DocumentKind.Save) == ".asg", label: "fixture host writes original extensions");
        EngineObject instance = new(null);
        Check(FrameFixtureInputs.AnimationOffset(instance) == ((ObjectAddress.Of(instance) >>> 2) & 65535), label: "ordinary animation phase");
        Check(!new GDPlay().Connected && new GDPlay().ConnectionType == ConnectionType.None, label: "offline connection queries");
        Check(ControlWindow.UnitMoveText(32) == "   32", label: "native unit movement label spacing");
        FrameFixtureInputs.AddressAnimationPhase = 0;
        Check(FrameFixtureInputs.AnimationOffset(instance) == 0, label: "capture phase");
        FrameFixtureInputs.AddressAnimationPhase = null;
        FixtureClock clock = new(new(2000, 1, 1, 12, 0, 0));
        clock.WaitMilliseconds(90000);
        Check(clock.Now == new DateTime(2000, 1, 1, 12, 0, 0) && clock.ElapsedMilliseconds == 90000, label: "wall time stays fixed while pacing advances");
        Check(DelphiDateTime.DateTimeToStr(DelphiDateTime.EncodeDate(2000, 1, 1) + DelphiDateTime.EncodeTime(12, 0, 0, millisecond: 0)) == "1/1/2000 12:00:00 PM", label: "native English file date includes seconds and the day period");

        DateTime displayedFileTime = new(2000, 1, 1, 13, 0, 0);
        Check(FrameFixture.FileStampUtc(displayedFileTime, offset: TimeSpan.FromHours(-7)) ==
            new DateTime(2000, 1, 1, 20, 0, 0, kind: DateTimeKind.Utc), label: "daylight file stamp preserves captured 1 PM text");
        Check(FrameFixture.FileStampUtc(displayedFileTime, offset: TimeSpan.FromHours(-8)) ==
            new DateTime(2000, 1, 1, 21, 0, 0, kind: DateTimeKind.Utc), label: "standard file stamp preserves captured 1 PM text");

        StrategicMap? oldGlobalMap = StrategicMap.Current;
        StrategicMap? oldSlotMap = startup.Engine.StrategicMap;
        ISettingsStore? oldSettings = RtlHost.Settings;
        try
        {
            Window mapWindow = new(null) { Modal = true };
            mapWindow.SetVisibleWithoutUpdate(true);
            UIContext ui = new(startup.Engine);
            _ = ui.Add(new MapWindow(ui) { MainWindow = mapWindow });
            StartMenu menu = new(null) { Modal = false };
            menu.SetVisibleWithoutUpdate(true);
            Window hidden = new(null) { Modal = true };
            hidden.SetVisibleWithoutUpdate(false);
            WindowManager manager = new(null) { Children = [] };
            _ = manager.Children.Add(mapWindow);
            _ = manager.Children.Add(menu);
            _ = manager.Children.Add(hidden);
            General controller = new(ui) { Manager = manager };
            Check(!General.HasModalWindow(controller), label: "modeless menu and hidden window do not block the map");
            menu.Modal = true;
            Check(General.HasModalWindow(controller), label: "modal sibling menu blocks input");
            controller.HideTransientWindows();
            Check(!menu.Visible && mapWindow.Visible, label: "hide modal sibling and retain map");

            PlayerCollection players = new(null) { Holder = startup.Engine };
            // The constructor sizes the list for two players. The check wants exactly three.
            players.ClearChildren();
            _ = players.AddChild(new Player(null) { Holder = startup.Engine, Status = PlayerStatus.Playing });
            _ = players.AddChild(new Player(null) { Holder = startup.Engine, Status = PlayerStatus.Terminated });
            _ = players.AddChild(new Player(null) { Holder = startup.Engine, Status = PlayerStatus.Playing });
            StrategicMap.Current = new StrategicMap(null, holder: startup.Engine)
            {
                Players = players
            };
            startup.Engine.StrategicMap = StrategicMap.Current;
            TaskBar bar = new(ui)
            {
                PlayerIndicatorFrame = new(null) { Aligned = true },
                WorldMessageEdit = new(null) { Aligned = true }
            };
            bar.WorldMessageEdit.Alignment.LeftOffset = 48;
            bar.UpdatePlayerIndicator();
            Check(bar.PlayerIndicatorFrame.WinWidth == 14 && bar.WorldMessageEdit.Alignment.RightOffset == 292 &&
                bar.WorldMessageEdit.Alignment.LeftOffset == 48, label: "indicator counts active players and reserves the right side");
            Check(!bar.PlayerIndicatorFrame.Aligned && !bar.WorldMessageEdit.Aligned, label: "indicator invalidates alignment");
            Check(GameTables.MagicSphereTexts[(int)MagicSphere.Life] == "Life" &&
                GameTables.MagicSphereTexts[(int)MagicSphere.Cosmos] == "Cosmos", label: "sphere names are initialized");
            Check(GameTables.PlayerBehaviorTexts[(int)PlayerBehavior.Normal] == "Normal" &&
                GameTables.PlayerBehaviorTexts[(int)PlayerBehavior.Random] == "Random", label: "setup behavior names are initialized");

            RtlHost.Settings = new MemorySettingsStore();
            startup.Engine.Registry.SetMovementSpeed(GameSettings.MovementSpeed.Normal);
            FrameFixtureInputs.MeasuredFrameRate = 9;
            MapWindow world = new(ui) { MainWindow = mapWindow };
            world.MapWindowUpdate();
            Check(startup.Engine.StrategicMap.FPS == 9, label: "captured FPS reaches the strategic movement input");
            MovementArmy army = new() { Holder = startup.Engine, MoveStep = -1, UnitGraphicsResource = new(null) { Holder = startup.Engine, MoveAnimationSpeed = 2 } };
            _ = (sbyte)army.MoveFirst(1, instant: false);
            Check(army.MoveSteps == 4, label: "native capture advances each eight-step move in four frames");
            foreach (int fps in new[] { 1, 6, 8, 9, 14 })
            {
                startup.Engine.StrategicMap.UpdateFPS(fps);
                army.MoveStep = -1;
                _ = (sbyte)army.MoveFirst(1, instant: false);
                Check(army.MoveSteps == 4, label: $"positive FPS below 15 preserves the captured movement tier: {fps}");
            }
            startup.Engine.StrategicMap.UpdateFPS(30);
            army.MoveStep = -1;
            _ = (sbyte)army.MoveFirst(1, instant: false);
            Check(army.MoveSteps == 8, label: "normal measured FPS retains the eight-step animation");
        }
        finally
        {
            StrategicMap.Current = oldGlobalMap;
            startup.Engine.StrategicMap = oldSlotMap;
            RtlHost.Settings = oldSettings;
            FrameFixtureInputs.AddressAnimationPhase = null;
            FrameFixtureInputs.MeasuredFrameRate = null;
        }
        Console.WriteLine($"fixture input checks: {checks} passed, 0 failed");
        return 0;
    }

    private sealed class StartupScope : IDisposable
    {
        private readonly IFileSystem _files = RtlHost.Files;
        private readonly ISettingsStore? _settings = RtlHost.Settings;
        private readonly IDialogService? _dialogs = RtlHost.Dialogs;
        private readonly IClock _clock = RtlHost.Clock;
        private readonly string _executable = LegacyApplication.Application.ExeName;
        private readonly bool _ownExtensions = RtlHost.WritesOwnExtensions;
        private readonly Microsoft.Extensions.Logging.ILoggerFactory _loggerFactory = RtlHost.GlobalLoggerFactory;
        private readonly string _scratch = Path.Combine(Path.GetTempPath(), $"aow-frame-inputs-{Guid.NewGuid():N}");

        internal StartupScope(string root)
        {
            _ = Directory.CreateDirectory(_scratch);
            RtlHost.InstallHost(new FrameFixture.FixtureHost(root, user: _scratch, settings: [], _clock, saveDirectory: null, loggerFactory: _loggerFactory));
            Startup.InitializeAll();
            NullSoundSystem.Install();
            Engine = Startup.CreateEngine(PlayerInput.Unattended);
        }

        internal GameEngine Engine { get; }

        public void Dispose()
        {
            Engine.Dispose();
            RtlHost.Files = _files;
            RtlHost.Settings = _settings;
            RtlHost.Dialogs = _dialogs;
            RtlHost.Clock = _clock;
            LegacyApplication.Application.ExeName = _executable;
            RtlHost.WritesOwnExtensions = _ownExtensions;
            RtlHost.GlobalLoggerFactory = _loggerFactory;
            Directory.Delete(_scratch, recursive: true);
        }
    }

    private sealed class MovementArmy : ArmyHexSprite
    {
        public MovementArmy() : base(null) { }

        public override void CalculateShowPriority() { }

        public override sbyte HexLevel => 0;
    }
}
