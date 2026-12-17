namespace Aow.Rtl.Host;

/// <summary>
/// The skip reason for one test over the installed game and the played saves.
/// An exact list names the files of one load whose open set is fixed.
/// The manifest names every shipped file of the reference install, for a load whose opens depend on the data.
/// A played save is a separate reason.
/// A shipped name with no extension names a directory. A name with an extension names a file.
/// A manifest name is always a file.
/// </summary>
public static class InstalledContent
{
    public static string? Missing(
        string? gameRoot,
        IReadOnlyList<string> shipped,
        string? savesDirectory,
        string? playedSaveName,
        bool requireGameRoot)
    {
        if (requireGameRoot || shipped.Count > 0)
        {
            if (string.IsNullOrEmpty(gameRoot))
            {
                return ConfiguredPaths.MissingGameRootEnvironmentMessage;
            }

            if (!Directory.Exists(gameRoot))
            {
                return $"Shipped directory is absent: {gameRoot}. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
            }

            foreach (string relative in shipped)
            {
                if (MissingShipped(gameRoot, relative) is { } missing)
                {
                    return missing;
                }
            }
        }

        return playedSaveName is null ? null : MissingPlayedSave(savesDirectory, fileName: playedSaveName);
    }

    /// <summary>
    /// The skip for a test that gates on the whole shipped manifest.
    /// A missing root names that directory. Missing files are listed in manifest order,
    /// or the first ten and the count when more are missing, and the reason names the root.
    /// A played save is a separate reason after the manifest.
    /// </summary>
    public static string? MissingManifest(
        string? gameRoot,
        IReadOnlyList<string> manifest,
        string? savesDirectory,
        string? playedSaveName)
    {
        if (string.IsNullOrEmpty(gameRoot))
        {
            return ConfiguredPaths.MissingGameRootEnvironmentMessage;
        }

        if (!Directory.Exists(gameRoot))
        {
            return $"Shipped directory is absent: {gameRoot}. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
        }

        List<string> missing = [];
        foreach (string relative in manifest)
        {
            string full = Path.Combine(gameRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full))
            {
                missing.Add(relative);
            }
        }

        return missing.Count > 0
            ? ManifestReason(gameRoot, missing)
            : playedSaveName is null ? null : MissingPlayedSave(savesDirectory, fileName: playedSaveName);
    }

    private static string ManifestReason(string gameRoot, List<string> missing)
    {
        const int reportedFileCount = 10;
        if (missing.Count <= reportedFileCount)
        {
            return $"Shipped files are absent from {gameRoot}: {string.Join(separator: ", ", values: missing)}. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
        }

        string listed = string.Join(separator: ", ", values: missing.Take(reportedFileCount));
        return $"Shipped files are absent from {gameRoot}: {listed}. {missing.Count} files are missing. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
    }

    private static string? MissingShipped(string gameRoot, string relative)
    {
        string full = Path.Combine(gameRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        bool isFile = Path.GetExtension(relative).Length > 0;
        bool present = isFile ? File.Exists(full) : Directory.Exists(full);
        string kind = isFile ? "file" : "directory";
        return present
            ? null
            : $"Shipped {kind} {relative} is absent: {full}. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
    }

    private static string? MissingPlayedSave(string? savesDirectory, string fileName)
    {
        if (savesDirectory is null)
        {
            return TestData.MissingRepositorySaveMessage(fileName);
        }

        string path = Path.Combine(savesDirectory, fileName);
        return File.Exists(path) ? null : $"Test data save {fileName} is absent: {path}.";
    }
}
