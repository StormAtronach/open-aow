using Aow.Platform;

namespace Aow.Game.Tests;

// Issue 577 fold 2 and nits. The attachment folder uses the same adoption as every other host
// path. These cases cover a form D user directory with a form C setting and the reverse, a user
// directory reached through a link with the setting in the other spelling, an attachment folder
// that is itself a link, a relative setting that matches a linked host path (which catches a
// host-root walk on Linux and macOS), and a setting equal to the user directory when the current
// directory is a subdirectory. Links are created inside the temporary test directory and removed
// before that directory is removed.
public sealed class UserFolderAdoptionTests
{
    [Fact]
    public void AFormDUserDirectoryAcceptsAFormCSetting()
        => AssertForm(userSpelling: "Cafe\u0301", settingSpelling: "Caf\u00E9");

    [Fact]
    public void AFormCUserDirectoryAcceptsAFormDSetting()
        => AssertForm(userSpelling: "Caf\u00E9", settingSpelling: "Cafe\u0301");

    [SkippableFact]
    public void AUserDirectoryReachedThroughALinkAcceptsTheRealPath()
    {
        using ProbeRoot probe = new();
        AssertLinked(probe, userRoot: LinkRoot(probe), settingRoot: RealRoot(probe));
    }

    [SkippableFact]
    public void ARealUserDirectoryAcceptsTheSettingThroughALink()
    {
        using ProbeRoot probe = new();
        AssertLinked(probe, userRoot: RealRoot(probe), settingRoot: LinkRoot(probe));
    }

    [SkippableFact]
    public void ALinkInsideTheUserDirectoryIsRefusedAndItsHostPathStaysThere()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string downloads = Path.Combine(probe.Root, "Downloads");
        string user = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(downloads);
        _ = Directory.CreateDirectory(user);
        File.WriteAllText(Path.Combine(downloads, "turn.asg"), contents: "turn");
        string link = Path.Combine(user, "Attachments");
        bool created = DirectoryLinks.TryCreate(link, target: downloads);
        if (DirectoryLinks.IsLink(link))
        {
            probe.Track(link);
        }

        Skip.If(!created, reason: DirectoryLinks.SkipReason);

