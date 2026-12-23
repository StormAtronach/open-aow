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
            Assert.Equal(save, expand.Invoke(null, parameters: ["relative.oasg"]));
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
                _ = Directory.CreateDirectory(hostDirectory);
                createdDirectory = true;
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
}
