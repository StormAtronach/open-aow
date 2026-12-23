using System.Text;

namespace Aow.Rtl.Host;

// Unicode form C for a host name. The tables in the paired data file are
// Unicode 17.0.0. A string whose UTF-16 code units are all below U+0300 is
// already form C. The generator checks that no code point in that range, and
// no composition pair, changes such a string.
internal static partial class UnicodeFormC
{
    private const int HangulSBase = 0xAC00;
    private const int HangulLBase = 0x1100;
    private const int HangulVBase = 0x1161;
    private const int HangulTBase = 0x11A7;
    private const int HangulLCount = 19;
    private const int HangulVCount = 21;
    private const int HangulTCount = 28;
    private const int HangulNCount = HangulVCount * HangulTCount;
    private const int HangulSCount = HangulLCount * HangulNCount;

    public static string Fold(string text)
    {
        foreach (char unit in text)
        {
            if (unit >= '\u0300')
            {
                return Apply(text);
            }
        }

        return text;
    }

    private static string Apply(string text)
    {
        List<int> decomposed = [];
        for (int i = 0; i < text.Length; i++)
        {
            int code = text[i];
            if (char.IsHighSurrogate((char)code) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                code = char.ConvertToUtf32(text[i], lowSurrogate: text[i + 1]);
                i++;
            }

            Decompose(code, into: decomposed);
        }

        Reorder(decomposed);
        string folded = Encode(Compose(decomposed));
        return string.Equals(folded, text, comparisonType: StringComparison.Ordinal) ? text : folded;
    }

    private static void Decompose(int code, List<int> into)
    {
        int syllable = code - HangulSBase;
        if ((uint)syllable < HangulSCount)
        {
            int lead = HangulLBase + (syllable / HangulNCount);
            int vowel = HangulVBase + (syllable % HangulNCount / HangulTCount);
            int trail = HangulTBase + (syllable % HangulTCount);
            into.Add(lead);
            into.Add(vowel);
            if (trail != HangulTBase)
            {
                into.Add(trail);
            }

            return;
        }

        int index = IndexOf(s_decompositionCodes, code);
        if (index < 0)
        {
            into.Add(code);
            return;
        }

        int offset = s_decompositionOffsets[index];
        int count = s_decompositionLengths[index];
        for (int i = 0; i < count; i++)
        {
            into.Add(s_decompositionValues[offset + i]);
        }
    }

    private static void Reorder(List<int> codes)
    {
        int start = 0;
        while (start < codes.Count)
        {
            if (CombiningClass(codes[start]) == 0)
            {
                start++;
                continue;
            }

            int end = start + 1;
            while (end < codes.Count && CombiningClass(codes[end]) != 0)
            {
                end++;
            }

            for (int i = start + 1; i < end; i++)
            {
                int code = codes[i];
                int codeClass = CombiningClass(code);
                int position = i;
                while (position > start && CombiningClass(codes[position - 1]) > codeClass)
                {
                    codes[position] = codes[position - 1];
                    position--;
                }

                codes[position] = code;
            }

            start = end;
        }
    }

    private static List<int> Compose(List<int> decomposed)
    {
        List<int> result = [];
        int starter = -1;
        int lastClass = 0;
        foreach (int code in decomposed)
        {
            int combiningClass = CombiningClass(code);
            if (starter >= 0)
            {
                int composed = TryCompose(result[starter], right: code, lastClass: lastClass, rightClass: combiningClass);
                if (composed >= 0)
                {
                    result[starter] = composed;
                    continue;
                }
            }

            result.Add(code);
            if (combiningClass == 0)
            {
                starter = result.Count - 1;
                lastClass = 0;
            }
            else
            {
                lastClass = combiningClass;
            }
        }

        return result;
    }

    // A mark composes with the last starter only when every mark between them
    // has a strictly lower combining class. Hangul leading and vowel jamo both
    // have class 0, so that pair is tried only when no mark has appeared since
    // the starter. An intervening mark blocks the syllable.
    private static int TryCompose(int left, int right, int lastClass, int rightClass)
    {
        if (lastClass == 0 && rightClass == 0)
        {
            int hangul = HangulComposition(left, right);
            return hangul >= 0 ? hangul : Composition(left, mark: right);
        }

        return lastClass < rightClass ? Composition(left, mark: right) : -1;
    }

    private static int HangulComposition(int left, int right)
    {
        if (left is >= HangulLBase and < HangulLBase + HangulLCount
            && right is >= HangulVBase and < HangulVBase + HangulVCount)
        {
            return HangulSBase
                + ((left - HangulLBase) * HangulNCount)
                + ((right - HangulVBase) * HangulTCount);
        }

        int index = left - HangulSBase;
        return index is >= 0 and < HangulSCount
            && index % HangulTCount == 0
            && right is > HangulTBase and < HangulTBase + HangulTCount
            ? left + (right - HangulTBase)
            : -1;
    }

    private static int Composition(int starter, int mark)
    {
        long key = ((long)starter << 32) | (uint)mark;
        int index = IndexOf(s_compositionKeys, key);
        return index < 0 ? -1 : s_compositionValues[index];
    }

    private static int CombiningClass(int code)
    {
        int index = IndexOf(s_combiningCodes, code);
        return index < 0 ? 0 : s_combiningClasses[index];
    }

    private static int IndexOf(int[] keys, int code)
    {
        int low = 0;
        int high = keys.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >>> 1);
            int candidate = keys[middle];
            if (candidate == code)
            {
                return middle;
            }

            if (candidate < code)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
    }

    private static int IndexOf(long[] keys, long key)
    {
        int low = 0;
        int high = keys.Length - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) >>> 1);
            long candidate = keys[middle];
            if (candidate == key)
            {
                return middle;
            }

            if (candidate < key)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return -1;
    }

    private static string Encode(List<int> codes)
    {
        StringBuilder built = new(codes.Count);
        foreach (int code in codes)
        {
            if (code <= 0xFFFF)
            {
                _ = built.Append((char)code);
            }
            else
            {
                int shifted = code - 0x1_0000;
                _ = built.Append((char)(0xD800 + (shifted >> 10)));
                _ = built.Append((char)(0xDC00 + (shifted & 0x3FF)));
            }
        }

        return built.ToString();
    }
}
