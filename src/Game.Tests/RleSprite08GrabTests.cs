using Aow.Game.Draw;
using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// TRLESprite08.GrabImage (ImageLib.pas 7659) on 8-bit surfaces: the smallest rectangle of opaque
// pixels, per row a length dword whose low word counts the row's bytes with the dword itself, the
// opaque indexes, and each transparent run as the transparent index and a length of at most 254.
// The expected bytes are worked by hand from the Pascal. ShowOpaque draws the grab back with
// ShowRLE08, which writes the opaque pixels and skips the runs.
public sealed class RleSprite08GrabTests
{
    private static (RleSprite08 Image, bool Grabbed) Grab(byte[,] pixels, Rect rectangle)
    {
        int w = pixels.GetLength(1), h = pixels.GetLength(0);
        DataSurface surface = new(palette: new Palette { PixelFormatId = PixelFormat.Bgr24 }, width: w, height: h, pixelFormatId: PixelFormat.Pal8);
        RleSprite08 image = new(null);
        GrabInfo grab = image.CreateGrabInfo();
        LockedSurface lockedSurface = default;
        Assert.Equal(GraphicsResult.Ok, surface.Lock(ref lockedSurface));
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                lockedSurface.View()[(y * lockedSurface.Pitch) + x] = pixels[y, x];
            }
        }

        grab.TransparentPixel = 0;
        grab.FileName = "grab.bmp";
        bool grabbed = image.GrabImage(lockedSurface, rectangle: rectangle, grabInfo: grab);
        _ = surface.Unlock();
        return (image, grabbed);
    }

    private static byte[] Encoded(RleSprite08 image) => image.Data.AsSpan(0, length: image.DataSize).ToArray();

    [Fact]
    public void GrabEncodesTheOpaqueRectangle()
    {
        byte[,] pixels =
        {
            { 0, 0, 0, 0, 0 },
            { 0, 7, 0, 0, 9 },
            { 0, 0, 0, 0, 0 },
        };
        (RleSprite08? image, bool grabbed) = Grab(pixels, rectangle: new Rect(0, 0, 5, 3));
        try
        {
            Assert.True(grabbed);
            Assert.Equal((5, 3), (image.Width, image.Height));
            Assert.Equal((1, 1, 4, 1), (image.RleLeft, image.RleTop, image.RleWidth, image.RleHeight));
            // Row 1 from x = 1: 7, a run of two, 9. The length word counts 8 bytes.
            Assert.Equal(new byte[] { 8, 0, 0, 0, 7, 0, 2, 9 }, Encoded(image));
            Assert.Equal(new byte[,] { { 0x55, 0x55, 0x55, 0x55, 0x55 }, { 0x55, 7, 0x55, 0x55, 9 }, { 0x55, 0x55, 0x55, 0x55, 0x55 } }, Draw(image, w: 5, h: 3));
        }
        finally
        {
            image.Dispose();
        }
    }

    [Fact]
    public void GrabSplitsLongRunsAt254()
    {
        byte[,] pixels = new byte[2, 300];
        pixels[0, 0] = 3;
        pixels[0, 299] = 4;
        pixels[1, 10] = 5;
        (RleSprite08? image, bool grabbed) = Grab(pixels, rectangle: new Rect(0, 0, 300, 2));
        try
        {
            Assert.True(grabbed);
            Assert.Equal((0, 0, 300, 2), (image.RleLeft, image.RleTop, image.RleWidth, image.RleHeight));
            // Row 0: 3, a run of 298 as 254 and 44, 4. Row 1: a run of 10, 5, a run of 289 as 254
            // and 35, flushed by EndLine.
            Assert.Equal(new byte[] { 10, 0, 0, 0, 3, 0, 254, 0, 44, 4, 11, 0, 0, 0, 0, 10, 5, 0, 254, 0, 35 }, Encoded(image));
            byte[,] drawn = Draw(image, w: 300, h: 2);
            for (int y = 0; y < 2; y++)
            {
                for (int x = 0; x < 300; x++)
                {
                    Assert.Equal(pixels[y, x] == 0 ? (byte)0x55 : pixels[y, x], drawn[y, x]);
                }
            }
        }
        finally
        {
            image.Dispose();
        }
    }

    [Fact]
    public void GrabOfAnInsetRectangleKeepsItsOffset()
    {
        byte[,] pixels =
        {
            { 1, 1, 1, 1 },
            { 1, 0, 6, 1 },
            { 1, 6, 6, 1 },
            { 1, 1, 1, 1 },
        };
        (RleSprite08? image, bool grabbed) = Grab(pixels, rectangle: new Rect(1, 1, 3, 3));
        try
        {
            Assert.True(grabbed);
            Assert.Equal((2, 2), (image.Width, image.Height));
            Assert.Equal((0, 0, 2, 2), (image.RleLeft, image.RleTop, image.RleWidth, image.RleHeight));
            Assert.Equal(new byte[] { 7, 0, 0, 0, 0, 1, 6, 6, 0, 0, 0, 6, 6 }, Encoded(image));
        }
        finally
        {
            image.Dispose();
        }
    }

    [Fact]
    public void GrabOfAnotherFormatFails()
    {
        DataSurface surface = new(2, 2, pixelFormatId: PixelFormat.Rgb555, palette: null);
        RleSprite08 image = new(null);
        GrabInfo grab = image.CreateGrabInfo();
        try
        {
            LockedSurface lockedSurface = default;
            _ = surface.Lock(ref lockedSurface);
            Assert.False(image.GrabImage(lockedSurface, rectangle: new Rect(0, 0, 2, 2), grabInfo: grab));
            _ = surface.Unlock();
        }
        finally
        {
            image.Dispose();
        }
    }

    [Fact]
    public void ImageDataIgnoresReservedDwordOnLoadAndWritesZero()
    {
        (RleSprite08 writer, bool grabbed) = Grab(new byte[,] { { 7 } }, rectangle: new Rect(0, 0, 1, 1));
        Assert.True(grabbed);
        using (writer)
        {
            using MemoryStream initial = new();
            writer.WriteImageData(initial);
            byte[] bytes = initial.ToArray();
            // The last four bytes are Delphi TRLESprite08.FReserved.
            bytes[^4] = 0x11;
            bytes[^3] = 0x22;
            bytes[^2] = 0x33;
            bytes[^1] = 0x44;

            using RleSprite08 reader = new(null);
            using MemoryStream input = new(bytes);
            reader.ReadImageData(input);
            Assert.Equal(bytes.Length, input.Position);

            using MemoryStream saved = new();
            reader.WriteImageData(saved);
            byte[] output = saved.ToArray();
            Assert.Equal(bytes.Length, output.Length);
            Assert.Equal(new byte[] { 0, 0, 0, 0 }, output[^4..]);
            Assert.Equal(bytes[..^4], output[..^4]);
        }
    }

    // Draws the image at (0, 0) on an 8-bit surface filled with $55.
    private static byte[,] Draw(RleSprite08 image, int w, int h)
    {
        DataSurface surface = new(palette: new Palette { PixelFormatId = PixelFormat.Bgr24 }, width: w, height: h, pixelFormatId: PixelFormat.Pal8);
        LockedSurface lockedSurface = default;
        Assert.Equal(GraphicsResult.Ok, surface.Lock(ref lockedSurface));
        for (int y = 0; y < h; y++)
        {
            lockedSurface.View().Bytes(y * lockedSurface.Pitch, count: w).Fill(0x55);
        }

        image.ShowOpaque(0, 0, lockedSurface);
        byte[,] result = new byte[h, w];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                result[y, x] = lockedSurface.View()[(y * lockedSurface.Pitch) + x];
            }
        }

        _ = surface.Unlock();
        return result;
    }
}
