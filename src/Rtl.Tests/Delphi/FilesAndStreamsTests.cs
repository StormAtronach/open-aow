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

    // A precomposed Latin-1 letter and the same letter with one combining mark
    // are one name. The compare composes that pair, then uses the ordinal rule.
    // Ordinal ignore case stays the case rule.
    [Fact]
    public void ListedNameFoldsPrecomposedAndDecomposedAccentedLetters()
    {
        string composed = "caf\u00e9.txt";
        string decomposed = "cafe\u0301.txt";
        Assert.Equal(decomposed, PhysicalFileSystem.ListedName(composed, names: [decomposed]));
        Assert.Equal(composed, PhysicalFileSystem.ListedName(decomposed, names: [composed]));
        Assert.Equal(decomposed, PhysicalFileSystem.ListedName("CAF\u00c9.txt", names: [decomposed]));
        Assert.Equal("caf\u00e9.txt", PhysicalFileSystem.ListedName("caf\u00e9.txt", names: ["cafe\u0301.txt", "caf\u00e9.txt"]));
    }

    // Unicode canonical equivalents are one name. The pairs are the ones a
    // normalization-insensitive volume stores as one file: a letter outside
    // Latin-1, a Hangul syllable, and a two-mark sequence whose marks are not
    // in canonical order. U+00F8 has no canonical decomposition in Unicode, so
    // o followed by U+0338 stays a different name.
    [Fact]
    public void ListedNameFoldsCanonicalEquivalents()
    {
        AssertFold(composed: "\u0105", decomposed: "a\u0328");
        AssertFold(composed: "\u03AC", decomposed: "\u03B1\u0301");
        AssertFold(composed: "\u0451", decomposed: "\u0435\u0308");
        AssertFold(composed: "\u1EBF", decomposed: "e\u0302\u0301");
        AssertFold(composed: "\uD55C", decomposed: "\u1112\u1161\u11AB");
        string reordered = "\u0044\u0307\u0323";
        string ordered = "\u0044\u0323\u0307";
        string foldedMarks = "\u1E0C\u0307";
        Assert.Equal(foldedMarks, PhysicalFileSystem.FormC(reordered));
        Assert.Equal(foldedMarks, PhysicalFileSystem.FormC(ordered));
        Assert.Equal(ordered, PhysicalFileSystem.ListedName(reordered, names: [ordered]));
        Assert.Equal(foldedMarks, PhysicalFileSystem.ListedName(reordered, names: [foldedMarks]));
        Assert.NotEqual(PhysicalFileSystem.FormC("\u00F8"), PhysicalFileSystem.FormC("o\u0338"));
        Assert.Equal("\u00F8", PhysicalFileSystem.ListedName("\u00F8", names: ["o\u0338"]));
        Assert.Equal("o\u0338", PhysicalFileSystem.ListedName("o\u0338", names: ["\u00F8"]));
    }

    [Fact]
    public void HostNameComparerTreatsCanonicalEquivalentsAsOneName()
    {
        HostNameComparer comparer = HostNameComparer.OrdinalIgnoreCase;
        Dictionary<string, int> names = [with(comparer)];
        names["a\u0328"] = 1;
        Assert.Equal(1, names["\u0105"]);
        Assert.True(comparer.Equals("\u03B1\u0301", "\u03AC"));
        Assert.True(comparer.Equals("\u0435\u0308", "\u0451"));
        Assert.True(comparer.Equals("e\u0302\u0301", "\u1EBF"));
        Assert.True(comparer.Equals("\u1112\u1161\u11AB", "\uD55C"));
        Assert.True(comparer.Equals("\u0044\u0307\u0323", "\u1E0C\u0307"));
        Assert.Equal(comparer.GetHashCode("a\u0328"), comparer.GetHashCode("\u0105"));
        Assert.False(comparer.Equals("\u00F8", "o\u0338"));
    }

    private static void AssertFold(string composed, string decomposed)
    {
        Assert.Equal(composed, PhysicalFileSystem.FormC(decomposed));
        Assert.Equal(composed, PhysicalFileSystem.FormC(composed));
        Assert.Equal(decomposed, PhysicalFileSystem.ListedName(composed, names: [decomposed]));
        Assert.Equal(composed, PhysicalFileSystem.ListedName(decomposed, names: [composed]));
    }

    // Off Windows the listing is the spelling ExpandPath returns. A file stored
    // under the decomposed name comes back under that name when the query uses
    // the composed letter. Windows keeps the given spelling, which is the
    // physical rule, so this fact checks that spelling there.
    [Fact]
    public void ExpandPathReturnsTheStoredDecomposedSpelling()
    {
        using ProbeDirectory directory = new();
        string decomposed = "a\u0328.txt";
        string composed = "\u0105.txt";
        File.WriteAllText(Path.Combine(directory.Root, decomposed), contents: "x");
        string? stored = null;
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory.Root))
        {
            stored = Path.GetFileName(entry);
        }

        IFileSystem files = new PhysicalFileSystem();
        _ = files.SetCurrentDirectory(directory.Root);
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(Path.GetFullPath(composed), files.ExpandPath(composed));
            return;
        }

        Assert.Equal(decomposed, stored);
        Assert.Equal(Path.Combine(directory.Root, decomposed), files.ExpandPath(composed));
    }

    // Windows keeps the given spelling, so this fact skips there. A host whose
    // volume stores both spellings skips with that reason. A probe that fails
    // does not skip. This fact then fails with the probe's error. On a
    // case-insensitive volume the three spellings come back as the one name the
    // directory stores.
    [CaseInsensitiveVolumeFact]
    public void ExpandPathReturnsTheStoredCaseOnACaseInsensitiveVolume()
    {
        if (CaseInsensitiveVolumeFactAttribute.ProbeError is string probeError)
        {
            Assert.Fail(probeError);
        }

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

    [Fact]
    public void AnEntryDeletedDuringEnumerationIsSkipped()
    {
        using ProbeDirectory directory = new();
        string[] paths = [Path.Combine(directory.Root, "a"), Path.Combine(directory.Root, "b"), Path.Combine(directory.Root, "c")];
        foreach (string path in paths)
        {
            File.WriteAllText(path, contents: path);
        }

        PhysicalFileSystem files = new();
        List<string> names = [];
        foreach (RtlFileEntry entry in files.Enumerate(directory.Root))
        {
            names.Add(entry.Name);
            if (names.Count == 1)
            {
                foreach (string path in paths)
                {
                    File.Delete(path);
                }
            }
        }

        _ = Assert.Single(names);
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
