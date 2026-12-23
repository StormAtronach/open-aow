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
    public void TextIndexPastTheEndNamesTheList()
    {
        using CollectingLoggerFactory logs = new();
        using IDisposable scope = RtlHost.IsolateLoggerFactory(logs);
        TextControl control = new(null);
        try
        {
            ArgumentOutOfRangeException first = Assert.Throws<ArgumentOutOfRangeException>(() => _ = control[4]);
            ArgumentOutOfRangeException second = Assert.Throws<ArgumentOutOfRangeException>(() => _ = control[4]);
            Assert.Equal("List index out of bounds (4) in TextControl.", first.Message);
            Assert.Equal(first.Message, second.Message);
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("TextControl has no text at index 4.", line);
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
            // One process writes the no-music line once. This test accepts the line when it is the first report, and an empty log when an earlier test already reported it.
            Assert.False(player.Play(0));
            Assert.False(player.Play(1));
            Assert.False(player.Play(0, fadeOut: 1, fadeIn: 1));
            SongList list = new(null!);
            try
            {
                _ = list.Songs.Add("Songs\\g619-no-such-a.it");
                _ = list.Songs.Add("Songs\\g619-no-such-b.it");
                string[] lines = Warnings(logs);
                Assert.True(lines.Length <= 1);
                if (lines.Length == 1)
                {
                    Assert.Equal("The song list has no music.", lines[0]);
                }

                int seen = lines.Length;
                Assert.False(player.Play(0));
                _ = list.Songs.Add("Songs\\g619-no-such-c.it");
                Assert.Equal(seen, Warnings(logs).Length);
            }
            finally
            {
                list.Dispose();
            }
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
    public void BadSongIndexNamesTheIndex()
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
            string line = Assert.Single(Warnings(logs));
            Assert.Equal("Song list has no song at index 4 in a list of 1.", line);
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
            SongList list = new(null!);
            try
            {
                list.Songs.BeginUpdate();
                _ = list.Songs.Add("g619-missing.it");
                _ = list.Songs.Add("g619-keep.txt");
                list.Songs.EndUpdate();
                list.Songs.BeginUpdate();
                list.Songs.Clear();
                _ = list.Songs.Add("g619-missing.it");
                _ = list.Songs.Add("g619-keep.txt");
                list.Songs.EndUpdate();
                string line = Assert.Single(Warnings(logs));
                Assert.Equal("Song list has no song g619-missing.it.", line);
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

    private static string[] Warnings(CollectingLoggerFactory logs)
        => [.. logs.Entries.Where(static entry => entry.EventId.Id == 35_509 && entry.Text.Contains(value: "has no ", comparisonType: StringComparison.Ordinal)).Select(static entry => entry.Text)];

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
