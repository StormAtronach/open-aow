using System.Reflection;
using System.Runtime.CompilerServices;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Grids;

namespace Aow.Game.Tests;

// Issue 606. ShowLooped skips a hole. The miss names the caller, the library and the index.
// The sink records every miss, including a repeat. The log line stays once.
[Collection("Engine")]
[EngineState]
public sealed class ImageMissTests
{
    [Fact]
    public void ShowLoopedNamesAMissingImage()
    {
        using ImageMissRecorder recorder = new();
        CustomImageLibrary library = new(null);
        try
        {
            library.FileName = "image-miss-loop.ilb";
            library.Count = 2;
            library.SetImage(0, image: new LibraryImage(library));
            ImageSequenceList list = new(null, imageLibrary: null);
            ImageSequence sequence = new(list);
            FieldInfo libraryField = MemberNames.Field(typeof(ImageSequence), name: "ImageLibrary")
                ?? throw new MissingFieldException(className: nameof(ImageSequence), fieldName: "ImageLibrary");
            libraryField.SetValue(sequence, value: library);
            sequence.SequenceMode = SequenceMode.None;
            sequence.ImageIndex = 1;
            _ = list.Add(sequence);
            list.ShowLooped(0, 0, 0, frame: 0, lockedSurface: default);
            list.ShowLooped(0, 0, 0, frame: 0, lockedSurface: default);
            Assert.Equal(2, recorder.Misses.Count);
            RecordedImageMiss first = recorder.Misses[0];
            Assert.Equal(first, recorder.Misses[1]);
            Assert.Contains(expectedSubstring: "ShowLooped", actualString: first.Miss.Caller);
            Assert.Equal("image-miss-loop.ilb", first.Miss.LibraryName);
            Assert.Equal(1, first.Miss.Index);
            Assert.True(first.Miss.Skipped);
        }
        finally
        {
            library.Dispose();
        }
    }

    // A null child and a null library carry no library identity. Two callers at one index are two misses.
    [Fact]
    public void TwoCallersAtOneIndexRecordBoth()
    {
        using ImageMissRecorder recorder = new();
        Catch(AskChild);
        Catch(AskChildToo);
        Catch(AskNullLibrary);
        Catch(AskNullLibraryToo);
        Assert.Equal(4, recorder.Misses.Count);
        Assert.Contains(recorder.Misses, filter: recorded => recorded.Miss.Caller.EndsWith(".AskChild", comparisonType: StringComparison.Ordinal));
        Assert.Contains(recorder.Misses, filter: recorded => recorded.Miss.Caller.EndsWith(".AskChildToo", comparisonType: StringComparison.Ordinal));
        Assert.Contains(recorder.Misses, filter: recorded => recorded.Miss.Caller.EndsWith(".AskNullLibrary", comparisonType: StringComparison.Ordinal));
        Assert.Contains(recorder.Misses, filter: recorded => recorded.Miss.Caller.EndsWith(".AskNullLibraryToo", comparisonType: StringComparison.Ordinal));
    }

    // The once-per-image record keeps the file name, not the library, so the library can be collected.
    [Fact]
    public void LibraryIsCollectableAfterAMiss()
    {
        WeakReference reference = MissAndDrop();
        GC.Collect(GC.MaxGeneration, mode: GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, mode: GCCollectionMode.Forced, blocking: true, compacting: true);
        Assert.False(reference.IsAlive);
    }

    // A reference at or past the image count is a named miss, not an index exception inside Get.
    [Fact]
    public void CorruptReferenceNamesTheMiss()
    {
        using ImageMissRecorder recorder = new();
        CustomImageLibrary library = new(null);
        try
        {
            library.FileName = "image-miss-border.ilb";
            library.Count = 1;
            library.SetImageReference(0, reference: 64);
            LibraryImage? image = ImageDraw.Optional(library, index: 0);
            Assert.Null(image);
            RecordedImageMiss recorded = Assert.Single(recorder.Misses);
            Assert.Contains(expectedSubstring: "CorruptReferenceNamesTheMiss", actualString: recorded.Miss.Caller);
            Assert.Equal("image-miss-border.ilb", recorded.Miss.LibraryName);
            Assert.Equal(0, recorded.Miss.Index);
            Assert.True(recorded.Miss.Skipped);
        }
        finally
        {
            library.Dispose();
        }
    }

