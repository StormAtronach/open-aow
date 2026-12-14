namespace Aow.Rtl.Localize;

// A line feed and every carriage return directly before it and directly after it are one break.
internal static class LineFeedSplit
{
    internal readonly record struct Cut(int LineLength, int Next);

    // lineFeed is the 1-based index of the line feed, as Pos returns it.
    internal static Cut BreakAt(string text, int lineFeed)
    {
        int lineLength = lineFeed - 1;
        while (lineLength > 0 && text[lineLength - 1] == '\r')
        {
            lineLength -= 1;
        }

        int next = lineFeed + 1;
        while (next <= text.Length && text[next - 1] == '\r')
        {
            next += 1;
        }

        return new(lineLength, Next: next);
    }
}
