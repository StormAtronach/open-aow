using System.Globalization;
using System.Text;
using Aow.Game.Draw.Images;

namespace Aow.Game.Tests;

// The test owns the miss list. The product keeps one sink and the once-per-image log line.
internal sealed class ImageMissRecorder : IDisposable
{
    private readonly List<RecordedImageMiss> _misses = [];

    private readonly bool _keepRepeats;

    private readonly Action<ImageMiss> _onMiss;

    internal ImageMissRecorder(bool keepRepeats = true)
    {
        _keepRepeats = keepRepeats;
        _onMiss = OnMiss;
        ImageDraw.Sink = _onMiss;
    }

    internal string Context { get; set; } = "";

    internal IReadOnlyList<RecordedImageMiss> Misses => _misses;

    public void Dispose()
    {
        if (ImageDraw.Sink == _onMiss)
        {
            ImageDraw.Sink = null;
        }
    }

    internal void RequireNone(string mapName)
    {
        if (_misses.Count == 0)
        {
            return;
        }

        StringBuilder text = new();
        _ = text.Append(mapName);
        _ = text.Append(" has a missing image.");
        foreach (RecordedImageMiss recorded in _misses)
        {
            ImageMiss miss = recorded.Miss;
            string kind = miss.Skipped ? "skipped" : "threw";
            _ = text.AppendLine();
            _ = text.Append(string.Create(CultureInfo.InvariantCulture, handler: $"{recorded.Context} {miss.Caller} index {miss.Index} in {miss.LibraryName} {kind}"));
        }

        throw new InvalidOperationException(text.ToString());
    }

    private void OnMiss(ImageMiss miss)
    {
        if (!_keepRepeats)
        {
            for (int i = 0; i < _misses.Count; i++)
            {
                ImageMiss stored = _misses[i].Miss;
                if (stored.Index == miss.Index
                    && stored.Skipped == miss.Skipped
                    && string.Equals(stored.Caller, miss.Caller, comparisonType: StringComparison.Ordinal)
                    && string.Equals(stored.LibraryName, miss.LibraryName, comparisonType: StringComparison.Ordinal))
                {
                    return;
                }
            }
        }

        _misses.Add(new RecordedImageMiss(Context, miss));
    }
}

internal readonly record struct RecordedImageMiss(string Context, ImageMiss Miss);
