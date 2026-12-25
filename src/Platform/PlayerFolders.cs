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
    /// files there from <paramref name="settingsDirectory"/>, where an earlier version kept them. A file or a
    /// folder that cannot move stays where it is and stops no other, and the next start tries again. No file
    /// replaces another one.
    /// </summary>
    public static void Prepare(string playerDirectory, string settingsDirectory, ILogger logger)
    {
        Try(() =>
        {
            foreach (string folder in Directory.Exists(settingsDirectory) ? Directory.GetDirectories(settingsDirectory) : [])
            {
                MoveFolder(folder, parent: playerDirectory, logger);
            }

            foreach (string file in Directory.Exists(settingsDirectory) ? Directory.GetFiles(settingsDirectory) : [])
            {
                if (!StaysWithSettings(Path.GetFileName(file)))
                {
                    MoveFile(file, folder: playerDirectory, logger);
                }
            }
        }, logger);
        Try(() => _ = Directory.CreateDirectory(Existing(playerDirectory, name: SaveFolder)), logger);
    }

    private static void Try(Action action, ILogger logger)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            HostLog.HostError(logger, error: error, location: "PlayerFolders");
        }
    }

    private static bool StaysWithSettings(string name)
        => name.StartsWith("settings.json", comparisonType: StringComparison.OrdinalIgnoreCase) || name.StartsWith("openaow.", comparisonType: StringComparison.OrdinalIgnoreCase);

    private static void MoveFolder(string folder, string parent, ILogger logger)
        => Try(() =>
        {
            string target = Existing(parent, name: Path.GetFileName(folder));
            foreach (string child in Directory.GetDirectories(folder))
            {
                MoveFolder(child, parent: target, logger);
            }

            foreach (string file in Directory.GetFiles(folder))
            {
                MoveFile(file, folder: target, logger);
            }

            if (!Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }, logger);

    private static void MoveFile(string file, string folder, ILogger logger)
        => Try(() =>
        {
            _ = Directory.CreateDirectory(folder);
            string name = Path.GetFileName(file), target = Path.Combine(folder, name);
            // The game takes names that differ only in the letter case as one name.
            for (int copy = 2; Directory.EnumerateFileSystemEntries(folder).Any(entry => string.Equals(Path.GetFileName(entry), Path.GetFileName(target), comparisonType: StringComparison.OrdinalIgnoreCase)); copy++)
            {
                target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({copy}){Path.GetExtension(name)}");
            }

            File.Move(file, destFileName: target);
        }, logger);

    // The folder's own spelling, when it is there in another letter case.
    private static string Existing(string parent, string name)
        => (Directory.Exists(parent) ? Directory.EnumerateDirectories(parent).Order(StringComparer.Ordinal).FirstOrDefault(folder => string.Equals(Path.GetFileName(folder), name, comparisonType: StringComparison.OrdinalIgnoreCase)) : null)
            ?? Path.Combine(parent, name);
}
