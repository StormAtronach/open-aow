#nullable disable warnings
// Translated from ImageLib.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Formats.Tree;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Draw.Images;

// the image sequences of the indices, each the first layer of a chain (nil for none). FLinked
// (the sequences are linked to their libraries), FILManager, FImageLibrary (the library of the
// sequences without a library name)
public sealed class ImageSequenceList(ImageLibraryManager? imageLibraryManager, CustomImageLibrary? imageLibrary) : DelphiList<ImageSequence>
{

    // { HSEngine's TMapObjectResource.MsgProc writes FILManager directly }

    // ImageLib.pas:8911
    public override void Dispose()
    {
        DestroyItems();
        base.Dispose();
    }

    // ImageLib.pas:8918
    // { The indices with a sequence, separated by commas }
    public string UsedIndexString()
    {
        string result = "";
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if (List[i] is not null)
            {
                result = $"{result}{i.ToString(CultureInfo.InvariantCulture)},";
            }
        }

        return !IsEmpty(result) ? Copy(result, index: 1, count: result.Length - 1) : result;
    }

    // ImageLib.pas:8928
    public void DestroyItems()
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            if (List[i] is not null)
            {
                ((List[i] ?? throw new NullReferenceException()) as IDisposable)?.Dispose();
            }

            Delete(i);
        }
    }

    // ImageLib.pas:8939
    public ImageSequence? GetLayerImageSequence(int index, int layer)
    {
        ImageSequence? result = index < Count ? List[index] : null;
        while (result is not null && layer != result.Layer)
        {
            result = result.Next;
        }

        return result;
    }

    // ImageLib.pas:8949
    // { Deletes the empty indices at the end; returns the last index with a sequence }
    public int ReduceCount()
    {
        int result = Count - 1;
        while (result >= 0 && List[result] is null)
        {
            Delete(result);
            result -= 1;
        }

        return result;
    }

    /// <summary>
    /// The entries <c>TImageSequenceList.SaveToStream</c> (ImageLib.pas:8986) writes, after the same
    /// <see cref="ReduceCount"/>.
    /// </summary>
    internal List<IReadOnlyList<SequenceLayer>?> SaveLayers()
    {
        _ = ReduceCount();
        List<IReadOnlyList<SequenceLayer>?> entries = [with(Count)];
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            entries.Add(List[i]?.SaveLayers());
        }

        return entries;
    }

    /// <summary>
    /// <c>TImageSequenceList.LoadFromStream</c> (ImageLib.pas:8959) from stored entries: the chains
    /// are built in entry and layer order, and each frame-table layer draws its image index from
    /// <c>Random</c> where the stream load draws it.
    /// </summary>
    internal void LoadLayers(IReadOnlyList<IReadOnlyList<SequenceLayer>?> entries)
    {
        DestroyItems();
        foreach (IReadOnlyList<SequenceLayer> layers in entries)
        {
            if (layers is not null)
            {
                ImageSequence sequence = new(this);
                sequence.LoadLayers(layers, index: 0);
                _ = Add(sequence);
            }
            else
            {
                _ = Add(null);
            }
        }

        if (Linked)
        {
            Linked = false;
            LinkToImageLibrary();
        }
    }

    // ImageLib.pas:9001
    public void SaveToIniFile(string section, IniFile iniFile)
        /* TODO: Implement IniFiles.WriteString in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:9016
    public void LoadFromIniFile(string section, IniFile iniFile)
        /* TODO: Implement IniFiles.ReadString in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:9044
    public ImageSequence? GetImageSequence(int index) => index >= 0 && index < Count ? List[index] : null;

    // ImageLib.pas:9052
    public void SetImageSequence(int index, ImageSequence? sequence)
    {
        while (index >= Count)
        {
            _ = Add(null);
        }

        if (List[index] is not null)
        {
            ((List[index] ?? throw new NullReferenceException()) as IDisposable)?.Dispose();
        }

        List[index] = sequence;
    }

    // ImageLib.pas:9059
    public int GetSubCount(int index)
    {
        int result = 0;
        ImageSequence? sequence = index < Count ? List[index] : null;

        while (sequence is not null)
        {
            sequence = sequence.Next;
            result += 1;
        }

        return result;
    }

    // ImageLib.pas:9076
    // { Original bug: a Sequence that is not in the chain runs past its end (nil dereference). }
    public int IndexOfSub(int index, ImageSequence sequence)
    {
        int result = 0;
        ImageSequence? currentSequence = index < Count ? List[index] : null;

        while (currentSequence != sequence)
        {
            currentSequence = currentSequence.Next;
            result += 1;
        }

        return currentSequence is null ? -1 : result;
    }

    // ImageLib.pas:9093
    public ImageSequence? GetSubImageSequence(int index, int subIndex)
    {
        int position = 0;
        ImageSequence? result = index < Count ? List[index] : null;

        while (result is not null && position != subIndex)
        {
            result = result.Next;
            position += 1;
        }

        return result;
    }

    // ImageLib.pas:9111
    // { Inserts Sequence into the chain of Index by its layer. Original bug: an existing layer is
    //   only detected after the first link, not at the head of the chain. }
    public void Add(int index, ImageSequence sequence)
    {
        ImageSequence? currentSequence = index < Count ? List[index] : null;

        if (currentSequence is not null)
        {
            ImageSequence? previous = null;
            while (currentSequence is not null && currentSequence.Layer < sequence.Layer)
            {
                previous = currentSequence;
                currentSequence = currentSequence.Next;
            }

            if (previous is not null)
            {
                if (currentSequence is not null && sequence.Layer == currentSequence.Layer)
                {
                    throw new InvalidOperationException("Layer does already exist");
                }

                previous.Next = sequence;
                sequence.Next = currentSequence;
            }
            else
            {
                List[index] = sequence;
                sequence.Next = currentSequence;
            }
        }
        else
        {
            SetImageSequence(index, sequence: sequence);
        }
    }

    // ImageLib.pas:9145
    // { Takes Sequence out of the chain of Index (it is not freed) }
    public void Delete(int index, ImageSequence sequence)
    {
        if (index < Count)
        {
            ImageSequence? previous = null;
            ImageSequence? currentSequence = List[index];
            while (currentSequence is not null && currentSequence != sequence)
            {
                previous = currentSequence;
                currentSequence = currentSequence.Next;
            }

            if (currentSequence is not null && currentSequence == sequence)
            {
                if (previous is not null)
                {
                    previous.Next = currentSequence.Next;
                }
                else
                {
                    List[index] = currentSequence.Next;
                }

                currentSequence.Next = null;
            }
        }
    }

    // ImageLib.pas:9169
    public void LinkToImageLibrary()
    {
        if (!Linked)
        {
            Linked = true;
            for (int i = 0, last = Count - 1; i <= last; i++)
            {
                ImageSequence? sequence = List[i];
                while (sequence is not null)
                {
                    sequence.LinkToImageLibrary();
                    sequence = sequence.Next;
                }
            }
        }
    }

    // ImageLib.pas:9189
    public void ReleaseImageLibrary()
    {
        if (Linked)
        {
            Linked = false;
            for (int i = 0, last = Count - 1; i <= last; i++)
            {
                ImageSequence? sequence = List[i];
                while (sequence is not null)
                {
                    sequence.ReleaseImageLibrary();
                    sequence = sequence.Next;
                }
            }
        }
    }

    // ImageLib.pas:9209
    public bool Animating()
    {
        bool result = false;
        int index = 0;
        while (index != Count && !result)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null && !result)
            {
                result = sequence.SequenceMode != SequenceMode.None;
                sequence = sequence.Next;
            }

            index += 1;
        }

        return result;
    }

    // ImageLib.pas:9228
    public LibraryImage? GetPreviewImage()
    {
        LibraryImage? result = null;
        int index = 0;
        while (index != Count && result is null)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null && result is null)
            {
                result = sequence.GetPreviewImage();
                sequence = sequence.Next;
            }

            index += 1;
        }

        return result;
    }

    // ImageLib.pas:9247
    public Rect GetDimensions(int index)
    {
        // The out value is assigned before its members are written.
        Rect dimensions = default;
        if (index < Count && index >= 0)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null)
            {
                Rect sequenceDimensions = sequence.GetDimensions();
                _ = dimensions.Union(right: sequenceDimensions, result: out dimensions);
                sequence = sequence.Next;
            }
        }
        return dimensions;
    }

    // ImageLib.pas:9270
    // { Shows the layers of Index for Frame without looping; returns False when no layer has an
    //   image for Frame }
    public bool Show(int index, int x, int y, int frame, in LockedSurface lockedSurface)
    {
        bool result = false;
        if (index < Count)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null)
            {
                int imageIndex = sequence.GetUnloopedFrameIndex(frame);
                if (imageIndex != -1)
                {
                    result = true;
                    if (ImageDraw.Optional(sequence.ImageLibrary, index: imageIndex) is { } drawnImage)
                    {
                        drawnImage.Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
                    }
                }

                sequence = sequence.Next;
            }
        }

        return result;
    }

    // ImageLib.pas:9293
    public int GetFramesCount(int index)
    {
        int result = 0;
        if (index < Count)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null)
            {
                int sequenceFrameCount = sequence.TotalSequenceFrames;
                if (sequenceFrameCount > result)
                {
                    result = sequenceFrameCount;
                }

                sequence = sequence.Next;
            }
        }

        return result;
    }

    // ImageLib.pas:9311
    public void ShowLooped(int index, int x, int y, int frame, in LockedSurface lockedSurface)
    {
        if (index < Count)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null)
            {
                int imageIndex = sequence.GetFrameIndex(frame, offset: 0);
                if (imageIndex != -1)
                {
                    if (ImageDraw.Optional(sequence.ImageLibrary, index: imageIndex) is { } drawnImage)
                    {
                        drawnImage.Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
                    }
                }

                sequence = sequence.Next;
            }
        }
    }

    // ImageLib.pas:9330
    public void ShowLooped(int index, int x, int y, int frame, int offset, in LockedSurface lockedSurface)
    {
        if (index < Count)
        {
            ImageSequence? sequence = List[index];
            while (sequence is not null)
            {
                int imageIndex = sequence.GetFrameIndex(frame, offset);
                if (imageIndex != -1)
                {
                    if (ImageDraw.Optional(sequence.ImageLibrary, index: imageIndex) is { } drawnImage)
                    {
                        drawnImage.Show(x + sequence.OffsetX, y + sequence.OffsetY, lockedSurface);
                    }
                }

                sequence = sequence.Next;
            }
        }
    }

    // ImageLib.pas:9350
    public void CopyToClipboard()
    {
    }

    // ImageLib.pas:9354
    public void PasteFromClipboard()
    {
    }

    public sealed class ImageSequencesAccessor(ImageSequenceList target)
    {
        // The image files of the game fill the slots the rules name, so the readers read on. An empty
        // slot still answers null. A reader that tests the slot asks GetImageSequence.
        [AllowNull]
        public ImageSequence this[int index] { get => target.GetImageSequence(index)!; set => target.SetImageSequence(index, sequence: value); }
    }

    public ImageSequencesAccessor ImageSequences => new(this);
    public bool Linked { get; private set; }
    public ImageLibraryManager? ImageLibraryManager { get; internal set; } = imageLibraryManager;
    public CustomImageLibrary? ImageLibrary { get; } = imageLibrary;

}
