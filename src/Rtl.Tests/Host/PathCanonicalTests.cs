using System.Diagnostics;
using Aow.Platform;

namespace Aow.Rtl.Tests;

// Issue 555 fold. Two spellings of one directory are one directory: a link such
// as /var and /private/var, and two case spellings on a volume that stores one
// name. A dangling link is refused on the link itself. Links are created only
// inside the test directory and removed before that directory is removed.
public sealed class PathCanonicalTests
{
    [Fact]
    public void NestedRootsInLinkSpellingsAreRefusedLikeOneSpelling()
    {
        using LinkedVarLayout layout = new(tail: Path.Combine("folders", "T"));
        string game = "game";
        _ = Directory.CreateDirectory(layout.ThroughReal(game));
        string user = Path.Combine(game, "user");
        ArgumentException one = Assert.Throws<ArgumentException>(() => new LayeredFileSystem(layout.ThroughLink(game), userDirectory: layout.ThroughLink(user)));
        ArgumentException mixed = Assert.Throws<ArgumentException>(() => new LayeredFileSystem(layout.ThroughLink(game), userDirectory: layout.ThroughReal(user)));
        ArgumentException reversed = Assert.Throws<ArgumentException>(() => new LayeredFileSystem(layout.ThroughReal(game), userDirectory: layout.ThroughLink(user)));
        Assert.Equal(one.Message, mixed.Message);
        Assert.Equal(one.Message, reversed.Message);
    }

    [Fact]
    public void SeparateRootsInLinkSpellingsKeepTheStoredSpelling()
    {
        using LinkedVarLayout layout = new(tail: Path.Combine("mobile", "Containers"));
        string game = layout.ThroughLink("game");
        string user = layout.ThroughReal("user");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(user);
        LayeredFileSystem files = new(game, userDirectory: user);
        Assert.Equal(Trim(game), files.GameRoot);
        Assert.Equal(Trim(user), files.UserDirectory);
        Assert.True(files.DirectoryExists(""));
    }

