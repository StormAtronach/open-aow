using System.Globalization;
using Aow.Formats.Schema;
using Aow.Rtl.Host;

namespace Aow.Formats.Original;

public enum IntegerMapping
{
    None,
    TwosComplement,
}

internal static class OriginalWidth
{
    internal static long Require(EncodeContext context, SchemaProperty? property, DocumentNodePath path, long value, int width, bool signed, IntegerMapping mapping = IntegerMapping.None)
    {
        bool signedDomain = signed || mapping == IntegerMapping.TwosComplement;
        long minimum = signedDomain ? -(1L << ((width * 8) - 1)) : 0;
        long maximum = signedDomain ? (1L << ((width * 8) - 1)) - 1 : (1L << (width * 8)) - 1;
        if (value < minimum || value > maximum)
        {
            if (!GateSwitches.EmulateOriginalBugs)
            {
                string delphiType = (width, signedDomain) switch
                {
                    (1, false) => "Byte",
                    (1, true) => "Shortint",
                    (2, false) => "Word",
                    (2, true) => "Smallint",
                    (4, false) => "Longword",
                    (4, true) => "Integer",
                    _ => throw new ArgumentOutOfRangeException(nameof(width)),
                };
                string number = value.ToString(CultureInfo.InvariantCulture);
                string constraint = $"Delphi {delphiType}, {minimum.ToString(CultureInfo.InvariantCulture)} to {maximum.ToString(CultureInfo.InvariantCulture)}";
                context.Refuse(context.Fail(
                    Codes.Unrepresentable,
                    message: $"{property?.Owner.Name ?? "The value"}.{property?.Name ?? "Value"} value {number} does not fit {constraint}.",
                    at: null,
                    path,
                    value: number,
                    constraint));
                return 0;
            }
        }

        int bits = width * 8;
        ulong mask = bits == 64 ? ulong.MaxValue : (1UL << bits) - 1;
        return (long)((ulong)value & mask);
    }
}
