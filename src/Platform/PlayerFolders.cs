using Aow.Rtl;
using Microsoft.Extensions.Logging;

namespace Aow.Platform;

/// <summary>
/// The player's files on a system that shows one folder of the application to the player. Saves, e-mail
/// games and own libraries are there, and the settings and the log stay in a folder that it does not show.
/// </summary>
public static class PlayerFolders
{
    // The folder that a player copies a save into before the game made one.
    private const string SaveFolder = "Save";

    /// <summary>
    /// Makes <paramref name="playerDirectory"/> ready for the start of the application, and moves the player's
    /// files there from <paramref name="settingsDirectory"/>, where an earlier version kept them. A file that
    /// cannot move stays where it is, and the next start tries again. No file replaces another one.
    /// </summary>
    public static void Prepare(string playerDirectory, string settingsDirectory, ILogger logger)
    {
        try
        {
            if (Directory.Exists(settingsDirectory))
            {
                foreach (string folder in Directory.GetDirectories(settingsDirectory))
                {
                    MoveFolder(folder, target: Existing(playerDirectory, name: Path.GetFileName(folder)), logger);
                }

                foreach (string file in Directory.GetFiles(settingsDirectory).Where(file => !StaysWithSettings(Path.GetFileName(file))))
                {
                    MoveFile(file, folder: playerDirectory, logger);
                }
            }

            _ = Directory.CreateDirectory(Existing(playerDirectory, name: SaveFolder));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            HostLog.HostError(logger, error: error, location: "PlayerFolders.Prepare");
        }
    }

    private static bool StaysWithSettings(string name)
        => name.StartsWith("settings.json", comparisonType: StringComparison.OrdinalIgnoreCase) || name.StartsWith("openaow.", comparisonType: StringComparison.OrdinalIgnoreCase);

    private static void MoveFolder(string folder, string target, ILogger logger)
    {
        foreach (string child in Directory.GetDirectories(folder))
        {
            MoveFolder(child, target: Existing(target, name: Path.GetFileName(child)), logger);
        }

        foreach (string file in Directory.GetFiles(folder))
        {
            MoveFile(file, folder: target, logger);
        }

        if (!Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }

    private static void MoveFile(string file, string folder, ILogger logger)
    {
        try
        {
            _ = Directory.CreateDirectory(folder);
            string name = Path.GetFileName(file), target = Path.Combine(folder, name);
            // The game takes names that differ only in the letter case as one name.
            for (int copy = 2; Directory.EnumerateFileSystemEntries(folder).Any(entry => string.Equals(Path.GetFileName(entry), Path.GetFileName(target), comparisonType: StringComparison.OrdinalIgnoreCase)); copy++)
            {
                target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({copy}){Path.GetExtension(name)}");
            }

            File.Move(file, destFileName: target);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            HostLog.HostError(logger, error: error, location: "PlayerFolders.MoveFile");
        }
    }

    // The folder's own spelling, when it is there in another letter case.
    private static string Existing(string parent, string name)
        => (Directory.Exists(parent) ? Directory.EnumerateDirectories(parent).Order(StringComparer.Ordinal).FirstOrDefault(folder => string.Equals(Path.GetFileName(folder), name, comparisonType: StringComparison.OrdinalIgnoreCase)) : null)
            ?? Path.Combine(parent, name);
}
