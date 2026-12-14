using Aow.Headless;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 528. The headless run's file service answers a refused name the way the layered service
/// does. A query returns the failure value and does not throw.
/// </summary>
public sealed class RunFilesRefusedNameTests
{
    [Fact]
    public void ARefusedNameOnTheHeadlessRunFilesIsAMissingFile()
    {
        string root = Path.Combine(Path.GetTempPath(), $"open-aow-runfiles-root-{Guid.NewGuid():N}");
        string user = Path.Combine(Path.GetTempPath(), $"open-aow-runfiles-user-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(root);
        try
        {
            RunFiles files = new(root, runDirectory: user);
            Exception? colon = Record.Exception(() => Assert.False(files.FileExists("ab:c")));
            Assert.Null(colon);
            char letter = files.VirtualDrive[0] == 'E' ? 'F' : 'E';
            Exception? foreign = Record.Exception(() => Assert.False(files.FileExists($"{letter}:\\x.asg")));
            Assert.Null(foreign);
            Assert.False(files.DirectoryExists("ab:c"));
            Assert.Equal("none", files.Layer("ab:c"));
        }
        finally
        {
            if (Directory.Exists(user))
            {
                Directory.Delete(user, recursive: true);
            }

            Directory.Delete(root, recursive: true);
        }
    }
}