    // A fog tile with an empty slot names the scanner, the library and the index.
    [Fact]
    public void MissingFogTileNamesItself()
    {
        ImageLibrary library = new(new Component());
        DataSurface map = new(16, 16, pixelFormatId: PixelFormat.Rgb555, palette: null);
        DataSurface objects = new(16, 16, pixelFormatId: PixelFormat.Rgb555, palette: null);
        Scanner scanner = new(new Component());
        try
        {
            library.FileName = "image-miss-fog.ilb";
            library.Count = 2;
            Set(scanner, name: "_fogImageLibrary", value: library);
            Set(scanner, name: "_mapSurface", value: map);
            Set(scanner, name: "_objectSurface", value: objects);
            Set(scanner, name: "_mapWidth", value: 4);
            Set(scanner, name: "_mapHeight", value: 4);
            Set(scanner, name: "_winWidth", value: 16);
            Set(scanner, name: "_winHeight", value: 16);
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(scanner.SetSize);
            Assert.Contains(expectedSubstring: "Scanner.SetSize", actualString: error.Message);
            Assert.Contains(expectedSubstring: "image-miss-fog.ilb", actualString: error.Message);
            Assert.Contains(expectedSubstring: "index 0", actualString: error.Message);
        }
        finally
        {
            scanner.Dispose();
            objects.Dispose();
            map.Dispose();
            library.Dispose();
        }
    }

    // A present image and a valid reference follow allocate nothing on the hit path.
    [Fact]
    public void PresentDrawAllocatesNothing()
    {
        CustomImageLibrary library = new(null);
        try
        {
            library.Count = 2;
            library.SetImage(0, image: new LibraryImage(library));
            library.SetImageReference(1, reference: 0);
            for (int i = 0; i < 10_000; i++)
            {
                _ = ImageDraw.Required(library, index: 0);
                _ = ImageDraw.Required(library, index: 1);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000_000; i++)
            {
                _ = ImageDraw.Required(library, index: 0);
                _ = ImageDraw.Required(library, index: 1);
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            library.Dispose();
        }
    }

    // A repeat miss with no sink walks no stack and builds no string.
    [Fact]
    public void RepeatMissAllocatesNothing()
    {
        Action<ImageMiss>? previous = ImageDraw.Sink;
        ImageDraw.Sink = null;
        CustomImageLibrary library = new(null);
        try
        {
            library.FileName = "image-miss-repeat.ilb";
            library.Count = 1;
            _ = ImageDraw.Optional(library, index: 0);
            for (int i = 0; i < 10_000; i++)
            {
                _ = ImageDraw.Optional(library, index: 0);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1_000_000; i++)
            {
                _ = ImageDraw.Optional(library, index: 0);
            }

            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        finally
        {
            library.Dispose();
            ImageDraw.Sink = previous;
        }
    }

    private static void Catch(Action ask)
    {
        try
        {
            ask();
        }
        catch (InvalidOperationException)
        {
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AskChild() => _ = ImageDraw.RequiredChild(image: null, index: 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AskChildToo() => _ = ImageDraw.RequiredChild(image: null, index: 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AskNullLibrary() => _ = ImageDraw.Required(library: null, index: 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AskNullLibraryToo() => _ = ImageDraw.Required(library: null, index: 0);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference MissAndDrop()
    {
        CustomImageLibrary library = new(null)
        {
            FileName = "image-miss-storm.ilb",
            Count = 1,
        };
        _ = ImageDraw.Optional(library, index: 0);
        return new WeakReference(library);
    }

    private static void Set(object target, string name, object value)
    {
        FieldInfo field = MemberNames.Field(target.GetType(), name: name)
            ?? throw new MissingFieldException(className: target.GetType().Name, fieldName: name);
        field.SetValue(target, value: value);
    }
}
