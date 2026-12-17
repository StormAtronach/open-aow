
namespace Aow.Game.Tests;

public sealed class InstalledFactAttribute : FactAttribute
{
    public InstalledFactAttribute(params string[] shipped)
    {
        Shipped = shipped;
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

    public IReadOnlyList<string> Shipped { get; }
}
