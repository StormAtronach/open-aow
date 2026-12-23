// Translated from GFXE.pas.
using System.Buffers.Binary;

namespace Aow.Game.Draw;

// A palette of 256 entries. Each entry is one 32-bit pixel value whose meaning follows
// PixelFormatId: red, green, blue and a flags byte for pfBGR24 and pfRGB24, a 16-bit colour in the
// low half after Remap to pfRGB565 or pfRGB555, a whole pixel after ImageLibraryFont.SetColor.
public sealed partial class Palette
{
    private const int EntryCount = 256;

    private readonly uint[] _pixels = new uint[EntryCount];

    public PixelFormat PixelFormatId { get; set; }

    // The pixel values of the entries, in entry order, for the blitters.
    public ReadOnlySpan<uint> Pixels => _pixels;

    public Entry this[int index]
    {
        get => new(_pixels[index]);
        set => _pixels[index] = value.Value;
    }

    // GFXE.pas:11050
    public void LoadFromStream(Stream stream)
    {
        Span<byte> image = stackalloc byte[4 + (4 * EntryCount)];
        stream.ReadExactly(image);
        PixelFormatId = (PixelFormat)BinaryPrimitives.ReadInt32LittleEndian(image);
        for (int i = 0; i < EntryCount; i++)
        {
            _pixels[i] = BinaryPrimitives.ReadUInt32LittleEndian(image.Slice(4 + (4 * i), length: 4));
        }
    }

    // GFXE.pas:11056
    public void SaveToStream(Stream stream)
    {
        Span<byte> image = stackalloc byte[4 + (4 * EntryCount)];
        BinaryPrimitives.WriteInt32LittleEndian(image, value: (int)PixelFormatId);
        for (int i = 0; i < EntryCount; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(image.Slice(4 + (4 * i), length: 4), value: _pixels[i]);
        }

        stream.Write(image);
    }

    // GFXE.pas:11068
    // The original returns a pointer to the entry, the entry's value here. Writes go through the
    // indexer.
    public Entry GetEntry(int index) => this[index];

    // GFXE.pas:11073
    public GraphicsResult Remap(PixelFormat newPixelFormatId)
    {
        GraphicsResult result = GraphicsResult.Ok;
        if (newPixelFormatId != PixelFormatId)
        {
            switch (PixelFormatId)
            {
                case PixelFormat.Bgr24:
                    switch (newPixelFormatId)
                    {
                        case PixelFormat.Rgb565:
                            {
                                for (int i = 0; i <= 255; i++)
                                {
                                    Entry paletteEntry = this[i];
                                    this[i] = paletteEntry with { PackedColor = (ushort)(((paletteEntry.Red & 0b1111_1000) << 8) + ((paletteEntry.Green & 0b1111_1100) << 3) + (paletteEntry.Blue >>> 3)) };
                                }
                            }

                            break;
                        case PixelFormat.Rgb555:
                            {
                                for (int i = 0; i <= 255; i++)
                                {
                                    Entry paletteEntry = this[i];
                                    this[i] = paletteEntry with { PackedColor = (ushort)(((paletteEntry.Red & 0b1111_1000) << 7) + ((paletteEntry.Green & 0b1111_1000) << 2) + (paletteEntry.Blue >>> 3)) };
                                }
                            }

                            break;
                        case PixelFormat.Xrgb32:
                            result = GraphicsResult.Ok;
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Rgb24:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Rgb32:
                        default:
                            result = GraphicsResult.NotSupported;
                            break;
                    }

                    break;
                case PixelFormat.Rgb24:
                    switch (newPixelFormatId)
                    {
                        case PixelFormat.Rgb565:
                            {
                                for (int i = 0; i <= 255; i++)
                                {
                                    Entry paletteEntry = this[i];
                                    this[i] = paletteEntry with { PackedColor = (ushort)(((paletteEntry.Blue & 0b1111_1000) << 8) + ((paletteEntry.Green & 0b1111_1100) << 3) + (paletteEntry.Red >>> 3)) };
                                }
                            }

                            break;
                        case PixelFormat.Rgb555:
                            {
                                for (int i = 0; i <= 255; i++)
                                {
                                    Entry paletteEntry = this[i];
                                    this[i] = paletteEntry with { PackedColor = (ushort)(((paletteEntry.Blue & 0b1111_1000) << 7) + ((paletteEntry.Green & 0b1111_1000) << 2) + (paletteEntry.Red >>> 3)) };
                                }
                            }

                            break;
                        case PixelFormat.Xrgb32:
                            result = GraphicsResult.Ok;
                            break;
                        case PixelFormat.None:
                        case PixelFormat.Pal8:
                        case PixelFormat.Argb1555:
                        case PixelFormat.Rgb24:
                        case PixelFormat.Bgr24:
                        case PixelFormat.Rgb32:
                        default:
                            result = GraphicsResult.NotSupported;
                            break;
                    }

                    break;
                case PixelFormat.None:
                case PixelFormat.Pal8:
                case PixelFormat.Rgb555:
                case PixelFormat.Argb1555:
                case PixelFormat.Rgb565:
                case PixelFormat.Rgb32:
                case PixelFormat.Xrgb32:
                default:
                    result = GraphicsResult.NotSupported;
                    break;
            }

            if (result.IsSuccess())
            {
                PixelFormatId = newPixelFormatId;
            }
        }
        else
        {
            return GraphicsResult.Ok;
        }

        return result;
    }

