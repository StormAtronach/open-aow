#nullable disable warnings
// Translated from Storms.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.World.Map;

namespace Aow.Game.Draw.Animations;

public class IceStorm(CustomNode? owner) : BlastStorm(owner)
{

    // Storms.pas:363
    public new const int ClassId = 135_738;

    // Storms.pas:390
    public override void ChangeStormTerrain(MapField mapField, ref sbyte terrainType, in sbyte overlayType)
    {
        // { Original sends terrain 13 to the default branch before the ice refresh test. }
        if (terrainType == 0)
        {
            terrainType = 6;
        }
        else
        {
            if (terrainType != 6)
            {
                terrainType = 3;
            }
            else
            {
                if (terrainType is (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundIce)
                {
                    FrozenWaterHexSprite ice = mapField.FindOwnedHexSprite<FrozenWaterHexSprite>();
                    if (ice is not null)
                    {
                        ice.DaysRemaining = CountDomain.FitSignedDuration(3 + ((GetEngine().StrategicMap.Random(11) - 5) / 5));
                        ice.CasterPlayer = Player;
                    }
                }
            }
        }
    }

    // Storms.pas:373. The original tests the stored terrain number, and -1 falls outside the ice terrains.
    public override void StormTerrainChanged(MapField mapField, sbyte originalTerrainType, sbyte originalOverlayType)
    {
        if (mapField.TerrainNumber is (sbyte)TerrainType.Ice or (sbyte)TerrainType.UndergroundIce && (byte)originalTerrainType is not (6 or 13))
        {
            FrozenWaterHexSprite ice = mapField.FindOwnedHexSprite<FrozenWaterHexSprite>();
            GameEngine engine = GetEngine();
            if (ice is null)
            {
                ice = new FrozenWaterHexSprite(null) { Holder = CreationHolder() };
                _ = engine.StrategicMap.PlaceHex(ice, mapField.HexX, mapField.HexY, L: mapField.HexLevel);
            }

            ice.DaysRemaining = CountDomain.FitSignedDuration(3 + ((engine.StrategicMap.Random(11) - 5) / 5));
            ice.CasterPlayer = Player;
        }
    }

    // Storms.pas:409
    public override string StormFileName() => "EFFECTS\\STORM1.ILB";

    // Storms.pas:414
    public override StormType StormType() => Magic.Spells.StormType.Ice;

    // Storms.pas:368
    public override string Name() => AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.IceStormText);

}
