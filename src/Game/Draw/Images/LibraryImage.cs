#nullable disable warnings
// Translated from ImageLib.pas.
using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

// an image of an image library. FOwner, FDataLoaded (the discardable data, the pixels, are in
// memory), FDataPosition (of the discardable data in the library file, -1 for none), FDataSize,
// FReloadingEnabled, FVersion, FLoadMode, FDataWidth, FDataHeight (of the pixels), FWidth,
// FHeight (the visual size), FXshift, FYshift (of the pixels in the visual rectangle),
// FFileName, FFileIndex (where the image was grabbed), FShowInfo
public class LibraryImage : Persistent, ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 0;
    static byte ILibraryImageClass.ClassVersion => 3;
    static string ILibraryImageClass.Name => "Abstract Library Image";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary owner) => new(owner);

    public LibraryImageClass ImageClass => field ??= LibraryImageClass.Of(GetType());

    public virtual byte ClassVersion() => ImageClass.ClassVersion;
    public virtual string Name() => ImageClass.Name;

    private CustomImageLibrary? _owner;
    private int _dataPosition;
    private int _dataSize;
    private bool _reloadingEnabled;
    private byte _version;
    private LoadMode _loadMode;
    private int _dataWidth;
    private int _dataHeight;
    private int _width;
    private int _height;
    private int _xshift;
    private int _yshift;
    private string _fileName = "";
    private int _fileIndex;

    internal ShowInfo ShowInfoValue { get; set; }

    // ImageLib.pas:1613
    public virtual void SetOwner(CustomImageLibrary? owner)
    {
        if (owner != _owner && _owner is not null && !DataLoaded)
        {
            SetReloadingEnabled(false);
        }

        _owner = owner;
    }

    // ImageLib.pas:1877
    public virtual void SetLoadMode(LoadMode loadMode)
    {
        _loadMode = loadMode;
        if (_loadMode == LoadMode.LoadAlways && !DataLoaded)
        {
            LoadDiscardableImageData();
        }
    }

    // ImageLib.pas:1883
    public virtual Palette? GetPalette() => null;

    // ImageLib.pas:1888
    public virtual Palette? RemapPalette => null;

    // ImageLib.pas:1893
    public virtual bool Transparent => false;

    // ImageLib.pas:1656
    public virtual void SetReloadingEnabled(bool isEnabled)
    {
        if (!isEnabled && !DataLoaded)
        {
            LoadThisDiscardableImageFromFile();
        }

        _reloadingEnabled = isEnabled && !_reloadingEnabled ? throw new InvalidOperationException("Cannot turn on Reloading when disabled") : isEnabled;
    }

    // ImageLib.pas:1991
    public virtual void SetDefaultShowInfo(ShowInfo showInfo)
    {
        if (SupportShowMode(showInfo.ShowMode, pixelFormatId: 0))
        {
            ShowInfoValue = showInfo;
        }
    }

    // ImageLib.pas:1620
    public virtual void SetXshift(int xshift) => _xshift = xshift;

    // ImageLib.pas:1625
    public virtual void SetYshift(int yshift) => _yshift = yshift;

    // ImageLib.pas:1630
    public virtual void SetWidth(int width) => _width = width;

    // ImageLib.pas:1635
    public virtual void SetHeight(int height) => _height = height;

    // ImageLib.pas:1640
    public virtual Rect GetVisualDimensions() => new() { Left = 0, Right = _width, Top = 0, Bottom = _height };

    // ImageLib.pas:1702
    public virtual void ReadImageData(Stream stream)
    {
        stream.ReadExactly(Bytes.Of(ref _version));
        LibraryDrawing.ReadStringFromStream(ref _fileName, stream);
        stream.ReadExactly(Bytes.Of(ref _dataWidth));
        stream.ReadExactly(Bytes.Of(ref _dataHeight));
        stream.ReadExactly(Bytes.Of(ref _xshift));
        stream.ReadExactly(Bytes.Of(ref _yshift));
        stream.ReadExactly(Bytes.Of(ref _fileIndex));
        stream.ReadExactly(Bytes.Of(ref _loadMode));
        stream.ReadExactly(Bytes.Of(ref _dataSize));
        if (_version > 0)
        {
            if (_version >= 2)
            {
                stream.ReadExactly(Bytes.Of(ref _dataPosition));
            }

            stream.ReadExactly(Bytes.Of(ref _width));
            stream.ReadExactly(Bytes.Of(ref _height));
        }
        else
        {
            _width = _dataWidth + _xshift;
            _height = _dataHeight + _yshift;
        }

        if (_version >= 3)
        {
            ShowInfo showInfo = ShowInfoValue;
            _ = showInfo.ReadImage(stream, exact: false);
            ShowInfoValue = showInfo;
        }
    }

    // ImageLib.pas:1727
    public virtual void WriteImageData(Stream stream)
    {
        byte classVersion = ClassVersion();
        stream.Write(Bytes.Of(ref classVersion));
        LibraryDrawing.WriteStringToStream(_fileName, stream);
        stream.Write(Bytes.Of(ref _dataWidth));
        stream.Write(Bytes.Of(ref _dataHeight));
        stream.Write(Bytes.Of(ref _xshift));
        stream.Write(Bytes.Of(ref _yshift));
        stream.Write(Bytes.Of(ref _fileIndex));
        stream.Write(Bytes.Of(ref _loadMode));
        stream.Write(Bytes.Of(ref _dataSize));
        stream.Write(Bytes.Of(ref _dataPosition));
        stream.Write(Bytes.Of(ref _width));
        stream.Write(Bytes.Of(ref _height));
        ShowInfo showInfo = ShowInfoValue;
        _ = showInfo.WriteImage(stream, exact: false);
        ShowInfoValue = showInfo;
    }

    // ImageLib.pas:1747
    public virtual void ReadDiscardableImageData(Stream stream) => DataLoaded = true;

    // ImageLib.pas:1752
    public virtual void WriteDiscardableImageData(Stream stream)
    {
    }

    // ImageLib.pas:1756
    public virtual void ReleaseDiscardableImageData() => DataLoaded = false;

    // Free-on-demand pixels stay loaded during play and on the title, so the next frame does not
    // reopen the library. The editor drops them after the draw that loaded them.
    protected void ReleaseAfterDraw()
    {
        if (_loadMode != LoadMode.LoadFreeOnDemand || !MapIsEditing())
        {
            return;
        }

        ReleaseDiscardableImageData();
    }

    // Play and the title keep pixels after the last link drops. The editor drops them.
    internal static bool MapIsEditing()
    {
        return (StrategicMap.Current is { } strategic && strategic.Status.Contains(HexSpriteMapStatuses.Editting))
            || (CombatMap.Current is { } combat && combat.Status.Contains(HexSpriteMapStatuses.Editting));
    }

    // ImageLib.pas:1761
    public virtual void LoadDiscardableImageData()
    {
        if (DataLoaded)
        {
            return;
        }

        // One read loads every image in the library and keeps those pixels for the session.
        // Memory holds every library touched. The first read pays for the whole file, and later
        // frames reuse the pixels. A damaged block of an image the session never draws fails
        // the first read of a sibling. The bulk read runs for a reloading owner, a map that is
        // not editing, and a loaded file name. SetLoadMode takes this path only for LoadAlways.
        // Both SaveToStream paths take it, and each releases this image again after the write
        // when the mode is LoadFreeOnDemand. The title screen takes this path, and so does a draw.
        if (_owner is { Reloading: true } owner && !MapIsEditing() && owner.LoadedFileName.Length > 0)
        {
            owner.LoadRemainingDiscardableImageData();
            if (DataLoaded)
            {
                return;
            }
        }

        LoadThisDiscardableImageFromFile();
    }

    internal void LoadThisDiscardableImageFromFile()
    {
        if (DataLoaded)
        {
            return;
        }

        Stream stream = new FastLoadFileStream(_owner.LoadedFileName);
        try
        {
            ReadDiscardableFrom(stream);
        }
        finally
        {
            stream?.Dispose();
        }
    }

    internal virtual void ReadDiscardableFrom(Stream stream)
    {
        if (DataLoaded)
        {
            return;
        }

        _ = stream.Seek(_dataPosition + _owner.DataOffset, origin: SeekOrigin.Begin);
        ReadDiscardableImageData(stream);
        DataLoaded = true;
    }

    // ImageLib.pas:1859
    public virtual void SaveToStream(Stream stream, Stream dataStream)
    {
        int savedPosition = _dataPosition;
        _dataPosition = (int)dataStream.Position;
        try
        {
            WriteImageData(stream);
        }
        finally
        {
            // The image reads its data from this position later.
            _dataPosition = savedPosition;
        }

        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            WriteDiscardableImageData(dataStream);
            if (_loadMode == LoadMode.LoadFreeOnDemand)
            {
                ReleaseDiscardableImageData();
            }
        }
        else
        {
            WriteDiscardableImageData(dataStream);
        }
    }

    // ImageLib.pas:1835
    public virtual void LoadFromStream(Stream stream, Stream dataStream)
    {
        ReadImageData(stream);
        if (_version >= 2)
        {
            if (_loadMode == LoadMode.LoadAlways || _owner is null || !_owner.Reloading || !_owner.Status.Contains(ImageLibraryStatuses.LoadingFromFile) || _dataPosition == -1)
            {
                if (_dataPosition != -1)
                {
                    dataStream.Position = _owner.DataOffset + _dataPosition;
                    ReadDiscardableImageData(dataStream);
                }
                else
                {
                    ReadDiscardableImageData(stream);
                }

                _reloadingEnabled = false;
            }
            else
            {
                _reloadingEnabled = true;
            }
        }
        else
        {
            throw new ArgumentException("Invalid image format");
        }
    }

    // ImageLib.pas:1985
    public virtual GraphicsResult RemapToPixelFormat(PixelFormat pixelFormatId) => throw new NotSupportedException("Surface format not supported");

    // ImageLib.pas:1685
    public virtual void Clear()
    {
        _version = ClassVersion();
        ReleaseDiscardableImageData();
        _dataSize = 0;
        DataLoaded = false;
        _dataPosition = -1;
        _dataSize = 0;
        _reloadingEnabled = false;
        _xshift = 0;
        _dataWidth = 0;
        _width = 0;
        _yshift = 0;
        _dataHeight = 0;
        _height = 0;
    }

    // ImageLib.pas:1596
    public LibraryImage(CustomImageLibrary? owner)
    {
        _dataPosition = -1;
        _reloadingEnabled = false;
        _loadMode = LoadMode.LoadOnDemand;
        ShowInfo opaqueShowInfo = ShowInfoValue;
        opaqueShowInfo.ShowMode = ShowMode.Opaque;
        ShowInfoValue = opaqueShowInfo;
        ShowInfo alphaShowInfo = ShowInfoValue;
        alphaShowInfo.BlendMode = BlendMode.Alpha;
        ShowInfoValue = alphaShowInfo;
        SetOwner(owner);
    }

    // ImageLib.pas:1979
    public virtual string Info()
    {
        string result = $"{Name()} {_width.ToString(CultureInfo.InvariantCulture)}x{_height.ToString(CultureInfo.InvariantCulture)}";
        if (Transparent)
        {
            result += " Transparent";
        }

        return result;
    }

    // ImageLib.pas:1670
    public virtual LibraryImage Copy()
    {
        MemoryStream stream = new();
        LibraryImage? result;
        try
        {
            WriteImageToStream(this, stream);
            stream.Position = 0;
            result = ImageStreams.ReadImageFromStream(stream, _owner);
            result.SetOwner(null);
        }
        finally
        {
            stream?.Dispose();
        }

        return result;
    }

    // ImageLib.pas:1778
    public virtual void SaveToStream(Stream stream)
    {
        int savedPosition = _dataPosition;
        _dataPosition = -1;
        try
        {
            WriteImageData(stream);
        }
        finally
        {
            _dataPosition = savedPosition;
        }

        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            WriteDiscardableImageData(stream);
            if (_loadMode == LoadMode.LoadFreeOnDemand)
            {
                ReleaseDiscardableImageData();
            }
        }
        else
        {
            WriteDiscardableImageData(stream);
        }
    }

    // ImageLib.pas:1796
    public virtual void LoadFromStream(Stream stream)
    {
        Clear();
        ReadImageData(stream);
        if (_version < 2)
        {
            _dataPosition = (int)stream.Position;
            if (_loadMode == LoadMode.LoadAlways || _owner is null || !_owner.Reloading || !_owner.Status.Contains(ImageLibraryStatuses.LoadingFromFile))
            {
                ReadDiscardableImageData(stream);
                _reloadingEnabled = false;
            }
            else
            {
                _ = stream.Seek(_dataSize, origin: SeekOrigin.Current);
                _reloadingEnabled = true;
            }
        }
        else
        {
            if (_loadMode == LoadMode.LoadAlways || _owner is null || !_owner.Reloading || !_owner.Status.Contains(ImageLibraryStatuses.LoadingFromFile) || _dataPosition == -1)
            {
                if (_dataPosition != -1)
                {
                    int savedPosition = (int)stream.Position;
                    stream.Position = _owner.DataOffset + _dataPosition;
                    ReadDiscardableImageData(stream);
                    stream.Position = savedPosition;
                }
                else
                {
                    ReadDiscardableImageData(stream);
                }

                _reloadingEnabled = false;
            }
            else
            {
                _reloadingEnabled = true;
            }
        }
    }

    // ImageLib.pas:1996
    public virtual void Show(int x, int y, in LockedSurface lockedSurface)
    {
        switch (ShowInfoValue.ShowMode)
        {
            case ShowMode.Opaque:
                ShowOpaque(x, y, lockedSurface);
                break;
            case ShowMode.Transparent:
                ShowTransparent(x, y, lockedSurface);
                break;
            case ShowMode.Blended:
                switch (ShowInfoValue.BlendMode)
                {
                    case BlendMode.User:
                        if (ShowInfoValue.Blend is BlendTable table)
                        {
                            ShowBlended(x, y, lockedSurface, table);
                        }

                        break;
                    case BlendMode.Alpha:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.AlphaBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Brighten:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.BrightenBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Intensity:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.IntensityBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Shadow:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.ShadowBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.LinearAlpha:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.LinearAlphaBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    default:
                        break;
                }

                break;
            default:
                break;
        }
    }

    // ImageLib.pas:2040
    public virtual void ShowStretched(in Rect rectangle, in LockedSurface lockedSurface)
    {
        switch (ShowInfoValue.ShowMode)
        {
            case ShowMode.Opaque:
                ShowOpaqueStretched(rectangle, lockedSurface);
                break;
            case ShowMode.Blended:
                switch (ShowInfoValue.BlendMode)
                {
                    case BlendMode.User:
                        if (ShowInfoValue.Blend is BlendTable table)
                        {
                            ShowBlendedStretched(rectangle, lockedSurface, table);
                        }

                        break;
                    case BlendMode.Alpha:
                        ShowBlendedStretched(rectangle, lockedSurface, table: GraphicsState.AlphaBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Brighten:
                        ShowBlendedStretched(rectangle, lockedSurface, table: GraphicsState.BrightenBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Intensity:
                        ShowBlendedStretched(rectangle, lockedSurface, table: GraphicsState.IntensityBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.Shadow:
                        ShowBlendedStretched(rectangle, lockedSurface, table: GraphicsState.ShadowBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    case BlendMode.LinearAlpha:
                        ShowBlendedStretched(rectangle, lockedSurface, table: GraphicsState.LinearAlphaBlendTable.Lookup[ShowInfoValue.Blend.Percentage]);
                        break;
                    default:
                        break;
                }

                break;
            case ShowMode.Transparent:
            default:
                break;
        }
    }

    // ImageLib.pas:2066
    public virtual void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
    }

    // ImageLib.pas:2070
    public virtual void ShowOpaqueStretched(in Rect rectangle, in LockedSurface lockedSurface)
    {
    }

    // ImageLib.pas:2078
    public virtual void ShowBlended(int x, int y, in LockedSurface lockedSurface, BlendTable table)
    {
    }

    // ImageLib.pas:2082
    public virtual void ShowBlendedStretched(in Rect rectangle, in LockedSurface lockedSurface, BlendTable table)
    {
    }

    // ImageLib.pas:2074
    public virtual void ShowTransparent(int x, int y, in LockedSurface lockedSurface)
    {
    }

    // ImageLib.pas:2020
    // { ShowEx: the blend mode comes from the image's own show info (an original bug: ShowInfo only
    //   gives the show mode and the blend value), and bmLinearAlpha is not handled. }
    public virtual void Show(int x, int y, in LockedSurface lockedSurface, in ShowInfo showInfo)
    {
        switch (showInfo.ShowMode)
        {
            case ShowMode.Opaque:
                ShowOpaque(x, y, lockedSurface);
                break;
            case ShowMode.Transparent:
                ShowTransparent(x, y, lockedSurface);
                break;
            case ShowMode.Blended:
                switch (ShowInfoValue.BlendMode)
                {
                    case BlendMode.User:
                        if (showInfo.Blend is BlendTable table)
                        {
                            ShowBlended(x, y, lockedSurface, table);
                        }

                        break;
                    case BlendMode.Alpha:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.AlphaBlendTable.Lookup[showInfo.Blend.Percentage]);
                        break;
                    case BlendMode.Brighten:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.BrightenBlendTable.Lookup[showInfo.Blend.Percentage]);
                        break;
                    case BlendMode.Intensity:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.IntensityBlendTable.Lookup[showInfo.Blend.Percentage]);
                        break;
                    case BlendMode.Shadow:
                        ShowBlended(x, y, lockedSurface, table: GraphicsState.ShadowBlendTable.Lookup[showInfo.Blend.Percentage]);
                        break;
                    case BlendMode.LinearAlpha:
                    default:
                        break;
                }

                break;
            default:
                break;
        }
    }

    // ImageLib.pas:2087
    public virtual void ShowDeviceContext(Rect? sourceRectangle, Rect? destinationRectangle, int deviceContext, Color backgroundColor)
    {
    }

    // ImageLib.pas:2091
    public virtual bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId) => false;

    // ImageLib.pas:1903
    public virtual bool SupportGrabPixelFormat(PixelFormat pixelFormatId) => false;

    // ImageLib.pas:1914
    public virtual bool GrabImage(in LockedSurface lockedSurface, in Rect rectangle, GrabInfo grabInfo) => false;

    // ImageLib.pas:1920
    public virtual GrabInfo CreateGrabInfo() => new();

    // ImageLib.pas:1607
    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    // ImageLib.pas:1648
    public Rect GetDimensions() => new() { Left = 0, Right = _width, Top = 0, Bottom = _height };

    // ImageLib.pas:2061
    public void ShowClipped(int x, int y, in LockedSurface lockedSurface) => Show(x, y, lockedSurface);

    public CustomImageLibrary? Owner { get => _owner; set => SetOwner(value); }

    protected void SetOwnerWithoutReloadCheck(CustomImageLibrary? owner) => _owner = owner;

    public bool DataLoaded { get; protected set; }
    public int DataPosition => _dataPosition;
    public int DataSize { get => _dataSize; protected set => _dataSize = value; }
    public bool ReloadingEnabled { get => _reloadingEnabled; set => SetReloadingEnabled(value); }
    public byte Version => _version;
    public LoadMode LoadMode { get => _loadMode; set => SetLoadMode(value); }

    protected void SetLoadModeWithoutOverrides(LoadMode loadMode) => _loadMode = loadMode;

    public int DataWidth { get => _dataWidth; protected set => _dataWidth = value; }
    public int DataHeight { get => _dataHeight; protected set => _dataHeight = value; }
    public int Width { get => _width; set => SetWidth(value); }

    protected void SetWidthWithoutOverrides(int width) => _width = width;

    public int Height { get => _height; set => SetHeight(value); }

    protected void SetHeightWithoutOverrides(int height) => _height = height;

    public int Xshift { get => _xshift; set => SetXshift(value); }
    public int Yshift { get => _yshift; set => SetYshift(value); }
    public string FileName { get => _fileName; protected set => _fileName = value; }
    public int FileIndex { get => _fileIndex; protected set => _fileIndex = value; }
    public ShowInfo ShowInfo { get => ShowInfoValue; internal set => SetDefaultShowInfo(value); }
    public Palette? Palette => GetPalette();

    public static void WriteImageToStream(LibraryImage? image, Stream stream)
    {
        int id;
        if (image is not null)
        {
            id = image.ImageClass.ClassId;
            stream.Write(Bytes.Of(ref id));
            image.SaveToStream(stream);
        }
        else
        {
            id = 0;
            stream.Write(Bytes.Of(ref id));
        }
    }

    internal static void WriteImageToStream(LibraryImage? image, Stream stream, Stream dataStream)
    {
        int id;
        if (image is not null)
        {
            id = image.ImageClass.ClassId;
            stream.Write(Bytes.Of(ref id));
            image.SaveToStream(stream, dataStream);
        }
        else
        {
            id = 0;
            stream.Write(Bytes.Of(ref id));
        }
    }
}
