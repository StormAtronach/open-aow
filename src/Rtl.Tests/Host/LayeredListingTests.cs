using Aow.Platform;

namespace Aow.Rtl.Tests;

/// <summary>
/// A user path is resolved live. A file created, removed or renamed outside the game is seen on
/// the next lookup even when the directory's last write time is put back, and a name still
/// matches without regard to case. A deleted user file that shadowed a shipped file falls back
/// to the shipped file.
/// </summary>
public sealed class LayeredListingTests
{
    [Fact]
    public void AFileCreatedAfterALookupIsFound()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        File.WriteAllText(Path.Combine(fixture.User, "Save", "new.asg"), contents: "new");
        Assert.True(fixture.Files.FileExists(@"Save\NEW.asg"));
        using Stream stream = fixture.Files.Open(@"save/new.asg", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'n';
        Assert.Equal(expected, first);
        Assert.Contains(fixture.Files.Enumerate("Save"), entry => entry.Name == "new.asg");
        Assert.True(fixture.Files.FileExists(@"Images\a.ilb"));
    }

    [Fact]
    public void AFileDeletedAfterALookupIsMissed()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        File.Delete(Path.Combine(fixture.User, "Save", "old.asg"));
        Assert.False(fixture.Files.FileExists(@"Save\old.asg"));
        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => fixture.Files.Open(@"Save\old.asg", mode: FileOpenMode.Read));
        Assert.Contains("old.asg", error.Message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.True(fixture.Files.FileExists(@"Images\a.ilb"));
    }

    [Fact]
    public void ADifferentCaseCreatedAfterALookupMatches()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"SAVE\OLD.ASG"));
        File.WriteAllText(Path.Combine(fixture.User, "Save", "Mixed.asg"), contents: "mix");
        Assert.True(fixture.Files.FileExists(@"save\mixed.ASG"));
        using Stream stream = fixture.Files.Open(@"SAVE/MIXED.asg", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'm';
        Assert.Equal(expected, first);
    }

    [Fact]
    public void ACreateWithTheDirectoryStampPutBackIsFound()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        string save = Path.Combine(fixture.User, "Save");
        WithStampHeld(save, () => File.WriteAllText(Path.Combine(save, "new.asg"), contents: "new"));
        Assert.True(fixture.Files.FileExists(@"Save\new.asg"));
        using Stream stream = fixture.Files.Open(@"save/new.asg", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'n';
        Assert.Equal(expected, first);
        Assert.Contains(fixture.Files.Enumerate("Save"), entry => entry.Name == "new.asg");
    }

    [Fact]
    public void ADeleteWithTheDirectoryStampPutBackIsMissed()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        string save = Path.Combine(fixture.User, "Save");
        WithStampHeld(save, () => File.Delete(Path.Combine(save, "old.asg")));
        Assert.False(fixture.Files.FileExists(@"Save\old.asg"));
        FileNotFoundException error = Assert.Throws<FileNotFoundException>(() => fixture.Files.Open(@"Save\old.asg", mode: FileOpenMode.Read));
        Assert.Contains("old.asg", error.Message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(fixture.Files.Enumerate("Save"), entry => entry.Name == "old.asg");
    }

    [Fact]
    public void ARenameWithTheDirectoryStampPutBackIsSeen()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        string save = Path.Combine(fixture.User, "Save");
        WithStampHeld(save, () => File.Move(Path.Combine(save, "old.asg"), destFileName: Path.Combine(save, "kept.asg")));
        Assert.False(fixture.Files.FileExists(@"Save\old.asg"));
        Assert.True(fixture.Files.FileExists(@"Save\kept.asg"));
        using Stream stream = fixture.Files.Open(@"SAVE\KEPT.asg", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'o';
        Assert.Equal(expected, first);
        Assert.Contains(fixture.Files.Enumerate("Save"), entry => string.Equals(entry.Name, "kept.asg", comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ACaseOnlyRenameWithTheDirectoryStampPutBackStillOpens()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        string save = Path.Combine(fixture.User, "Save");
        WithStampHeld(save, () => File.Move(Path.Combine(save, "old.asg"), destFileName: Path.Combine(save, "OLD.asg")));
        Assert.True(fixture.Files.FileExists(@"save\old.asg"));
        using Stream stream = fixture.Files.Open(@"SAVE\old.ASG", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'o';
        Assert.Equal(expected, first);
    }

    [Fact]
    public void ASubdirectoryCreatedOutsideWithTheStampPutBackIsFound()
    {
        using ListingFixture fixture = new();
        Assert.True(fixture.Files.FileExists(@"Save\old.asg"));
        string save = Path.Combine(fixture.User, "Save");
        WithStampHeld(save, () =>
        {
            string nestedDirectory = Path.Combine(save, "Out");
            _ = Directory.CreateDirectory(nestedDirectory);
            File.WriteAllText(Path.Combine(nestedDirectory, "note.asg"), contents: "note");
        });
        Assert.True(fixture.Files.DirectoryExists(@"Save\Out"));
        Assert.True(fixture.Files.FileExists(@"Save\out\note.asg"));
        using Stream stream = fixture.Files.Open(@"save/OUT/note.asg", mode: FileOpenMode.Read);
        int first = stream.ReadByte();
        int expected = 'n';
        Assert.Equal(expected, first);
        Assert.Contains(fixture.Files.Enumerate("Save"), entry => string.Equals(entry.Name, "Out", comparisonType: StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ADeletedUserFileFallsBackToTheShippedFileWhenTheStampIsPutBack()
    {
        using ListingFixture fixture = new();
        string images = Path.Combine(fixture.User, "Images");
        _ = Directory.CreateDirectory(images);
        File.WriteAllText(Path.Combine(images, "a.ilb"), contents: "shadow");
        using (Stream warm = fixture.Files.Open(@"Images\a.ilb", mode: FileOpenMode.Read))
        {
            int first = warm.ReadByte();
            int expected = 's';
            Assert.Equal(expected, first);
        }

        WithStampHeld(images, () => File.Delete(Path.Combine(images, "a.ilb")));
        using Stream stream = fixture.Files.Open(@"images\a.ilb", mode: FileOpenMode.Read);
        int shipped = stream.ReadByte();
        int shippedExpected = 'i';
        Assert.Equal(shippedExpected, shipped);
        Assert.Equal("root", fixture.Files.Layer(@"Images\a.ilb"));
    }

    // This host refused fsutil file setCaseSensitiveInfo (access denied), so the pick is tested
    // on a name list. Both helpers take the ordinal-first of two names that differ only in case.
    [Fact]
    public void CaseTwinsPickTheOrdinalFirstName()
    {
        System.Reflection.MethodInfo match = typeof(LayeredFileSystem).GetMethod("OrdinalFirstMatch", bindingAttr: System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException("OrdinalFirstMatch is missing.");
        System.Reflection.MethodInfo entries = typeof(LayeredFileSystem).GetMethod("OrdinalFirstEntries", bindingAttr: System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException("OrdinalFirstEntries is missing.");
        string[] names = ["b.txt", "B.txt"];
        string foundName = Assert.IsType<string>(match.Invoke(obj: null, parameters: [names, "b.TXT"]));
        Assert.Equal("B.txt", foundName);
        // Relative names. A drive letter in this file fails the public hygiene check.
        string[] paths = [@"dir\b.txt", @"dir\B.txt"];
        string[] kept = [.. Assert.IsAssignableFrom<IEnumerable<string>>(entries.Invoke(obj: null, parameters: [paths]))];
        string winnerName = Assert.Single(kept);
        Assert.Equal(@"dir\B.txt", winnerName);
    }

    [Fact]
    public void AnExactLosingTwinLosesToTheOrdinalFirstName()
    {
        System.Reflection.MethodInfo choose = typeof(LayeredFileSystem).GetMethod("ChooseExistingName", bindingAttr: System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException("ChooseExistingName is missing.");
        string[] both = ["b.txt", "B.txt"];
        string foundName = Assert.IsType<string>(choose.Invoke(obj: null, parameters: [true, "b.txt", true, both]));
        Assert.Equal("B.txt", foundName);
        string exactName = Assert.IsType<string>(choose.Invoke(obj: null, parameters: [false, "b.txt", true, Array.Empty<string>()]));
        Assert.Equal("b.txt", exactName);
    }

    [Fact]
    public void ADeleteDuringLookupDoesNotThrow()
    {
        using ListingFixture fixture = new();
        string path = Path.Combine(fixture.User, "Save", "race.asg");
        File.WriteAllText(path, contents: "race");
        using CancellationTokenSource cancel = new();
        Thread deleter = new(() =>
        {
            while (!cancel.IsCancellationRequested)
            {
                try
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    else
                    {
                        File.WriteAllText(path, contents: "race");
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }
        })
        {
            IsBackground = true,
        };
        deleter.Start();
        int loopCount = 0;
        try
        {
            for (int i = 0; i < 300; i++)
            {
                _ = fixture.Files.FileExists(@"Save\race.asg");
                _ = fixture.Files.DirectoryExists("Save");
                _ = fixture.Files.GetAttributes(@"Save\race.asg");
                _ = fixture.Files.LastWriteTime(@"Save\race.asg");
                _ = fixture.Files.Layer(@"Save\race.asg");
                foreach (RtlFileEntry _ in fixture.Files.Enumerate("Save"))
                {
                }

                _ = fixture.Files.SetCurrentDirectory("Save");
                foreach (RtlFileEntry _ in fixture.Files.FindEntries(@"Save\*", attributes: 0))
                {
                }

                try
                {
                    Directory.Delete(Path.Combine(fixture.User, "Save"), recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }

                foreach (RtlFileEntry _ in fixture.Files.Enumerate("Save"))
                {
                }

                loopCount++;
            }
        }
        finally
        {
            cancel.Cancel();
            _ = deleter.Join(millisecondsTimeout: 2_000);
        }

        Assert.Equal(300, loopCount);
        _ = Assert.Throws<FileNotFoundException>(() => fixture.Files.Open(@"Save\missing-race.asg", mode: FileOpenMode.Read));
    }

    private static void WithStampHeld(string directory, Action change)
    {
        DateTime stamp = Directory.GetLastWriteTimeUtc(directory);
        change();
        Directory.SetLastWriteTimeUtc(directory, lastWriteTimeUtc: stamp);
        Assert.Equal(stamp, Directory.GetLastWriteTimeUtc(directory));
    }

    private sealed class ListingFixture : IDisposable
    {
        private readonly ProbeDirectory _probe = new();

        // The probe changed the process directory, so a throw here disposes it before it rethrows.
        internal ListingFixture()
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
