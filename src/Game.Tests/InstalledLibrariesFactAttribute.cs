
namespace Aow.Game.Tests;

/// <summary>Skips when AOW_GAME_ROOT is unset or the installed image libraries are absent.</summary>
public sealed class InstalledLibrariesFactAttribute : FactAttribute
{
    internal static string[] Folders => [Path.Combine(InstalledFontsFactAttribute.Root, "Images"), Path.Combine(InstalledFontsFactAttribute.Root, "Int")];

    public InstalledLibrariesFactAttribute()
    {
        if (InstalledFontsFactAttribute.ConfiguredRoot is null)
        {
            Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            return;
        }

        if (Folders.Any(folder => !Directory.Exists(folder) || !Directory.EnumerateFiles(folder, searchPattern: "*.ILB", searchOption: SearchOption.AllDirectories).Any()))
        {
            Skip = ConfiguredPaths.AbsentGameContentMessage("Installed image libraries", location: string.Join(", ", value: Folders));
        }
    }
}
