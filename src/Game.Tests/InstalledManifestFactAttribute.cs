namespace Aow.Game.Tests;

/// <summary>
/// One manifest walk per process, root, and played-save flag.
/// xUnit builds every gate while it discovers the assembly, and an isolated child discovers the whole assembly inside a short wait.
/// A second call with the same root and flag returns the first result.
/// The install is read once for that key, so a later change in the same process is not seen.
/// </summary>
internal static class InstalledManifestGate
{
    private readonly record struct Key(string? Root, bool PlayedSave);

    private static readonly Dictionary<Key, string?> s_reasons = [];

    private static readonly Lock s_gate = new();

    internal static string? Missing(string? gameRoot, bool playedSave)
    {
        Key key = new(gameRoot, playedSave);
        lock (s_gate)
        {
            if (s_reasons.TryGetValue(key, out string? cached))
            {
                return cached;
            }

            string? reason = InstalledContent.MissingManifest(
                gameRoot,
                manifest: ShippedManifest.Files,
                savesDirectory: playedSave ? TestData.SavesDirectory : null,
                playedSaveName: playedSave ? TestData.PlayedSaveName : null);
            s_reasons[key] = reason;
            return reason;
        }
    }
}

/// <summary>
/// A fact that gates on every shipped file of the reference install.
/// The skip lists every missing file, or the first ten and the count when more are missing, and it names the root.
/// </summary>
public sealed class InstalledManifestFactAttribute : FactAttribute
{
    /// <param name="playedSave">Also require the played save under testdata.</param>
    public InstalledManifestFactAttribute(bool playedSave = false)
    {
        if (InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: playedSave) is string reason)
        {
            Skip = reason;
        }
    }
}

/// <summary>
/// A theory that gates on every shipped file of the reference install.
/// The skip lists every missing file, or the first ten and the count when more are missing, and it names the root.
/// </summary>
public sealed class InstalledManifestTheoryAttribute : TheoryAttribute
{
    /// <param name="playedSave">Also require the played save under testdata.</param>
    public InstalledManifestTheoryAttribute(bool playedSave = false)
    {
        if (InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: playedSave) is string reason)
        {
            Skip = reason;
        }
    }
}
