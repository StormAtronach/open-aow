namespace Aow.Game.Tests;

/// <summary>
/// An installed-game window fact whose <c>MainForm.Create</c> runs past a logged create.
/// A missing display skips it with the display reason. With a display, the test gates on the shipped manifest.
/// </summary>
public sealed class InstalledManifestWindowFactAttribute : SdlWindowFactAttribute
{
    public InstalledManifestWindowFactAttribute()
    {
        if (Skip is null && InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: false) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// An installed-game window theory whose <c>MainForm.Create</c> runs past a logged create.
/// A missing display skips every row with the display reason. With a display, the test gates on the shipped manifest.
/// </summary>
public sealed class InstalledManifestWindowTheoryAttribute : SdlWindowTheoryAttribute
{
    public InstalledManifestWindowTheoryAttribute()
    {
        if (Skip is null && InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: false) is string reason)
        {
            Skip = reason;
        }
    }
}
