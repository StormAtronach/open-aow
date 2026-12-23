#nullable disable warnings
// Translated from ImageLib.pas.
using System.Buffers.Binary;

using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;

namespace Aow.Game.Draw.Images;

// a mask of one bit per pixel (ClassID $13), shown as white pixels. _pitch (bytes per row,
// whole dwords), FMaskData (rows of dwords, the first pixel in the high bit), FMaskLeft,
// FMaskTop, FMaskWidth, FMaskHeight (the rectangle of the mask in the data rectangle)
public class BitMask(CustomImageLibrary owner) : LibraryImage(owner), ILibraryImageClass
{
    static int ILibraryImageClass.ClassId => 19;
    static string ILibraryImageClass.Name => "Bit Mask";

    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary owner) => new BitMask(owner);

    private int _pitch;

    internal byte[]? MaskData { get; private set; }

    internal int MaskLeft { get; private set; }
    internal int MaskTop { get; private set; }
    internal int MaskWidth { get; private set; }
    internal int MaskHeight { get; private set; }

    // ImageLib.pas:4662
    public override void SetXshift(int xshift)
    {
        if (xshift < -MaskLeft)
        {
            xshift = -MaskLeft;
        }

        base.SetXshift(xshift);
        SetWidth(Width);
    }

    // ImageLib.pas:4669
    public override void SetYshift(int yshift)
    {
        if (yshift < -MaskTop)
        {
            yshift = -MaskTop;
        }

        base.SetYshift(yshift);
        SetHeight(Height);
    }

    // ImageLib.pas:4676
    public override void SetWidth(int width)
    {
        int minimumWidth = Xshift + MaskLeft + MaskWidth;
        if (width < minimumWidth)
        {
            width = minimumWidth;
        }

        base.SetWidth(width);
    }

    // ImageLib.pas:4685
    public override void SetHeight(int height)
    {
        int minimumHeight = Yshift + MaskTop + MaskHeight;
        if (height < minimumHeight)
        {
            height = minimumHeight;
        }

        base.SetHeight(height);
    }

    // ImageLib.pas:4694
    public override void ReadImageData(Stream stream)
    {
        base.ReadImageData(stream);
        int maskWidth = MaskWidth;
        stream.ReadExactly(Bytes.Of(ref maskWidth));
        MaskWidth = maskWidth;
        int maskHeight = MaskHeight;
        stream.ReadExactly(Bytes.Of(ref maskHeight));
        MaskHeight = maskHeight;
        int maskLeft = MaskLeft;
        stream.ReadExactly(Bytes.Of(ref maskLeft));
        MaskLeft = maskLeft;
        int maskTop = MaskTop;
        stream.ReadExactly(Bytes.Of(ref maskTop));
        MaskTop = maskTop;
    }

    // ImageLib.pas:4703
    public override void WriteImageData(Stream stream)
    {
        base.WriteImageData(stream);
        int maskWidth = MaskWidth;
        stream.Write(Bytes.Of(ref maskWidth));
        MaskWidth = maskWidth;
        int maskHeight = MaskHeight;
        stream.Write(Bytes.Of(ref maskHeight));
        MaskHeight = maskHeight;
        int maskLeft = MaskLeft;
        stream.Write(Bytes.Of(ref maskLeft));
        MaskLeft = maskLeft;
        int maskTop = MaskTop;
        stream.Write(Bytes.Of(ref maskTop));
        MaskTop = maskTop;
    }

    // ImageLib.pas:4721
    public override void ReleaseDiscardableImageData()
    {
        MaskData = null;
        DataLoaded = false;
    }

    // ImageLib.pas:4727
    public override void ReadDiscardableImageData(Stream stream)
    {
        base.ReadDiscardableImageData(stream);
        AllocateMaskData(MaskWidth, MaskHeight);
        stream.ReadExactly(MaskData.AsSpan(0, length: DataSize));
    }

    // ImageLib.pas:4734
    public override void WriteDiscardableImageData(Stream stream)
    {
        base.WriteDiscardableImageData(stream);
        stream.Write(MaskData.AsSpan(0, length: DataSize));
    }

    // ImageLib.pas:4740
    public override bool SupportGrabPixelFormat(PixelFormat pixelFormatId) => pixelFormatId is PixelFormat.Rgb565 or PixelFormat.Rgb555 or PixelFormat.Rgb24 or PixelFormat.Pal8;

    // ImageLib.pas:4746
    public override Images.GrabInfo CreateGrabInfo() => new GrabInfo();

    // ImageLib.pas:4759
    // { GrabImage sets a bit for every pixel that differs from the transparent pixel value. With an
    //   inverse grab info no bit is added at all (an original bug: the mask stays empty). }
    public override bool GrabImage(in LockedSurface lockedSurface, in Rect rectangle, Images.GrabInfo grabInfo)
    {
        int bits;
        int bitCount;
        int offset;
        void AddBit(bool isSet)
        {
            bits <<= 1;
            if (isSet)
            {
                bits += 1;
            }

            bitCount += 1;
            if (bitCount == 32)
            {
                BinaryPrimitives.WriteInt32LittleEndian(MaskData.AsSpan(offset, length: 4), value: bits);

                offset += 4;
                bitCount = 0;
                bits = 0;
            }
        }

        void FlushBits()
        {
            bits <<= 32 - bitCount;
            BinaryPrimitives.WriteInt32LittleEndian(MaskData.AsSpan(offset, length: 4), value: bits);
            bitCount = 0;
            bits = 0;
        }

        Clear();
        DataLoaded = true;
        bits = 0;
        bitCount = 0;
        DataWidth = rectangle.Right - rectangle.Left;
        DataHeight = rectangle.Bottom - rectangle.Top;
        SetWidthWithoutOverrides(DataWidth);
        SetHeightWithoutOverrides(DataHeight);
        FileName = ExtractFileName(grabInfo.FileName);
        FileIndex = grabInfo.FileIndex;
        int transparentColor = grabInfo.TransparentPixel;
        // CreateGrabInfo builds the nested grab info. Another grab info fails. Null stays null.
        GrabInfo maskGrab = (GrabInfo)grabInfo;
        Rect minRectangle;
        if (!maskGrab.Inverse)
        {
            LockedSurface.MinimizeTransparentRectangle(lockedSurface, searchRectangle: rectangle, transparentColor, opaqueRectangle: out minRectangle);
        }
        else
        {
            MinimizeInverseTransparentRectangle(lockedSurface, searchRectangle: rectangle, transparentColor, maskRectangle: out minRectangle);
        }

        int left = minRectangle.Left;
        MaskLeft = left - rectangle.Left;
        int top = minRectangle.Top;
        MaskTop = top - rectangle.Top;
        MaskWidth = minRectangle.Right - left;
        int bottom = minRectangle.Bottom;
        MaskHeight = bottom - top;
        AllocateMaskData(MaskWidth, MaskHeight);
        for (int y = top; y <= bottom - 1; y++)
        {
            offset = (y - minRectangle.Top) * _pitch;
            for (int x = minRectangle.Left, last = minRectangle.Right - 1; x <= last; x++)
            {
                if (!maskGrab.Inverse)
                {
                    AddBit(GetPixelInfo(lockedSurface, x, y) != transparentColor);
                }
            }

            FlushBits();
        }

        return true;
    }

    // ImageLib.pas:4827
    // { ShowDC clears the surface to gray, not to BkColor. }
    public override void ShowDeviceContext(Rect? sourceRectangle, Rect? destinationRectangle, int deviceContext, Color backgroundColor)
        /* TODO: Implement Windows.WindowFromDC in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:4861
    public override void ShowOpaque(int x, int y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
        }

        ShowBitMask16(x + Xshift + MaskLeft, y + Yshift + MaskTop, lockedSurface, mask: MaskData, MaskWidth, MaskHeight);
    }

    public void AllocateMaskData(int width, int height)
    {
        _pitch = checked(((width + 31) >> 5) * 4);
        DataSize = checked(_pitch * MaskHeight);
        // GrabImage flushes one extra zero dword after a full final word.
        MaskData = MemorySurfaces.Reallocate(MaskData, byteCount: checked(DataSize + 4));
    }

    internal static int GetPixelInfo(in LockedSurface lockedSurface, int x, int y)
    {
        SurfaceView view;
        switch (lockedSurface.BitCount)
        {
            case 8:
                view = lockedSurface.View();
                return view.Byte(x + (lockedSurface.Pitch * y));
            case 16:
                view = lockedSurface.View();
                return view.UInt16(x + x + (lockedSurface.Pitch * y));
            case 24:
                view = lockedSurface.View();
                return (int)(view.Dword((x * 3) + (lockedSurface.Pitch * y)) & 0xFF_FF_FF);
            case 32:
                view = lockedSurface.View();
                return (int)view.Dword((x * 4) + (lockedSurface.Pitch * y));
            default:
                throw new NotSupportedException("PixelFormat is not supported");
        }
    }

    internal static void MinimizeInverseTransparentRectangle(in LockedSurface lockedSurface, in Rect searchRectangle, int transparentColor, out Rect maskRectangle)
    {
        LockedSurface surfaceCopy = lockedSurface;
        Rect rectangle = searchRectangle;
        bool isFound = false;
        while (!isFound && rectangle.Top < rectangle.Bottom)
        {
            int x = rectangle.Left;
            while (!isFound && x != rectangle.Right)
            {
                isFound = GetPixel(x, rectangle.Top) == transparentColor;
                x++;
            }
            if (!isFound)
            {
                rectangle.Top++;
            }
        }
        isFound = false;
        while (!isFound && rectangle.Bottom > rectangle.Top)
        {
            int x = rectangle.Left;
            while (!isFound && x != rectangle.Right)
            {
                isFound = GetPixel(x, rectangle.Bottom - 1) == transparentColor;
                x++;
            }
            if (!isFound)
            {
                rectangle.Bottom--;
            }
        }
        isFound = false;
        while (!isFound && rectangle.Left < rectangle.Right)
        {
            int y = rectangle.Top;
            while (!isFound && y != rectangle.Bottom)
            {
                isFound = GetPixel(rectangle.Left, y) == transparentColor;
                y++;
            }
            if (!isFound)
            {
                rectangle.Left++;
            }
        }
        isFound = false;
        while (!isFound && rectangle.Right > rectangle.Left)
        {
            int y = rectangle.Top;
            while (!isFound && y != rectangle.Bottom)
            {
                isFound = GetPixel(rectangle.Right - 1, y) == transparentColor;
                y++;
            }
            if (!isFound)
            {
                rectangle.Right--;
            }
        }
        maskRectangle = rectangle;
        int GetPixel(int x, int y)
        {
            SurfaceView view;
            switch (surfaceCopy.BitCount)
            {
                case 8:
                    view = surfaceCopy.View();
                    return view.Byte(x + (surfaceCopy.Pitch * y));
                case 16:
                    view = surfaceCopy.View();
                    return view.UInt16(x + x + (surfaceCopy.Pitch * y));
                case 24:
                    view = surfaceCopy.View();
                    return (int)(view.Dword((x * 3) + (surfaceCopy.Pitch * y)) & 0xFF_FF_FF);
                case 32:
                    view = surfaceCopy.View();
                    return (int)view.Dword((x * 4) + (surfaceCopy.Pitch * y));
                default:
                    throw new NotSupportedException("PixelFormat is not supported");
            }
        }
    }

    private static void ShowBitMask16(int x, int y, in LockedSurface lockedSurface, ReadOnlySpan<byte> mask, int width, int height) => Blit.ShowBitMask16(x, y, destination: lockedSurface.View(), data: mask, w: width, h: height);

    // Inverse (grab the non-transparent rectangle with MinimizeInvTransparentRect)
    public sealed class GrabInfo : Images.GrabInfo
    {
        public static new GrabInfoClass Descriptor { get; } = new("BitMask.GrabInfo", static () => new GrabInfo());

        public bool Inverse { get; internal set; }

        // ImageLib.pas:4638
        public override void LoadFromStream(Stream stream)
        {
            base.LoadFromStream(stream);
            bool isInverse = Inverse;
            stream.ReadExactly(Bytes.Of(ref isInverse));
            Inverse = isInverse;
        }

        // ImageLib.pas:4644
        public override void SaveToStream(Stream stream)
        {
            base.SaveToStream(stream);
            bool isInverse = Inverse;
            stream.Write(Bytes.Of(ref isInverse));
            Inverse = isInverse;
        }

        // ImageLib.pas:4633
        public override GrabInfoClass GrabInfoClass() => Descriptor;
    }
}
