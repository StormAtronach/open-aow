using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Saves;
using Aow.Game.Units;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Atomic replacement at the file boundary (own-formats.md 4.2): serialization and validation
/// finish before anything is written, a sibling temporary is written and closed, and only a
/// complete temporary replaces the old file. Every failure keeps the old file.
/// </summary>
// The file service and the file log are process globals, so the case runs in the engine collection.
[Collection("Engine")]
public sealed class AtomicReplacementTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"open-aow-replace-{Guid.NewGuid():N}");
    private readonly IFileSystem _previous = RtlHost.Files;
    private readonly Action<FileLogRecord>? _previousLog = FileBoundary.Log;
    private readonly List<FileLogRecord> _log = [];

    public AtomicReplacementTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_directory, "root", "User"));
        _ = Directory.CreateDirectory(Path.Combine(_directory, "user"));
        FileBoundary.Log = _log.Add;
    }

    public void Dispose()
    {
        RtlHost.Files = _previous;
        FileBoundary.Log = _previousLog;
        Directory.Delete(_directory, recursive: true);
    }

    /// <summary>The engine image of an empty hero list: the stored image of one root property.</summary>
    private static byte[] HeroListImage(string name = "") => GameFiles.ExportImage((JsonObject)JsonReader.Parse(
        $"{{\"$format\": \"OpenAoW\", \"$version\": {OwnFormat.CurrentVersion}, \"$kind\": \"hero-list\", \"$container\": {{\"profile\": \"hero-list\", \"compression\": \"none\"}}, \"root\": {{{(name.Length == 0 ? "" : $"\"LibraryName\": \"{name}\"")}}}}}"));

    /// <summary>A hero list the game saves through the tree.</summary>
    private static HeroLibrary HeroList(string name = "") => new(null) { Holder = EngineFixture.Engine, LibraryName = name };

    private string Old => Path.Combine(_directory, "user", "User", "list.ahl");
    private string Logical => Path.Combine(_directory, "root", "User", "list.ahl");
    private string Temporary => FileBoundary.TemporaryFor(Old);

    private LayeredFileSystem Layers(bool withOld = true)
    {
        if (withOld)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(Old)!);
            File.WriteAllBytes(Old, bytes: HeroListImage());
        }
        LayeredFileSystem files = new(Path.Combine(_directory, "root"), userDirectory: Path.Combine(_directory, "user"));
        RtlHost.Files = files;
        return files;
    }

    [Fact]
    public void OriginalUserSaveIsReplacedByItsDocument()
    {
        _ = Layers();
        using HeroLibrary list = HeroList("Replaced");
        FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: list);
        byte[] written = File.ReadAllBytes(Old);
        Assert.True(GameFiles.IsJsonCandidate(written));
        Assert.False(File.Exists(Temporary));
        GameFileResult reread = GameBoundary.PrepareLoad(written, fileName: Logical, use: GameProfile.HeroList, FormatMapping.Validators);
        Assert.True(reread.Succeeded, userMessage: reread.Report.Error?.ToString());
        Assert.Equal("Replaced", ((JsonString)((JsonObject)reread.Document!["root"]!)["LibraryName"]!).Value);
        FileLogRecord record = Assert.Single(_log);
        Assert.True(record.Succeeded);
        Assert.Equal("user", record.Layer);
        Assert.Equal("write", record.Report.Operation);
    }

    // A name outside code page 1252 has no stored form, so the document is refused before anything is written.
    [Fact]
    public void SerializationFailureKeepsTheOldFileAndWritesNothing()
    {
        _ = Layers();
        byte[] before = File.ReadAllBytes(Old);
        using HeroLibrary list = HeroList("\u4e00");
        GameFileErrorException error = Assert.Throws<GameFileErrorException>(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: list));
        Assert.Equal(before, File.ReadAllBytes(Old));
        Assert.False(File.Exists(Temporary));
        Assert.False(error.Record.Succeeded);
    }

    [Fact]
    public void WriteFailureKeepsTheOldFileAndRemovesTheTemporary()
    {
        LayeredFileSystem layers = Layers();
        byte[] before = File.ReadAllBytes(Old);
        RtlHost.Files = new FailingFiles(layers, failWrite: true);
        _ = Assert.Throws<GameFileErrorException>(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: HeroList("New")));
        Assert.Equal(before, File.ReadAllBytes(Old));
        Assert.False(File.Exists(Temporary));
        Assert.Equal(Codes.Output, Assert.Single(_log).Report.Error!.Code);
    }

    [Fact]
    public void ReplaceFailureKeepsTheOldFileAndRemovesTheTemporary()
    {
        LayeredFileSystem layers = Layers();
        byte[] before = File.ReadAllBytes(Old);
        RtlHost.Files = new FailingFiles(layers, failReplace: true);
        _ = Assert.Throws<GameFileErrorException>(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: HeroList("New")));
        Assert.Equal(before, File.ReadAllBytes(Old));
        Assert.False(File.Exists(Temporary));
    }

    [Fact]
    public void ShippedFileIsShadowedNeverWritten()
    {
        _ = Layers(withOld: false);
        string shipped = Path.Combine(_directory, "root", "User", "list.ahl");
        File.WriteAllBytes(shipped, bytes: HeroListImage());
        RtlHost.Files = new LayeredFileSystem(Path.Combine(_directory, "root"), userDirectory: Path.Combine(_directory, "user"));
        FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: HeroList("New"));
        Assert.Equal(HeroListImage(), File.ReadAllBytes(shipped));
        Assert.True(GameFiles.IsJsonCandidate(File.ReadAllBytes(Old)));
        Assert.Equal("user", RtlHost.Files.Layer(Logical));
    }

    [Fact]
    public void FileServiceWithoutReplacementRefusesTheSave()
    {
        LayeredFileSystem layers = Layers();
        byte[] before = File.ReadAllBytes(Old);
        RtlHost.Files = new NoReplaceFiles(layers);
        _ = Assert.Throws<GameFileErrorException>(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: HeroList("New")));
        Assert.Equal(before, File.ReadAllBytes(Old));
        Assert.False(File.Exists(Temporary));
    }

    // Issue 528. A save after an ignored input exception logs the warning. The postmortem write
    // itself does not, because that write is the record of the exception.
    [Fact]
    public void ASaveAfterAnIgnoredExceptionLogsAWarning()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        WarningLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new WarningFactory(logger));
        _ = Layers();
        using HeroLibrary list = HeroList(name: "After");
        FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: list);
        Assert.DoesNotContain(InputFault.LaterSaveWarning, collection: logger.Texts);
        InputFault.MarkStateUnknownForTests();
        FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: list);
        Assert.Contains(InputFault.LaterSaveWarning, collection: logger.Texts);
        using (InputFault.HoldPostmortemWrite())
        {
            FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: list);
        }

        int warnings = 0;
        foreach (string text in logger.Texts)
        {
            if (text == InputFault.LaterSaveWarning)
            {
                warnings++;
            }
        }

        Assert.Equal(1, warnings);
    }

    // A player save that writes nested libraries logs the warning once for that action.
    [Fact]
    public void APlayerSaveLogsTheLaterSaveWarningOnce()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        WarningLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new WarningFactory(logger));
        _ = Layers();
        InputFault.MarkStateUnknownForTests();
        GameEngine engine = EngineFixture.Engine;
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.HssFileName))
            ?? throw new InvalidOperationException(nameof(GameEngine.HssFileName));
        MethodInfo setter = property.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException(nameof(GameEngine.HssFileName));
        string previous = engine.HssFileName;
        string hss = Path.Combine(_directory, "user", "RELEASE.HSS");
        File.WriteAllText(hss, contents: "x");
        _ = setter.Invoke(engine, parameters: [hss]);
        try
        {
            using HeroLibraryManager manager = new(null) { Holder = engine };
            FieldInfo librariesField = typeof(HeroLibraryManager).GetField("_libraries", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The library list is missing.");
            object libraries = librariesField.GetValue(manager) ?? throw new InvalidOperationException("The library list is missing.");
            HeroLibrary userLibrary = new(null) { Holder = engine, LibraryName = "Mine" };
            MethodInfo setOwner = userLibrary.GetType().GetMethod("SetOwner")
                ?? throw new InvalidOperationException("SetOwner is missing.");
            _ = setOwner.Invoke(userLibrary, parameters: [libraries]);
            Exception? error = Record.Exception(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: manager));
            int warnings = 0;
            foreach (string text in logger.Texts)
            {
                if (text == InputFault.LaterSaveWarning)
                {
                    warnings++;
                }
            }

            Assert.True(warnings == 1, userMessage: $"warnings={warnings} error={error}");
        }
        finally
        {
            _ = setter.Invoke(engine, parameters: [previous]);
        }
    }

    // The nested user-library save is a second FileBoundary.Save. The warning stays at one, and the library file is written.
    [Fact]
    public void ANestedLibrarySaveLogsTheWarningOnce()
    {
        using IDisposable isolation = InputFault.IsolateForTests();
        WarningLogger logger = new();
        using IDisposable logs = RtlHost.IsolateLoggerFactory(new WarningFactory(logger));
        _ = Layers();
        InputFault.MarkStateUnknownForTests();
        GameEngine engine = EngineFixture.Engine;
        PropertyInfo property = typeof(GameEngine).GetProperty(nameof(GameEngine.HssFileName))
            ?? throw new InvalidOperationException(nameof(GameEngine.HssFileName));
        MethodInfo setter = property.GetSetMethod(nonPublic: true)
            ?? throw new InvalidOperationException(nameof(GameEngine.HssFileName));
        string previous = engine.HssFileName;
        string previousStartup = engine.StartupDirectory;
        string hss = Path.Combine(_directory, "user", "RELEASE.HSS");
        File.WriteAllText(hss, contents: "x");
        try
        {
            _ = setter.Invoke(engine, parameters: [hss]);
            engine.StartupDirectory = Path.Combine(_directory, "user") + "\\";
            using HeroLibraryManager manager = new(null) { Holder = engine };
            FieldInfo librariesField = typeof(HeroLibraryManager).GetField("_libraries", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("The library list is missing.");
            object libraries = librariesField.GetValue(manager) ?? throw new InvalidOperationException("The library list is missing.");
            void Own(HeroLibrary library)
            {
                MethodInfo setOwner = library.GetType().GetMethod("SetOwner")
                    ?? throw new InvalidOperationException("SetOwner is missing.");
                _ = setOwner.Invoke(library, parameters: [libraries]);
            }

            Own(new HeroLibrary(null) { Holder = engine, LibraryName = "Slot" });
            Own(new HeroLibrary(null) { Holder = engine, LibraryName = "Mine" });
            Exception? error = Record.Exception(() => FileBoundary.Save(Logical, profile: GameProfile.HeroList, root: manager));
            int warnings = 0;
            foreach (string text in logger.Texts)
            {
                if (text == InputFault.LaterSaveWarning)
                {
                    warnings++;
                }
            }

            string extension = FileBoundary.WriteExtension(DocumentKind.HeroList);
            string library = Path.Combine(_directory, "user", "User", "Mine" + extension);
            bool written = File.Exists(library);
            Assert.True(written && warnings == 1, userMessage: $"library={written} warnings={warnings} error={error} path={library}");
        }
        finally
        {
            _ = setter.Invoke(engine, parameters: [previous]);
            engine.StartupDirectory = previousStartup;
        }
    }

    private sealed class WarningLogger : ILogger
    {
        public List<string> Texts { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Texts.Add(formatter(state, exception));
    }

    private sealed class WarningFactory(WarningLogger logger) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void AddProvider(ILoggerProvider provider) { }

        public void Dispose() { }
    }

    private sealed class FailingFiles(IFileSystem inner, bool failWrite = false, bool failReplace = false) : DelegatingFileSystem(inner)
    {
        public override Stream Open(string path, FileOpenMode mode)
        {
            Stream stream = Inner.Open(path, mode: mode);
            return failWrite && mode == FileOpenMode.Create ? new BrokenStream(stream) : stream;
        }

        public override bool ReplaceFile(string source, string target) => !failReplace && Inner.ReplaceFile(source, target: target);
    }

    // A file service written before the replacement primitive. The save refuses, so the old file stays.
    private sealed class NoReplaceFiles(IFileSystem inner) : DelegatingFileSystem(inner)
    {
        [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The interface member keeps both parameters and this service refuses the replacement.")]
        public override bool ReplaceFile(string source, string target) => false;
    }

    // The disk fills after the first byte.
    private sealed class BrokenStream(Stream inner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count: Math.Min(count, 1));
            throw new IOException("There is not enough space on the disk.");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
