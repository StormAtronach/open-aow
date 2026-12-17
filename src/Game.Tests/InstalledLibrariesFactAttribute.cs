using Xunit.Sdk;

namespace Aow.Game.Tests;

/// <summary>Skips when AOW_GAME_ROOT is unset or the installed image libraries are absent.</summary>
[XunitTestCaseDiscoverer("Xunit.Sdk.SkippableFactDiscoverer", "Xunit.SkippableFact")]
public sealed class InstalledLibrariesFactAttribute : FactAttribute
{
    internal static string[] Folders => [Path.Combine(InstalledGamePaths.Root, "Images"), Path.Combine(InstalledGamePaths.Root, "Int")];

    public InstalledLibrariesFactAttribute()
    {
        if (InstalledGamePaths.ConfiguredRoot is null)
        {
            Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            return;
        }

        if (Folders.Any(folder => !Directory.Exists(folder) || !InstalledLibraryFiles.FromFolders([folder]).Any()))
        {
            Skip = ConfiguredPaths.AbsentGameContentMessage("Installed image libraries", location: string.Join(", ", value: Folders));
        }
    }
}

/// <summary>
/// The installed image libraries in one order on every platform. The shipped
/// libraries mix the case of the .ILB extension, and a pattern match is
/// case-sensitive on non-Windows platforms, so the match ignores case. The
/// order is by the relative name with a slash, so the platform separator
/// takes no part in it.
/// </summary>
internal static class InstalledLibraryFiles
{
    internal static string[] Libraries() => FromFolders(InstalledLibrariesFactAttribute.Folders);

    internal static string[] FromFolders(IEnumerable<string> folders)
        => [.. folders
            .SelectMany(folder => Directory.EnumerateFiles(folder, searchPattern: "*.ILB", enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, RecurseSubdirectories = true }))
            .OrderBy(file => Path.GetRelativePath(InstalledGamePaths.Root, path: file).Replace('\\', '/'), comparer: StringComparer.OrdinalIgnoreCase)];

    internal static string[] FromFolder(string folder)
        => [.. Directory.EnumerateFiles(folder, searchPattern: "*.ILB", enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
            .OrderBy(file => Path.GetFileName(file), comparer: StringComparer.OrdinalIgnoreCase)];
}
