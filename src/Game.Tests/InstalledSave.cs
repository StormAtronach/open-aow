
namespace Aow.Game.Tests;

/// <summary>Whether the installed game is present at AOW_GAME_ROOT.</summary>
internal static class InstalledSave
{
    public static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    public static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    /// <summary>A shipped original save, the source of the edited documents.</summary>
    public static string Save => Path.Combine(Root, "Save", "After the Fall.asg");

    public static string? SkipReason
        => ConfiguredRoot is null
            ? ConfiguredPaths.MissingGameRootEnvironmentMessage
            : File.Exists(Save) ? null : ConfiguredPaths.AbsentGameRootMessage(ConfiguredRoot);
}
