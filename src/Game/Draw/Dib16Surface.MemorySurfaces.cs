#nullable disable warnings

using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw;

public sealed partial class Dib16Surface { private bool _memoryLocked; }

public sealed partial class Dib16Surface
{
    public Dib16Surface(int width, int height, PixelFormat pixelFormatId)
    {
        SetPixelFormatId(pixelFormatId);
        _ = Resize(width, height);
    }

    internal void SetPixelFormatId(PixelFormat pixelFormat)
    {
        if (pixelFormat is not PixelFormat.Rgb555 and not PixelFormat.Rgb565 and not PixelFormat.Argb1555)
        {
            throw new NotSupportedException("Pixel format");
        }

        if (_memoryLocked && pixelFormat != _pixelFormatId)
        {
            throw new InvalidOperationException("Pixel format after Lock");
        }

        _pixelFormatId = pixelFormat;
    }

    public override GraphicsResult Resize(int width, int height)
    {
        if (_width == width && _height == height && _bits is not null)
        {
            return GraphicsResult.Ok;
        }

        (_pitch, _bits) = MemorySurfaces.Allocate(width, height: height, format: _pixelFormatId, alignment: 4);
        _width = width;
        _height = height;
        return GraphicsResult.Ok;
    }

    public override GraphicsResult Lock(ref LockedSurface lockedSurface)
    {
        _memoryLocked = true;
        lockedSurface = MemorySurfaces.Describe(_width, height: _height, _pitch, format: _pixelFormatId, _bits, palette: null);
        return GraphicsResult.Ok;
    }

    public override GraphicsResult Unlock() => GraphicsResult.Ok;
    public override GraphicsResult Blit(Surface? destination, Rect? sourceRectangle, int x, int y) => base.Blit(destination, sourceRectangle, x, y);
    public override GraphicsResult Clear(Color color) => base.Clear(color);
    public override int BlitDeviceContext(int deviceContext, Rect? sourceRectangle, Rect? destinationRectangle) => throw new NotSupportedException("Native device context");

    public override void Dispose()
    {
        _bits = null;
        _width = _height = _pitch = 0;
        base.Dispose();
    }

    public int Handle => throw new NotSupportedException("Native surface handle");
}