        LayeredFileSystem files = new(game, userDirectory: user);
        string place = Path.Combine(files.UserDirectory, "Attachments");
        string gamePath = files.ExpandPath("Attachments");
        Assert.Null(files.UserFolder("Attachments"));
        Assert.Null(files.UserFolder(link));
        Assert.Equal(place, files.HostPath("Attachments"));
        Assert.Equal(place, files.HostPath(gamePath));
        Assert.NotEqual(gamePath, files.HostPath(gamePath));
        Assert.False(files.DirectoryExists(gamePath));
        Assert.Equal(0, CountTurnFiles(files, folder: gamePath));
        Assert.True(File.Exists(Path.Combine(downloads, "turn.asg")));
    }

    // On Linux and macOS, a relative remainder prefixed with a directory separator is a
    // host-rooted path, so passing it to Relative walks the host root through CanonicalUntilRoot
    // and follows the link back into the user directory. Passing the adopted path to Relative
    // keeps the lookup inside the user directory. On Windows, the same relative path stays inside
    // the user directory too.
    [SkippableFact]
    public void ARelativeSettingMatchingALinkedHostPathStaysInsideTheUserDirectory()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string real = RealRoot(probe);
        string link = LinkRoot(probe);
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(real);
        bool created = DirectoryLinks.TryCreate(link, target: real);
        if (DirectoryLinks.IsLink(link))
        {
            probe.Track(link);
        }

        Skip.If(!created, reason: DirectoryLinks.SkipReason);
        string user = Path.Combine(real, "user");
        string linkedUser = Path.Combine(link, "user");
        string root = Path.GetPathRoot(linkedUser)!;
        string relativeSetting = Path.Combine(linkedUser[root.Length..], "sub");
        string nested = Path.Combine(user, relativeSetting);
        _ = Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "turn.asg"), contents: "turn");

        LayeredFileSystem files = new(game, userDirectory: user);
        string? folder = files.UserFolder(relativeSetting);
        Assert.NotNull(folder);
        Assert.Equal(nested, files.HostPath(folder));
        Assert.True(files.DirectoryExists(folder));
        Assert.Equal(1, CountTurnFiles(files, folder: folder));
    }

    // Setting the attachment directory to the user directory itself returns the root of the
    // virtual drive even when the current directory is a subdirectory.
    [Fact]
    public void AUserDirectorySettingIgnoresTheCurrentDirectory()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(Path.Combine(user, "Save"));
        File.WriteAllText(Path.Combine(user, "turn.asg"), contents: "turn");

        LayeredFileSystem files = new(game, userDirectory: user);
        Assert.True(files.SetCurrentDirectory("Save"));

        string? byHostPath = files.UserFolder(user);
        Assert.NotNull(byHostPath);
        Assert.Equal(files.UserDirectory, files.HostPath(byHostPath));
        Assert.Equal(1, CountTurnFiles(files, folder: byHostPath));

        string? byDot = files.UserFolder(".");
        Assert.NotNull(byDot);
        Assert.Equal(files.UserDirectory, files.HostPath(byDot));
        Assert.Equal(1, CountTurnFiles(files, folder: byDot));
    }

    private static void AssertForm(string userSpelling, string settingSpelling)
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "names", userSpelling);
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(Path.Combine(user, "Attachments"));
        File.WriteAllText(Path.Combine(user, "Attachments", "turn.asg"), contents: "turn");
        LayeredFileSystem files = new(game, userDirectory: user);
        string setting = Path.Combine(probe.Root, "names", settingSpelling, "Attachments");
        AssertFolder(files, setting: setting);
    }

    private static void AssertLinked(ProbeRoot probe, string userRoot, string settingRoot)
    {
        string game = Path.Combine(probe.Root, "game");
        string real = RealRoot(probe);
        string link = LinkRoot(probe);
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(real);
        bool created = DirectoryLinks.TryCreate(link, target: real);
        if (DirectoryLinks.IsLink(link))
        {
            probe.Track(link);
        }

        Skip.If(!created, reason: DirectoryLinks.SkipReason);
        string user = Path.Combine(userRoot, "user");
        _ = Directory.CreateDirectory(Path.Combine(user, "Attachments"));
        File.WriteAllText(Path.Combine(user, "Attachments", "turn.asg"), contents: "turn");
        LayeredFileSystem files = new(game, userDirectory: user);
        AssertFolder(files, setting: Path.Combine(settingRoot, "user", "Attachments"));
    }

    private static void AssertFolder(LayeredFileSystem files, string setting)
    {
        string? folder = files.UserFolder(setting);
        Assert.NotNull(folder);
        string place = Path.Combine(files.UserDirectory, "Attachments");
        Assert.Equal(place, files.HostPath(folder));
        Assert.True(files.DirectoryExists(folder));
        Assert.Equal(1, CountTurnFiles(files, folder: folder));
    }

    private static int CountTurnFiles(LayeredFileSystem files, string folder)
        => files.FindEntries($"{folder}\\*.asg", attributes: DelphiFiles.faDirectory)
            .Count(entry => (entry.Attribute & DelphiFiles.faDirectory) == 0
                && entry.Name.EndsWith(".asg", comparisonType: StringComparison.OrdinalIgnoreCase));

    private static string RealRoot(ProbeRoot probe) => Path.Combine(probe.Root, "real");

    private static string LinkRoot(ProbeRoot probe) => Path.Combine(probe.Root, "link");

    private sealed class ProbeRoot : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("openaow-uf-");
        private readonly List<string> _links = [];

        internal string Root => _directory.FullName;

        internal void Track(string link) => _links.Add(link);

        public void Dispose()
        {
            bool linksGone = true;
            foreach (string link in _links.AsEnumerable().Reverse())
            {
                linksGone &= DirectoryLinks.Remove(link);
            }

            if (linksGone && _directory.Exists && !DirectoryLinks.IsLink(Root))
            {
                _directory.Delete(recursive: true);
            }
        }
    }
}
