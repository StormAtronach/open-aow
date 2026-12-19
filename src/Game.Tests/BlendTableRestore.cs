using Aow.Game.Draw;

namespace Aow.Game.Tests;

// Puts back the blend tables a fact replaced. The saved tables stay installed until the new
// tables replace them, so a fact that never installed its own tables changes nothing here.
internal static class BlendTableRestore
{
    internal static void Restore((LookupBlendTableCollection100 Alpha, LookupBlendTableCollection100 Intensity, LookupBlendTableCollection100 Brighten, LookupBlendTableCollection100 Shadow, LookupBlendTableCollection100 Linear) previousTables)
    {
        if (ReferenceEquals(GraphicsState.AlphaBlendTable, previousTables.Alpha))
        {
            return;
        }

        GraphicsState.AlphaBlendTable?.Dispose();
        GraphicsState.IntensityBlendTable?.Dispose();
        GraphicsState.BrightenBlendTable?.Dispose();
        GraphicsState.ShadowBlendTable?.Dispose();
        GraphicsState.LinearAlphaBlendTable?.Dispose();
        (GraphicsState.AlphaBlendTable, GraphicsState.IntensityBlendTable, GraphicsState.BrightenBlendTable, GraphicsState.ShadowBlendTable, GraphicsState.LinearAlphaBlendTable) = previousTables;
    }
}
