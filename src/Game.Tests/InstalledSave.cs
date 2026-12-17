
namespace Aow.Game.Tests;

/// <summary>The installed game at AOW_GAME_ROOT, and the played save the installed-game tests load.</summary>
internal static class InstalledSave
{
    public static string? ConfiguredRoot => ConfiguredPaths.ConfiguredFullGameRoot;

    public static string Root => ConfiguredPaths.RequireConfiguredFullGameRoot();

    /// <summary>The played save After the Fall.asg from testdata/saves.</summary>
    public static string Save => TestData.RequireSave(TestData.PlayedSaveName);

    /// <summary>
    /// Copies the played save into the user directory. The layered file service opens that
    /// copy. A path outside the game root and the user directory does not open.
    /// </summary>
    public static string Stage(string userDirectory)
    {
        string destinationDirectory = Path.Combine(userDirectory, "Save");
        _ = Directory.CreateDirectory(destinationDirectory);
        string destination = Path.Combine(destinationDirectory, TestData.PlayedSaveName);
        File.Copy(Save, destFileName: destination, overwrite: true);
        return destination;
    }
}
