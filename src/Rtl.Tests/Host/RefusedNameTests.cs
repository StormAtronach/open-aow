using Aow.Platform;

namespace Aow.Rtl.Tests;

/// <summary>
/// Issue 528. A name the file service refuses is a missing file for every query. A create or a
/// write of a malformed component throws <see cref="IOException"/>. A create or a write of a drive
/// other than the virtual drive throws <see cref="UnauthorizedAccessException"/>, which the host
/// check already requires. A read of either name throws <see cref="FileNotFoundException"/> whose
/// text contains "No such file". Windows refuses "?" and a colon in a name part. Linux and macOS
/// keep both as real names. The layered service also refuses a colon in a name part on every host,
/// and a drive letter other than the virtual drive, because the game reads a colon as a drive mark.
/// </summary>
public sealed class RefusedNameTests
{
    [Fact]
    public void AColonInANamePartIsAMissingFileOnEveryHost()
    {
        using TwoLayers layers = new();
        AssertMissing(layers.Files, name: "ab:c");
        Assert.Empty(layers.Files.FindEntries(path: "ab:c", attributes: 31));
        Assert.Equal("ab:c", layers.Files.ExtractRelativePath(baseFile: @"Save\old.asg", destination: "ab:c"));
        AssertReadReportsNoSuchFile(layers.Files, name: "ab:c");
        AssertWriteThrowsIoException(layers.Files, name: "ab:c");
        Assert.True(layers.Files.FileExists(@"Save\old.asg"));
    }

    [Fact]
    public void ADriveOtherThanTheVirtualDriveIsAMissingFileOnEveryHost()
    {
        using TwoLayers layers = new();
        char letter = layers.Files.VirtualDrive[0] == 'E' ? 'F' : 'E';
        string name = $"{letter}:\\x.asg";
        AssertMissing(layers.Files, name);
        Assert.True(layers.Files.IsExternalPath(name));
        AssertReadReportsNoSuchFile(layers.Files, name);
        UnauthorizedAccessException created = Assert.Throws<UnauthorizedAccessException>(() => layers.Files.Open(name, mode: FileOpenMode.Create));
        UnauthorizedAccessException written = Assert.Throws<UnauthorizedAccessException>(() => layers.Files.Open(name, mode: FileOpenMode.Write));
        Assert.Equal("Unknown virtual drive.", created.Message);
        Assert.Equal("Unknown virtual drive.", written.Message);
        Assert.True(layers.Files.FileExists(@"Images\a.ilb"));
    }

    [Fact]
    public void WindowsRefusesAQuestionMarkAndOtherHostsKeepItAsARealName()
    {
        using TwoLayers layers = new();
        if (OperatingSystem.IsWindows())
        {
            AssertMissing(layers.Files, name: "a?b");
            AssertReadReportsNoSuchFile(layers.Files, name: "a?b");
            AssertWriteThrowsIoException(layers.Files, name: "a?b");
            return;
        }

        // Linux and macOS accept "?" in a file name. .NET treats both the same way, NUL and slash only.
        File.WriteAllText(Path.Combine(layers.User, "a?b"), contents: "mark");
        Assert.True(layers.Files.FileExists("a?b"));
        Assert.NotEqual("none", layers.Files.Layer("a?b"));
        using Stream stream = layers.Files.Open("a?b", mode: FileOpenMode.Read);
        int mark = 'm';
        Assert.Equal(mark, stream.ReadByte());
    }

    [Fact]
    public void WindowsPhysicalNamesFollowTheHostAndOtherHostsKeepTheSameCharacters()
    {
        using ProbeDirectory probe = new();
        PhysicalFileSystem files = new();
        Assert.True(files.SetCurrentDirectory(probe.Root));
        // The drive and the separator stay apart so the source holds no machine path.
        string foreignName = "E" + ":\\" + "x.asg";
        Exception? foreign = Record.Exception(() => files.FileExists(foreignName));
        Assert.Null(foreign);
        if (OperatingSystem.IsWindows())
        {
            AssertMissing(files, name: "ab:c");
            AssertMissing(files, name: "a?b");
            Assert.Empty(files.FindEntries(path: "a?b", attributes: 31));
            AssertReadReportsNoSuchFile(files, name: "ab:c");
            FileNotFoundException shared = Assert.Throws<FileNotFoundException>(() => files.Open("ab:c", mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite));
            Assert.Contains("No such file", shared.Message, comparisonType: StringComparison.OrdinalIgnoreCase);
            AssertWriteThrowsIoException(files, name: "a?b");
            AssertWriteThrowsIoException(files, name: "ab:c");
            return;
        }

        File.WriteAllText(Path.Combine(probe.Root, "a?b"), contents: "q");
        File.WriteAllText(Path.Combine(probe.Root, "ab:c"), contents: "c");
        IFileSystem service = files;
        Assert.True(service.FileExists("a?b"));
        Assert.True(service.FileExists("ab:c"));
        Assert.Equal("file", service.Layer("a?b"));
        Assert.Equal("file", service.Layer("ab:c"));
    }

