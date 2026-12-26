// Translated from CombatILTer.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Terrain;

namespace Aow.Game.Draw;

public sealed class CombatImageLibraryTerrainShadow(CustomNode? owner) : HexSprite(owner)
{
    // The terrain that makes the shadow sets it.
    public CombatImageLibraryTerrain Terrain { get; init; } = null!;

    // CombatILTer.pas:82
    public override int GetShowPriority() => (Terrain.GetShowPriority() & 0b0011_1111_1111_1111_1111_1111_1111) - 1_677_721_600;

    // CombatILTer.pas:96
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface) => Terrain.ShowShadow(pixelXSurface, pixelYSurface, lockedSurface);
}
