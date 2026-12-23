// Translated from City.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Game.World.Structures;

// { ot=1 }
// City
public sealed partial class CityProductionControl(CustomNode? owner) : ProductionControl(owner)
{
    // The city sets itself in the initializer that creates its control.
    public City City { get; init; } = null!;

    // City.pas:645
    public override MapCoordinate Location => new(
        City.HexX,
        City.HexY,
        City.HexLevel);

    // City.pas:707
    public override PlayerId? GetPlayer() => City.Player;

    // City.pas:675
    public override bool UnitProduced()
    {
        // The control calls this for the unit whose production ends here, and the settings hold it.
        City city = City;
        bool valid = false;
        int count = city.TerrainCount;
        MapLevel level = city.Owner.Owner;
        int hexY = city.HexY;
        int hexX = city.HexX;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.HexNumber < count && !valid)
        {
            if (city.Resource.TerrainList.Terrain[walk.HexNumber].Value is not null && walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                int hexLevel = city.HexLevel;
                valid = Settings.Unit!.Place(walk.X, walk.Y, L: hexLevel, city.Player, mode: UnitPlaceModes.None) is not null;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (!valid)
        {
            int hexLevel = city.HexLevel;
            int cityHexY = city.HexY;
            int cityHexX = city.HexX;
            valid = Settings.Unit!.Place(cityHexX, cityHexY, L: hexLevel, city.Player, mode: UnitPlaceModes.ScanArea) is not null;
        }

        // The initialization below sets it.
        EventLogbook? logControl = null;
        StrategicMap? strategicMap = null;
        CityProductionEventLog log = RefCountedInitialization.Run(
            () => new CityProductionEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                strategicMap = GetEngine().StrategicMap;
                built.Player = city.Player;
                string name = Settings.Unit!.GetName();
                string fCityName = City.GetName();
                built.Text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.ProducedFormat), args: [name, fCityName]);
                built.SetLocation(level: city.HexLevel, y: city.HexY, x: city.HexX);
                // The built reads the day and player of its creator engine, so it lands on that engine's map too.
                logControl = strategicMap.Players.GetPlayers(built.Player).EventLogbook;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => logControl!.AddEvent(log));
        return valid;
    }

    // City.pas:658
    public override void UnitResearched()
    {
        base.UnitResearched();
        City city = City;
        // The initialization below sets it.
        EventLogbook? logControl = null;
        StrategicMap? strategicMap = null;
        CityProductionEventLog log = RefCountedInitialization.Run(
            () => new CityProductionEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                strategicMap = GetEngine().StrategicMap;
                built.Player = city.Player;
                UnitProduction? unitProduction = UnitProductions.GetItem(Settings.UnitProductionIndex);
                string unitName = GetEngine().GamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex).GetUnitName();
                string name = City.GetName();
                built.Text = DelphiFormat.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.InstalledFormat), args: [unitName, name]);
                built.SetLocation(level: city.HexLevel, y: city.HexY, x: city.HexX);
                // The built reads the day and player of its creator engine, so it lands on that engine's map too.
                logControl = strategicMap.Players.GetPlayers(built.Player).EventLogbook;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => logControl!.AddEvent(log));
    }

    // City.pas:639
    public override void Update()
    {
        base.Update();
        if (UpdateCount == 0)
        {
            City.Update();
        }
    }

    // City.pas:652
    public override Unit? CreateUnitProduction(int index)
    {
        Unit? result = base.CreateUnitProduction(index);
        if (result is not null && City.Enchantments.Contains(CityEnchantmentIds.Warmonger))
        {
            result.SetRank(Unit.Rank.Silver);
        }

        return result;
    }

    // City.pas:710
    public override int UnitProductionTime(int index)
    {
        int unitIndex = UnitProductions.GetItem(index).UnitIndex;
        UnitResource? unitResource = GetEngine().GamePack.UnitResources.GetUnitResource(unitIndex);
        int size = City.Size;
        int result = unitResource.Level - (size / 2) + 1;
        return result < 1 ? 1 : result;
    }
}
