using Aow.Game.World.Movement;

namespace Aow.Game.World.Map;

public partial class GameMap
{
    // HSMAP.PAS:496. The view combines the two signed terrain bytes as one word.
    public bool CanChangeTerrain(MapObject sender, int x, int y, int level, TerrainList terrain)
    {
        bool result = true;
        TerrainList savedTerrainList = new();
        savedTerrainList.SetCount(terrain.Count);
        MapLevel mapLevel = MapContainer.GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        bool InRange() => terrain.GetUsed(walk.HexNumber) && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height;
        while (walk.HexNumber < terrain.Count)
        {
            if (InRange())
            {
                // The field values before the footprint applies, as the original number pair: a field
                // without a terrain yet saves -1 and gets it back below.
                MapField field = mapLevel.GetField(walk.X, walk.Y);
                sbyte oldTerrainNumber = field.TryGetTerrain(out TerrainType currentTerrain) ? currentTerrain.ToOriginal() : (sbyte)-1;
                savedTerrainList.SetTandO(walk.HexNumber, terrainAndOverlay: (byte)oldTerrainNumber | ((byte)field.OverlayType.ToOriginal() << 8));
                if (terrain.GetTerrain(walk.HexNumber).Value is { } newTerrain)
                {
                    field.SetTerrain(newTerrain);
                }

                if (terrain.GetOverlay(walk.HexNumber).Value is { } newOverlay)
                {
                    field.OverlayType = newOverlay;
                }
            }
            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
        HexNumberWalkData.InitializeHexNumberWalk(out walk, x, y, radius: 0);
        try
        {
            while (walk.HexNumber < terrain.Count && result)
            {
                if (InRange())
                {
                    result = mapLevel.GetField(walk.X, walk.Y).CanChangeTerrain(sender);
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }
        finally
        {
            // The question leaves no answer in the fields, and a sprite that throws leaves none either.
            HexNumberWalkData.InitializeHexNumberWalk(out walk, x, y, radius: 0);
            while (walk.HexNumber < terrain.Count)
            {
                if (InRange())
                {
                    MapField field = mapLevel.GetField(walk.X, walk.Y);
                    int pair = savedTerrainList.GetTandO(walk.HexNumber);
                    field.SetTerrain(TerrainType.FromOriginal((sbyte)pair));
                    field.OverlayType = OverlayType.FromOriginal((sbyte)(pair >> 8));
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }
        }

        return result;
    }

    // The walks of ChangeTerrain write the new values into every field before the sprites change. A throw in between
    // leaves the hexes from the given number on with sprites of the old terrain, so their fields get the old values
    // back (deviations.md section 274).
    private static void RestoreTerrain(MapLevel mapLevel, int x, int y, int radius, int firstHexNumber, Action<MapField, int> restore)
    {
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.HexNumber >= firstHexNumber && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                restore(mapLevel.GetField(walk.X, walk.Y), arg2: walk.HexNumber);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }
}
