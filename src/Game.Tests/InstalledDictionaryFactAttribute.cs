namespace Aow.Game.Tests;

/// <summary>A fact that skips when a dictionary file it reads is absent. No names means the Dict directory.</summary>
public sealed class InstalledDictionaryFactAttribute : FactAttribute
{
    public InstalledDictionaryFactAttribute(params string[] names)
    {
        string[] shipped = names.Length == 0
            ? ["Dict"]
            : [.. names.Select(name => name.Contains('/') ? name : "Dict/" + name)];
        if (InstalledContent.Missing(
                InstalledSave.ConfiguredRoot,
                shipped: shipped,
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) is string reason)
        {
            Skip = reason;
        }
    }
}
