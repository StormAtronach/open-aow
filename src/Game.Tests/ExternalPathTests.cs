using System.Reflection;
using Aow.Platform;

namespace Aow.Game.Tests;

public sealed class ExternalPathTests
{
    [Fact]
    public void AnExternalSaveReadsWithoutBecomingAWriteTarget()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string user = Path.Combine(probe.Root, "user");
        string outside = Path.Combine(probe.Root, "outside");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(outside);
        string save = Path.Combine(outside, "named.oasg");
        File.WriteAllText(save, contents: "save bytes");
        LayeredFileSystem files = new(game, userDirectory: user);

        Assert.Equal(save, files.ExpandPath(save));
        Assert.True(files.FileExists(save));
        Assert.Equal("input", files.Layer(save));
        Assert.Equal(save, files.HostPath(save));
        Assert.True(files.SetCurrentDirectory(outside));
        Assert.Equal(outside, files.CurrentDirectory);
        Assert.True(files.FileExists("named.oasg"));
        Assert.Contains(files.Enumerate(outside), entry => entry.Name == "named.oasg");
        using (Stream stream = files.Open(save, mode: FileOpenMode.Read))
        using (StreamReader reader = new(stream))
        {
            Assert.Equal("save bytes", reader.ReadToEnd());
        }

        Assert.False(files.DeleteFile(save));
        Assert.False(files.RenameFile(save, target: Path.Combine(outside, "renamed.oasg")));
        Assert.False(files.ReplaceFile(save, target: Path.Combine(outside, "replaced.oasg")));
        Assert.False(files.CreateDirectory(Path.Combine(outside, "new")));
        Assert.Equal(-1, files.SetAttributes(save, attributes: 0));
        _ = Assert.Throws<UnauthorizedAccessException>(() => files.Open(save, mode: FileOpenMode.Create));
        Assert.Equal("save bytes", File.ReadAllText(save));
        Assert.True(File.Exists(save));
        Assert.False(File.Exists(Path.Combine(outside, "renamed.oasg")));
        Assert.Null(files.UserFolder(outside));
    }

    [Fact]
    public void ARelativeCommandLineSaveUsesTheProcessDirectory()
    {
        using ProbeRoot probe = new();
        string game = Path.Combine(probe.Root, "game");
        string outside = Path.Combine(probe.Root, "outside");
        _ = Directory.CreateDirectory(game);
        _ = Directory.CreateDirectory(outside);
        string save = Path.Combine(outside, "relative.oasg");
        File.WriteAllText(save, contents: "relative");
        LayeredFileSystem files = new(game, userDirectory: Path.Combine(probe.Root, "user"));
        IFileSystem previousFiles = RtlHost.Files;
        string previousDirectory = Directory.GetCurrentDirectory();
        try
        {
            RtlHost.Files = files;
            Directory.SetCurrentDirectory(outside);
            MethodInfo expand = typeof(MainForm).GetMethod("ExpandCommandLine", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The command-line expansion is missing.");
            // The process directory is already resolved. /var/folders and /private/var/folders are one directory.
            string expected = PhysicalFileSystem.Canonical(save, followFinalLink: true);
            Assert.Equal(expected, expand.Invoke(null, parameters: ["relative.oasg"]));
        }
        finally
        {
            Directory.SetCurrentDirectory(previousDirectory);
            RtlHost.Files = previousFiles;
        }
    }

    [Fact]
    public void ARelativeCommandLineSaveThroughALinkedDirectoryUsesTheResolvedProcessDirectory()
    {
        using LinkedProcessDirectory linked = new();
        File.WriteAllText(Path.Combine(linked.RealDirectory, "relative.oasg"), contents: "relative");
        LayeredFileSystem files = new(linked.GameDirectory, userDirectory: linked.UserDirectory);
        IFileSystem previousFiles = RtlHost.Files;
        string previousDirectory = Directory.GetCurrentDirectory();
        try
        {
            RtlHost.Files = files;
            Directory.SetCurrentDirectory(linked.LinkDirectory);
            MethodInfo expand = typeof(MainForm).GetMethod("ExpandCommandLine", bindingAttr: BindingFlags.Static | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The command-line expansion is missing.");
            object? expanded = expand.Invoke(null, parameters: ["relative.oasg"]);
            string throughProcess = Path.Combine(Directory.GetCurrentDirectory(), "relative.oasg");
            Assert.Equal(throughProcess, expanded);
            if (!OperatingSystem.IsWindows())
            {
                string throughLink = Path.Combine(linked.LinkDirectory, "relative.oasg");
                Assert.Equal(PhysicalFileSystem.Canonical(throughLink, followFinalLink: true), expanded);
                Assert.NotEqual(throughLink, expanded);
            }
        }
        finally
        {
            Directory.SetCurrentDirectory(previousDirectory);
            RtlHost.Files = previousFiles;
        }
    }

    [SkippableFact]
    public void AHostSaveDirectoryMakesSaveAHostPathOnLinux()
    {
        Skip.If(!OperatingSystem.IsLinux(), reason: "This case pins the Linux host directory rule.");
        string hostDirectory = Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "Save");
        bool createdDirectory = false;
        try
        {
            if (!Directory.Exists(hostDirectory))
            {
                try
                {
                    _ = Directory.CreateDirectory(hostDirectory);
                    createdDirectory = true;
                }
                catch (UnauthorizedAccessException)
                {
                    // The skip below reports it.
                }

                Skip.If(!createdDirectory, reason: $"This user has no right to create {hostDirectory}. The case runs as root.");
            }
            string hostFile = Path.Combine(hostDirectory, "host.oasg");
            File.WriteAllText(hostFile, contents: "host");
            using ProbeRoot probe = new();
            _ = Directory.CreateDirectory(Path.Combine(probe.Root, "game"));
            LayeredFileSystem files = new(Path.Combine(probe.Root, "game"), userDirectory: Path.Combine(probe.Root, "user"));
            _ = Directory.CreateDirectory(Path.Combine(probe.Root, "user", "Save"));
            File.WriteAllText(Path.Combine(probe.Root, "user", "Save", "host.oasg"), contents: "virtual");

            using Stream stream = files.Open("/Save/host.oasg", mode: FileOpenMode.Read);
            using StreamReader reader = new(stream);
            Assert.Equal("host", reader.ReadToEnd());
            Assert.Equal("input", files.Layer("/Save/host.oasg"));
            Assert.False(files.DeleteFile("/Save/host.oasg"));
            Assert.Equal("host", File.ReadAllText(hostFile));
        }
        finally
        {
            string hostFile = Path.Combine(hostDirectory, "host.oasg");
            if (File.Exists(hostFile))
            {
                File.Delete(hostFile);
            }
            if (createdDirectory && Directory.Exists(hostDirectory))
            {
                Directory.Delete(hostDirectory);
            }
        }
    }

    private sealed class ProbeRoot : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("openaow-external-");

        internal string Root => _directory.FullName;

        public void Dispose() => _directory.Delete(recursive: true);
    }

    // The link is removed before the real tree. A recursive delete through the link removes the target.
    private sealed class LinkedProcessDirectory : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "openaow-linked-" + Guid.NewGuid().ToString("N"));

        internal LinkedProcessDirectory()
        {
            RealDirectory = Path.Combine(_root, "private", "var");
            LinkDirectory = Path.Combine(_root, "var");
            GameDirectory = Path.Combine(_root, "game");
            UserDirectory = Path.Combine(_root, "user");
            _ = Directory.CreateDirectory(RealDirectory);
            _ = Directory.CreateDirectory(GameDirectory);
            _ = Directory.CreateSymbolicLink(LinkDirectory, pathToTarget: RealDirectory);
        }

        internal string RealDirectory { get; }

        internal string LinkDirectory { get; }

        internal string GameDirectory { get; }

        internal string UserDirectory { get; }

        public void Dispose()
        {
            if (Directory.Exists(LinkDirectory) && new DirectoryInfo(LinkDirectory).LinkTarget is not null)
            {
                Directory.Delete(LinkDirectory);
            }

            if (Directory.Exists(_root) && new DirectoryInfo(_root).LinkTarget is null)
            {
                Directory.Delete(_root, recursive: true);
            }
        }
    }
}
