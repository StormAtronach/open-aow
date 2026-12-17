namespace Aow.Game.Tests;

/// <summary>Paths in the installed game. The caller gates on the files it reads.</summary>
internal static class InstalledGamePaths
{
    internal static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    internal static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    internal static string Fonts => Path.Combine(Root, "Int", "Fonts");
}
