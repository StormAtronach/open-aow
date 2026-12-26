// Translated from GFXE.pas.
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

// FBits, FTable (the bytes of the table, which the original addresses with a pointer into the
// derived class's own field)
public class BlendTable
{

    // GFXE.pas:741
    public virtual BlendTable Copy() => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:742
    public virtual void Assign(BlendTable source) => throw AbstractErrorException.Create("Abstract Error");

    // GFXE.pas:9601
    public void Initialize(int bits, byte[] table)
    {
        Table = table;
        Bits = bits;
    }

    public int Bits { get; private set; }
    // The constructor of each table class calls Initialize, which sets it.
    public byte[] Table { get; private set; } = null!;

    // The bytes of the table in one span, as the blenders read them.
    public ReadOnlySpan<byte> Bytes => Table;

    internal static void GenerateAlphaBlendTable(BlendTable? table, float alpha)
    {
        if (table is BlendTable5Bit fiveBit)
        {
            for (int sourceChannel = 0; sourceChannel <= 31; sourceChannel++)
            {
                for (int destinationChannel = 0; destinationChannel <= 31; destinationChannel++)
                {
                    fiveBit.RowView[sourceChannel][destinationChannel] = (byte)Round((double)((double)sourceChannel * alpha) + ((double)((double)1 - alpha) * destinationChannel));
                }
            }
        }
        else
        {
            throw new NotSupportedException("BlendTable format not supported");
        }
    }

    internal static void GenerateIntensityBlendTable(BlendTable? table, float intensity)
    {
        if (table is BlendTable5Bit fiveBit)
        {
            for (int sourceChannel = 0; sourceChannel <= 31; sourceChannel++)
            {
                for (int destinationChannel = 0; destinationChannel <= 31; destinationChannel++)
                {
                    float factor = sourceChannel == 0 ? 0 : (float)((double)((double)((double)sourceChannel * intensity) * 1.75) / (sourceChannel + destinationChannel));

                    int blendedChannel = Round((double)sourceChannel * factor) + destinationChannel;
                    if (blendedChannel > 31)
                    {
                        blendedChannel = 31;
                    }

                    fiveBit.RowView[sourceChannel][destinationChannel] = (byte)blendedChannel;
                }
            }
        }
    }

    internal static void GenerateShadowBlendTable(BlendTable? table, float shadow)
    {
        if (table is BlendTable5Bit fiveBit)
        {
            for (int sourceChannel = 0; sourceChannel <= 31; sourceChannel++)
            {
                for (int destinationChannel = 0; destinationChannel <= 31; destinationChannel++)
                {
                    float darkening = (float)((double)((31 - sourceChannel) * ((double)1 / 31)) * shadow);
                    int blendedChannel = Round((double)((double)1 - darkening) * destinationChannel);
                    if (blendedChannel < 0)
                    {
                        blendedChannel = 0;
                    }

                    if (blendedChannel > destinationChannel)
                    {
                        blendedChannel = destinationChannel;
                    }

                    fiveBit.RowView[sourceChannel][destinationChannel] = (byte)blendedChannel;
                }
            }
        }
    }

    internal static void GenerateBrightenBlendTable(BlendTable? table, float brighten)
    {
        if (table is BlendTable5Bit fiveBit)
        {
            for (int sourceChannel = 0; sourceChannel <= 31; sourceChannel++)
            {
                for (int destinationChannel = 0; destinationChannel <= 31; destinationChannel++)
                {
                    int blendedChannel = Round((double)((double)sourceChannel * brighten) + ((double)((double)1 - brighten) * destinationChannel));
                    if (blendedChannel < destinationChannel)
                    {
                        blendedChannel = destinationChannel;
                    }

                    fiveBit.RowView[sourceChannel][destinationChannel] = (byte)blendedChannel;
                }
            }
        }
    }

    internal static void GenerateLinearAlphaBlendTable(BlendTable? table, float alpha)
    {
        if (table is BlendTable5Bit fiveBit)
        {
            for (int sourceChannel = 0; sourceChannel <= 31; sourceChannel++)
            {
                float opacity = (double)alpha > 0 ? (float)(sourceChannel / ((double)31 * alpha)) : 1;

                if ((double)opacity > 1)
                {
                    opacity = 1;
                }

                for (int destinationChannel = 0; destinationChannel <= 31; destinationChannel++)
                {
                    fiveBit.RowView[sourceChannel][destinationChannel] = (byte)Round((double)((double)sourceChannel * opacity) + ((double)((double)1 - opacity) * destinationChannel));
                }
            }
        }
        else
        {
            throw new NotSupportedException("BlendTable format not supported");
        }
    }
}
