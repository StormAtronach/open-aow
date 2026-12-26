using System.Reflection;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Xunit.Sdk;

namespace Aow.Game.Tests;

// Each case restores the fields it injects into the shared startup engine.
[AttributeUsage(AttributeTargets.Class)]
public sealed class EngineStateAttribute : BeforeAfterTestAttribute
{
    private IFileSystem _files = null!;
    private ISettingsStore? _settings;
    private IDialogService? _dialogs;
    private IShellService? _shell;
    private IClock _clock = null!;
    private string _executable = "";
    private Action<string> _message = null!;
    private int _randSeed;
    private int _pictureSeed;
    private string _hostDirectory = "";
    private string _imagePath = "";

    public override void Before(MethodInfo methodUnderTest)
    {
        _files = RtlHost.Files;
        _settings = RtlHost.Settings;
        _dialogs = RtlHost.Dialogs;
        _shell = RtlHost.Shell;
        _clock = RtlHost.Clock;
        _executable = LegacyApplication.Application.ExeName;
        _message = LegacyApplication.MessageHandler;
        IFileSystem hostFiles = (IFileSystem)EngineFixture.Services;
        _hostDirectory = hostFiles.CurrentDirectory;
        _imagePath = ImageLibraries.BaseImageLibraryPath;
        EngineFixture.InstallServices();
        EngineFixture.RestoreEngine();
        _ = hostFiles.SetCurrentDirectory(EngineFixture.Root);
        ImageLibraries.BaseImageLibraryPath = EngineFixture.Root + Path.DirectorySeparatorChar;
        EmulationRandom.Generator = EngineFixture.Engine.Random;
        _randSeed = EngineFixture.Engine.Random.Seed;
        _pictureSeed = PresentationRandom.GetSeed(emulate: false);
    }

    // The hook runs ahead of each restore step, so a fact can make one step throw.
    internal Action<string> Hook { get; init; } = static _ => { };

    public override void After(MethodInfo methodUnderTest) => RestoreSteps.Run(
        Hook,
        ("engine", EngineFixture.RestoreEngine),
        ("rand seed", () => EngineFixture.Engine.Random.Seed = _randSeed),
        ("picture seed", () => PresentationRandom.SetSeed(_pictureSeed, emulate: false)),
        ("files", () => RtlHost.Files = _files),
        ("settings", () => RtlHost.Settings = _settings),
        ("dialogs", () => RtlHost.Dialogs = _dialogs),
        ("shell", () => RtlHost.Shell = _shell),
        ("clock", () => RtlHost.Clock = _clock),
        ("executable", () => LegacyApplication.Application.ExeName = _executable),
        ("message", () => LegacyApplication.MessageHandler = _message),
        ("image path", () => ImageLibraries.BaseImageLibraryPath = _imagePath),
        ("host directory", () => _ = ((IFileSystem)EngineFixture.Services).SetCurrentDirectory(_hostDirectory)));
}
