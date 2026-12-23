using static Aow.Rtl.DelphiStrings;

namespace Aow.Rtl;

public static class PCharStrings
{
    public static int StrLen(Ptr<byte> value)
    {
        int count = 0;
        while (value[count] != 0)
        {
            count++;
        }

        return count;
    }

    public static string StrPasBuffer(ReadOnlySpan<byte> value)
    {
        int end = value.IndexOf((byte)0);
        return Cp1252.Decode((end < 0 ? value : value[..end]).ToArray());
    }

    public static Ptr<byte> StrCopy(Ptr<byte> destination, Ptr<byte> source)
    {
        Ptr<byte>.Copy(source, destination, count: StrLen(source) + 1);
        return destination;
    }

    public static int StrLComp(Ptr<byte> left, Ptr<byte> right, int maxLength)
    {
        for (int i = 0; i < maxLength; i++)
        {
            int difference = left[i] - right[i];
            if (difference != 0 || left[i] == 0)
            {
                return difference;
            }
        }
        return 0;
    }

    public static Ptr<byte> StrScan(Ptr<byte> value, byte character)
    {
        for (int i = 0; ; i++)
        {
            if (value[i] == character)
            {
                return value + i;
            }

            if (value[i] == 0)
            {
                return default;
            }
        }
    }

    public static string SetString(Ptr<byte> source, int length) => length <= 0 ? ""
        : source.IsNull ? new string('\0', count: length) : Cp1252.Decode(source.AsSpan(length));

    public static string FromPChar(Ptr<byte> value) => value.IsNull ? "" : Cp1252.Decode(value.AsSpan(StrLen(value)));

    public static string NullTerminatedText(string? value)
    {
        value = RequireString(value);
        int end = value.IndexOf('\0');
        return end < 0 ? value : value[..end];
    }
}
