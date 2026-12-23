// Translated from GFXE.pas.

namespace Aow.Game.Draw;

// Table (32 x 32 bytes, row I at byte I * 32)
public sealed partial class BlendTable5Bit : BlendTable
{
    // The rows of the table. RowView[I][J] reads and writes the byte at row I and column J.
    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash of the
    // byte array on the game thread (issue 417).
    public readonly struct Rows(byte[] bytes)
    {
        public Span<byte> this[int row] => bytes.AsSpan(row * 32, length: 32);

        public override bool Equals(object? obj)
            => throw new NotSupportedException("Rows does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("Rows does not support identity hashing on the game thread (issue 417).");
    }

    public Rows RowView => new(Table);

    // GFXE.pas:9609
    public BlendTable5Bit() => Initialize(5, table: new byte[32 * 32]);

    // GFXE.pas:9621
    public override BlendTable Copy()
    {
        BlendTable result = new BlendTable5Bit();
        result.Assign(this);
        return result;
    }
}
