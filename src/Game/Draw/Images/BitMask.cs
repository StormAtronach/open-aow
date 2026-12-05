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
    public override void SetXshift(int value)
    {
        if (value < -MaskLeft)
        {
            value = -MaskLeft;
        }

        base.SetXshift(value);
        SetWidth(Width);
    }

    // ImageLib.pas:4669
    public override void SetYshift(int value)
    {
        if (value < -MaskTop)
        {
            value = -MaskTop;
        }

        base.SetYshift(value);
        SetHeight(Height);
    }

    // ImageLib.pas:4676
    public override void SetWidth(int value)
    {
        int w = Xshift + MaskLeft + MaskWidth;
        if (value < w)
        {
            value = w;
        }

        base.SetWidth(value);
    }

    // ImageLib.pas:4685
    public override void SetHeight(int value)
    {
        int h = Yshift + MaskTop + MaskHeight;
        if (value < h)
        {
            value = h;
        }

        base.SetHeight(value);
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
    public override bool GrabImage(in LockedSurface lockedSurface, in Rect R, Images.GrabInfo grabInfo)
    {
        int bits;
        int bitCount;
        int offset;
        void AddBit(bool bit)
        {
            bits <<= 1;
            if (bit)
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
        DataWidth = R.Right - R.Left;
        DataHeight = R.Bottom - R.Top;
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
            LockedSurface.MinimizeTransparentRectangle(lockedSurface, R, transparentColor, result: out minRectangle);
        }
        else
        {
            MinimizeInverseTransparentRectangle(lockedSurface, R, transparentColor, result: out minRectangle);
        }

        int left = minRectangle.Left;
        MaskLeft = left - R.Left;
        int top = minRectangle.Top;
        MaskTop = top - R.Top;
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
    public override void ShowDeviceContext(Rect? sourceRectangle, Rect? destinationRectangle, int deviceContext, Color bkColor)
        /* TODO: Implement Windows.WindowFromDC in the platform or editor service. */
        => throw new NotImplementedException();

    // ImageLib.pas:4861
    public override void ShowOpaque(int X, int Y, in LockedSurface lockedSurface)
    {
        if (!DataLoaded)
        {
            LoadDiscardableImageData();
        }

        ShowBitMask16(X + Xshift + MaskLeft, Y + Yshift + MaskTop, lockedSurface, data: MaskData, MaskWidth, MaskHeight);
    }

    public void AllocateMaskData(int width, int height)
    {
        _pitch = checked(((width + 31) >> 5) * 4);
        DataSize = checked(_pitch * MaskHeight);
        // GrabImage flushes one extra zero dword after a full final word.
        MaskData = MemorySurfaces.Reallocate(MaskData, size: checked(DataSize + 4));
    }

    internal static int GetPixelInfo(in LockedSurface lockedSurface, int X, int Y)
    {
        SurfaceView value;
        switch (lockedSurface.BitCount)
        {
            case 8:
                value = lockedSurface.View();
                return value.Byte(X + (lockedSurface.Pitch * Y));
            case 16:
                value = lockedSurface.View();
                return value.UInt16(X + X + (lockedSurface.Pitch * Y));
            case 24:
                value = lockedSurface.View();
                return (int)(value.Dword((X * 3) + (lockedSurface.Pitch * Y)) & 0xFF_FF_FF);
            case 32:
                value = lockedSurface.View();
                return (int)value.Dword((X * 4) + (lockedSurface.Pitch * Y));
            default:
                throw new NotSupportedException("PixelFormat is not supported");
        }
    }

    internal static void MinimizeInverseTransparentRectangle(in LockedSurface lockedSurface, in Rect R, int transparentColor, out Rect result)
    {
        LockedSurface lockedSurfaceValue = lockedSurface;
        Rect value = R;
        bool flag = false;
        while (!flag && value.Top < value.Bottom)
        {
            int number = value.Left;
            while (!flag && number != value.Right)
            {
                flag = GetPixel(number, value.Top) == transparentColor;
                number++;
            }
            if (!flag)
            {
                value.Top++;
            }
        }
        flag = false;
        while (!flag && value.Bottom > value.Top)
        {
            int number = value.Left;
            while (!flag && number != value.Right)
            {
                flag = GetPixel(number, value.Bottom - 1) == transparentColor;
                number++;
            }
            if (!flag)
            {
                value.Bottom--;
            }
        }
        flag = false;
        while (!flag && value.Left < value.Right)
        {
            int number2 = value.Top;
            while (!flag && number2 != value.Bottom)
            {
                flag = GetPixel(value.Left, number2) == transparentColor;
                number2++;
            }
            if (!flag)
            {
                value.Left++;
            }
        }
        flag = false;
        while (!flag && value.Right > value.Left)
        {
            int number2 = value.Top;
            while (!flag && number2 != value.Bottom)
            {
                flag = GetPixel(value.Right - 1, number2) == transparentColor;
                number2++;
            }
            if (!flag)
            {
                value.Right--;
            }
        }
        result = value;
        int GetPixel(int X, int Y)
        {
            SurfaceView value2;
            switch (lockedSurfaceValue.BitCount)
            {
                case 8:
                    value2 = lockedSurfaceValue.View();
                    return value2.Byte(X + (lockedSurfaceValue.Pitch * Y));
                case 16:
                    value2 = lockedSurfaceValue.View();
                    return value2.UInt16(X + X + (lockedSurfaceValue.Pitch * Y));
                case 24:
                    value2 = lockedSurfaceValue.View();
                    return (int)(value2.Dword((X * 3) + (lockedSurfaceValue.Pitch * Y)) & 0xFF_FF_FF);
                case 32:
                    value2 = lockedSurfaceValue.View();
                    return (int)value2.Dword((X * 4) + (lockedSurfaceValue.Pitch * Y));
                default:
                    throw new NotSupportedException("PixelFormat is not supported");
            }
        }
    }

    private static void ShowBitMask16(int X, int Y, in LockedSurface lockedSurface, ReadOnlySpan<byte> data, int width, int height) => Blit.ShowBitMask16(X, Y, destination: lockedSurface.View(), data, w: width, h: height);

    // Inverse (grab the non-transparent rectangle with MinimizeInvTransparentRect)
    public sealed class GrabInfo : Images.GrabInfo
    {
        public static new GrabInfoClass Descriptor { get; } = new("BitMask.GrabInfo", static () => new GrabInfo());

        public bool Inverse { get; internal set; }

        // ImageLib.pas:4638
        public override void LoadFromStream(Stream stream)
        {
            base.LoadFromStream(stream);
            bool inverse = Inverse;
            stream.ReadExactly(Bytes.Of(ref inverse));
            Inverse = inverse;
        }

        // ImageLib.pas:4644
        public override void SaveToStream(Stream stream)
        {
            base.SaveToStream(stream);
            bool inverse = Inverse;
            stream.Write(Bytes.Of(ref inverse));
            Inverse = inverse;
        }

        // ImageLib.pas:4633
        public override GrabInfoClass GrabInfoClass() => Descriptor;
    }
}
