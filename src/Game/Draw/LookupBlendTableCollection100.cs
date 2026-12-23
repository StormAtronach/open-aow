#nullable disable warnings
// Translated from GFXE.pas.

namespace Aow.Game.Draw;

// FTables, Lookup (101 tables, indexed by percentage)
public sealed class LookupBlendTableCollection100 : IDisposable
{

    // { ImageLib's blitters read Lookup directly; adding lines here moves the Asserts below }
    public BlendTable[] Lookup { get; } = new BlendTable[101];

    // GFXE.pas:9687
    public BlendTable GetLookupTables(int index) => Lookup[index];

    // GFXE.pas:9674
    public LookupBlendTableCollection100() => Tables = new BlendTableList();

    // GFXE.pas:9680
    public void Dispose() => Clear();

    // GFXE.pas:9692
    public void Clear()
    {
        Tables.Clear();
        Array.Clear(Lookup);
    }

    // GFXE.pas:9698
    public bool GenerateLookupTables(int bits, Action<BlendTable?, float> generateTable, int count)
    {
        Clear();
        if (bits == 5 && count > 0)
        {
            for (int tableIndex = 0; tableIndex <= count - 1; tableIndex++)
            {
                BlendTable? table = bits switch
                {
                    5 => new BlendTable5Bit(),
                    _ => null,
                };
                float weight = count != 1 ? (float)((double)tableIndex / (count - 1)) : (float)0.5;

                generateTable(table, weight);
                Tables.Add(table);
            }

            for (int percentage = 0; percentage <= 100; percentage++)
            {
                int tableIndex = percentage * count / 100;
                if (tableIndex == count)
                {
                    tableIndex = count - 1;
                }

                BlendTable blendTable = Tables.Tables[tableIndex];
                Lookup[percentage] = blendTable;
            }

            return true;
        }
        else
        {
            return false;
        }
    }

    public BlendTableList Tables { get; }

    public sealed class LookupTablesAccessor(LookupBlendTableCollection100 target)
    {
        public BlendTable this[int index] => target.GetLookupTables(index);
    }

    public LookupTablesAccessor LookupTables => new(this);
}
