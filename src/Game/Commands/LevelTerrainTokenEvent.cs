#nullable disable warnings
// Translated from GlobalTargetSpells.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Commands;

public class LevelTerrainTokenEvent(CustomNode? owner) : GlobalTargetSpellTokenEvent(owner)
{

    // GlobalTargetSpells.pas:940
    public new const int ClassId = 135_945;

    // GlobalTargetSpells.pas:968
    public override bool Process(Troop source, int value)
    {
        _ = base.Process(source, value);
        PlayDefaultEffects(Location.X, Location.Y, layer: Location.MapLevel);
        LevelTerrain();
        GamePack gamePack = GetEngine().GamePack;
        Spell? spell = gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))];
        gamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(EventSpellId))].CastingDone(source, mana: spell.BaseManaCost);
        return false;
    }

    // GlobalTargetSpells.pas:943
    public void LevelTerrain()
    {
        MapLevel level = GetEngine().StrategicMap.MapContainer.MapLevels[Location.MapLevel];
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, Location.X, Location.Y, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                MapField mapField = level.Field[walk.X, walk.Y];
                if (((GlobalTargetSpell)(object?)GetEngine().GamePack.SpellControl[SpellId.LevelTerrain]).ValidTargetMapField(mapField) && mapField.GetArmyHexSprite() is null)
                {
                    GetEngine().StrategicMap.ClearTerrain(walk.X, walk.Y, L: Location.MapLevel, radius: 0, terrainType: -1);
                    if (mapField.TerrainNumber == TerrainType.Earth.ToOriginal())
                    {
                        _ = GetEngine().StrategicMap.ChangeTerrain(null, walk.X, walk.Y, L: Location.MapLevel, radius: 0, terrainType: (int)TerrainType.Dirt);
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }
}
