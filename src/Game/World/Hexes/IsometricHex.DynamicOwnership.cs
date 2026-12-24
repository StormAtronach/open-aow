using Aow.Game.Draw;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.World.Hexes;

public partial class IsometricHex
{
    protected void UpdateTransitionCore(Type peer, bool isWater, Action<int, int>? shore = null)
    {
        OpenSides = 0;
        Sides &= 0b1100_0000;
        MapField? field = Owner;
        MapLevel level = field.Owner;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, field.HexX, field.HexY, radius: 1);
        while (walk.HexNumber <= 6)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                MapField neighbour = level.GetField(walk.X, walk.Y);
                // A neighbour without a terrain yet reads -1, as the original reads it, in play too (a dead tree
                // regrowing changes the terrain beside such a field).
                int neighbourTerrainNumber = neighbour.TryGetTerrain(out TerrainType terrain) ? terrain.ToOriginal() : -1;
                HexSprite? sprite = neighbour.FindOwnedHexSprite(peer);
                bool hasPeer = sprite is not null;
                sprite ??= neighbour.FindOwnedHexSprite(typeof(BorderHex));
                if (sprite is null)
                {
                    OpenSides |= (byte)(1 << (walk.HexNumber - 1));
                    if (isWater)
                    {
                        // A water hexagon passes its shore handler.
                        shore!(walk.HexNumber, neighbourTerrainNumber switch { 3 => 40, 5 => 80, _ => 0 });
                    }
                }
                else if ((!isWater || hasPeer) && neighbourTerrainNumber != GetTerrain(0).ToOriginal())
                {
                    Sides |= (byte)(1 << (walk.HexNumber - 1));
                }
            }
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
        if (isWater || OpenSides != 0)
        {
            Dynamic ??= new DynamicIsometricHex(this);
        }
        else if (Dynamic is not null)
        {
            Dynamic.Dispose();
            Dynamic = null;
            Sides = (PresentationRandom.Draw(4) << 6).TruncateToByte();
            // A hexagon changes on the map that the engine runs.
            Resource.Engine.HexSpriteMap!.InvalidateStaticScene(field.HexX, field.HexY, field.HexLevel);
        }
    }
}
