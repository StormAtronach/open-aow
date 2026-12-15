using Aow.Platform;

namespace Aow.Rtl.Tests;

// Issue 555. A link that is an ancestor of a layer root belongs to the operating
// system layout, and the layer check does not refuse it. A link inside a layer
// is still refused. macOS keeps temporary directories under /var/folders. iOS
// keeps an application container under /var/mobile/Containers. On both systems
// /var is a symbolic link to /private/var. These tests build that layout inside
// their own temporary directory, so Windows, Linux and macOS follow one rule.
public sealed class PathIdentityTests
{
    [Fact]
    public void ALayerRootUnderVarFoldersIsAcceptedWhenVarIsALink()
        => AcceptLayerRootUnderLinkedVar(tail: Path.Combine("folders", "T"));

    [Fact]
    public void ALayerRootUnderVarMobileContainersIsAcceptedWhenVarIsALink()
        => AcceptLayerRootUnderLinkedVar(tail: Path.Combine("mobile", "Containers", "Data", "Application", "app"));

    private static void AcceptLayerRootUnderLinkedVar(string tail)
    {
        using ProbeDirectory probe = new();
        string realVar = Path.Combine(probe.Root, "private", "var");
        _ = Directory.CreateDirectory(realVar);
        string link = Path.Combine(probe.Root, "var");
        _ = Directory.CreateSymbolicLink(link, pathToTarget: realVar);
        string? interior = null;
        try
        {
            string game = Path.Combine(link, tail, "game");
            string user = Path.Combine(link, tail, "user");
            _ = Directory.CreateDirectory(Path.Combine(game, "Images"));
            File.WriteAllText(Path.Combine(game, "Images", "a.ilb"), contents: "ilb");
            _ = Directory.CreateDirectory(Path.Combine(user, "Save"));
            LayeredFileSystem files = new(game, userDirectory: user);
            Assert.True(files.FileExists(@"Images\a.ilb"));

            string elsewhere = Path.Combine(user, "elsewhere");
            _ = Directory.CreateDirectory(elsewhere);
            File.WriteAllText(Path.Combine(elsewhere, "old.asg"), contents: "old");
            interior = Path.Combine(user, "Save", "linked");
            _ = Directory.CreateSymbolicLink(interior, pathToTarget: elsewhere);
            Assert.False(files.FileExists(@"Save\linked\old.asg"));
            Assert.False(files.DirectoryExists(@"Save\linked"));
            Assert.Equal(-1, files.GetAttributes(@"Save\linked\old.asg"));
            Assert.Null(files.LastWriteTime(@"Save\linked\old.asg"));
            Assert.Equal("none", files.Layer(@"Save\linked"));
            Assert.Empty(files.Enumerate(@"Save\linked"));
            _ = Assert.Throws<UnauthorizedAccessException>(() => files.Open(@"Save\linked\old.asg", mode: FileOpenMode.Read));
            _ = Assert.Throws<UnauthorizedAccessException>(() => files.Open(@"Save\linked\old.asg", mode: FileOpenMode.Write));
        }
        finally
        {
            if (interior is not null && new DirectoryInfo(interior).LinkTarget is not null)
            {
                Directory.Delete(interior);
            }

            if (new DirectoryInfo(link).LinkTarget is not null)
            {
                Directory.Delete(link);
            }
        }
    }
}
