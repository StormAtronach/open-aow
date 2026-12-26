// Translated from ImageLib.pas.
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

// the base of the 8 bit images. FOwnPalette (the image owns FImagePalette. otherwise it is
// shared through the palette manager of the library), FImagePalette, FRemapPalette (the palette
// the pixels are shown with: the image palette, or the copy remapped to the pixel format of the
// last surface). RegisterPalette (share the palette through the owner's palette manager) and
// UnregisterPalette (make a private copy again)
public class Image08(CustomImageLibrary? owner) : LibraryImage(owner), ILibraryImageClass
{
    static LibraryImage ILibraryImageClass.CreateInstance(CustomImageLibrary? owner) => new Image08(owner);

    private bool _ownPalette;
    // Loading or creating the palette sets both. A cleared image has none, and nothing draws one.
    private LibraryImagePalette? _imagePalette;

    internal Palette RemapPaletteValue { get; private set; } = null!;

    // ImageLib.pas:7152
    public override void Clear()
    {
        UnregisterPalette();
        _imagePalette?.Dispose();
        _imagePalette = null;
        base.Clear();
    }

    // ImageLib.pas:7160
    public override void ReadImageData(Stream stream)
    {
        base.ReadImageData(stream);
        stream.ReadExactly(Bytes.Of(ref _ownPalette));
        if (_ownPalette)
        {
            _imagePalette = new LibraryImagePalette();
            _imagePalette.LoadFromStream(stream);
        }
        else
        {
            int index = default;
            stream.ReadExactly(Bytes.Of(ref index));
            // Only an image of a library stores the index of a shared palette.
            _imagePalette = Owner!.PaletteManager.LinkToPalette(index);
        }

        RemapPaletteValue = _imagePalette.Palette;
    }

    // ImageLib.pas:7179
    public override void WriteImageData(Stream stream)
    {
        base.WriteImageData(stream);
        stream.Write(Bytes.Of(ref _ownPalette));
        if (_ownPalette)
        {
            // An image with data has its palette.
            _imagePalette!.SaveToStream(stream);
        }
        else
        {
            int indexValue = _imagePalette!.IndexValue;
            stream.Write(Bytes.Of(ref indexValue));
            _imagePalette.IndexValue = indexValue;
        }
    }

    // ImageLib.pas:7189
    public virtual void RegisterPalette()
    {
        if (_ownPalette && _imagePalette is not null && Owner is not null)
        {
            LibraryImagePalette previousPalette = _imagePalette;
            _imagePalette = Owner.PaletteManager.RegisterPalette(_imagePalette.Palette);
            previousPalette.Dispose();
            RemapPaletteValue = _imagePalette.Palette;
            _ownPalette = false;
        }
    }

    // ImageLib.pas:7203
    public virtual void UnregisterPalette()
    {
        if (!_ownPalette && _imagePalette is not null)
        {
            LibraryImagePalette palette = new();
            palette.Assign(_imagePalette);
            // RegisterPalette shared the palette through the library of the image.
            Owner!.PaletteManager.UnregisterPalette(_imagePalette.IndexValue);
            _imagePalette = palette;
            RemapPaletteValue = _imagePalette.Palette;
            _ownPalette = true;
        }
    }

    // ImageLib.pas:7218
    public void CreateLibraryImagePalette(Palette palette)
    {
        UnregisterPalette();
        _imagePalette ??= new LibraryImagePalette();

        _imagePalette.Palette.Assign(palette);
        RemapPaletteValue = _imagePalette.Palette;
        _ownPalette = true;
    }

    // ImageLib.pas:7227
    public override void SetOwner(CustomImageLibrary? owner)
    {
        if (owner != Owner)
        {
            UnregisterPalette();
            base.SetOwner(owner);
            RegisterPalette();
        }
    }

    // ImageLib.pas:7237
    public override GraphicsResult RemapToPixelFormat(PixelFormat pixelFormatId)
    {
        // An image with data has its palette.
        RemapPaletteValue = _imagePalette!.RemapPalette(pixelFormatId);
        return GraphicsResult.Ok;
    }

    // ImageLib.pas:7251
    public override bool SupportGrabPixelFormat(PixelFormat pixelFormatId) => pixelFormatId == PixelFormat.Pal8;

    // ImageLib.pas:7258
    // { ShowDC remaps the palette to pfPAL8 (an original slip: the surface is pfRGB565; ShowOpaque
    //   remaps the palette again when it differs). }
    public override void ShowDeviceContext(Rect? sourceRectangle, Rect? destinationRectangle, int deviceContext, Color backgroundColor)
        /* TODO: Implement Windows.WindowFromDC in the platform or editor service. */
        => throw new NotImplementedException();
}
