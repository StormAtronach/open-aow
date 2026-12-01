
namespace Aow.Game.Tests;

/// <summary>Skips when AOW_GAME_ROOT is unset or the installed fonts are absent.</summary>
public sealed class InstalledFontsFactAttribute : FactAttribute
{
    // The verification suite sets AOW_GAME_ROOT. The German language frames run from a copy of
    // the same install, so its fonts are the same files.
    internal static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    internal static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    internal static string Fonts => Path.Combine(Root, "Int", "Fonts");

    public InstalledFontsFactAttribute()
    {
        if (ConfiguredRoot is null)
        {
            Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            return;
        }

        if (!Directory.Exists(Fonts) || !Directory.EnumerateFiles(Fonts, searchPattern: "*.ILB").Any())
        {
            Skip = ConfiguredPaths.AbsentGameContentMessage("Installed fonts", location: Fonts);
        }
    }
}
