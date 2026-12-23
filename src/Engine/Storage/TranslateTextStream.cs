// Translated from AoWE.pas.
using Aow.Game;

using Aow.Rtl;
using Aow.Rtl.Localize;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Engine.Storage;

public sealed class TranslateTextStream(GameEngine engine) : TranslateVisit(engine)
{
    // The creator sets the dictionary right after construction, before the stream visits an object.
    public IvDictionary FDictionary { get; internal set; } = null!;

    // Army.PAS:5614
    public override void TranslateStrings(DelphiStringCollection lines)
    {
        if (lines.Count != 0)
        {
            // The join puts <eol> between lines and not after the last, as the loop did.
            string text = string.Join(separator: "<eol>", values: lines);

            text = FDictionary.Translate(text);
            lines.Clear();
            do
            {
                int endOfLine = Pos("<eol>", haystack: text);
                int lineFeed = Pos("\n", haystack: text);
                if ((endOfLine < lineFeed || lineFeed == 0) && endOfLine != 0)
                {
                    _ = lines.Add(Copy(text, index: 1, count: endOfLine - 1));
                    text = Copy(text, index: endOfLine + 5, count: text.Length - endOfLine - 4);
                }
                else
                {
                    if ((lineFeed < endOfLine || endOfLine == 0) && lineFeed != 0)
                    {
                        // Army.PAS:5638. A line feed and every carriage return directly beside it are
                        // one break. A lone carriage return stays. The read stays inside the string
                        // (deviations.md section 43).
                        LineFeedSplit.Cut cut = LineFeedSplit.BreakAt(text, lineFeed: lineFeed);
                        _ = lines.Add(Copy(text, index: 1, count: cut.LineLength));
                        text = Copy(text, index: cut.Next, count: text.Length - cut.Next + 1);
                    }
                    else
                    {
                        _ = lines.Add(text);
                        text = "";
                    }
                }
            }
            while (!IsEmpty(text));
        }
    }

    // Army.PAS:5609
    public override void TranslateString(ref string value) => value = FDictionary.Translate(value);

}
