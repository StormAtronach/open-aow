// Translated from ImageLib.pas.
using System.Runtime.InteropServices;

using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;

namespace Aow.Game.Draw.Images;

// (ClassID $10): an opaque 16 bit picture. _pitch (bytes per row, a multiple of 4, or of 8 from
// 32 pixels on), FBuffer (the rows from its first byte. The original's FData, FBuffer aligned to
// 8 bytes, is FBuffer itself in the port)
public partial class Picture16(CustomImageLibrary? owner) : Image16(owner), ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 16;
    static string ILibraryImageClass.Name => "Picture (16bpp)";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary? owner) => new Picture16(owner);

    private int _pitch;
    private byte[]? _buffer;

    // The rows of the picture: FBuffer from its first byte, FPitch bytes apart.
    internal SurfaceView View => new(_buffer, start: 0, _pitch);

    // ImageLib.pas:2206
    internal void AllocateDiscardableImageData(int width, int height)
    {
        _pitch = width < 32 ? ((width << 1) + 3) & ~0b0011 : ((width << 1) + 7) & ~0b0111;

        // The rows start at the first byte of FBuffer, as TPicture08's (graphics.md 6.8).
        int byteCount = (_pitch * height) + 7;
        _buffer = MemorySurfaces.Reallocate(_buffer, byteCount);
    }

    // ImageLib.pas:2174
    public override void SetXshift(int xshift)
    {
        if (xshift < 0)
        {
            xshift = 0;
        }

        base.SetXshift(xshift);
        SetWidth(Width);
    }

    // ImageLib.pas:2181
    public override void SetYshift(int yshift)
    {
        if (yshift < 0)
        {
            yshift = 0;
        }

        base.SetYshift(yshift);
        SetHeight(Height);
    }

    // ImageLib.pas:2188
    public override void SetWidth(int width)
    {
        if (width < Xshift + DataWidth)
        {
            width = Xshift + DataWidth;
        }

        base.SetWidth(width);
    }

    // ImageLib.pas:2194
    public override void SetHeight(int height)
    {
        if (height < Yshift + DataHeight)
        {
            height = Yshift + DataHeight;
        }

        base.SetHeight(height);
    }

    // ImageLib.pas:2200
    public override bool SupportShowMode(ShowMode showMode, PixelFormat pixelFormatId) => (pixelFormatId is PixelFormat.None or PixelFormat.Rgb565 or PixelFormat.Rgb555) && showMode is >= ShowMode.Opaque and <= ShowMode.Blended;

    // ImageLib.pas:2219
    public override void ReleaseDiscardableImageData()
    {
        if (DataLoaded)
        {
            _buffer = null;
            DataLoaded = false;
        }
    }

    // ImageLib.pas:2228
    public override void ReadDiscardableImageData(Stream stream)
    {
        base.ReadDiscardableImageData(stream);
        AllocateDiscardableImageData(DataWidth, DataHeight);
        for (int y = 0, last = DataHeight - 1; y <= last; y++)
        {
            stream.ReadExactly(_buffer.AsSpan(y * _pitch, length: DataWidth * 2));
        }
    }

    // ImageLib.pas:2238
    public override void WriteDiscardableImageData(Stream stream)
    {
        base.WriteDiscardableImageData(stream);
        for (int y = 0, last = DataHeight - 1; y <= last; y++)
        {
            stream.Write(_buffer.AsSpan(y * _pitch, length: DataWidth * 2));
        }
    }

    // ImageLib.pas:2253
    public override bool SupportGrabPixelFormat(PixelFormat pixelFormatId) => pixelFormatId is PixelFormat.Rgb565 or PixelFormat.Rgb555 or PixelFormat.Rgb24 or PixelFormat.Pal8;

    // ImageLib.pas:2259
    public override bool GrabImage(in LockedSurface lockedSurface, in Rect rectangle, GrabInfo grabInfo)
    {
        bool result;
        try
        {
            Clear();
            result = true;
            DataLoaded = true;
            DataWidth = rectangle.Right - rectangle.Left;
            DataHeight = rectangle.Bottom - rectangle.Top;
            SetWidthWithoutOverrides(DataWidth);
            SetHeightWithoutOverrides(DataHeight);
            FileName = ExtractFileName(grabInfo.FileName);
            FileIndex = grabInfo.FileIndex;
            DataSize = DataWidth * DataHeight * 2;
            AllocateDiscardableImageData(Width, Height);
            switch (lockedSurface.PixelFormatId)
            {
                case PixelFormat.Pal8:
                    {
                        // A surface with 8 bits for a pixel has a palette.
                        Palette palette = lockedSurface.Palette!;
                        for (int y = 0, last = Height - 1; y <= last; y++)
                        {
                            Span<byte> sourceRow = lockedSurface.View().Bytes(((rectangle.Top + y) * lockedSurface.Pitch) + rectangle.Left, count: Width);
                            Span<ushort> destinationRow = MemoryMarshal.Cast<byte, ushort>(_buffer.AsSpan(_pitch * y, length: Width * 2));
                            for (int x = 0, lastX = Width - 1; x <= lastX; x++)
                            {
                                Palette.Entry entry = palette[sourceRow[x]];
                                destinationRow[x] = (ushort)(((entry.Red & 0b1111_1000) << 8) + ((entry.Green & 0b1111_1100) << 3) + (entry.Blue >>> 3));
                            }
                        }
                    }

                    StoredPixelFormatId = PixelFormat.Rgb565;
                    break;
                case PixelFormat.Rgb565:
                case PixelFormat.Rgb555:
                    {
                        for (int y = 0, last = Height - 1; y <= last; y++)
                        {
                            lockedSurface.View().Bytes(((rectangle.Top + y) * lockedSurface.Pitch) + (rectangle.Left * 2), count: Width * 2).CopyTo(_buffer.AsSpan(_pitch * y, length: Width * 2));
                        }
                    }

                    StoredPixelFormatId = lockedSurface.PixelFormatId;
                    break;
                case PixelFormat.Rgb24:
                    {
                        for (int y = 0, last = Height - 1; y <= last; y++)
                        {
                            Span<ushort> destinationRow = MemoryMarshal.Cast<byte, ushort>(_buffer.AsSpan(_pitch * y, length: Width * 2));
                            Span<byte> sourceRow = lockedSurface.View().Bytes(((rectangle.Top + y) * lockedSurface.Pitch) + (rectangle.Left * 3), count: Width * 3);
                            for (int x = 0, lastX = Width - 1; x <= lastX; x++)
                            {
                                destinationRow[x] = (ushort)(((sourceRow[(x * 3) + 2] & 0b1111_1000) << 8) + ((sourceRow[(x * 3) + 1] & 0b1111_1100) << 3) + (sourceRow[x * 3] >>> 3));
                            }
                        }
                    }

                    StoredPixelFormatId = PixelFormat.Rgb565;
                    break;
                case PixelFormat.None:
                case PixelFormat.Argb1555:
                case PixelFormat.Bgr24:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    result = false;
                    break;
            }

            PixelFormatId = StoredPixelFormatId;
        }
        catch
        {
            ReleaseDiscardableImageData();
            return false;
        }

        return result;
    }

    // ImageLib.pas:2329
    public override GraphicsResult RemapToPixelFormat(PixelFormat pixelFormatId)
    {
        if (pixelFormatId != PixelFormatId)
        {
            switch (pixelFormatId)
            {
                case PixelFormat.Rgb565:
                    Blit.RemapSurface555To565(View, d: View, w: DataWidth, h: DataHeight);
                    PixelFormatId = PixelFormat.Rgb565;
                    break;
                case PixelFormat.Rgb555:
                    Blit.RemapSurface565To555(View, d: View, w: DataWidth, h: DataHeight);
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

    // ImageLib.pas:2349
    public override void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
        int destinationX = x + Xshift;
        int width = DataWidth;
        int right = DataWidth + destinationX;
        int sourceX;
        if (destinationX < lockedSurface.ClipRectangle.Left)
        {
            sourceX = lockedSurface.ClipRectangle.Left - x;
            destinationX = lockedSurface.ClipRectangle.Left;
            width -= sourceX;
        }
        else
        {
            sourceX = 0;
        }

        if (right > lockedSurface.ClipRectangle.Right)
        {
            width -= right - lockedSurface.ClipRectangle.Right;
        }

        if (width > 0)
        {
            int destinationY = y + Yshift;
            int height = DataHeight;
            int bottom = destinationY + DataHeight;
            int sourceY;
            if (destinationY < lockedSurface.ClipRectangle.Top)
            {
                sourceY = lockedSurface.ClipRectangle.Top - y;
                destinationY = lockedSurface.ClipRectangle.Top;
                height -= sourceY;
            }
            else
            {
                sourceY = 0;
            }

            if (bottom > lockedSurface.ClipRectangle.Bottom)
            {
                height -= bottom - lockedSurface.ClipRectangle.Bottom;
            }

            if (height > 0)
            {
                SurfaceView source;
                SurfaceView destination;
                if (!DataLoaded)
                {
                    LoadDiscardableImageData();
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        Blit.BlitRectangle(source, d: destination, w: width * 2, h: height);
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        Blit.BlitRectangle(source, d: destination, w: width * 2, h: height);
                    }

                    ReleaseAfterDraw();
                }
                else
                {
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        Blit.BlitRectangle(source, d: destination, w: width * 2, h: height);
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        Blit.BlitRectangle(source, d: destination, w: width * 2, h: height);
                    }
                }
            }
        }
    }

    // ImageLib.pas:2412
    public override void ShowBlended(int x, int y, in LockedSurface lockedSurface, BlendTable table)
    {
        int destinationX = x + Xshift;
        int width = DataWidth;
        int right = DataWidth + destinationX;
        int sourceX;
        if (destinationX < lockedSurface.ClipRectangle.Left)
        {
            sourceX = lockedSurface.ClipRectangle.Left - x;
            destinationX = lockedSurface.ClipRectangle.Left;
            width -= sourceX;
        }
        else
        {
            sourceX = 0;
        }

        if (right > lockedSurface.ClipRectangle.Right)
        {
            width -= right - lockedSurface.ClipRectangle.Right;
        }

        if (width > 0)
        {
            int destinationY = y + Yshift;
            int height = DataHeight;
            int bottom = destinationY + DataHeight;
            int sourceY;
            if (destinationY < lockedSurface.ClipRectangle.Top)
            {
                sourceY = lockedSurface.ClipRectangle.Top - y;
                destinationY = lockedSurface.ClipRectangle.Top;
                height -= sourceY;
            }
            else
            {
                sourceY = 0;
            }

            if (bottom > lockedSurface.ClipRectangle.Bottom)
            {
                height -= bottom - lockedSurface.ClipRectangle.Bottom;
            }

            if (height > 0)
            {
                SurfaceView source;
                SurfaceView destination;
                if (!DataLoaded)
                {
                    LoadDiscardableImageData();
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        if (table.Bits == 5)
                        {
                            switch (PixelFormatId)
                            {
                                case PixelFormat.Rgb565:
                                    BlendSurface565(source, destination, width, height, table: table.Bytes);
                                    break;
                                case PixelFormat.Rgb555:
                                    BlendSurface555(source, destination, width, height, table: table.Bytes);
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
                        else
                        {
                            throw new ArgumentException("Invalid BlendTable format");
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        if (table.Bits == 5)
                        {
                            switch (PixelFormatId)
                            {
                                case PixelFormat.Rgb565:
                                    BlendSurface565(source, destination, width, height, table: table.Bytes);
                                    break;
                                case PixelFormat.Rgb555:
                                    BlendSurface555(source, destination, width, height, table: table.Bytes);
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
                        else
                        {
                            throw new ArgumentException("Invalid BlendTable format");
                        }
                    }

                    ReleaseAfterDraw();
                }
                else
                {
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        if (table.Bits == 5)
                        {
                            switch (PixelFormatId)
                            {
                                case PixelFormat.Rgb565:
                                    BlendSurface565(source, destination, width, height, table: table.Bytes);
                                    break;
                                case PixelFormat.Rgb555:
                                    BlendSurface555(source, destination, width, height, table: table.Bytes);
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
                        else
                        {
                            throw new ArgumentException("Invalid BlendTable format");
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        if (table.Bits == 5)
                        {
                            switch (PixelFormatId)
                            {
                                case PixelFormat.Rgb565:
                                    BlendSurface565(source, destination, width, height, table: table.Bytes);
                                    break;
                                case PixelFormat.Rgb555:
                                    BlendSurface555(source, destination, width, height, table: table.Bytes);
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
                        else
                        {
                            throw new ArgumentException("Invalid BlendTable format");
                        }
                    }
                }
            }
        }
    }

    // ImageLib.pas:2511
    public override void ShowTransparent(int x, int y, in LockedSurface lockedSurface)
    {
        int destinationX = x + Xshift;
        int width = DataWidth;
        int right = DataWidth + destinationX;
        int sourceX;
        if (destinationX < lockedSurface.ClipRectangle.Left)
        {
            sourceX = lockedSurface.ClipRectangle.Left - x;
            destinationX = lockedSurface.ClipRectangle.Left;
            width -= sourceX;
        }
        else
        {
            sourceX = 0;
        }

        if (right > lockedSurface.ClipRectangle.Right)
        {
            width -= right - lockedSurface.ClipRectangle.Right;
        }

        if (width > 0)
        {
            int destinationY = y + Yshift;
            int height = DataHeight;
            int bottom = destinationY + DataHeight;
            int sourceY;
            if (destinationY < lockedSurface.ClipRectangle.Top)
            {
                sourceY = lockedSurface.ClipRectangle.Top - y;
                destinationY = lockedSurface.ClipRectangle.Top;
                height -= sourceY;
            }
            else
            {
                sourceY = 0;
            }

            if (bottom > lockedSurface.ClipRectangle.Bottom)
            {
                height -= bottom - lockedSurface.ClipRectangle.Bottom;
            }

            if (height > 0)
            {
                SurfaceView source;
                SurfaceView destination;
                if (!DataLoaded)
                {
                    LoadDiscardableImageData();
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        if (PixelFormatId == PixelFormat.Rgb565)
                        {
                            BlitTransparent565(source, destination, width, height);
                        }
                        else
                        {
                            BlitTransparent555(source, destination, width, height);
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        if (PixelFormatId == PixelFormat.Rgb565)
                        {
                            BlitTransparent565(source, destination, width, height);
                        }
                        else
                        {
                            BlitTransparent555(source, destination, width, height);
                        }
                    }

                    ReleaseAfterDraw();
                }
                else
                {
                    source = View.At((sourceX * 2) + (sourceY * _pitch));
                    destination = lockedSurface.View((destinationX << 1) + (lockedSurface.Pitch * destinationY));
                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        if (PixelFormatId == PixelFormat.Rgb565)
                        {
                            BlitTransparent565(source, destination, width, height);
                        }
                        else
                        {
                            BlitTransparent555(source, destination, width, height);
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        if (PixelFormatId == PixelFormat.Rgb565)
                        {
                            BlitTransparent565(source, destination, width, height);
                        }
                        else
                        {
                            BlitTransparent555(source, destination, width, height);
                        }
                    }
                }
            }
        }
    }

    private static void BlitTransparent565(SurfaceView source, SurfaceView destination, int width, int height) => Blit.BlitTransparent565(source, d: destination, w: width, h: height);

    private static void BlitTransparent555(SurfaceView source, SurfaceView destination, int width, int height) => Blit.BlitTransparent555(source, d: destination, w: width, h: height);

    internal static void BlitStretched16(SurfaceView source, ReadOnlySpan<int> rowTable, ReadOnlySpan<int> columnTable, SurfaceView destination, int width, int height) => Blit.BlitStretched16(source, rows: rowTable, cols: columnTable, destination, w: width, h: height);

    private static void BlendSurface555(SurfaceView source, SurfaceView destination, int width, int height, ReadOnlySpan<byte> table) => Blit.BlendSurface555(source, d: destination, w: width, h: height, t: table);

    private static void BlendSurface565(SurfaceView source, SurfaceView destination, int width, int height, ReadOnlySpan<byte> table) => Blit.BlendSurface565(source, d: destination, w: width, h: height, t: table);

    internal static void BlendStretched555(SurfaceView source, ReadOnlySpan<int> rowTable, ReadOnlySpan<int> columnTable, SurfaceView destination, int width, int height, ReadOnlySpan<byte> table) => Blit.BlendStretched555(source, rows: rowTable, cols: columnTable, destination, w: width, h: height, table);

    private static void BlendStretched565(SurfaceView source, ReadOnlySpan<int> rowTable, ReadOnlySpan<int> columnTable, SurfaceView destination, int width, int height, ReadOnlySpan<byte> table) => Blit.BlendStretched565(source, rows: rowTable, cols: columnTable, destination, w: width, h: height, table);

}
