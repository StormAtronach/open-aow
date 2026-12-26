using Aow.Formats.Json;

namespace Aow.Game.Tests;

/// <summary>The pictures of a map level in a document that a test builds.</summary>
internal static class LevelPictures
{
    private const int Players = 12;

    /// <summary>What each player explored, from the flags of each cell.</summary>
    internal static JsonObject Explored(int width, int height, Func<int, int, int> flags)
    {
        JsonObject explored = new();
        for (int player = 0; player < Players; player++)
        {
            int bit = 1 << player;
            if (!Enumerable.Range(0, count: width * height).Any(i => (flags(i % width, i / width) & bit) != 0))
            {
                continue;
            }

            JsonArray rows = new();
            for (int y = 0; y < height; y++)
            {
                _ = rows.Add(new JsonString(string.Concat(Enumerable.Range(0, count: width).Select(x => (flags(x, y) & bit) != 0 ? '#' : '.'))));
            }

            _ = explored.Add($"Player[{player + 1}]", rows);
        }

        return explored;
    }
}
