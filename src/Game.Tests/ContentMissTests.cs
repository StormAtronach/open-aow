using System.Collections.Concurrent;
using Aow.Game.Audio;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// Issue 619. A missing glyph, text, sound effect or song names itself once.
// The test reads the log the host writes. The product has no sink.
// The fixture directory is current, so a bare font name stays a bare name.
[Collection("Engine")]
[EngineState]
public sealed class ContentMissTests
{
    [Fact]
    public void TenMissingCharactersNameEachCharacterOnce()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-ten.ilb", count: 32);
        try
        {
            _ = font.GetTextWidth("ABCDEFGHIJ");
            _ = font.GetTextWidth("ABCDEFGHIJ");
            string[] lines = Warnings(logs);
            Assert.Equal(10, lines.Length);
            string glyphs = "ABCDEFGHIJ";
            for (int code = 65; code <= 74; code++)
            {
                char glyph = glyphs[code - 65];
                string line = string.Create(System.Globalization.CultureInfo.InvariantCulture, handler: $"glyph-miss-ten.ilb has no glyph for U+{code:X4} '{glyph}' (code {code}) in \"ABCDEFGHIJ\".");
                Assert.Contains(line, collection: lines);
            }
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void OneMissingCharacterRepeatedInALineNamesOnce()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-repeat-line.ilb", count: 32);
        try
        {
            _ = font.GetTextWidth("AAAAAAAAAA");
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("glyph-miss-repeat-line.ilb has no glyph for U+0041 'A' (code 65) in \"AAAAAAAAAA\".", line);
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void PresentGlyphAllocatesNothing()
    {
        ImageLibraryFont font = Font("glyph-miss-present.ilb", count: 80);
        try
        {
            font.SetImage(65, image: new LibraryImage(font));
            for (int i = 0; i < 10_000; i++)
            {
                _ = font.GetTextWidth("A");
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000_000; i++)
            {
                _ = font.GetTextWidth("A");
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void RepeatMissAllocatesNothing()
    {
        ImageLibraryFont font = Font("glyph-miss-alloc.ilb", count: 32);
        try
        {
            _ = font.GetTextWidth("A");
            for (int i = 0; i < 10_000; i++)
            {
                _ = font.GetTextWidth("AAAAAAAAAA");
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000_000; i++)
            {
                _ = font.GetTextWidth("AAAAAAAAAA");
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void FontIsCollectableAfterAMiss()
    {
        WeakReference reference = MissAndDrop();
        GC.Collect(GC.MaxGeneration, mode: GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, mode: GCCollectionMode.Forced, blocking: true, compacting: true);
        Assert.False(reference.IsAlive);
    }

    [Fact]
    public void MissingTextIdNamesTheListAndLeavesTheDestinationEmpty()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        TextControl control = new(null);
        try
        {
            DelphiStringList destination = [];
            control.RetrieveText(id: 61901, text: destination);
            control.RetrieveText(id: 61901, text: destination);
            Assert.Equal(0, destination.Count);
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("TextControl has no text 61901.", line);
        }
        finally
        {
            control.Dispose();
        }
    }

    [Fact]
    public void TextIndexPastTheEndStaysQuiet()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        TextControl control = new(null);
        try
        {
            _ = Assert.Throws<IndexOutOfRangeException>(() => _ = control[4]);
            Assert.Empty(Warnings(logs));
        }
        finally
        {
            control.Dispose();
        }
    }

    [Fact]
    public void UnlabeledStringListKeepsTheOldMessage()
    {
        DelphiStringList lines = [];
        ArgumentOutOfRangeException error = Assert.Throws<ArgumentOutOfRangeException>(() => _ = lines[0]);
        Assert.Equal("List index out of bounds (0)", error.Message);
    }

    [Fact]
    public void MissingSoundNamesTheLibraryOnce()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        SfxLibrary library = new(null);
        try
        {
            Assert.Null(library.Play(7));
            Assert.Null(library.Play(7));
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("SfxLibrary has no sound effect 7.", line);
        }
        finally
        {
            library.Dispose();
        }
    }

    [Fact]
    public void FindOfAMissingSoundStaysQuiet()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        SfxLibrary library = new(null);
        try
        {
            Assert.Null(library.Find(3));
            Assert.Null(library.Find(4));
            Assert.Empty(Warnings(logs));
        }
        finally
        {
            library.Dispose();
        }
    }

    [Fact]
    public void EmptySongListNamesMusicOnce()
    {
        SoundSystem? previous = AudioHost.SoundSystem;
        try
        {
            AudioHost.SoundSystem = new NullSoundSystem();
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            SongPlayer player = new();
            Assert.False(player.Play(0));
            Assert.False(player.Play(1));
            Assert.False(player.Play(0, fadeOut: 1, fadeIn: 1));
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("The song list has no music.", line);
        }
        finally
        {
            AudioHost.SoundSystem = previous;
        }
    }

    [Fact]
    public void SilentSoundSystemIsNotAMiss()
    {
        SoundSystem? previous = AudioHost.SoundSystem;
        try
        {
            AudioHost.SoundSystem = null;
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            SongPlayer player = new();
            Assert.False(player.Play(0));
            Assert.False(player.Play(0, fadeOut: 1, fadeIn: 1));
            Assert.Empty(Warnings(logs));
        }
        finally
        {
            AudioHost.SoundSystem = previous;
        }
    }

    [Fact]
    public void BadSongIndexStaysQuiet()
    {
        SoundSystem? previous = AudioHost.SoundSystem;
        try
        {
            AudioHost.SoundSystem = new NullSoundSystem();
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            SongPlayer player = new();
            NotifyEvent<DelphiStringList>? change = player.Songs.OnChange;
            player.Songs.OnChange = null;
            _ = player.Songs.Add("Songs\\g619-listed.txt");
            player.Songs.OnChange = change;
            Assert.True(player.Play(0));
            Assert.False(player.Play(4));
            Assert.False(player.Play(4));
            Assert.Empty(Warnings(logs));
        }
        finally
        {
            AudioHost.SoundSystem = previous;
        }
    }

    [Fact]
    public void APartialDropNamesEachMissingFile()
    {
        string root = EngineFixture.Root;
        string kept = Path.Combine(root, "g619-keep.txt");
        string previousBase = AudioHost.BaseSoundEnginePath;
        File.WriteAllBytes(kept, bytes: []);
        try
        {
            AudioHost.BaseSoundEnginePath = root + Path.DirectorySeparatorChar;
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            SongList list = new(null);
            try
            {
                list.Songs.BeginUpdate();
                _ = list.Songs.Add("g619-keep.txt");
                _ = list.Songs.Add("g619-missing.it");
                list.Songs.EndUpdate();
                Assert.Equal(1, list.Songs.Count);
                Assert.Equal("g619-keep", list.SongNames[0]);
                list.Songs.BeginUpdate();
                list.Songs.Clear();
                _ = list.Songs.Add("g619-keep.txt");
                _ = list.Songs.Add("g619-missing.it");
                list.Songs.EndUpdate();
                string line = Assert.Single(Warnings(logs));
                Assert.Equal("Song list has no song g619-missing.it.", line);
                Assert.Equal(1, list.SongNames.Count);
            }
            finally
            {
                list.Dispose();
            }
        }
        finally
        {
            AudioHost.BaseSoundEnginePath = previousBase;
            if (File.Exists(kept))
            {
                File.Delete(kept);
            }
        }
    }

    [Fact]
    public void ABatchThatRemovesThePlayingSongKeepsOneName()
    {
        string root = EngineFixture.Root;
        string kept = Path.Combine(root, "g619-keep.txt");
        string other = Path.Combine(root, "g619-other.txt");
        string previousBase = AudioHost.BaseSoundEnginePath;
        SoundSystem? previous = AudioHost.SoundSystem;
        File.WriteAllBytes(kept, bytes: []);
        File.WriteAllBytes(other, bytes: []);
        try
        {
            AudioHost.BaseSoundEnginePath = root + Path.DirectorySeparatorChar;
            AudioHost.SoundSystem = new NullSoundSystem();
            SongPlayer player = new();
            player.SetSongChangeHandler(static songPlayer => _ = songPlayer.SongNames[songPlayer.CurrentIndex]);
            _ = player.Songs.Add("g619-other.txt");
            Assert.True(player.Play(0));
            player.Songs.BeginUpdate();
            player.Songs.Clear();
            _ = player.Songs.Add("g619-keep.txt");
            _ = player.Songs.Add("g619-missing.it");
            player.Songs.EndUpdate();
            Assert.Equal(1, player.Songs.Count);
            Assert.Equal(1, player.SongNames.Count);
            Assert.Equal("g619-keep", player.SongNames[player.CurrentIndex]);
        }
        finally
        {
            AudioHost.SoundSystem = previous;
            AudioHost.BaseSoundEnginePath = previousBase;
            if (File.Exists(kept))
            {
                File.Delete(kept);
            }

            if (File.Exists(other))
            {
                File.Delete(other);
            }
        }
    }

    [Fact]
    public void TwoMissingSongsWhileOnePlaysStopTheSongOnce()
    {
        SoundSystem? previous = AudioHost.SoundSystem;
        StopCountSystem system = new("g619-playing.txt");
        try
        {
            AudioHost.SoundSystem = system;
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            SongPlayer player = new();
            NotifyEvent<DelphiStringList>? change = player.Songs.OnChange;
            player.Songs.OnChange = null;
            _ = player.Songs.Add("g619-playing.txt");
            player.Songs.OnChange = change;
            Assert.True(player.Play(0));
            player.Songs.BeginUpdate();
            player.Songs.Clear();
            _ = player.Songs.Add("Songs\\g619-fold4-a.it");
            _ = player.Songs.Add("Songs\\g619-fold4-b.it");
            player.Songs.EndUpdate();
            Assert.Equal(0, player.Songs.Count);
            Assert.Equal(1, system.StopCount);
            string[] lines = Warnings(logs);
            Assert.Equal(2, lines.Length);
            Assert.Equal("Song list has no song Songs\\g619-fold4-b.it.", lines[0]);
            Assert.Equal("Song list has no song Songs\\g619-fold4-a.it.", lines[1]);
        }
        finally
        {
            AudioHost.SoundSystem = previous;
        }
    }

    [Fact]
    public void TwoMissingSongsInOneUpdateNameEachFile()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        SongList list = new(null);
        try
        {
            list.Songs.BeginUpdate();
            _ = list.Songs.Add("Songs\\g619-no-such-a.it");
            _ = list.Songs.Add("Songs\\g619-no-such-b.it");
            list.Songs.EndUpdate();
            Assert.Equal(0, list.Songs.Count);
            Assert.Equal(0, list.SongNames.Count);
            string[] lines = Warnings(logs);
            Assert.Equal(2, lines.Length);
            Assert.Equal("Song list has no song Songs\\g619-no-such-b.it.", lines[0]);
            Assert.Equal("Song list has no song Songs\\g619-no-such-a.it.", lines[1]);
            list.Songs.BeginUpdate();
            _ = list.Songs.Add("Songs\\g619-no-such-a.it");
            _ = list.Songs.Add("Songs\\g619-no-such-b.it");
            list.Songs.EndUpdate();
            Assert.Equal(2, Warnings(logs).Length);
        }
        finally
        {
            list.Dispose();
        }
    }

    [Fact]
    public void UnreadableSoundFileNamesTheFileOnce()
    {
        SoundSystem? previousSystem = AudioHost.SoundSystem;
        SampleDataList? previousData = AudioHost.SampleDataList;
        try
        {
            AudioHost.SampleDataList = [];
            AudioHost.SoundSystem = new UnreadableSampleSystem();
            using CollectingLoggerFactory logs = new();
            using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
            Assert.Null(AudioPlayback.PlaySample("Sounds\\g619-missing.wav"));
            Assert.Null(AudioPlayback.PlaySample("Sounds\\g619-missing.wav"));
            Assert.Null(AudioPlayback.PlaySample("Sounds\\g619-missing-b.wav", volume: 1, looped: false, delay: 0, panning: SamplePanning.Center, callback: null));
            Assert.Null(AudioPlayback.PlaySample("Sounds\\g619-missing-b.wav", volume: 1, looped: false, delay: 0, panning: SamplePanning.Center, callback: null));
            string[] lines = Warnings(logs);
            Assert.Equal(2, lines.Length);
            Assert.Contains("Sound file Sounds\\g619-missing.wav did not play.", collection: lines);
            Assert.Contains("Sound file Sounds\\g619-missing-b.wav did not play.", collection: lines);
        }
        finally
        {
            AudioHost.SoundSystem = previousSystem;
            AudioHost.SampleDataList = previousData;
        }
    }

    [Fact]
    public void SampleKeepsAnAccentReplacesAControlAndCutsAtForty()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-sample.ilb", count: 32);
        try
        {
            _ = font.GetTextWidth("Aé\nB");
            string[] lines = Warnings(logs);
            Assert.Contains("glyph-miss-sample.ilb has no glyph for U+0041 'A' (code 65) in \"Aé?B\".", collection: lines);
            Assert.Contains("glyph-miss-sample.ilb has no glyph for U+00E9 (code 233) in \"Aé?B\".", collection: lines);
            Assert.Contains("glyph-miss-sample.ilb has no glyph for U+000A (code 10) in \"Aé?B\".", collection: lines);
            Assert.Contains("glyph-miss-sample.ilb has no glyph for U+0042 'B' (code 66) in \"Aé?B\".", collection: lines);
            Assert.Equal(4, lines.Length);
        }
        finally
        {
            font.Dispose();
        }

        using CollectingLoggerFactory exactLogs = new();
        using IDisposable exactScope = RtlHost.IsolateLoggerFactory(exactLogs);
        ImageLibraryFont exactFont = Font("glyph-miss-exact.ilb", count: 32);
        try
        {
            string forty = new('A', count: 40);
            _ = exactFont.GetTextWidth(forty);
            string exact = Assert.Single(Warnings(exactLogs));
            Assert.Equal($"glyph-miss-exact.ilb has no glyph for U+0041 'A' (code 65) in \"{forty}\".", exact);
        }
        finally
        {
            exactFont.Dispose();
        }

        using CollectingLoggerFactory cutLogs = new();
        using IDisposable cutScope = RtlHost.IsolateLoggerFactory(cutLogs);
        ImageLibraryFont cut = Font("glyph-miss-cut.ilb", count: 32);
        try
        {
            string longText = new('A', count: 41);
            _ = cut.GetTextWidth(longText);
            string cutLine = Assert.Single(Warnings(cutLogs));
            string prefix = new('A', count: 37);
            string sample = prefix + "...";
            Assert.Equal($"glyph-miss-cut.ilb has no glyph for U+0041 'A' (code 65) in \"{sample}\".", cutLine);
        }
        finally
        {
            cut.Dispose();
        }
    }

    [Fact]
    public void ASampleDoesNotSplitASurrogatePair()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-surrogate.ilb", count: 32);
        try
        {
            string text = new string('A', count: 36) + "\uD800\uDC00ZZZZ";
            _ = font.GetTextWidth(text);
            string sample = new string('A', count: 36) + "...";
            string[] lines = Warnings(logs);
            Assert.NotEmpty(lines);
            Assert.All(lines, line => Assert.Contains($"in \"{sample}\".", line, comparisonType: StringComparison.Ordinal));
            Assert.DoesNotContain("\uD800", string.Join(separator: "\n", value: lines), comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void OtherDrawPathsNameAMissAndASpaceStaysQuiet()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-paths.ilb", count: 32);
        try
        {
            _ = font.GetTextHeight("E ");
            font.ShowText(0, 0, text: "D ", lockedSurface: default);
            font.SetText(0, 0, text: "F ", lockedSurface: default, mode: SetTextModes.None, showInfo: default);
            _ = font.GetTextWidth(" ");
            string[] lines = Warnings(logs);
            Assert.Contains("glyph-miss-paths.ilb has no glyph for U+0045 'E' (code 69) in \"E \".", collection: lines);
            Assert.Contains("glyph-miss-paths.ilb has no glyph for U+0044 'D' (code 68) in \"D \".", collection: lines);
            Assert.Contains("glyph-miss-paths.ilb has no glyph for U+0046 'F' (code 70) in \"F \".", collection: lines);
            Assert.Equal(3, lines.Length);
        }
        finally
        {
            font.Dispose();
        }
    }

    [Fact]
    public void MiddleDotHasNoQuotedCharacter()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        ImageLibraryFont font = Font("glyph-miss-dot.ilb", count: 32);
        try
        {
            _ = font.GetTextWidth("·");
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("glyph-miss-dot.ilb has no glyph for U+00B7 (code 183) in \"·\".", line);
        }
        finally
        {
            font.Dispose();
        }
    }

    private static ImageLibraryFont Font(string fileName, int count)
    {
        return new(null!)
        {
            FileName = fileName,
            Count = count,
        };
    }

    private static WeakReference MissAndDrop()
    {
        ImageLibraryFont font = Font("glyph-miss-collect.ilb", count: 1);
        _ = font.GetTextWidth("A");
        return new WeakReference(font);
    }

    private sealed class UnreadableSampleSystem : SoundSystem
    {
        protected internal override SampleDataClass SampleDataClass()
            => new(name: "unreadable", create: MissingFile, createEx: MissingMemory);

        public override bool SfxEnabled => true;

        private static SampleData MissingFile(string name) => throw new FileNotFoundException(name);

        private static SampleData MissingMemory(in WaveFormat format, object data, int size)
        {
            _ = format;
            _ = data;
            _ = size;
            throw new InvalidOperationException();
        }
    }

    private sealed class StopCountSystem : SoundSystem
    {
        private readonly string _playing;

        internal StopCountSystem(string playing) => _playing = playing;

        internal int StopCount { get; private set; }

        public override bool PlaySong(string fileName, int fadeOut, int fadeIn, bool loop)
        {
            _ = fadeOut;
            _ = fadeIn;
            _ = loop;
            return fileName == _playing;
        }

        public override bool StopSong()
        {
            StopCount += 1;
            return true;
        }
    }

    private static string[] Warnings(CollectingLoggerFactory logs)
        => [.. logs.Entries.Where(static entry => entry.EventId.Id == 35_509 && IsMiss(entry.Text)).Select(static entry => entry.Text)];

    private static bool IsMiss(string text)
        => text.Contains(value: "has no ", comparisonType: StringComparison.Ordinal)
            || text.Contains(value: "did not play.", comparisonType: StringComparison.Ordinal);

    private readonly record struct LogEntry(EventId EventId, LogLevel Level, string Text);

    private sealed class CollectingLoggerFactory : ILoggerFactory
    {
        private readonly ConcurrentQueue<LogEntry> _entries = new();

        public LogEntry[] Entries => [.. _entries];

        public ILogger CreateLogger(string categoryName) => new Collector(_entries);

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }

        private sealed class Collector(ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => entries.Enqueue(new LogEntry(eventId, Level: logLevel, Text: formatter(state, exception)));
        }
    }
}
