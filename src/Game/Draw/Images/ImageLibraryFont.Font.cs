#nullable disable warnings

using System.Globalization;
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

public sealed partial class ImageLibraryFont
{
    private HashSet<int>? _missingGlyphs;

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
            if (image is null)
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
            if (image is null)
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

    // A missing space is the 5 pixel gap and is not a miss. The sample keeps accents and replaces a control.
    private void NoteGlyph(int code, string text)
    {
        if (code == 32 || !(_missingGlyphs ??= []).Add(code))
        {
            return;
        }

        char glyph = Cp1252.Char((byte)code);
        int point = glyph;
        string mark = glyph is >= ' ' and <= '~' and not '\'' and not '"' ? $" '{glyph}'" : "";
        string label = FileName.Length == 0 ? nameof(ImageLibraryFont) : Path.GetFileName(FileName);
        HostLog.Warning(RtlHost.Logger, text: string.Create(CultureInfo.InvariantCulture, handler: $"{label} has no glyph for U+{point:X4}{mark} (code {code}) in \"{Sample(text)}\"."));
    }

    private static string Sample(string text)
    {
        int keep = text.Length > 40 ? 37 : text.Length;
        if (keep < text.Length && text[keep - 1] is >= '\uD800' and <= '\uDBFF')
        {
            keep -= 1;
        }

        string cut = keep == text.Length ? text : string.Concat(text.AsSpan(0, length: keep), "...");
        return string.Concat(cut.Select(static c => c is <= '\u001F' or (>= '\u007F' and <= '\u009F') ? '?' : c));
    }
}