    // GFXE.pas:11140
    public bool Compare(Palette palette)
    {
        bool result;
        if (palette.PixelFormatId == PixelFormatId)
        {
            int index;
            switch ((int)PixelFormatId & 0b0001_1111)
            {
                case 8:
                    result = true;
                    index = 255;
                    while (index >= 0 && result)
                    {
                        result = palette[index].PackedColor == this[index].PackedColor;
                        index -= 1;
                    }

                    break;
                case 16:
                    result = true;
                    index = 255;
                    while (index >= 0 && result)
                    {
                        result = palette[index].PackedColor == this[index].PackedColor;
                        index -= 1;
                    }

                    break;
                case 24:
                    result = true;
                    index = 255;
                    while (index >= 0 && result)
                    {
                        result = palette[index].PackedColor == this[index].PackedColor && palette[index].Blue == this[index].Blue;
                        index -= 1;
                    }

                    break;
                // Never reached: and 31 leaves 0 for a 32-bit format, as in the original.
                case 32:
                    return Pixels.SequenceEqual(palette.Pixels);
                default:
                    return false;
            }
        }
        else
        {
            return false;
        }

        return result;
    }

    // One palette entry, a 32-bit pixel value stored little-endian (GFXE.pas TPaletteEntry). The
    // channels name its bytes: Red, Green, Blue and Flags (the record's Reserved), and PackedColor
    // the low 16 bits (the record's W) that a 16-bit pixel format keeps there.
    public readonly record struct Entry(uint Value)
    {
        public Entry(byte red, byte green, byte blue, byte flags = 0)
            : this(red | ((uint)green << 8) | ((uint)blue << 16) | ((uint)flags << 24))
        {
        }

        public byte Red { get => (byte)Value; init => Value = (Value & 0xFFFF_FF00u) | value; }

        public byte Green { get => (byte)(Value >> 8); init => Value = (Value & 0xFFFF_00FFu) | ((uint)value << 8); }

        public byte Blue { get => (byte)(Value >> 16); init => Value = (Value & 0xFF00_FFFFu) | ((uint)value << 16); }

        public byte Flags { get => (byte)(Value >> 24); init => Value = (Value & 0xFF_FF_FFu) | ((uint)value << 24); }

        public ushort PackedColor { get => (ushort)Value; init => Value = (Value & 0xFFFF_0000u) | value; }
    }
}
