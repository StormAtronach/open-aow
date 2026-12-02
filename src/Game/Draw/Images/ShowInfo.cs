// Translated from ImageLib.pas.
using System.Buffers.Binary;

namespace Aow.Game.Draw.Images;

// { How an image is shown (8 bytes): the blend value is a percentage into the blend table
//     collection of the blend mode, or the blend table itself for bmUser. }
public struct ShowInfo
{
    public ShowMode ShowMode { get; set; }
    public BlendMode BlendMode { get; set; }
    public BlendValue Blend { get; set; }

    // The file image: the mode bytes at 0 and 1, two zero padding bytes at 2 and the percentage at
    // 4. A table writes 0 where the original wrote its address, which no reader of a file uses,
    // and reading always yields the percentage case. Bytes 2 and 3 are padding in Delphi TShowInfo
    // (0 in every stored image): load ignores them and save writes 0.
    private readonly byte[] Image()
    {
        byte[] image = new byte[8];
        image[0] = (byte)ShowMode;
        image[1] = (byte)BlendMode;
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(4), value: Blend.TryGetValue(out int percentage) ? percentage : 0);
        return image;
    }

    public int ReadImage(Stream stream, bool exact)
    {
        byte[] image = Image();
        int count = stream.Read(image);
        ShowMode = (ShowMode)image[0];
        BlendMode = (BlendMode)image[1];
        Blend = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(4));
        return exact && count != 8 ? throw new EndOfStreamException("Stream read error") : count;
    }

    public readonly int WriteImage(Stream stream, bool exact)
    {
        byte[] image = Image();
        stream.Write(image);
        int count = image.Length;
        return exact && count != 8 ? throw new IOException("Stream write error") : count;
    }

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override readonly bool Equals(object? obj)
        => throw new NotSupportedException("ShowInfo does not support value equality or identity hashing (issue 417).");

    public override readonly int GetHashCode()
        => throw new NotSupportedException("ShowInfo does not support identity hashing on the game thread (issue 417).");
}
