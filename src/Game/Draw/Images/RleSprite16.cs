#nullable disable warnings
// Translated from ImageLib.pas.
using System.Buffers.Binary;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;

namespace Aow.Game.Draw.Images;

// (ClassID $11): a run length encoded 16 bit sprite. FColorKey (the transparent color, in
// FPixelFormatID), _data (FDataSize bytes), _spriteX, _spriteY, _spriteWidth, _spriteHeight (as
// TSprite16). The data is FSpriteHeight rows. a row is a word with its size in bytes (the
// header included), a zero word, then pixels and skips (the color key and the size of the skip
// in bytes), padded with the color key to a dword
public class RleSprite16(CustomImageLibrary owner) : Image16(owner), ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 17;
    static string ILibraryImageClass.Name => "RLE Sprite (16bpp)";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary owner) => new RleSprite16(owner);

    private int _colorKey;
    private byte[]? _data;
    private int _spriteX;
    private int _spriteY;
    private int _spriteWidth;
    private int _spriteHeight;

    // ImageLib.pas:2896
    public override void SetXshift(int xshift)
    {
        if (xshift < -_spriteX)
        {
            xshift = -_spriteX;
        }

        base.SetXshift(xshift);
        SetWidth(Width);
    }

    // ImageLib.pas:2903
    public override void SetYshift(int yshift)
    {
        if (yshift < -_spriteY)
        {
            yshift = -_spriteY;
        }

        base.SetYshift(yshift);
        SetHeight(Height);
    }

    // ImageLib.pas:2910
    public override void SetWidth(int width)
    {
        int minimumWidth = Xshift + _spriteX + _spriteWidth;
        if (width < minimumWidth)
        {
            width = minimumWidth;
        }

        base.SetWidth(width);
    }

    // ImageLib.pas:2919
    public override void SetHeight(int height)
    {
        int minimumHeight = Yshift + _spriteY + _spriteHeight;
        if (height < minimumHeight)
        {
            height = minimumHeight;
        }

        base.SetHeight(height);
    }

    // ImageLib.pas:2928
    public override Rect GetVisualDimensions()
    {
        int left = Xshift + _spriteX;
        int top = Yshift + _spriteY;
        Rect dimensions = new() { Left = left, Right = left + _spriteWidth, Top = top, Bottom = top + _spriteHeight };
        return dimensions;
    }

    // ImageLib.pas:2936
    public override void ReleaseDiscardableImageData()
    {
        if (DataLoaded)
        {
            _data = null;
            DataLoaded = false;
        }
    }

    // ImageLib.pas:2947
    // { The last dword of the image data is not used: ReadImageData skips it and WriteImageData
    //   writes an uninitialized local variable (an original bug). }
    public override void ReadImageData(Stream stream)
    {
        int reserved = default;
        base.ReadImageData(stream);
        stream.ReadExactly(Bytes.Of(ref _spriteWidth));
        stream.ReadExactly(Bytes.Of(ref _spriteHeight));
        stream.ReadExactly(Bytes.Of(ref _spriteX));
        stream.ReadExactly(Bytes.Of(ref _spriteY));
        stream.ReadExactly(Bytes.Of(ref _colorKey));
        stream.ReadExactly(Bytes.Of(ref reserved));
    }

    // ImageLib.pas:2960
    public override void WriteImageData(Stream stream)
    {
        int reserved = default;
        base.WriteImageData(stream);
        stream.Write(Bytes.Of(ref _spriteWidth));
        stream.Write(Bytes.Of(ref _spriteHeight));
        stream.Write(Bytes.Of(ref _spriteX));
        stream.Write(Bytes.Of(ref _spriteY));
        stream.Write(Bytes.Of(ref _colorKey));
        stream.Write(Bytes.Of(ref reserved));
    }

    // ImageLib.pas:2973
    public override void ReadDiscardableImageData(Stream stream)
    {
        base.ReadDiscardableImageData(stream);
        _data = MemorySurfaces.Reallocate(_data, byteCount: DataSize);
        stream.ReadExactly(_data.AsSpan(0, length: DataSize));
    }

    // ImageLib.pas:2980
    public override void WriteDiscardableImageData(Stream stream)
    {
        base.WriteDiscardableImageData(stream);
        stream.Write(_data.AsSpan(0, length: DataSize));
    }

    // ImageLib.pas:2986
    public override GraphicsResult RemapToPixelFormat(PixelFormat pixelFormatId)
    {
        if (pixelFormatId != PixelFormatId)
        {
            switch (pixelFormatId)
            {
                case PixelFormat.Rgb565:
                    RemapRle555To565(_data, height: _spriteHeight, _colorKey);
                    PixelFormatId = PixelFormat.Rgb565;
                    break;
                case PixelFormat.Rgb555:
                    RemapRle565To555(_data, height: _spriteHeight, _colorKey);
                    PixelFormatId = PixelFormat.Rgb555;
                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb24:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    return GraphicsResult.NotSupported;
            }
        }

        return GraphicsResult.Ok;
    }

    // ImageLib.pas:3006
    public override bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId) => (pixelFormatId is PixelFormat.None or PixelFormat.Rgb565 or PixelFormat.Rgb555) && showMode is ShowMode.Opaque or ShowMode.Transparent;

    // ImageLib.pas:3012
    public override void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            if (lockedSurface.PixelFormatId == PixelFormatId)
            {
                BlitRle16(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
            }
            else
            {
                if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                {
                    throw new NotSupportedException("Surface pixel format not supported!");
                }

                BlitRle16(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
            }

            ReleaseAfterDraw();
        }
        else
        {
            if (lockedSurface.PixelFormatId == PixelFormatId)
            {
                BlitRle16(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
            }
            else
            {
                if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                {
                    throw new NotSupportedException("Surface pixel format not supported!");
                }

                BlitRle16(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
            }
        }
    }

    // ImageLib.pas:3045
    // { ShowTransparent shows the sprite blended 50% }
    public override void ShowTransparent(int x, int y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
            if (lockedSurface.PixelFormatId != PixelFormatId && RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
            {
                throw new NotSupportedException("Surface pixel format not supported!");
            }

            switch (PixelFormatId)
            {
                case PixelFormat.Rgb565:
                    BlendRle565(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
                    break;
                case PixelFormat.Rgb555:
                    BlendRle555(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb24:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    break;
            }

            ReleaseAfterDraw();
        }
        else
        {
            if (lockedSurface.PixelFormatId != PixelFormatId && RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
            {
                throw new NotSupportedException("Surface pixel format not supported!");
            }

            switch (PixelFormatId)
            {
                case PixelFormat.Rgb565:
                    BlendRle565(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
                    break;
                case PixelFormat.Rgb555:
                    BlendRle555(x + Xshift + _spriteX, y + Yshift + _spriteY, lockedSurface, encodedRows: _data, _spriteWidth, _spriteHeight, _colorKey);
                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb24:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    break;
            }
        }
    }

    // ImageLib.pas:3073
    public override bool SupportGrabPixelFormat(PixelFormat pixelFormatId) => pixelFormatId is PixelFormat.Rgb565 or PixelFormat.Rgb555 or PixelFormat.Rgb24 or PixelFormat.Pal8;

    // ImageLib.pas:3090
    // The sprites take their transparent color from TGrabInfo (declared Reserved in the core),
    // not from TransparentColor (+4, the color GetSurfaceRectangles separates the images with).
    // GrabImage encodes the rows into FData, which grows in 4 KB steps. FDataSize stays 0 until
    // the end, so every word added past the first step reallocates (an original inefficiency)
    public override bool GrabImage(in LockedSurface lockedSurface, in Rect rectangle, GrabInfo grabInfo)
    {
        int position;
        Rect grabRectangle = default;
        void AddWord(int word)
        {
            if (DataSize <= position)
            {
                _data = MemorySurfaces.Reallocate(_data, byteCount: position + 4_096);
            }

            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(position, length: 2), value: (ushort)word);
            position += 2;
        }

        int rowStart;
        void StartRow()
        {
            rowStart = position;
            AddWord(0);
            AddWord(0);
        }

        int skip;
        void FlushSkip()
        {
            if (skip != 0)
            {
                AddWord(_colorKey.TruncateToUInt16());
                AddWord((skip * 2).TruncateToUInt16());
                skip = 0;
            }
        }

        void EndRow()
        {
            FlushSkip();
            if (DataSize <= position)
            {
                _data = MemorySurfaces.Reallocate(_data, byteCount: position + 4_096);
            }

            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(rowStart, length: 2), value: (ushort)(position - rowStart));

            if ((position & 0b0011) != 0)
            {
                AddWord(_colorKey.TruncateToUInt16());
            }
        }
        try
        {
            DataSurface? surface = null;
            LockedSurface grabSurface = default;
            if (lockedSurface.BitCount != 16)
            {
                surface = new DataSurface(rectangle.Right - rectangle.Left, rectangle.Bottom - rectangle.Top, pixelFormatId: PixelFormat.Rgb565, palette: null);
                grabRectangle.Left = 0;
                grabRectangle.Top = 0;
                int width = surface.Width;
                grabRectangle.Right = width;
                int height = surface.Height;
                grabRectangle.Bottom = height;
                _ = surface.Lock(ref grabSurface);
                if (LockedSurface.RemapSurfacePart(width: surface.Width, height: surface.Height, source: lockedSurface, sourceX: rectangle.Left, sourceY: rectangle.Top, destination: grabSurface, destinationX: 0, destinationY: 0) != 0)
                {
                    throw new ArgumentException("Invalid PixelFormat");
                }

                _colorKey = PixelRemap.RemapPixelInfo(grabInfo.TransparentPixel, sourcePixelFormatId: lockedSurface.PixelFormatId, sourcePalette: lockedSurface.Palette, destinationPixelFormatId: grabSurface.PixelFormatId, destinationPalette: null);
            }
            else
            {
                grabSurface = lockedSurface;
                grabRectangle = rectangle;
                _colorKey = grabInfo.TransparentPixel;
            }

            Clear();
            DataLoaded = true;
            DataWidth = grabRectangle.Right - grabRectangle.Left;
            DataHeight = grabRectangle.Bottom - grabRectangle.Top;
            SetWidthWithoutOverrides(DataWidth);
            SetHeightWithoutOverrides(DataHeight);
            FileName = ExtractFileName(grabInfo.FileName);
            FileIndex = grabInfo.FileIndex;
            StoredPixelFormatId = grabSurface.PixelFormatId;
            PixelFormatId = StoredPixelFormatId;
            position = 0;
            skip = 0;
            LockedSurface.MinimizeTransparentRectangle(grabSurface, searchRectangle: grabRectangle, transparentColor: _colorKey, opaqueRectangle: out Rect opaqueRectangle);
            _spriteX = opaqueRectangle.Left - grabRectangle.Left;
            _spriteY = opaqueRectangle.Top - grabRectangle.Top;
            _spriteWidth = opaqueRectangle.Right - opaqueRectangle.Left;
            _spriteHeight = opaqueRectangle.Bottom - opaqueRectangle.Top;
            for (int y = opaqueRectangle.Top, last = opaqueRectangle.Bottom - 1; y <= last; y++)
            {
                int row = grabSurface.Pitch * y;
                StartRow();
                for (int x = opaqueRectangle.Left, lastX = opaqueRectangle.Right - 1; x <= lastX; x++)
                {
                    int pixel = grabSurface.View().UInt16(row + x + x);
                    if (pixel != _colorKey)
                    {
                        FlushSkip();
                        AddWord(pixel.TruncateToUInt16());
                    }
                    else
                    {
                        skip += 1;
                    }
                }

                EndRow();
            }

            _data = MemorySurfaces.Reallocate(_data, byteCount: position);
            DataSize = position;
        }
        catch
        {
            ReleaseDiscardableImageData();
            return false;
        }

        return true;
    }

    private static void RemapRle565To555(Span<byte> encodedRows, int height, int colorKey) => Blit.RemapRle565To555(encodedRows, h: height, key: colorKey);

    private static void RemapRle555To565(Span<byte> encodedRows, int height, int colorKey) => Blit.RemapRle555To565(encodedRows, h: height, key: colorKey);

    private static void BlitRle16(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> encodedRows, int width, int height, int colorKey) => Blit.BlitRle16(x, y, destination: lockedSurface.View(), data: encodedRows, w: width, h: height, key: colorKey);

    private static void BlendRle565(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> encodedRows, int width, int height, int colorKey) => Blit.BlendRle565(x, y, destination: lockedSurface.View(), data: encodedRows, w: width, h: height, key: colorKey);

    private static void BlendRle555(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> encodedRows, int width, int height, int colorKey) => Blit.BlendRle555(x, y, destination: lockedSurface.View(), data: encodedRows, w: width, h: height, key: colorKey);

}
