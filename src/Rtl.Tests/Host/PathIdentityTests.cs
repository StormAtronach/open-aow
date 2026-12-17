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
            RefuseAbsoluteInterior(files, user: user, realUser: Path.Combine(realVar, tail, "user"), elsewhere: elsewhere);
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

    [Fact]
    public void AnAbsoluteSpellingThroughAnInteriorLinkWithARelativeTargetIsRefused()
        => RefuseAbsoluteInteriorLink(relativeTarget: true);

    [Fact]
    public void AnAbsoluteSpellingThroughAnInteriorLinkWithAnAbsoluteTargetIsRefused()
        => RefuseAbsoluteInteriorLink(relativeTarget: false);

    // The absolute spelling of a path through a link inside the layer is the
    // same refusal as the relative spelling. One target is relative to the
    // link. The other is absolute. Each query uses the stored root and the
    // real root, so a walk that stops at the root still leaves the link for
    // the layer to refuse. A write does not change the target file.
    private static void RefuseAbsoluteInteriorLink(bool relativeTarget)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "path-identity-" + Guid.NewGuid().ToString("N"));
        string? varLink = null;
        string? interior = null;
        try
        {
            string realVar = Path.Combine(root, "private", "var");
            string tail = Path.Combine("folders", "T");
            string user = Path.Combine(realVar, tail, "user");
            string game = Path.Combine(realVar, tail, "game");
            _ = Directory.CreateDirectory(game);
            _ = Directory.CreateDirectory(Path.Combine(user, "Save"));
            string elsewhere = Path.Combine(user, "elsewhere");
            _ = Directory.CreateDirectory(elsewhere);
            string payload = Path.Combine(elsewhere, "old.asg");
            File.WriteAllText(payload, contents: "old");
            varLink = Path.Combine(root, "var");
            _ = Directory.CreateSymbolicLink(varLink, pathToTarget: realVar);
            string storedUser = Path.Combine(varLink, tail, "user");
            string storedGame = Path.Combine(varLink, tail, "game");
            interior = Path.Combine(storedUser, "Save", "linked");
            string linkTarget = relativeTarget ? Path.Combine("..", "elsewhere") : elsewhere;
            _ = Directory.CreateSymbolicLink(interior, pathToTarget: linkTarget);
            LayeredFileSystem files = new(storedGame, userDirectory: storedUser);
            RefuseAbsoluteInterior(files, user: storedUser, realUser: user, elsewhere: elsewhere);
            Assert.Equal("old", File.ReadAllText(payload));
        }
        finally
        {
            if (interior is not null && new DirectoryInfo(interior).LinkTarget is not null)
            {
                Directory.Delete(interior);
            }

            if (varLink is not null && new DirectoryInfo(varLink).LinkTarget is not null)
            {
                Directory.Delete(varLink);
            }

            if (Directory.Exists(root) && new DirectoryInfo(root).LinkTarget is null)
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void ALayerFindsADecomposedStoredNameFromTheComposedSpelling()
    {
        using ProbeDirectory probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(user);
        File.WriteAllText(Path.Combine(user, "a\u0328.txt"), contents: "x");
        LayeredFileSystem files = new(game, userDirectory: user);
        Assert.True(files.FileExists("\u0105.txt"));
        Assert.True(files.FileExists("a\u0328.txt"));
    }

    private static void RefuseAbsoluteInterior(LayeredFileSystem files, string user, string realUser, string elsewhere)
    {
        string throughStored = Path.Combine(user, "Save", "linked", "old.asg");
        string throughReal = Path.Combine(realUser, "Save", "linked", "old.asg");
        string[] paths = [throughReal, throughStored];
        foreach (string path in paths)
        {
            Assert.False(files.FileExists(path), userMessage: path);
            Assert.False(files.DirectoryExists(Path.GetDirectoryName(path)!), userMessage: path);
            Assert.Equal(-1, files.GetAttributes(path));
            Assert.Null(files.LastWriteTime(path));
            Assert.Equal("none", files.Layer(Path.GetDirectoryName(path)!));
            Assert.Empty(files.Enumerate(Path.GetDirectoryName(path)!));
            _ = Assert.Throws<UnauthorizedAccessException>(() => files.Open(path, mode: FileOpenMode.Read));
            _ = Assert.Throws<UnauthorizedAccessException>(() => files.Open(path, mode: FileOpenMode.Write));
        }

        Assert.Equal("old", File.ReadAllText(Path.Combine(elsewhere, "old.asg")));
    }
}
