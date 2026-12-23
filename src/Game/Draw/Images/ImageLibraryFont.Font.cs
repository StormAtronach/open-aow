#nullable disable warnings

using System.Globalization;
using System.Runtime.CompilerServices;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

public sealed partial class ImageLibraryFont
{
    [InlineArray(4)]
    private struct GlyphMiss
    {
        private ulong _element0;
    }

    // One bit per character code. Touched only when the glyph is absent.
    private GlyphMiss _glyphMiss;

    // ImageLib.pas:6308 and 6337 store a reference index in an image variable.
    internal int TextWidth(string text)
    {
        int width = 0;
        // One table lookup per char, no allocation (strings.md 2.4). IsEmpty reads the null switch as Encode did.
        if (DelphiStrings.IsEmpty(text))
        {
            return width;
        }

        foreach (char c in text)
        {
            int code = Cp1252.Byte(c);
            LibraryImage? image = GetSafe(code);
            // A missing space is the 5 pixel gap.
            if (image is null && code != 32)
            {
                NoteGlyph(code, text: text);
            }

            width += (image?.Width ?? 5) + CharacterDistance;
        }
        return width;
    }

    internal void ShowText(int x, int y, string text, in LockedSurface lockedSurface)
    {
        if (DelphiStrings.IsEmpty(text))
        {
            return;
        }

        foreach (char c in text)
        {
            int code = Cp1252.Byte(c);
            LibraryImage? image = GetSafe(code);
            // A missing space is the 5 pixel gap.
            if (image is null && code != 32)
            {
                NoteGlyph(code, text: text);
            }

            image?.Show(x, y, lockedSurface);
            x += (image?.Width ?? 5) + CharacterDistance;
        }
    }

    internal void SetColor(Color value)
    {
        if (_fontColorPaletteIndex >= 0 && PaletteManager.Palettes.Count != 0)
        {
            LibraryImagePalette palette = PaletteManager.Palettes[0];
            palette.Palette[_fontColorPaletteIndex] =
                new((uint)PixelFormats.Color2PixelInfo(value, palette.Palette.PixelFormatId, palette: null));
            palette.RemapPaletteValue?[_fontColorPaletteIndex] =
                    new((uint)PixelFormats.Color2PixelInfo(value, palette.RemapPaletteValue.PixelFormatId, palette: null));
        }
        _color = value;
    }

    // The quoted character and the sample stay in ASCII. A byte from the system code page is not
    // valid UTF-8 in the frame log.
    private void NoteGlyph(int code, string text)
    {
        ref ulong word = ref _glyphMiss[code >> 6];
        ulong mask = 1UL << (code & 63);
        if ((word & mask) != 0)
        {
            return;
        }

        word |= mask;
        char glyph = Cp1252.Char((byte)code);
        int point = glyph;
        bool quote = glyph is >= ' ' and <= '~' and not '\'' and not '"';
        string shown = quote
            ? string.Create(CultureInfo.InvariantCulture, handler: $"U+{point:X4} '{glyph}'")
            : string.Create(CultureInfo.InvariantCulture, handler: $"U+{point:X4}");
        string sample = Sample(text);
        string label = FileName.Length == 0 ? nameof(ImageLibraryFont) : Path.GetFileName(FileName);
        HostLog.Warning(RtlHost.Logger, text: string.Create(CultureInfo.InvariantCulture, handler: $"{label} has no glyph for {shown} (code {code}) in \"{sample}\"."));
    }

    private static string Sample(string text)
    {
        int count = text.Length < 40 ? text.Length : 40;
        return count == 0 ? "" : string.Create(count, state: text, action: static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = c is >= ' ' and <= '~' and not '"' and not '\\' ? c : '?';
            }

            if (source.Length > 40)
            {
                span[^3] = '.';
                span[^2] = '.';
                span[^1] = '.';
            }
        });
    }
}
