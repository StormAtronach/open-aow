using System.Runtime.InteropServices;
using static Aow.Rtl.DelphiDateTime;
using static Aow.Rtl.DelphiFiles;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStreams;
using static Aow.Rtl.RtlHost;
using Assert = Xunit.Assert;

namespace Aow.Rtl.Tests;

public sealed class FilesAndStreamsTests
{
    // SysUtils.ExtractRelativePath compares the drives of the two paths first. An empty base has
    // none, so the destination comes back unchanged on any drive and from any current directory.
    [Fact]
    public void AnEmptyBaseKeepsTheDestination()
    {
        IFileSystem files = new PhysicalFileSystem();
        string current = Directory.GetCurrentDirectory();
        string sameDrive = Path.Combine(Path.GetPathRoot(current)!, "Games", "x.ilb");
        Assert.Equal(sameDrive, files.ExtractRelativePath("", destination: sameDrive));
        Assert.Equal(@"Images\x.ilb", files.ExtractRelativePath("", destination: @"Images\x.ilb"));
        Assert.Equal(@"Images\x.ilb", files.ExtractRelativePath(Path.Combine(current, "base") + Path.DirectorySeparatorChar, destination: Path.Combine(current, "base", "Images", "x.ilb")));
    }

    [Fact]
    public void ExpandPathResolvesOnDiskCaseKeepsTrailingAndMissingTail()
    {
        using ProbeDirectory directory = new();
        string root = directory.Root;
        _ = Directory.CreateDirectory(Path.Combine(root, "MiXeD", "Inner"));
        File.WriteAllText(Path.Combine(root, "MiXeD", "Inner", "File.TXT"), contents: "x");
        IFileSystem files = new PhysicalFileSystem();
        _ = files.SetCurrentDirectory(root);
        string mixed = Path.Combine(root, "MiXeD", "Inner");
        if (OperatingSystem.IsWindows())
        {
            // Windows keeps the given spelling in the string, and its filesystem
            // resolves the case at open time.
            Assert.Equal(Path.Combine(root, "mixed", "inner", "file.txt"), files.ExpandPath(@"mixed\inner\file.txt"));
            return;
        }

        Assert.Equal(Path.Combine(mixed, "File.TXT"), files.ExpandPath(@"mixed\inner\file.txt"));
        Assert.Equal(mixed + Path.DirectorySeparatorChar, files.ExpandPath(@"mixed\inner\"));
        Assert.Equal(Path.Combine(mixed, "NewFile.txt"), files.ExpandPath(@"mixed\inner\NewFile.txt"));
        {
            // An exact spelling wins over a case twin in the same folder. The
            // twins sit inside Inner and the asserted part is the intermediate
            // one, with a tail that does not exist, so the exact hit in the
            // walk decides and the result holds in any listing order. On a
            // case-insensitive volume the two creates name one folder, and
            // every spelling returns the case that folder has on disk.
            _ = Directory.CreateDirectory(Path.Combine(root, "MiXeD", "Inner", "Twin"));
            _ = Directory.CreateDirectory(Path.Combine(root, "MiXeD", "Inner", "twin"));
            int twinCount = 0;
            string? storedTwin = null;
            foreach (string entry in Directory.EnumerateFileSystemEntries(Path.Combine(root, "MiXeD", "Inner")))
            {
                string? name = Path.GetFileName(entry);
                if (name is not null && name.Equals("twin", comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    twinCount++;
                    storedTwin = name;
                }
            }

            if (twinCount == 1 && storedTwin is string stored)
            {
                Assert.Equal(Path.Combine(mixed, stored, "NewFile.txt"), files.ExpandPath(@"mixed\inner\twin\NewFile.txt"));
                Assert.Equal(Path.Combine(mixed, stored, "NewFile.txt"), files.ExpandPath(@"mixed\inner\Twin\NewFile.txt"));
                Assert.Equal(Path.Combine(mixed, stored, "NewFile.txt"), files.ExpandPath(@"mixed\inner\TWIN\NewFile.txt"));
            }
            else
            {
                Assert.Equal(2, twinCount);
                Assert.Equal(Path.Combine(mixed, "twin", "NewFile.txt"), files.ExpandPath(@"mixed\inner\twin\NewFile.txt"));
                Assert.Equal(Path.Combine(mixed, "Twin", "NewFile.txt"), files.ExpandPath(@"mixed\inner\Twin\NewFile.txt"));
                // A third spelling over the two twins takes the ordinal-first one,
                // as the layered host does.
                Assert.Equal(Path.Combine(mixed, "Twin", "NewFile.txt"), files.ExpandPath(@"mixed\inner\TWIN\NewFile.txt"));
            }

            // A folder with no read permission keeps the given spelling and the
            // probe returns instead of throwing.
            string locked = Path.Combine(root, "Locked");
            _ = Directory.CreateDirectory(locked);
            File.SetUnixFileMode(locked, mode: UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            try
            {
                Assert.Equal(Path.Combine(root, "Locked", "Inner.txt"), files.ExpandPath(@"Locked\Inner.txt"));
                Assert.False(files.FileExists(@"Locked\Inner.txt"));
            }
            finally
            {
                File.SetUnixFileMode(locked, mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }
        }
    }

    // The listing is the case source. An exact spelling wins. A spelling that
    // matches only by ignoring case takes the ordinal-first stored name. A
    // missing part keeps the spelling the caller gave. The test passes the
    // listing in, so Windows, Linux, macOS and a case-sensitive or
    // case-insensitive volume follow one rule.
    [Fact]
    public void ListedNameTakesTheStoredSpellingFromTheListing()
    {
        Assert.Equal("File.TXT", PhysicalFileSystem.ListedName("file.txt", names: ["File.TXT"]));
        Assert.Equal("File.TXT", PhysicalFileSystem.ListedName("File.TXT", names: ["File.TXT"]));
        Assert.Equal("twin", PhysicalFileSystem.ListedName("twin", names: ["Twin", "twin"]));
        Assert.Equal("Twin", PhysicalFileSystem.ListedName("Twin", names: ["twin", "Twin"]));
        // 'T' precedes 't' in ordinal order, so Twin is the stored twin of TWIN.
        Assert.Equal("Twin", PhysicalFileSystem.ListedName("TWIN", names: ["twin", "Twin"]));
        Assert.Equal("Twin", PhysicalFileSystem.ListedName("TWIN", names: ["Twin", "twin"]));
        Assert.Equal("NewFile.txt", PhysicalFileSystem.ListedName("NewFile.txt", names: ["File.TXT"]));
        Assert.Equal("File.TXT", PhysicalFileSystem.ListedName("file.txt", names: [null, "File.TXT"]));
    }

    // Windows keeps the given spelling, so this fact skips there. A host whose
    // volume stores both spellings skips with that reason. On a case-insensitive
    // volume the three spellings come back as the one name the directory stores.
    [CaseInsensitiveVolumeFact]
    public void ExpandPathReturnsTheStoredCaseOnACaseInsensitiveVolume()
    {
        using ProbeDirectory directory = new();
        string root = directory.Root;
        _ = Directory.CreateDirectory(Path.Combine(root, "MiXeD", "Inner"));
        File.WriteAllText(Path.Combine(root, "MiXeD", "Inner", "File.TXT"), contents: "x");
        IFileSystem files = new PhysicalFileSystem();
        _ = files.SetCurrentDirectory(root);
        string stored = Path.Combine(root, "MiXeD", "Inner", "File.TXT");
        Assert.Equal(stored, files.ExpandPath(@"mixed\inner\file.txt"));
        Assert.Equal(stored, files.ExpandPath(@"MIXED\INNER\FILE.TXT"));
    }

    [Fact]
    public void FileOperationsUseReplaceableSystemIODefault()
    {
        using ProbeDirectory directory = new();
        IFileSystem saved = Files;
        try
        {
            Files = new PhysicalFileSystem();
            Assert.Equal(directory.Root, Files.CurrentDirectory);
            Assert.False(Files.FileExists("a"));
            Assert.False(Files.DirectoryExists("a"));
            Assert.False(Files.DeleteFile("a"));
            Assert.False(Files.RenameFile("a", target: "b"));
            Assert.Equal(-1, FileAge("a"));
            Assert.False(Files.CreateDirectory("absent/child"));
            Assert.True(Files.CreateDirectory("a"));
            Assert.False(Files.CreateDirectory("a"));
            Assert.True(Files.DirectoryExists("a"));
            Assert.False(Files.FileExists("a"));
            using (Stream f = OpenFile("a/test.bin", mode: FileOpenMode.Create))
            {
                f.WriteBuffer([1, 2, 3]);
            }

            Assert.True(Files.FileExists("a\\test.bin"));
            Assert.True(Files.FileExists("A/TEST.BIN"));
            Assert.False(Files.DirectoryExists("a/test.bin"));
            DateTime modified = new(2024, 2, 29, 12, 34, 56);
            File.SetLastWriteTime("a/test.bin", lastWriteTime: modified);
            // The native file API uses the current Windows time-zone bias.
            DateTime nativeTime = OperatingSystem.IsWindows() ? modified.ToUniversalTime() + TimeZoneInfo.Local.GetUtcOffset(DateTime.Now) : modified;
            Assert.Equal(EncodeDate(nativeTime.Year, nativeTime.Month, nativeTime.Day) + EncodeTime(nativeTime.Hour, nativeTime.Minute, nativeTime.Second, millisecond: 0), FileDateToDateTime(FileAge("a/test.bin")));
            Assert.True(Files.RenameFile("a/test.bin", target: "a/new.bin"));
            Assert.False(Files.FileExists("a/test.bin"));
            using (Stream readwrite = OpenFile("a/new.bin", mode: FileOpenMode.ReadWrite))
            {
                readwrite.Position = 1;
                readwrite.Write([4]);
                Assert.Equal(2L, readwrite.Position);
            }

            using (Stream write = OpenFile("a/new.bin", mode: FileOpenMode.Write))
            {
                _ = Assert.Throws<NotSupportedException>(() => write.Read(new byte[1]));
            }

            Assert.True(Files.DeleteFile("a/new.bin"));
            Assert.False(Files.DeleteFile("a/new.bin"));
            Assert.Equal("Cannot open file missing", Assert.Throws<FileNotFoundException>(() => OpenFile("missing", mode: FileOpenMode.Read)).Message);
            Assert.Equal("Cannot create file absent/file", Assert.Throws<IOException>(() => OpenFile("absent/file", mode: FileOpenMode.Create)).Message);
            Assert.Empty(Files.FindEntries("absent\\*", attributes: faAnyFile));
            File.WriteAllBytes("a/hidden", bytes: []);
            File.SetAttributes("a/hidden", fileAttributes: FileAttributes.Hidden);
            // Only Windows has a hidden attribute. On Linux a hidden file is one whose name starts with a dot.
            if (OperatingSystem.IsWindows())
            {
                Assert.Empty(Files.FindEntries("a\\hidden", attributes: 0));
                RtlFileEntry hidden = Assert.Single(Files.FindEntries("a/hidden", attributes: faHidden));
                Assert.True((hidden.Attribute & faHidden) != 0);
            }
            Assert.Equal("C:\\", ExtractFileDir("C:\\file.ext"));
            Assert.Equal("\\", ExtractFileDir("\\file"));
            Assert.Equal("C:", ExtractFileDir("C:file"));
            Assert.Equal("\\\\server\\share\\", ExtractFilePath("\\\\server\\share\\file"));
        }
        finally
        {
            Files = saved;
        }
    }

    private sealed class MemoryFiles : IFileSystem
    {
        internal MemoryStream Opened { get; } = new();
        internal List<string> Calls { get; } = [];

        public string CurrentDirectory => "fake";

        public string ExpandPath(string path)
        {
            Calls.Add($"expand {path}");
            return $"fake/{path}";
        }

        public Stream Open(string path, FileOpenMode mode)
        {
            Calls.Add($"open {path} {(int)mode}");
            return Opened;
        }

        public bool FileExists(string path)
        {
            Calls.Add($"file {path}");
            return true;
        }

        public bool DirectoryExists(string path)
        {
            Calls.Add($"directory {path}");
            return true;
        }

        public bool DeleteFile(string path)
        {
            Calls.Add($"delete {path}");
            return true;
        }

        public bool RenameFile(string source, string target)
        {
            Calls.Add($"rename {source} {target}");
            return true;
        }

        public bool CreateDirectory(string path)
        {
            Calls.Add($"create {path}");
            return true;
        }

        public DateTime? LastWriteTime(string path) => new DateTime(2020, 1, 2);

        public IEnumerable<RtlFileEntry> Enumerate(string directory)
        {
            Calls.Add($"enumerate {directory}");
            return new[] { new RtlFileEntry("b", Size: 3, Attribute: 128, Modified: new DateTime(2020, 1, 2)), new RtlFileEntry("A", Size: 1, Attribute: 128, Modified: new DateTime(2020, 1, 2)) };
        }
    }

    // A listing takes the defined order on every host (rtl-shim.md 3.5): by the
    // upper-cased name and then by the name itself. A file system that lists two
    // names that differ only in case in the other order still gives that order.
    [Fact]
    public void FindEntriesOrdersCaseTwinsByNameWhateverTheListingOrder()
    {
        IFileSystem saved = Files;
        try
        {
            Files = new UnsortedFiles();
            IReadOnlyList<RtlFileEntry> entries = Files.FindEntries(@"fake\*.txt", attributes: faAnyFile);
            Assert.Equal(["A.TXT", "a.txt", "B.TXT", "b.txt"], [.. entries.Select(entry => entry.Name)]);
        }
        finally
        {
            Files = saved;
        }
    }

    private sealed class UnsortedFiles : IFileSystem
    {
        public string CurrentDirectory => "fake";

        public string ExpandPath(string path) => path;

        public Stream Open(string path, FileOpenMode mode) => new MemoryStream();

        public bool FileExists(string path) => true;

        public bool DirectoryExists(string path) => true;

        public bool DeleteFile(string path) => true;

        public bool RenameFile(string source, string target) => true;

        public bool CreateDirectory(string path) => true;

        public DateTime? LastWriteTime(string path) => new DateTime(2020, 1, 2);

        public IEnumerable<RtlFileEntry> Enumerate(string directory)
            => [
                new RtlFileEntry("b.txt", Size: 1, Attribute: 0, Modified: new DateTime(2020, 1, 2)),
                new RtlFileEntry("B.TXT", Size: 1, Attribute: 0, Modified: new DateTime(2020, 1, 2)),
                new RtlFileEntry("a.txt", Size: 1, Attribute: 0, Modified: new DateTime(2020, 1, 2)),
                new RtlFileEntry("A.TXT", Size: 1, Attribute: 0, Modified: new DateTime(2020, 1, 2)),
            ];
    }

    [Fact]
    public void EveryFileEntryPointUsesTheInjectedFileSystem()
    {
        IFileSystem saved = Files;
        MemoryFiles files = new();
        try
        {
            Files = files;
            Assert.Equal("fake", Files.CurrentDirectory);
            Assert.Equal("fake/a", ExpandFileName("a"));
            Assert.True(Files.FileExists("a"));
            Assert.True(Files.DirectoryExists("a"));
            Assert.True(Files.CreateDirectory("a"));
            Assert.True(Files.DeleteFile("a"));
            Assert.True(Files.RenameFile("a", target: "b"));
            using (Stream stream = OpenFile("virtual", mode: FileOpenMode.Create))
            {
                stream.WriteBuffer([7]);
                Assert.Equal(new byte[] { 7 }, files.Opened.ToArray());
            }
            Assert.Contains("open virtual 65535", collection: files.Calls);
            IReadOnlyList<RtlFileEntry> entries = Files.FindEntries("*", attributes: 0);
            Assert.Equal(2, entries.Count);
            Assert.Equal("A", entries[0].Name);
            Assert.Equal(1, entries[0].Size);
            Assert.Equal(FileAge("A"), entries[0].FileDate);
            Assert.Equal("b", entries[1].Name);
            Assert.Contains("enumerate fake", collection: files.Calls);
        }
        finally
        {
            Files = saved;
        }
    }

    [StoredLayout]
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    private struct Record
    {
        [FieldOffset(0)] public int Number;
        [FieldOffset(4)] public byte Tail;
    }

    private sealed class ShortStream : Stream
    {
        internal int Calls { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => 0;

        public override long Position { get => 0; set { } }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Calls++;
            return 0;
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            Calls++;
            return 0;
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, length: count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return;
            }

            Calls++;
            throw new IOException("Stream write error");
        }

        public override long Seek(long offset, SeekOrigin origin) => 0;

        public override void SetLength(long value) { }
    }

    [Fact]
    public void TypedStreamBuffersUseRecordBytesAndShortTransfersRaise()
    {
        // CLASSES.PAS:2792..2854. The translated forms preserve the struct's byte layout.
        using MemoryStream memory = new();
        Record record = new() { Number = 0x04030201, Tail = 5 };
        Assert.Equal(8, memory.Write(in record));
        memory.WriteBuffer(in record);
        Assert.Equal(2, memory.Write(in record, count: 2));
        memory.WriteBuffer(in record, count: 2);
        memory.Position = 0;
        Record restored = new();
        Assert.Equal(8, memory.Read(ref restored));
        Assert.Equal(record.Number, restored.Number);
        Assert.Equal(record.Tail, restored.Tail);
        restored = default;
        memory.ReadBuffer(ref restored);
        Assert.Equal(record.Number, restored.Number);
        restored = default;
        Assert.Equal(2, memory.Read(ref restored, count: 2));
        Assert.Equal(0x0201, restored.Number);
        memory.ReadBuffer(ref restored, count: 2);
        _ = Assert.Throws<EndOfStreamException>(() => memory.ReadBuffer(ref restored));
        memory.Clear();
        Ptr<byte> pointer = Ptr<byte>.To([1, 2, 3, 4], index: 1);
        Assert.Equal(2, memory.Write(pointer, count: 2));
        memory.WriteBuffer(pointer, count: 2);
        memory.Position = 0;
        Assert.Equal(2, memory.Read(pointer, count: 2));
        memory.ReadBuffer(pointer, count: 2);
        _ = Assert.Throws<EndOfStreamException>(() => memory.ReadBuffer(pointer, count: 1));
        Assert.Equal(0, memory.Write(pointer, count: -1));
        Assert.Equal(0, memory.Read(pointer, count: -1));
        Assert.Equal(0, memory.Write(new byte[1], count: -1));
        Assert.Equal(0, memory.Read(new byte[1], count: -1));
        memory.Clear();
        Assert.Equal(1, memory.Write([9, 8], count: 1));
        Assert.Equal(0, memory.Read(new byte[2], count: 1));
        memory.ReadBuffer(default, count: 0);
        memory.WriteBuffer(default, count: 0);
        using ShortStream shortStream = new();
        shortStream.ReadBuffer([]);
        shortStream.WriteBuffer([]);
        Assert.Equal(0, shortStream.Calls);
        _ = Assert.Throws<EndOfStreamException>(() => shortStream.ReadBuffer(new byte[1]));
        _ = Assert.Throws<IOException>(() => shortStream.WriteBuffer(new byte[1]));
        Assert.Equal(2, shortStream.Calls);
        _ = Assert.Throws<IOException>(() => shortStream.CopyFrom(memory, count: -1));
    }

    [Fact]
    public void MemoryLoadSaveCapacityAndFileFailuresFollowSource()
    {
        // CLASSES.PAS:2985..3134. LoadFromStream preserves the destination position.
        using ProbeDirectory directory = new();
        using MemoryStream source = new();
        using MemoryStream destination = new();
        source.WriteBuffer([1, 2, 3, 4]);
        source.Position = 2;
        destination.SetLength(8);
        destination.Position = 3;
        destination.LoadFromStream(source);
        Assert.Equal(4L, source.Position);
        Assert.Equal(3L, destination.Position);
        Assert.Equal(4L, destination.Length);
        destination.SaveToFile("memory.bin");
        Assert.Equal(3L, destination.Position);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes("memory.bin"));
        destination.Clear();
        destination.LoadFromFile("memory.bin");
        Assert.Equal(0L, destination.Position);
        Assert.Equal(4L, destination.Length);
        using MemoryStream copy = new();
        destination.WriteTo(copy);
        Assert.Equal(4L, copy.Position);
        Assert.Equal(0L, destination.Position);
        source.Clear();
        destination.LoadFromStream(source);
        Assert.Equal(0L, destination.Length);
        Assert.Equal(0L, destination.Position);
        using Stream file = OpenFile("memory.bin", mode: FileOpenMode.Read | FileOpenMode.ShareDenyWrite);
        // .NET enforces share modes between opens only on Windows.
        if (OperatingSystem.IsWindows())
        {
            _ = Assert.Throws<IOException>(() => OpenFile("memory.bin", mode: FileOpenMode.Write));
        }

        _ = Assert.Throws<NotSupportedException>(() => file.SetLength(2));
        Assert.Equal(0L, file.Position);
        Assert.Equal(4L, file.Length);
    }
}
