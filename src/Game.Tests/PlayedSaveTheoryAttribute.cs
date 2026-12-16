namespace Aow.Game.Tests;

/// <summary>A theory that skips when the played save it loads is absent. Extra arguments are shipped files the same test reads.</summary>
public sealed class PlayedSaveTheoryAttribute : TheoryAttribute
{
    public PlayedSaveTheoryAttribute(params string[] shipped)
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
