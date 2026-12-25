using Aow.Engine.Nodes;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 677 point 4. "X produced at Y" is written when the unit is placed. A day with no
// room writes nothing, and the next day writes nothing again. The original has no line for
// that case.
[Collection("Engine")]
[EngineState]
public sealed class Issue677ProductionLogTests
{
    [Fact]
    public void ACityWritesTheLineOnlyWhenTheUnitIsPlaced()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Yard yard = Yard.Open(terrain: false);

        Assert.False(yard.CityControl.UnitProduced());
        Assert.False(yard.CityControl.UnitProduced());

        Assert.Equal(expected: 0, actual: yard.Logbook.GetCount());
    }

    [Fact]
    public void EmulatingACityWritesTheLineWhenTheUnitHasNoRoom()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Yard yard = Yard.Open(terrain: false);

        Assert.False(yard.CityControl.UnitProduced());
        Assert.False(yard.CityControl.UnitProduced());

        Assert.Equal(expected: 2, actual: yard.Logbook.GetCount());
        Assert.Contains("produced at", yard.Logbook[0].GetText(), comparisonType: StringComparison.Ordinal);
        Assert.Contains("produced at", yard.Logbook[1].GetText(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ACityWritesTheLineWhenTheUnitIsPlaced()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Yard yard = Yard.Open(terrain: true);

        bool placed = yard.CityControl.UnitProduced();

        Assert.True(placed);
        Assert.Equal(expected: 1, actual: yard.Logbook.GetCount());
        Assert.Contains("produced at", yard.Logbook[0].GetText(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AProductionPlaceWritesTheLineOnlyWhenTheUnitIsPlaced()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Yard yard = Yard.Open(terrain: false);

        Assert.False(yard.PlaceControl.UnitProduced());
        Assert.False(yard.PlaceControl.UnitProduced());

        Assert.Equal(expected: 0, actual: yard.Logbook.GetCount());
    }

    [Fact]
    public void EmulatingAProductionPlaceWritesTheLineWhenTheUnitHasNoRoom()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using Yard yard = Yard.Open(terrain: false);

        Assert.False(yard.PlaceControl.UnitProduced());

        Assert.Equal(expected: 1, actual: yard.Logbook.GetCount());
        Assert.Contains("produced at", yard.Logbook[0].GetText(), comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AProductionPlaceWritesTheLineWhenTheUnitIsPlaced()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using Yard yard = Yard.Open(terrain: true);

        bool placed = yard.PlaceControl.UnitProduced();

        Assert.True(placed);
        Assert.Equal(expected: 1, actual: yard.Logbook.GetCount());
        Assert.Contains("produced at", yard.Logbook[0].GetText(), comparisonType: StringComparison.Ordinal);
    }

    private sealed class Yard : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly UnitGraphicsResource? _addedGraphics;

        internal EventLogbook Logbook { get; }

        internal CityProductionControl CityControl { get; }

        internal ProductionPlaceControl PlaceControl { get; }

        private Yard(StrategicMap map, IDisposable mapScope, EventLogbook logbook, CityProductionControl cityControl, ProductionPlaceControl placeControl, UnitGraphicsResource? addedGraphics)
        {
            _mapScope = mapScope;
            _addedGraphics = addedGraphics;
            Map = map;
            Logbook = logbook;
            CityControl = cityControl;
            PlaceControl = placeControl;
        }

        private StrategicMap Map { get; }

        internal static Yard Open(bool terrain)
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine);
            IDisposable mapScope = EngineFixture.UseMap(map);
            UnitGraphicsResource? addedGraphics = null;
            try
            {
                // Disposing the map releases the pack's general, cursor and combat libraries. The extra
                // hold is the one that release returns.
                HoldPackLibraries();
                // A removed graphics resource leaves a null slot, so the next case adds its own and uses that slot.
                addedGraphics = new UnitGraphicsResource(EngineFixture.Engine.GamePack.UnitGraphicsResources)
                {
                    Holder = EngineFixture.Engine,
                };
                int graphicsIndex = EngineFixture.Engine.GamePack.UnitGraphicsResources.Count - 1;

                MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
                MapLevel level = new(container);
                level.CreateMapFieldList(3, 3);
                container.Width = 3;
                container.Height = 3;
                container.LevelCount = 1;
                map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
                for (int x = 0; x < 3; x++)
                {
                    for (int y = 0; y < 3; y++)
                    {
                        MapField grass = container.GetField(x, y, level: 0);
                        if (terrain)
                        {
                            grass.SetTerrain(TerrainType.Grass);
                        }

                        grass.UpdateMapField();
                    }
                }

                Player player = map.Players.GetPlayers(PlayerId.Player1);
                player.PlayerType = PlayerType.Human;
                map.SynchronizeBegin();

                Resource resource = new(null) { Holder = EngineFixture.Engine };
                resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
                IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);
                City city = new(null, holder: EngineFixture.Engine);
                city.SetResource(resource);
                MapField cityField = container.GetField(0, 0, level: 0);
                city.SetOwnerWithoutNotify(cityField);
                _ = cityField.AddHexSprite(city, hexNumber: 0);
                city.SetPlayer(PlayerId.Player1);

                Resource placeResource = new(null) { Holder = EngineFixture.Engine };
                ProductionPlace place = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
                place.SetResource(placeResource);
                MapField placeField = container.GetField(1, 0, level: 0);
                place.SetOwnerWithoutNotify(placeField);
                _ = placeField.AddHexSprite(place, hexNumber: 0);
                city.Production.Settings.Unit = Walker(graphicsIndex);
                place.ProductionControl.Settings.Unit = Walker(graphicsIndex);
                return new Yard(
                    map,
                    mapScope: mapScope,
                    logbook: player.EventLogbook,
                    cityControl: city.Production,
                    placeControl: place.ProductionControl,
                    addedGraphics: addedGraphics);
            }
            catch
            {
                mapScope.Dispose();
                map.Dispose();
                ReleaseGraphics(addedGraphics);
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                Map.Dispose();
            }
            finally
            {
                try
                {
                    ReleaseGraphics(_addedGraphics);
                }
                finally
                {
                    _mapScope.Dispose();
                }
            }
        }

        private static void HoldPackLibraries()
        {
            ImageLibraryManager manager = EngineFixture.Engine.GamePack.ImageLibraryManager;
            _ = manager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "GENERAL.ILB");
            _ = manager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "CURSORS.ILB");
            _ = manager.LinkToImageLibrary(ImageLibraryManagerCategories.Disk, fileName: "COMBAT.ILB");
        }

        private static void ReleaseGraphics(UnitGraphicsResource? addedGraphics)
        {
            if (addedGraphics is null)
            {
                return;
            }

            _ = EngineFixture.Engine.GamePack.UnitGraphicsResources.RemoveChild(addedGraphics);
            addedGraphics.Dispose();
        }

        private static Unit Walker(int graphicsIndex)
        {
            UnitResource resource = new(null) { Holder = EngineFixture.Engine, Level = 1 };
            WalkingUnit unit = new(null, graphicsIndex) { Holder = EngineFixture.Engine };
            unit.SetUnitResource(resource);
            return unit;
        }

        private sealed class WalkingUnit(CustomNode? owner, int graphicsIndex) : Unit(owner)
        {
            public override int Moves => 40;

            public override int UnitGraphicsResourceIndex => graphicsIndex;

            public override string GetName() => "Walker";

            public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

            public override int GetAbilityLevel(AbilityId abilityId) => 0;

            public override int GetRace() => -1;

            public override Alignment GetAlignment() => default;

            public override UnitType GetUnitType() => default;

            public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
        }
    }
}
