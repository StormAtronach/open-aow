#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from Shipyard.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

using Aow.Rtl;

namespace Aow.Game.World.Structures;

public class ShipyardConstructionControl(CustomNode owner) : StructureConstructionControl(owner)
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
            MapCoordinate coordinate37 = troop.GetLocation();
            int x = coordinate37.X;
            int y = coordinate37.Y;
            int l = coordinate37.MapLevel;
            MapLevel mapLevel = GetEngine().StrategicMap.MapContainer.GetMapLevel(l);
            HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, x, y, radius: 0);
            while (walk.HexNumber < 7 && !result)
            {
                if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
                {
                    MapField fieldValue = mapLevel.GetField(walk.X, walk.Y);
                    result = fieldValue.TerrainNumber is (sbyte)TerrainType.Water or (sbyte)TerrainType.UndergroundWater;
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
    public override StructureResource StructureResource(Troop troop)
    {
        MapCoordinate coordinate38 = troop.GetLocation();
        _ = coordinate38.X;
        _ = coordinate38.Y;
        int l = coordinate38.MapLevel;
        return l == 0
            ? GetEngine().GamePack.MapObjectResourceList.FindResource<StructureResource>(60)
            : GetEngine().GamePack.MapObjectResourceList.FindResource<StructureResource>(107);
    }

    // Shipyard.pas:78
    public override int Id() => 4;

    private static readonly string s_canOnlyBuildNextToWaterText = "Can only be built next to water";

}
