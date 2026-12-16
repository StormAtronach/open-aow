namespace Aow.Game.Tests;

/// <summary>A fact that skips when the played save it loads is absent. Extra arguments are shipped files the same test reads.</summary>
public sealed class PlayedSaveFactAttribute : FactAttribute
{
    public PlayedSaveFactAttribute(params string[] shipped)
    {
        if (InstalledContent.Missing(
                InstalledSave.ConfiguredRoot,
                shipped: shipped,
                savesDirectory: TestData.SavesDirectory,
                playedSaveName: TestData.PlayedSaveName,
                requireGameRoot: shipped.Length > 0) is string reason)
        {
            Skip = reason;
        }
    }
}
