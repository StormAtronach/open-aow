// Translated from ImageLib.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Formats.Tree;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Draw.Images;

// an animation of the images of a library, one layer of a chain sorted by layer. FOwner,
// FLayer, FNext (the next layer), FImageLibrary (linked by LinkToIL: FImageLibraryName from the
// manager of FOwner, or the library of FOwner), FImageLibraryName, FSequenceSpeed (frames per
// image - 1), FSequenceMode, FFrameTable (the image indices of smFrameTable and
// smRndFrameTable), FImageIndex (the image of smNone, the random start of smRandom and
// smRndFrameTable), _offsetX, _offsetY, _lastFrame, _speedCount, _frameCounter
public sealed class ImageSequence(ImageSequenceList? owner) : IDisposable
{
    private byte _layer;
    private string _imageLibraryName = "";
    private byte _sequenceSpeed;
    private SequenceMode _sequenceMode;
    private int _imageIndex;
    private int _offsetX;
    private int _offsetY;
    private int _lastFrame;
    private int _frameCounter;

    // ImageLib.pas:8606
    internal void SetImageLibraryName(string name)
    {
        ReleaseImageLibrary();
        _imageLibraryName = name;
        if (Owner.Linked)
        {
            LinkToImageLibrary();
        }
    }

    // ImageLib.pas:8613
    internal void SetSequenceMode(SequenceMode mode)
    {
        if (mode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable && FrameTableOrNull is null)
        {
            FrameTable = new FrameTableList();
        }

        _sequenceMode = mode;
    }

    // ImageLib.pas:8559
    public void Dispose()
    {
        ReleaseImageLibrary();
        Next?.Dispose();
    }

    // ImageLib.pas:8567
    public ImageSequence Copy(ImageSequenceList owner)
    {
        MemoryStream stream = new();
        ImageSequence result;
        try
        {
            result = new ImageSequence(owner);
            SaveToStream(stream);
            stream.Position = 0;
            result.LoadFromStream(stream);
        }
        finally
        {
            stream.Dispose();
        }

        return result;
    }

    // ImageLib.pas:8582
    public LibraryImage? GetPreviewImage()
    {
        LibraryImage? result = null;
        if (FrameTableOrNull is not null && FrameTable.Count != 0)
        {
            result = ImageLibrary.GetSafe(FrameTable.List[0]);
        }

        if (_sequenceMode == SequenceMode.None)
        {
            result = ImageLibrary.GetSafe(_imageIndex);
        }

        if (result is null)
        {
            int index = 0;
            while (index != ImageLibrary.Count && result is null)
            {
                result = ImageLibrary[index];
                index += 1;
            }
        }

        return result;
    }

    // ImageLib.pas:8620
    public Rect GetDimensions()
    {
        // The out value is assigned before its members are written.
        Rect dimensions = default;
        if (ImageLibraryOrNull is not null)
        {
            Rect imageDimensions;
            LibraryImage? image;
            switch (_sequenceMode)
            {
                case SequenceMode.FrameTable:
                case SequenceMode.RandomFrameTable:
                    {
                        for (int i = 0, last = FrameTable.Count - 1; i <= last; i++)
                        {
                            int imageIndex = FrameTable[i];
                            image = ImageLibrary.GetSafe(imageIndex);
                            if (image is not null)
                            {
                                imageDimensions = image.GetVisualDimensions();
                                _ = dimensions.Union(right: imageDimensions, result: out dimensions);
                            }
                        }
                    }

                    break;
                case SequenceMode.Up:
                case SequenceMode.UpDown:
                case SequenceMode.Random:
                    {
                        for (int i = 0, last = ImageLibrary.Count - 1; i <= last; i++)
                        {
                            image = ImageLibrary.GetSafe(i);
                            if (image is not null)
                            {
                                imageDimensions = image.GetVisualDimensions();
                                _ = dimensions.Union(right: imageDimensions, result: out dimensions);
                            }
                        }
                    }

                    break;
                case SequenceMode.None:
                    image = ImageLibrary.GetSafe(_imageIndex);
                    if (image is not null)
                    {
                        dimensions = image.GetVisualDimensions();
                    }

                    break;
                default:
                    break;
            }

            dimensions.Left += _offsetX;
            dimensions.Right += _offsetX;
            dimensions.Top += _offsetY;
            dimensions.Bottom += _offsetY;
        }
        return dimensions;
    }

