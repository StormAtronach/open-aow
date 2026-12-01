namespace Aow.Formats.Tests;

/// <summary>Whether the installed game is present at AOW_GAME_ROOT.</summary>
internal static class InstalledGame
{
    public static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    public static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    public static bool Present
        => ConfiguredRoot is { } root
            && File.Exists(Path.Combine(root, "Release", "Release.hss"))
            && Directory.Exists(Path.Combine(root, "Scenario", "Custom"));

    public static string? SkipReason
        => ConfiguredRoot is null
            ? ConfiguredPaths.MissingGameRootEnvironmentMessage
            : Present ? null : ConfiguredPaths.AbsentGameRootMessage(ConfiguredRoot);
}

/// <summary>A fact that skips with the resolved root when the installed game is absent.</summary>
public sealed class GameFactAttribute : FactAttribute
{
    public GameFactAttribute()
    {
        if (InstalledGame.SkipReason is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>A theory that skips with the resolved root when the installed game is absent.</summary>
public sealed class GameTheoryAttribute : TheoryAttribute
{
    public GameTheoryAttribute()
    {
        if (InstalledGame.SkipReason is string reason)
        {
            Skip = reason;
        }
    }
}
