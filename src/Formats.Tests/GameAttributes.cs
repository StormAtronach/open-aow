using Xunit.Sdk;

namespace Aow.Formats.Tests;

/// <summary>The installed game directory at AOW_GAME_ROOT.</summary>
internal static class InstalledGame
{
    public static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    public static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    /// <summary>Skips the current row when this shipped file, or the game root, is absent.</summary>
    public static void SkipUnlessShipped(string relative)
    {
        string? missing = InstalledContent.Missing(
            ConfiguredRoot,
            shipped: [relative],
            savesDirectory: null,
            playedSaveName: null,
            requireGameRoot: true);
        Skip.If(missing is not null, reason: missing ?? "");
    }
}

/// <summary>A fact that skips when a shipped file it reads is absent. No arguments means the game root directory.</summary>
public sealed class GameFactAttribute : FactAttribute
{
    public GameFactAttribute(params string[] shipped)
    {
        if (InstalledContent.Missing(
                InstalledGame.ConfiguredRoot,
                shipped: shipped,
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// A theory that skips when the game root is absent. Each row skips for the file that row reads.
/// No shipped file is named here, because the rows do not share one.
/// </summary>
[XunitTestCaseDiscoverer("Xunit.Sdk.SkippableTheoryDiscoverer", "Xunit.SkippableFact")]
public sealed class GameTheoryAttribute : SkippableTheoryAttribute
{
    public GameTheoryAttribute()
    {
        if (InstalledContent.Missing(
                InstalledGame.ConfiguredRoot,
                shipped: [],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>A fact that reads shipped files and the played save. It skips for the first of those that is absent.</summary>
public sealed class GameAndSaveFactAttribute : FactAttribute
{
    public GameAndSaveFactAttribute(params string[] shipped)
    {
        if (InstalledContent.Missing(
                InstalledGame.ConfiguredRoot,
                shipped: shipped,
                savesDirectory: TestData.SavesDirectory,
                playedSaveName: TestData.PlayedSaveName,
                requireGameRoot: true) is string reason)
        {
            Skip = reason;
        }
    }
}