    [Fact]
    public void NestedRootsInCaseSpellingsAreRefusedAsOneDirectory()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "Game");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(Path.Combine(probe.Root, "game"));
        string nested = Path.Combine(probe.Root, "game", "user");
        ArgumentException one = Assert.Throws<ArgumentException>(() => new LayeredFileSystem(game, userDirectory: Path.Combine(game, "user")));
        ArgumentException mixed = Assert.Throws<ArgumentException>(() => new LayeredFileSystem(game, userDirectory: nested));
        Assert.Equal(one.Message, mixed.Message);
    }

    [Fact]
    public void AnAbsoluteAliasOfALayerFileIsTheStoredFile()
    {
        using LinkedVarLayout layout = new(tail: Path.Combine("folders", "T"));
        string gameReal = layout.ThroughReal("game");
        string userReal = layout.ThroughReal("user");
        _ = Directory.CreateDirectory(Path.Combine(gameReal, "Images"));
        File.WriteAllText(Path.Combine(gameReal, "Images", "a.ilb"), contents: "ilb");
        _ = Directory.CreateDirectory(userReal);
        LayeredFileSystem files = new(layout.ThroughLink("game"), userDirectory: layout.ThroughLink("user"));
        string throughLink = Path.Combine(layout.ThroughLink("game"), "Images", "a.ilb");
        string throughReal = Path.Combine(gameReal, "Images", "a.ilb");
        Assert.True(files.FileExists(throughLink));
        Assert.True(files.FileExists(throughReal));
        Assert.Equal(files.ExpandPath(throughLink), files.ExpandPath(throughReal));
    }

    [Fact]
    public void AnAbsoluteCaseAliasOfALayerFileFollowsTheVolume()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "Game");
        string user = Path.Combine(probe.Root, "User");
        _ = Directory.CreateDirectory(Path.Combine(game, "Images"));
        File.WriteAllText(Path.Combine(game, "Images", "A.ilb"), contents: "ilb");
        _ = Directory.CreateDirectory(user);
        LayeredFileSystem files = new(game, userDirectory: user);
        _ = Directory.CreateDirectory(Path.Combine(probe.Root, "game"));
        string stored = Path.Combine(game, "Images", "A.ilb");
        string alias = Path.Combine(probe.Root, "game", "Images", "a.ilb");
        Assert.True(files.FileExists(stored));
        if (CountSpellings(probe.Root, name: "game") == 1)
        {
            Assert.True(files.FileExists(alias));
            Assert.Equal(files.ExpandPath(stored), files.ExpandPath(alias));
        }
    }

    [Fact]
    public void DefaultExtractRelativePathTreatsLinkSpellingsAsOneTree()
    {
        using LinkedVarLayout layout = new(tail: Path.Combine("folders", "T"));
        _ = Directory.CreateDirectory(layout.ThroughReal("sub"));
        IFileSystem files = new HostSpellingFiles();
        string one = files.ExtractRelativePath(layout.ThroughReal("a.txt"), destination: layout.ThroughReal(Path.Combine("sub", "b.txt")));
        string two = files.ExtractRelativePath(layout.ThroughLink("a.txt"), destination: layout.ThroughReal(Path.Combine("sub", "b.txt")));
        Assert.Equal(one, two);
        Assert.Equal(@"sub\b.txt", one);
    }

    [Fact]
    public void DefaultExtractRelativePathTreatsCaseSpellingsAsTheVolumeDoes()
    {
        using ProbeRoot probe = new();
        string upper = Path.Combine(probe.Root, "Fold");
        _ = Directory.CreateDirectory(Path.Combine(upper, "sub"));
        _ = Directory.CreateDirectory(Path.Combine(probe.Root, "fold"));
        IFileSystem files = new HostSpellingFiles();
        string one = files.ExtractRelativePath(Path.Combine(upper, "a.txt"), destination: Path.Combine(upper, "sub", "b.txt"));
        string mixed = files.ExtractRelativePath(Path.Combine(probe.Root, "fold", "a.txt"), destination: Path.Combine(upper, "sub", "b.txt"));
        Assert.Equal(@"sub\b.txt", one);
        if (CountSpellings(probe.Root, name: "fold") == 1)
        {
            Assert.Equal(one, mixed);
        }
    }

    [Fact]
    public void ADanglingLinkAtTheUserRootIsRefused()
        => RefuseDanglingRoot(create: (link, target) => { _ = Directory.CreateSymbolicLink(link, pathToTarget: target); });

    [WindowsJunctionFact]
    public void ADanglingJunctionAtTheUserRootIsRefused()
        => RefuseDanglingRoot(create: CreateJunction);

    [Fact]
    public void ADanglingLinkInsideTheUserLayerIsRefused()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(Path.Combine(user, "Save"));
        _ = Directory.CreateDirectory(game);
        LayeredFileSystem files = new(game, userDirectory: user);
        string missing = Path.Combine(probe.Root, "missing-target");
        string link = Path.Combine(user, "Save", "dangling");
        _ = Directory.CreateSymbolicLink(link, pathToTarget: missing);
        probe.Track(link);
        Assert.False(files.FileExists(@"Save\dangling\old.asg"));
        Assert.False(files.DirectoryExists(@"Save\dangling"));
        Assert.Equal(-1, files.GetAttributes(@"Save\dangling"));
        Assert.Null(files.LastWriteTime(@"Save\dangling"));
        Assert.Equal("none", files.Layer(@"Save\dangling"));
        UnauthorizedAccessException read = Assert.Throws<UnauthorizedAccessException>(() => files.Open(@"Save\dangling\old.asg", mode: FileOpenMode.Read));
        Assert.Contains(link, actualString: read.Message);
        Assert.False(files.CreateDirectory(@"Save\dangling\child"));
        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public void ADanglingLinkInsideTheGameRootDoesNotEscapeTheConstructor()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "user");
        _ = Directory.CreateDirectory(game);
        string missing = Path.Combine(probe.Root, "missing-install");
        string link = Path.Combine(game, "dangling");
        _ = Directory.CreateSymbolicLink(link, pathToTarget: missing);
        probe.Track(link);
        LayeredFileSystem files = new(game, userDirectory: user);
        Assert.False(files.FileExists("dangling"));
        Assert.Equal(-1, files.GetAttributes("dangling"));
        Assert.False(Directory.Exists(missing));
    }

    // A junction exists only on Windows. The symbolic-link facts cover the other hosts.
    private sealed class WindowsJunctionFactAttribute : FactAttribute
    {
        public WindowsJunctionFactAttribute()
        {
            if (!OperatingSystem.IsWindows())
            {
                Skip = "A Windows junction is a reparse point. This host has none. The dangling symbolic link tests cover the other platforms.";
            }
        }
    }

    private static void RefuseDanglingRoot(Action<string, string> create)
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        _ = Directory.CreateDirectory(game);
        string missing = Path.Combine(probe.Root, "missing-user");
        string user = Path.Combine(probe.Root, "user-link");
        create(user, missing);
        probe.Track(user);
        UnauthorizedAccessException error = Assert.Throws<UnauthorizedAccessException>(() => new LayeredFileSystem(game, userDirectory: user));
        Assert.Contains(user, actualString: error.Message);
        Assert.False(Directory.Exists(missing));
    }

    private static void CreateJunction(string link, string target)
    {
        using Process process = new();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/d /c mklink /J \"{link}\" \"{target}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        _ = process.Start();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new IOException($"The junction was not created: {error}");
        }
    }

    private static int CountSpellings(string directory, string name)
    {
        int count = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            string? stored = Path.GetFileName(entry);
            if (stored is not null && stored.Equals(name, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                count++;
            }
        }

        return count;
    }

    private static string Trim(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private sealed class HostSpellingFiles : IFileSystem
    {
        public string CurrentDirectory => Directory.GetCurrentDirectory();

        public string ExpandPath(string path) => Path.GetFullPath(path);

        public Stream Open(string path, FileOpenMode mode) => throw new NotSupportedException();

        public bool FileExists(string path) => false;

        public bool DirectoryExists(string path) => false;

        public bool DeleteFile(string path) => false;

        public bool RenameFile(string source, string target) => false;

        public bool CreateDirectory(string path) => false;

        public DateTime? LastWriteTime(string path) => null;

        public IEnumerable<RtlFileEntry> Enumerate(string directory) => [];
    }

    private sealed class ProbeRoot : IDisposable
    {
        private readonly List<string> _links = [];

        internal string Root { get; } = Path.Combine(AppContext.BaseDirectory, "path-canon-" + Guid.NewGuid().ToString("N"));

        internal ProbeRoot() => _ = Directory.CreateDirectory(Root);

        internal void Track(string link) => _links.Add(link);

        public void Dispose()
        {
            foreach (string link in _links.AsEnumerable().Reverse())
            {
                RemoveLink(link);
            }

            if (Directory.Exists(Root) && new DirectoryInfo(Root).LinkTarget is null)
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }

    private sealed class LinkedVarLayout : IDisposable
    {
        private readonly ProbeRoot _probe = new();

        internal LinkedVarLayout(string tail)
        {
            Tail = tail;
            RealVar = Path.Combine(_probe.Root, "private", "var");
            Link = Path.Combine(_probe.Root, "var");
            _ = Directory.CreateDirectory(RealVar);
            _ = Directory.CreateSymbolicLink(Link, pathToTarget: RealVar);
            _probe.Track(Link);
        }

        internal string Tail { get; }

        internal string RealVar { get; }

        internal string Link { get; }

        internal string ThroughReal(string relative) => Path.Combine(RealVar, Tail, relative);

        internal string ThroughLink(string relative) => Path.Combine(Link, Tail, relative);

        public void Dispose() => _probe.Dispose();
    }

    private static void RemoveLink(string path)
    {
        try
        {
            Directory.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception inner) when (inner is IOException or UnauthorizedAccessException or FileNotFoundException)
            {
            }
        }
    }
}