    // ImageLib.pas:8666
    public int TotalSequenceFrames => _sequenceMode switch
    {
        SequenceMode.FrameTable => FrameTable.Count * (_sequenceSpeed + 1),
        SequenceMode.Up => ImageLibrary.Count * (_sequenceSpeed + 1),
        SequenceMode.UpDown => ImageLibrary.Count * (_sequenceSpeed + 1) * 2,
        SequenceMode.None or SequenceMode.Random or SequenceMode.RandomFrameTable or _ => _sequenceSpeed + 1,
    };

    // ImageLib.pas:8677
    public int GetFrameIndex(int frame, int offset)
    {
        int result;
        if (frame >= 0)
        {
            if (_sequenceMode != SequenceMode.None)
            {
                switch (_sequenceMode)
                {
                    case SequenceMode.FrameTable:
                        if (frame != _lastFrame)
                        {
                            if (SpeedCount == 0)
                            {
                                _frameCounter = (_frameCounter + 1) & 0xFF_FF_FF;
                                SpeedCount = _sequenceSpeed;
                            }
                            else
                            {
                                SpeedCount = (byte)(SpeedCount - 1);
                            }

                            _lastFrame = frame;
                        }

                        result = _frameCounter + offset;
                        if (FrameTable.Count != 0)
                        {
                            result %= FrameTable.Count;
                            return FrameTable.List[result];
                        }
                        else
                        {
                            return -1;
                        }
                    case SequenceMode.Up:
                        if (frame != _lastFrame)
                        {
                            if (SpeedCount == 0)
                            {
                                _frameCounter = (_frameCounter + 1) & 0xFF_FF_FF;
                                SpeedCount = _sequenceSpeed;
                            }
                            else
                            {
                                SpeedCount = (byte)(SpeedCount - 1);
                            }

                            _lastFrame = frame;
                        }

                        result = _frameCounter + offset;
                        result %= ImageLibrary.Count;
                        break;
                    case SequenceMode.UpDown:
                        if (frame != _lastFrame)
                        {
                            if (SpeedCount == 0)
                            {
                                _frameCounter = (_frameCounter + 1) & 0xFF_FF_FF;
                                SpeedCount = _sequenceSpeed;
                            }
                            else
                            {
                                SpeedCount = (byte)(SpeedCount - 1);
                            }

                            _lastFrame = frame;
                        }

                        result = (_frameCounter + offset) % ((ImageLibrary.Count - 1) * 2);
                        return Math.Abs(result - (ImageLibrary.Count - 2));
                    case SequenceMode.RandomFrameTable:
                        if (frame != _lastFrame && frame % (_sequenceSpeed + 1) == 0)
                        {
                            _imageIndex = PresentationRandom.Draw(FrameTable.Count);
                            _lastFrame = frame;
                        }

                        return FrameTable.Count != 0 ? FrameTable.List[(_imageIndex + offset) % FrameTable.Count] : -1;
                    case SequenceMode.Random:
                        if (frame != _lastFrame && frame % (_sequenceSpeed + 1) == 0)
                        {
                            _imageIndex = PresentationRandom.Draw(ImageLibrary.Count);
                            _lastFrame = frame;
                        }

                        return (_imageIndex + offset) % ImageLibrary.Count;
                    case SequenceMode.None:
                    default:
                        return -1;
                }
            }
            else
            {
                return _imageIndex;
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    // ImageLib.pas:8768
    public int GetUnloopedFrameIndex(int frame)
    {
        int result;
        if (frame >= 0)
        {
            if (_sequenceMode != SequenceMode.None)
            {
                switch (_sequenceMode)
                {
                    case SequenceMode.FrameTable:
                        result = frame / (_sequenceSpeed + 1);
                        return result < FrameTable.Count ? FrameTable.List[result] : -1;
                    case SequenceMode.Up:
                        result = frame / (_sequenceSpeed + 1);
                        if (result >= ImageLibrary.Count)
                        {
                            return -1;
                        }

                        break;
                    case SequenceMode.UpDown:
                        return -1;
                    case SequenceMode.RandomFrameTable:
                        return -1;
                    case SequenceMode.Random:
                        return -1;
                    case SequenceMode.None:
                    default:
                        return -1;
                }
            }
            else
            {
                return _imageIndex;
            }
        }
        else
        {
            return -1;
        }

        return result;
    }

    // ImageLib.pas:8803
    public void LinkToImageLibrary()
    {
        if (ImageLibraryOrNull is not null)
        {
            ReleaseImageLibrary();
        }

        ImageLibrary = !IsEmpty(_imageLibraryName)
            // A list whose sequences name a library has the manager of its game set.
            ? Owner.ImageLibraryManager!.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName)
            : Owner.ImageLibrary;
    }

    // ImageLib.pas:8812
    public void ReleaseImageLibrary()
    {
        if (ImageLibraryOrNull is not null)
        {
            if (!IsEmpty(_imageLibraryName))
            {
                Owner.ImageLibraryManager!.ReleaseImageLibrary(ImageLibraryManagerCategories.Disk, fileName: _imageLibraryName);
            }

            ImageLibrary = null;
        }
    }

    // ImageLib.pas:8822
    public void SaveToStream(Stream stream)
    {
        LibraryDrawing.WriteStringToStream(_imageLibraryName, stream);
        stream.Write(Bytes.Of(ref _layer));
        stream.Write(Bytes.Of(ref _sequenceSpeed));
        stream.Write(Bytes.Of(ref _sequenceMode));
        stream.Write(Bytes.Of(ref _imageIndex));
        stream.Write(Bytes.Of(ref _offsetX));
        stream.Write(Bytes.Of(ref _offsetY));
        if (_sequenceMode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable)
        {
            FrameTable.SaveToStream(stream);
        }

        bool hasNext = Next is not null;
        stream.Write(Bytes.Of(ref hasNext));
        Next?.SaveToStream(stream);
    }

    // ImageLib.pas:8839
    public void LoadFromStream(Stream stream)
    {
        bool hasNext = default;
        ReleaseImageLibrary();
        LibraryDrawing.ReadStringFromStream(ref _imageLibraryName, stream);
        stream.ReadExactly(Bytes.Of(ref _layer));
        stream.ReadExactly(Bytes.Of(ref _sequenceSpeed));
        stream.ReadExactly(Bytes.Of(ref _sequenceMode));
        stream.ReadExactly(Bytes.Of(ref _imageIndex));
        stream.ReadExactly(Bytes.Of(ref _offsetX));
        stream.ReadExactly(Bytes.Of(ref _offsetY));
        if (_sequenceMode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable)
        {
            if (FrameTableOrNull is null)
            {
                FrameTable = new FrameTableList();
            }

            FrameTable.LoadFromStream(stream);
            _imageIndex = PresentationRandom.Draw(FrameTable.Count);
        }

        stream.ReadExactly(Bytes.Of(ref hasNext));
        if (hasNext)
        {
            Next = new ImageSequence(Owner);
            Next.LoadFromStream(stream);
        }
    }

    /// <summary>The layers of this chain as <see cref="SaveToStream"/> writes them.</summary>
    internal List<SequenceLayer> SaveLayers()
    {
        List<SequenceLayer> layers = [];
        for (ImageSequence? sequence = this; sequence is not null; sequence = sequence.Next)
        {
            FrameTable? frames = null;
            if (sequence._sequenceMode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable)
            {
                frames = new FrameTable(Default: sequence.FrameTable.DefaultValue, Items: sequence.FrameTable.List.AsSpan(0, length: sequence.FrameTable.Count).ToArray());
            }

            layers.Add(new SequenceLayer
            {
                Library = sequence._imageLibraryName,
                Layer = sequence._layer,
                Speed = sequence._sequenceSpeed,
                Mode = (byte)sequence._sequenceMode,
                ImageIndex = sequence._imageIndex,
                OffsetX = sequence._offsetX,
                OffsetY = sequence._offsetY,
                Frames = frames,
            });
        }

        return layers;
    }

    /// <summary>
    /// <see cref="LoadFromStream"/> from the stored layer at <paramref name="index"/> and the
    /// layers after it. A frame-table layer draws its image index from the picture generator after
    /// its frame table, before the next layer, as the stream load does.
    /// </summary>
    internal void LoadLayers(IReadOnlyList<SequenceLayer> layers, int index)
    {
        SequenceLayer stored = layers[index];
        ReleaseImageLibrary();
        _imageLibraryName = stored.Library;
        _layer = stored.Layer;
        _sequenceSpeed = stored.Speed;
        _sequenceMode = (SequenceMode)stored.Mode;
        _imageIndex = stored.ImageIndex;
        _offsetX = stored.OffsetX;
        _offsetY = stored.OffsetY;
        if (_sequenceMode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable)
        {
            if (FrameTableOrNull is null)
            {
                FrameTable = new FrameTableList();
            }

            // The stored layer of a frame table mode has its frame table.
            FrameTable.LoadItems(stored.Frames!.Default, stored.Frames.Items);
            _imageIndex = PresentationRandom.Draw(FrameTable.Count);
        }

        if (index + 1 < layers.Count)
        {
            Next = new ImageSequence(Owner);
            Next.LoadLayers(layers, index: index + 1);
        }
    }

    // ImageLib.pas:8865
    public void SaveToIniFile(string section, IniFile iniFile)
        /* TODO: Implement IniFiles.WriteString in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:8880
    public void LoadFromIniFile(string section, IniFile iniFile)
        /* TODO: Implement IniFiles.ReadString in the platform or editor service. */
        => throw new NotImplementedException();

    // A sequence without a list is never linked to a library and names none.
    public ImageSequenceList Owner { get; } = owner!;
    public byte Layer { get => _layer; set => _layer = value; }
    public ImageSequence? Next { get; set; }
    // LinkToImageLibrary sets it and ReleaseImageLibrary clears it. The game links the sequences of its set
    // before it draws one. A reader that runs for a sequence that is not linked asks ImageLibraryOrNull.
    [AllowNull]
    public CustomImageLibrary ImageLibrary { get; private set; }

    public CustomImageLibrary? ImageLibraryOrNull => ImageLibrary;
    public string ImageLibraryName { get => _imageLibraryName; set => SetImageLibraryName(value); }
    public byte SequenceSpeed { get => _sequenceSpeed; set => _sequenceSpeed = value; }
    public byte SpeedCount { get; private set; }
    public SequenceMode SequenceMode { get => _sequenceMode; internal set => SetSequenceMode(value); }
    // Only the two frame table modes have a table, and they set it with the mode. A test asks FrameTableOrNull.
    [AllowNull]
    public FrameTableList FrameTable { get; private set; }

    public FrameTableList? FrameTableOrNull => FrameTable;
    public int ImageIndex { get => _imageIndex; set => _imageIndex = value; }
    public int OffsetX { get => _offsetX; set => _offsetX = value; }
    public int OffsetY { get => _offsetY; set => _offsetY = value; }

    internal static void BlitImageSequence(ImageSequence? sequence, int x, int y, in Rect rectangle, int frame, Color backgroundColor)
    {
        LockedSurface lockedSurface = default;
        Dib16Surface surface = new(rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top, pixelFormatId: PixelFormat.Rgb565);
        _ = surface.Clear(backgroundColor);
        _ = surface.Lock(ref lockedSurface);
        while (sequence is not null)
        {
            int index = sequence.GetUnloopedFrameIndex(frame);
            if (index != -1 && sequence.ImageLibraryOrNull is not null && ImageDraw.Optional(sequence.ImageLibrary, index: index) is { } drawnImage)
            {
                drawnImage.Show(x + sequence._offsetX, y + sequence._offsetY, lockedSurface);
            }

            sequence = sequence.Next;
        }

        _ = surface.Unlock();
        /* TODO: Implement cell or array backing for this address. */
        throw new NotImplementedException();
    }
}
