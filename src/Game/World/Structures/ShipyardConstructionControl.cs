// Translated from Shipyard.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;

namespace Aow.Game.World.Structures;

public class ShipyardConstructionControl(CustomNode? owner) : StructureConstructionControl(owner)
{

    // Shipyard.pas:93
    public override void GetInfo(Troop troop, out string text, out int gold, out int days)
    {
        string shipyard = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ShipyardText);
        text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.BuildFormat), args: [shipyard]);
        gold = 50;
        days = 2;
    }

    // Shipyard.pas:100
    public override bool ValidateLocation(Troop troop, ref string reason)
    {
        bool result = base.ValidateLocation(troop, ref reason);
        if (result)
        {
            result = false;
            MapCoordinate location = troop.GetLocation();
            int x = location.X;
            int y = location.Y;
            int mapLevel = location.MapLevel;
            MapLevel level = GetEngine().StrategicMap.MapContainer.GetMapLevel(mapLevel);
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
            while (walk.HexNumber < 7 && !result)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
                {
                    MapField field = level.GetField(walk.X, walk.Y);
                    result = field.TerrainNumber is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater;
                }

                HexNumberWalkData.WalkToNextHexNumber(ref walk);
            }

            if (!result)
            {
                reason = AbilityRules.TranslateResourceString(GetEngine(), S: s_canOnlyBuildNextToWaterText);
            }
        }

        return result;
    }

    // Shipyard.pas:81
    public override StructureResource? StructureResource(Troop troop)
    {
        MapCoordinate location = troop.GetLocation();
        _ = location.X;
        _ = location.Y;
        int mapLevel = location.MapLevel;
        return mapLevel == 0
            ? GetEngine().GamePack.MapObjectResourceList.FindResource<StructureResource>(60)
            : GetEngine().GamePack.MapObjectResourceList.FindResource<StructureResource>(107);
    }

    // Shipyard.pas:78
    public override int Id() => 4;

    private static readonly string s_canOnlyBuildNextToWaterText = "Can only be built next to water";

}