    // A refused name has no relative form. The destination comes back unchanged, and creating
    // it reports failure. NUL is refused on every host. Windows also refuses "ab:c" and "a?b".
    [Fact]
    public void APhysicalRelativePathOfARefusedNameReturnsTheDestination()
    {
        using ProbeDirectory probe = new();
        PhysicalFileSystem files = new();
        IFileSystem service = files;
        Assert.True(files.SetCurrentDirectory(probe.Root));
        string nul = "a\0b";
        Assert.Equal(nul, service.ExtractRelativePath(baseFile: "old.asg", destination: nul));
        Assert.False(files.CreateDirectory(nul));
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal("ab:c", service.ExtractRelativePath(baseFile: "old.asg", destination: "ab:c"));
        Assert.Equal("a?b", service.ExtractRelativePath(baseFile: "old.asg", destination: "a?b"));
        Assert.False(files.CreateDirectory("ab:c"));
        Assert.False(files.CreateDirectory("a?b"));
    }

    // "\\?\" is an extended-path prefix, not a question mark in the name. A real file under that
    // prefix is found on Windows. A refused character after the prefix stays a missing file.
    [Fact]
    public void AnExtendedPathToARealFileIsFoundOnWindows()
    {
        using ProbeDirectory probe = new();
        string file = Path.Combine(probe.Root, "real.txt");
        File.WriteAllText(file, contents: "x");
        PhysicalFileSystem files = new();
        string extended = @"\\?\" + file;
        if (OperatingSystem.IsWindows())
        {
            Assert.True(files.FileExists(extended));
            string root = Path.GetPathRoot(file) ?? "";
            string refusedName = @"\\?\" + root + "a?b";
            Exception? refused = Record.Exception(() => Assert.False(files.FileExists(refusedName)));
            Assert.Null(refused);
            return;
        }

        Exception? other = Record.Exception(() => Assert.False(files.FileExists(extended)));
        Assert.Null(other);
    }

    // A query that walks a link RejectLink refuses returns the failure value. Creating a link
    // needs no elevation on Linux. Windows returns before the link. Opens still throw.
    [Fact]
    public void AQueryThatMeetsARefusedLinkReturnsTheFailureValueOnLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using TwoLayers layers = new();
        string elsewhere = Path.Combine(layers.User, "elsewhere");
        _ = Directory.CreateDirectory(elsewhere);
        string link = Path.Combine(layers.User, "Save", "linked");
        _ = Directory.CreateSymbolicLink(link, pathToTarget: elsewhere);
        try
        {
            string name = @"Save\linked\old.asg";
            Exception? query = Record.Exception(() => AssertLinkQueriesFail(layers.Files, name));
            Assert.Null(query);
            _ = Assert.Throws<UnauthorizedAccessException>(() => layers.Files.Open(name, mode: FileOpenMode.Read));
            _ = Assert.Throws<UnauthorizedAccessException>(() => layers.Files.Open(name, mode: FileOpenMode.Write));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    private static void AssertLinkQueriesFail(LayeredFileSystem files, string name)
    {
        string directory = files.CurrentDirectory;
        Assert.False(files.FileExists(name));
        Assert.False(files.DirectoryExists(name));
        Assert.Equal(-1, files.GetAttributes(name));
        Assert.Null(files.LastWriteTime(name));
        Assert.Equal("none", files.Layer(name));
        Assert.False(files.SetCurrentDirectory(name));
        Assert.Equal(directory, files.CurrentDirectory);
        Assert.Empty(files.Enumerate(name));
    }

    private static void AssertMissing(IFileSystem files, string name)
    {
        string directory = files.CurrentDirectory;
        Assert.False(files.FileExists(name));
        Assert.False(files.DirectoryExists(name));
        Assert.Equal(-1, files.GetAttributes(name));
        Assert.Null(files.LastWriteTime(name));
        Assert.Empty(files.Enumerate(name));
        Assert.Equal("none", files.Layer(name));
        Assert.False(files.SetCurrentDirectory(name));
        Assert.Equal(directory, files.CurrentDirectory);
    }

    private static void AssertReadReportsNoSuchFile(IFileSystem files, string name)
    {
        FileNotFoundException missing = Assert.Throws<FileNotFoundException>(() => files.Open(name, mode: FileOpenMode.Read));
        Assert.Contains("No such file", missing.Message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Equal(name, missing.FileName);
    }

    private static void AssertWriteThrowsIoException(IFileSystem files, string name)
    {
        IOException created = Assert.Throws<IOException>(() => files.Open(name, mode: FileOpenMode.Create));
        Assert.IsNotType<FileNotFoundException>(created);
        IOException written = Assert.Throws<IOException>(() => files.Open(name, mode: FileOpenMode.Write));
        Assert.IsNotType<FileNotFoundException>(written);
    }

    private sealed class TwoLayers : IDisposable
    {
        private readonly ProbeDirectory _probe = new();

        // The probe changed the process directory, so a throw here disposes it before it rethrows.
        internal TwoLayers()
        {
            try
            {
                Root = Path.Combine(_probe.Root, "root");
                User = Path.Combine(_probe.Root, "user");
                _ = Directory.CreateDirectory(Path.Combine(Root, "Images"));
                File.WriteAllText(Path.Combine(Root, "Images", "a.ilb"), contents: "ilb");
                _ = Directory.CreateDirectory(Path.Combine(User, "Save"));
                File.WriteAllText(Path.Combine(User, "Save", "old.asg"), contents: "old");
                Files = new LayeredFileSystem(Root, userDirectory: User);
            }
            catch
            {
                ConstructionUndo.Call(_probe.Dispose);
                throw;
            }
        }

        internal string Root { get; }

        internal string User { get; }

        internal LayeredFileSystem Files { get; }

        public void Dispose() => _probe.Dispose();
    }
}
