#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Draw;

// signed days remaining, caster player
public class FrozenWaterHexSprite(CustomNode? owner) : SingleHexSprite(owner), ITurnCycle
{
    public new const int ClassId = 131_436;

    public int DaysRemaining { get; set; }
    public PlayerId? CasterPlayer { get; set; } = PlayerId.Independent;

    // Structur.PAS:4280
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        DaysRemaining = CountDomain.RequireLoaded(
            persister,
            field: "DaysRemaining",
            value: persister.SByte("DaysRemaining", value: DaysRemaining.TruncateToSByte()),
            minimum: CountDomain.SteppingSignedMinimum,
            maximum: CountDomain.SteppingSignedMaximum,
            objectName: "FrozenWaterHexSprite");
        CasterPlayer = persister.OptionalPlayer("CasterPlayer", value: CasterPlayer, width: IdWidth.SByte, fallback: 0);
    }

    // Structur.PAS:4518
    public virtual void StartTurnAfterChildren(PlayerId? player) => NewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));

    // Structur.PAS:4482
    public override int Level => 28;

    // Structur.PAS:4503. A notice with no terrain reads as -1, which is outside ice, and the sprite disposes.
    public override void TerrainChanged(in HexSpriteTerrainInfo info)
    {
        base.TerrainChanged(info);
        if (info.HexNumber == 0 && !(info.TryGetTerrain(out TerrainType terrain) && (terrain is TerrainType.Ice or TerrainType.UndergroundIce)))
        {
            Dispose();
        }
    }

    // Structur.PAS:4524
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        int hexY = HexY;
        HexGeometry.HexToPixel(HexX, hexY, out int x, out int y);
        x = x - pixelXSurface + 16;
        y = y - pixelYSurface + 16;
        int hexX = HexX;
        int hexY2 = HexY;
        int hexY3 = HexY;
        GameEngine engine = GetEngine();
        engine.GamePack.ImageSequences.ShowLooped(70, x, y, engine.StrategicMap.Frame, offset: hexX + hexY2 + (hexY3 * 2), lockedSurface);
    }

    // Structur.PAS:4494
    public void MeltIce()
    {
        GameEngine engine = GetEngine();
        if (Owner.TerrainNumber == TerrainType.Ice.ToOriginal())
        {
            int hexY = HexY;
            int hexX = HexX;
            _ = engine.StrategicMap.ChangeTerrain(this, hexX, hexY, L: HexLevel, radius: 0, terrainType: 0);
        }
        else
        {
            if (Owner.TerrainNumber == TerrainType.UndergroundIce.ToOriginal())
            {
                int hexY = HexY;
                int hexX = HexX;
                _ = engine.StrategicMap.ChangeTerrain(this, hexX, hexY, L: HexLevel, radius: 0, terrainType: 10);
            }
            else
            {
                Dispose();
            }
        }
    }

    // Structur.PAS:4299
    public void NewTurn(PlayerId player)
    {
        if (player == CasterPlayer)
        {
            DaysRemaining = CountDomain.FitSteppingSigned(DaysRemaining - 1);
            if (DaysRemaining <= 0)
            {
                MeltIce();
            }
        }
    }
}
