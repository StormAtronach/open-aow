using System.Reflection;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Platform;

namespace Aow.Game.Tests;

// EngineState restores each value in its own step. A step that throws leaves every other step
// to run, and the first failure is the result.
[Collection("Engine")]
[EngineState]
public sealed class EngineStateRestoreTests
{
    [Theory]
    [InlineData("engine")]
    [InlineData("rand seed")]
    [InlineData("picture seed")]
    [InlineData("files")]
    [InlineData("settings")]
    [InlineData("dialogs")]
    [InlineData("shell")]
    [InlineData("clock")]
    [InlineData("executable")]
    [InlineData("message")]
    [InlineData("image path")]
    [InlineData("host directory")]
    public void AFailedRestoreStepStillRunsTheOtherSteps(string failingStep)
    {
        MethodInfo method = typeof(EngineStateRestoreTests).GetMethod(nameof(AFailedRestoreStepStillRunsTheOtherSteps))!;
        IFileSystem hostFiles = (IFileSystem)EngineFixture.Services;
        EngineStateAttribute failing = new()
        {
            Hook = step =>
            {
                if (step == failingStep)
                {
                    throw new InvalidOperationException("Restore fails at " + step + ".");
                }
            },
        };
        // Before records these values ahead of the fixture install and the seeds after it.
        IFileSystem files = RtlHost.Files;
        ISettingsStore? settings = RtlHost.Settings;
        IDialogService? dialogs = RtlHost.Dialogs;
        IShellService? shell = RtlHost.Shell;
        IClock clock = RtlHost.Clock;
        string executable = LegacyApplication.Application.ExeName;
        Action<string> message = LegacyApplication.MessageHandler;
        string imagePath = ImageLibraries.BaseImageLibraryPath;
        string hostDirectory = hostFiles.CurrentDirectory;
        failing.Before(method);
        int randSeed = EngineFixture.Engine.Random.Seed;
        int pictureSeed = PresentationRandom.GetSeed(emulate: false);
        try
        {
            EngineFixture.Engine.Random.Seed = randSeed + 1;
            PresentationRandom.SetSeed(pictureSeed + 1, emulate: false);
            RtlHost.Files = new PhysicalFileSystem();
            RtlHost.Settings = new MemorySettingsStore();
            RtlHost.Dialogs = null;
            RtlHost.Shell = new RefusingShell();
            RtlHost.Clock = new FixtureClock(DateTime.UnixEpoch);
            LegacyApplication.Application.ExeName = "changed.exe";
            LegacyApplication.MessageHandler = _ => { };
            ImageLibraries.BaseImageLibraryPath = "changed";
            // The host refuses a directory outside the fixture root.
            string otherDirectory = Path.Combine(EngineFixture.Root, "restore-steps");
            _ = Directory.CreateDirectory(otherDirectory);
            _ = hostFiles.SetCurrentDirectory(otherDirectory);

            _ = Assert.Throws<InvalidOperationException>(() => failing.After(method));

            Assert.Equal(failingStep != "rand seed", actual: randSeed == EngineFixture.Engine.Random.Seed);
            Assert.Equal(failingStep != "picture seed", actual: pictureSeed == PresentationRandom.GetSeed(emulate: false));
            Assert.Equal(failingStep != "files", actual: ReferenceEquals(files, RtlHost.Files));
            Assert.Equal(failingStep != "settings", actual: ReferenceEquals(settings, RtlHost.Settings));
            Assert.Equal(failingStep != "dialogs", actual: ReferenceEquals(dialogs, RtlHost.Dialogs));
            Assert.Equal(failingStep != "shell", actual: ReferenceEquals(shell, RtlHost.Shell));
            Assert.Equal(failingStep != "clock", actual: ReferenceEquals(clock, RtlHost.Clock));
            Assert.Equal(failingStep != "executable", actual: executable == LegacyApplication.Application.ExeName);
            Assert.Equal(failingStep != "message", actual: ReferenceEquals(message, LegacyApplication.MessageHandler));
            Assert.Equal(failingStep != "image path", actual: imagePath == ImageLibraries.BaseImageLibraryPath);
            Assert.Equal(failingStep != "host directory", actual: hostDirectory == hostFiles.CurrentDirectory);
        }
        finally
        {
            EngineFixture.Engine.Random.Seed = randSeed;
            PresentationRandom.SetSeed(pictureSeed, emulate: false);
            RtlHost.Files = files;
            RtlHost.Settings = settings;
            RtlHost.Dialogs = dialogs;
            RtlHost.Shell = shell;
            RtlHost.Clock = clock;
            LegacyApplication.Application.ExeName = executable;
            LegacyApplication.MessageHandler = message;
            ImageLibraries.BaseImageLibraryPath = imagePath;
            _ = hostFiles.SetCurrentDirectory(hostDirectory);
        }
    }
}
