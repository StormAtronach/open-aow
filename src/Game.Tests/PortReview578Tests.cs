using System.Buffers.Binary;
using System.Text;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class PortReview578Tests
{
    private sealed class PlacedUnitHexSprite(CustomNode? owner, sbyte hexX, sbyte hexY) : TacticalBattleUnitHexSprite(owner)
    {
        public override sbyte HexX => hexX;

        public override sbyte HexY => hexY;

        public override sbyte HexLevel => 0;
    }

    private sealed class WoundedUnit(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 1;

        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;

        public override int GetHits() => 10;

        public override int UnitGraphicsResourceIndex => 0;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    // Item 1: City.NewDay with stored race byte 0x80 (-128) takes the random-race branch without OverflowException.
    [Fact]
    public void CityNewDayWithRaceByte0x80PicksRandomRaceWithoutOverflow()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        WorldMapCampaign? savedCampaign = EngineFixture.Engine.Campaign;
        using WorldMapCampaign campaign = new(null!) { Holder = EngineFixture.Engine };
        try
        {
            MemberNames.Field(typeof(GameEngine), name: "Campaign")!.SetValue(EngineFixture.Engine, value: campaign);
            campaign.RaceHistory.Add(1);
            MemberNames.Field(typeof(StrategicMap), name: "GameType")!.SetValue(map, value: GameType.Campaign);
            map.Day = 2;

            _ = new RaceResource(pack.RaceResources) { Holder = EngineFixture.Engine };
            _ = new RaceResource(pack.RaceResources) { Holder = EngineFixture.Engine };
            Race firstRace = new(map.Races) { RaceIndex = 0, Enabled = true };
            Race secondRace = new(map.Races) { RaceIndex = 1, Enabled = true };
            _ = firstRace;
            _ = secondRace;

            _ = CreateGrid(map, width: 5, height: 5, terrain: TerrainType.Grass);

            Resource cityResource = new(pack.MapObjectResourceList) { Holder = EngineFixture.Engine, ResourceId = 1 };
            cityResource.ImageSequenceList = new ImageSequenceList(null, imageLibrary: cityResource.ImageLibrary);
            _ = cityResource.ImageSequenceList.Add(new ImageSequence(cityResource.ImageSequenceList));
            cityResource.AttachToEngineAfterChildren(EngineFixture.Engine);
            using City sourceCity = new(null!, holder: EngineFixture.Engine)
            {
                Player = PlayerId.Independent,
                Mode = City.Modes.Razed,
            };
            sourceCity.SetResource(cityResource);
            sourceCity.ResourceLinked = true;
            MemberNames.Field(typeof(City), name: "Race")!.SetValue(sourceCity, value: -128);

            // Round-trip race byte 0x80 (-128) through persistence, the exact shape from a crafted or damaged file.
            EnginePersistableFactory factory = new(EngineFixture.Engine);
            ObjectNode cityTree = TreeWriter.Write(sourceCity, factory: factory);
            using City city = new(null!, holder: EngineFixture.Engine);
            TreeReader.Read(cityTree, objectValue: city, factory: factory);
            Assert.Equal(-128, city.Race);

            city.SetOwnerWithoutNotify(map.MapContainer!.GetField(2, 2, level: 0));
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(city, value: 2);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(city, value: 2);

            city.NewDay();

            Assert.InRange(city.Race, low: 0, high: 1);
        }
        finally
        {
            MemberNames.Field(typeof(GameEngine), name: "Campaign")!.SetValue(EngineFixture.Engine, value: savedCampaign);
        }
    }

    // Item 1 class search: PlayerMagicControl.NewTurn with ResearchPointsLeft == int.MinValue does not throw OverflowException.
    [Fact]
    public void PlayerMagicControlNewTurnWithMinIntResearchPointsDoesNotOverflow()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        Spell spell = new(null, holder: EngineFixture.Engine, spellId: SpellId.FromInt32(1));
        pack.SpellControl.RegisterSpell(spell);

        Player player = new(map.Players)
        {
            PlayerIndex = PlayerId.Player1,
            PlayerType = PlayerType.Cpu1,
        };
        map.SynchronizeBegin();
        player.MagicControl.ResearchSpellId = SpellId.FromInt32(1);
        player.MagicControl.ResearchPointsLeft = int.MinValue;
        player.MagicControl.SetMana(10);

        player.MagicControl.NewTurn();

        // Adding unchecked(-int.MinValue) to 10 wraps negative and NewTurn clamps negative mana to 0.
        Assert.Equal(0, player.MagicControl.Mana);
        Assert.Contains(1, collection: player.MagicControl.Spells);
    }

    // Item 1 class search: AIBudgetManager.ValidateManaUpkeep with ManaUpkeep == int.MinValue does not throw OverflowException.
    [Fact]
    public void AIBudgetManagerValidateManaUpkeepWithMinIntDoesNotOverflow()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        Player player = new(map.Players)
        {
            PlayerIndex = PlayerId.Player1,
            PlayerType = PlayerType.Cpu1,
        };
        using AIBudgetManager budgetManager = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player,
            ManaUpkeep = int.MinValue,
        };

        budgetManager.ValidateManaUpkeep();
    }

    // Item 2: Flood and Restore over a road on a blank field (no hexagon under it) keeps null from RoadControl.Place with no fault.
    [Fact]
    public void FloodRestoreOverRoadOnBlankFieldReturnsNullWithoutFault()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        MapContainer container = CreateGrid(map, width: 5, height: 5, terrain: TerrainType.Grass);

        // Water at (1, 1) next to a blank field at (2, 1) holding only a road (no hexagon under it).
        container.GetField(1, 1, level: 0).SetTerrain(TerrainType.Water);
        MapField blankField = container.GetField(2, 1, level: 0);
        blankField.OverlayType = null;

        AbstractRoadResource roadResource = new(null) { Holder = EngineFixture.Engine };
        roadResource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
        roadResource.TerrainList.SetOverlay(0, overlayNumber: (int)OverlayType.Road);
        AbstractRoad road = new(null) { Holder = EngineFixture.Engine };
        road.SetResource(roadResource);
        Assert.True(map.PlaceHex(road, hexX: 2, hexY: 1, L: 0));
        blankField.UpdateTerrain();
        Assert.Equal((sbyte)TerrainType.Grass, blankField.TerrainNumber);
        Assert.Equal(OverlayType.Road, blankField.OverlayType);

        // All three MapObjectResourceTerrainControl entries return null for terrain -1.
        Assert.Null(pack.RoadControl.Place(container, 2, 1, L: 0, terrainType: -1));
        Assert.Null(pack.RoadControl.PlaceClass(container, 2, 1, mapLevel: 0, terrainType: -1, classId: roadResource.EngineClass.ClassId));
        Assert.Null(pack.RoadControl.CreateMapObject(-1));

        using FloodControl flood = new(null) { Holder = EngineFixture.Engine };
        flood.Setup();
        flood.Flood();
        Assert.Null(blankField.FindOwnedHexSprite(typeof(AbstractRoad)));
        // With no hexagon under the removed road, TerrainChanged leaves TerrainNumber at -1.
        Assert.Equal(-1, blankField.TerrainNumber);

        flood.Restore();

        // Restore calls RoadControl.Place with TerrainNumber -1 and gets null cleanly.
        Assert.Equal(-1, blankField.TerrainNumber);
        Assert.Null(blankField.FindOwnedHexSprite(typeof(AbstractRoad)));
    }

    // Item 3: Plain left click with two or more units selected, CurrentMove == -1, nearest unit locked, and pointer at top 16 pixels of odd column (HexX == 1, HexY == -1) runs ExecuteMoveSelection (AoWTC.pas:3169).
    [Fact]
    public void CombatPlainClickWithLockedNearestUnitOnTopOddPixelRunsExecuteMoveSelection()
    {
        using GamePack pack = CreateMinimalPack();
        pack.AbilityControl.RegisterAbility(new FrozenAbility(null!, holder: EngineFixture.Engine));
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(strategicMap);
        using IDisposable combatScope = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMapOrNull);
        using CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        try
        {
            _ = CreateGrid(combatMap, width: 6, height: 6, terrain: TerrainType.Grass);
            combatMap.SetExplorationEnabled(false);

            using TacticalBattle combat = new(null) { Holder = EngineFixture.Engine };
            TacticalBattlePlayer combatPlayer = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = (sbyte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            };
            combatPlayer.SetAuto(false);
            combatPlayer.SetOwner(combat.CombatData.Players);
            combatMap.SetCombat(combat);
            combatMap.SetSeatedCombatPlayer(0);
            MemberNames.Field(typeof(CombatMap), name: "CurrentCombatPlayer")!.SetValue(combatMap, value: (sbyte)0);

            using Troop lockedTroop = new(null) { Holder = EngineFixture.Engine };
            lockedTroop.SetAbilitySet(AbilityId.Frozen, value: 1);
            using TacticalBattleUnit lockedUnit = new(null) { Holder = EngineFixture.Engine, MovePoints = 20, Combat = combat };
            lockedUnit.SetUnit(lockedTroop);
            lockedUnit.SetCombatPlayer(0);
            Assert.True(lockedUnit.GetLocked());

            using Troop freeTroop = new(null) { Holder = EngineFixture.Engine };
            using TacticalBattleUnit freeUnit = new(null) { Holder = EngineFixture.Engine, MovePoints = 20, Combat = combat };
            freeUnit.SetUnit(freeTroop);
            freeUnit.SetCombatPlayer(0);
            Assert.False(freeUnit.GetLocked());

            PlacedUnitHexSprite nearLockedSprite = new(null, hexX: 1, hexY: 1) { Holder = EngineFixture.Engine };
            nearLockedSprite.Initialize(lockedUnit);
            PlacedUnitHexSprite farFreeSprite = new(null, hexX: 4, hexY: 4) { Holder = EngineFixture.Engine };
            farFreeSprite.Initialize(freeUnit);

            CombatUnitSelectionControl control = combatMap.UnitSelection;
            control.Clear();
            // Put the farther unit first so ExecuteMoveSelection visibly reorders the nearest locked unit to index 0.
            _ = control.AddUnit(farFreeSprite);
            _ = control.AddUnit(nearLockedSprite);
            _ = control.MoveSettingsList.GetMoveSettings(0).Path.AddMapCoordinate(3, 3, mapLevel: 0);
            _ = control.MoveSettingsList.GetMoveSettings(1).Path.AddMapCoordinate(2, 2, mapLevel: 0);
            control.SetCurrentMove(-1);
            Assert.Null(control.TacticalBattleUnitHexSprite);

            combatMap.Mouse.SetCapture(control);
            combatMap.Mouse.Down(MouseButton.Left, shift: ShiftStates.None, viewX: 48, viewY: 4);
            Assert.Equal(1, combatMap.Mouse.HexX);
            Assert.Equal(-1, combatMap.Mouse.HexY);

            control.MouseDownEvent(combatMap.Mouse, e: EventArgs.Empty);

            Assert.Same(nearLockedSprite, control.MoveSettingsList.GetMoveSettings(0).MoveObject);
            Assert.Empty(control.MoveSettingsList.GetMoveSettings(0).Path);
            Assert.Empty(control.MoveSettingsList.GetMoveSettings(1).Path);
        }
        finally
        {
            combatMap.SetOwner(null);
        }
    }

    // Item 3 class search: Non-seated branch of CombatUnitSelectionControl.MouseDownEvent unselects without reading GetField(-1).
    [Fact]
    public void CombatNonSeatedClickOffMapUnselectsWithoutOutOfRangeRead()
    {
        using GamePack pack = CreateMinimalPack();
        pack.AbilityControl.RegisterAbility(new FrozenAbility(null!, holder: EngineFixture.Engine));
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap strategicMap = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(strategicMap);
        using IDisposable combatScope = EngineFixture.UseCombatMap(EngineFixture.Engine.CombatMapOrNull);
        using CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        try
        {
            _ = CreateGrid(combatMap, width: 6, height: 6, terrain: TerrainType.Grass);
            using HexSprite marker = new(null) { Holder = EngineFixture.Engine };
            combatMap.Selection.SelectLocationHexSprite(marker);
            _ = Assert.Single(combatMap.Selection.LocationHexSprite);

            MemberNames.Field(typeof(CombatMap), name: "SeatedCombatPlayer")!.SetValue(combatMap, value: (sbyte)0);
            MemberNames.Field(typeof(CombatMap), name: "CurrentCombatPlayer")!.SetValue(combatMap, value: (sbyte)1);
            combatMap.Mouse.SetCapture(combatMap.UnitSelection);
            combatMap.Mouse.Down(MouseButton.Left, shift: ShiftStates.None, viewX: 48, viewY: 4);
            Assert.Equal(1, combatMap.Mouse.HexX);
            Assert.Equal(-1, combatMap.Mouse.HexY);

            combatMap.UnitSelection.MouseDownEvent(combatMap.Mouse, e: EventArgs.Empty);

            Assert.Empty(combatMap.Selection.LocationHexSprite);
        }
        finally
        {
            combatMap.SetOwner(null);
        }
    }

    // Item 3 class search: HexSpriteSelection.SelectLocation guards off-map coordinates from HexSpriteMapMouse.MouseDown.
    [Fact]
    public void HexSpriteSelectionSelectLocationGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);

        // Top 16 pixels of odd column 1 gives HexX == 1, HexY == -1.
        map.Mouse.Move(ShiftStates.None, viewX: 48, viewY: 4);
        Assert.Equal(1, map.Mouse.HexX);
        Assert.Equal(-1, map.Mouse.HexY);

        map.Selection.SelectLocation(48, 4, mapLevel: 0);

        Assert.Equal(0, map.Selection.GetCount());
    }

    // Item 3 class search: AowHexSpriteMapMouse.DoubleClick guards HexY == -1 before GetField.
    [Fact]
    public void AowHexSpriteMapMouseDoubleClickGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);
        map.Mouse.Move(ShiftStates.None, viewX: 48, viewY: 4);
        Assert.Equal(1, map.Mouse.HexX);
        Assert.Equal(-1, map.Mouse.HexY);

        map.Mouse.DoubleClick();

        Assert.Null(map.Mouse.Capture);
        Assert.Equal(0, map.Selection.GetCount());
    }

    // Item 3 class search: SelectedArmy Shift-click guards HexY == -1 before GetField.
    [Fact]
    public void SelectedArmyShiftClickGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);
        using HexSprite firstArmy = new(null) { Holder = EngineFixture.Engine };
        using HexSprite secondArmy = new(null) { Holder = EngineFixture.Engine };
        _ = map.SelectedArmy.AddMoveObject(firstArmy);
        _ = map.SelectedArmy.AddMoveObject(secondArmy);
        map.SelectedArmy.SetCurrentMove(-1);
        map.Mouse.SetCapture(map.SelectedArmy);

        map.Mouse.Down(MouseButton.Left, shift: ShiftStates.Shift, viewX: 48, viewY: 4);
        map.SelectedArmy.MouseDownEvent(map.Mouse, e: EventArgs.Empty);

        Assert.Equal(2, map.SelectedArmy.MoveSettingsList.Count);
        Assert.Equal(-1, map.SelectedArmy.CurrentMove);
    }

    // Item 3 class search: SelectedArmy Ctrl-click guards HexY == -1 before GetField.
    [Fact]
    public void SelectedArmyCtrlClickGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);
        using HexSprite firstArmy = new(null) { Holder = EngineFixture.Engine };
        using HexSprite secondArmy = new(null) { Holder = EngineFixture.Engine };
        _ = map.SelectedArmy.AddMoveObject(firstArmy);
        _ = map.SelectedArmy.AddMoveObject(secondArmy);
        map.SelectedArmy.SetCurrentMove(-1);
        map.Mouse.SetCapture(map.SelectedArmy);

        map.Mouse.Down(MouseButton.Left, shift: ShiftStates.Ctrl, viewX: 48, viewY: 4);
        map.SelectedArmy.MouseDownEvent(map.Mouse, e: EventArgs.Empty);

        Assert.Equal(2, map.SelectedArmy.MoveSettingsList.Count);
        Assert.Equal(-1, map.SelectedArmy.CurrentMove);
    }

    // Item 3 class search: SelectedArmy.SelectPath multi-select branch guards HexY == -1 before GetField.
    [Fact]
    public void SelectedArmySelectPathGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);
        using HexSprite firstArmy = new(null) { Holder = EngineFixture.Engine };
        using HexSprite secondArmy = new(null) { Holder = EngineFixture.Engine };
        map.SelectedArmy.Activate(map);
        _ = map.SelectedArmy.AddMoveObject(firstArmy);
        _ = map.SelectedArmy.AddMoveObject(secondArmy);
        map.SelectedArmy.SetCurrentMove(-1);

        map.SelectedArmy.SelectPath(1, -1, mapLevel: 0);

        Assert.Equal(2, map.SelectedArmy.MoveSettingsList.Count);
        Assert.Equal(-1, map.SelectedArmy.CurrentMove);
        map.SelectedArmy.Deactivate();
    }

    // Item 3 class search: MoveSelector.SelectPath guards Y == -1 before GetField.
    [Fact]
    public void MoveSelectorSelectPathGuardsNegativeHexY()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 6, height: 6, terrain: TerrainType.Grass);
        using HexSprite firstArmy = new(null) { Holder = EngineFixture.Engine };
        using MoveSelector selector = new(map);
        selector.Activate(map);
        _ = selector.AddMoveObject(firstArmy);
        selector.SetCurrentMove(0);

        selector.SelectPath(1, -1, mapLevel: 0);

        Assert.Equal(1, selector.MoveSettingsList.Count);
        Assert.Equal(0, selector.CurrentMove);
        selector.Deactivate();
    }

    // Item 4: Day-0 map load with CustMaps.mld present skips unowned items under TranslatePersister (Army.PAS:4678).
    [Fact]
    public void Day0MapLoadWithCustMapsDictionaryLeavesUnownedItemNameUnchanged()
    {
        string tempRoot = Directory.CreateTempSubdirectory("openaow-n578-item4-").FullName;
        IFileSystem savedFiles = RtlHost.Files;
        ISettingsStore? savedSettings = RtlHost.Settings;
        string savedStartup = EngineFixture.Engine.StartupDirectory;
        try
        {
            string dictionaryDirectory = Path.Combine(tempRoot, "Dict");
            _ = Directory.CreateDirectory(dictionaryDirectory);
            string custMapsPath = Path.Combine(dictionaryDirectory, "CustMaps.mld");
            {
                using FileStream stream = File.Create(custMapsPath);
                using BinaryWriter writer = new(stream, encoding: Encoding.ASCII);
                WriteDictionary(writer, source: "Ancient Blade", translated: "Translated Blade");
            }

            RtlHost.Files = new PhysicalFileSystem();
            RtlHost.Settings = new MemorySettingsStore();
            EngineFixture.Engine.StartupDirectory = tempRoot + Path.DirectorySeparatorChar;
            EngineFixture.Engine.Registry.SetLanguage(GameSettings.Language.English);

            using GamePack pack = CreateMinimalPack();
            using IDisposable packScope = EngineFixture.UsePack(pack);
            using StrategicMap sourceMap = new(null, holder: EngineFixture.Engine);
            using IDisposable mapScope = EngineFixture.UseMap(sourceMap);
            _ = CreateGrid(sourceMap, width: 3, height: 3, terrain: TerrainType.Grass);
            sourceMap.Day = 0;
            MemberNames.Field(typeof(StrategicMap), name: "GameType")!.SetValue(sourceMap, value: GameType.Custom);
            sourceMap.MapName = "Ancient Blade";

            Item unownedItem = new(null)
            {
                Holder = EngineFixture.Engine,
                Name = "Ancient Blade",
                ItemId = 42,
            };
            sourceMap.ItemControl!.RegisterItem(unownedItem);
            Assert.Null(unownedItem.Owner);

            EnginePersistableFactory factory = new(EngineFixture.Engine);
            ObjectNode mapTree = TreeWriter.Write(sourceMap, factory: factory);

            using StrategicMap loadedMap = new(null, holder: EngineFixture.Engine);
            _ = CreateGrid(loadedMap, width: 3, height: 3, terrain: TerrainType.Grass);
            TreeReader.Read(mapTree, objectValue: loadedMap, factory: factory);

            // MapName proves CustMaps.mld ran on the day-0 load.
            Assert.Equal("Translated Blade", loadedMap.MapName);
            Assert.Equal(1, loadedMap.ItemControl!.GetCount());
            Assert.Equal("Ancient Blade", loadedMap.ItemControl[0].Name);
        }
        finally
        {
            EngineFixture.Engine.StartupDirectory = savedStartup;
            RtlHost.Files = savedFiles;
            RtlHost.Settings = savedSettings;
            Directory.Delete(tempRoot, recursive: true);
        }
    }

    // Item 8: GameMap.UnFogExploreArea throws the same AssertionFailedException as FogArea and UnFogArea for range >= 16.
    [Fact]
    public void UnFogExploreAreaRange16ThrowsAssertionFailureLikeSiblings()
    {
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        using StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);

        _ = CreateGrid(map, width: 5, height: 5, terrain: TerrainType.Grass);

        AssertionFailedException fogError = Assert.Throws<AssertionFailedException>(() => map.FogArea(2, 2, level: 0, range: 16));
        AssertionFailedException unfogError = Assert.Throws<AssertionFailedException>(() => map.UnFogArea(2, 2, level: 0, range: 16));
        AssertionFailedException exploreError = Assert.Throws<AssertionFailedException>(() => map.UnFogExploreArea(2, 2, level: 0, player: PlayerId.Player1, range: 16));

        Assert.Contains("Invalid Unfog Range", fogError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Invalid Unfog Range", unfogError.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Invalid Unfog Range", exploreError.Message, comparisonType: StringComparison.Ordinal);
    }

    // Item 6: HealingShowersTokenEvent heals both visible and hidden armies but places
    // ImageSequenceAnimation only on a hex the seated player sees (docs/specs/deviations.md section 82).
    [Fact]
    public void HealingShowersAnimatesOnlyVisibleHealedArmies()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using GamePack pack = CreateMinimalPack();
        using IDisposable packScope = EngineFixture.UsePack(pack);
        _ = new UnitGraphicsResource(pack.UnitGraphicsResources) { Holder = EngineFixture.Engine };
        Ability healingAbility = new(null, holder: EngineFixture.Engine, abilityId: AbilityId.Healing);
        _ = healingAbility.ImageSequences.Add(new ImageSequence(healingAbility.ImageSequences));
        pack.AbilityControl.RegisterAbility(healingAbility);
        Spell healingShowersSpell = new(null, holder: EngineFixture.Engine, spellId: SpellId.HealingShowers);
        pack.SpellControl.RegisterSpell(healingShowersSpell);

        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            MapContainer container = CreateGrid(map, width: 20, height: 5, terrain: TerrainType.Grass);

            _ = new Player(map.Players) { PlayerIndex = PlayerId.Player1, PlayerType = PlayerType.Human };
            _ = new Player(map.Players) { PlayerIndex = PlayerId.Player2, PlayerType = PlayerType.Cpu1 };
            map.SeatedPlayer = PlayerId.Player1;
            map.ExplorationEnabled = true;

            ArmyHexSprite hiddenArmy = new(null) { Holder = EngineFixture.Engine };
            hiddenArmy.Army.SetPlayer(PlayerId.Player2);
            WoundedUnit hiddenUnit = new(null) { Holder = EngineFixture.Engine };
            Assert.True(hiddenArmy.Army.AddUnit(hiddenUnit));
            Assert.True(map.PlaceHex(hiddenArmy, hexX: 2, hexY: 2, L: 0));
            hiddenArmy.Army.Update();

            ArmyHexSprite visibleArmy = new(null) { Holder = EngineFixture.Engine };
            visibleArmy.Army.SetPlayer(PlayerId.Player1);
            WoundedUnit visibleUnit = new(null) { Holder = EngineFixture.Engine };
            Assert.True(visibleArmy.Army.AddUnit(visibleUnit));
            Assert.True(map.PlaceHex(visibleArmy, hexX: 16, hexY: 2, L: 0));
            visibleArmy.Army.Update();

            Assert.False(map.VisibleForPlayer(2, 2, level: 0, player: PlayerId.Player1));
            Assert.True(map.VisibleForPlayer(16, 2, level: 0, player: PlayerId.Player1));

            using HealingShowersTokenEvent hiddenCast = new(null) { Holder = EngineFixture.Engine };
            hiddenCast.Initialize(SpellId.HealingShowers, playerIndex: PlayerId.Player1, sourceId: 0, mana: 0);
            hiddenCast.SetLocation(new MapCoordinate(2, 2, 0));
            _ = hiddenCast.Process(visibleUnit, executeCount: 50);

            Assert.Equal(6, hiddenUnit.GetHitPoints());
            Assert.Null(container.GetField(2, 2, level: 0).FindHexSprite(typeof(ImageSequenceAnimation)));

            using HealingShowersTokenEvent visibleCast = new(null) { Holder = EngineFixture.Engine };
            visibleCast.Initialize(SpellId.HealingShowers, playerIndex: PlayerId.Player1, sourceId: 0, mana: 0);
            visibleCast.SetLocation(new MapCoordinate(16, 2, 0));
            _ = visibleCast.Process(visibleUnit, executeCount: 50);

            Assert.Equal(6, visibleUnit.GetHitPoints());
            Assert.NotNull(container.GetField(16, 2, level: 0).FindHexSprite(typeof(ImageSequenceAnimation)));
        }
        finally
        {
            map.Dispose();
        }
    }

    private static GamePack CreateMinimalPack()
    {
        GamePack pack = EngineFixture.CreateGamePack(new ImageLibraryManager(null));
        pack.RoadControl.AttachToEngineAfterChildren(EngineFixture.Engine);
        pack.HexControl.AttachToEngineAfterChildren(EngineFixture.Engine);
        return pack;
    }

    private static MapContainer CreateGrid(GameMap map, int width, int height, TerrainType terrain)
    {
        MapContainer container = new(map) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        map.MapContainer = container;
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                MapField field = container.GetField(x, y, level: 0);
                field.SetTerrain(terrain);
                field.OverlayType = null;
            }
        }

        return container;
    }

    private static void WriteDictionary(BinaryWriter writer, string source, string translated)
    {
        byte[] header = new byte[42];
        "MLD\x03"u8.CopyTo(header);
        header[4] = header[5] = header[6] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), value: 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), value: 42);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(18), value: 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), value: 120);
        writer.Write(header);
        for (ushort language = 0; language < 3; language++)
        {
            writer.Write((ushort)26);
            writer.Write(language);
            writer.Write("en"u8);
            writer.Write((ushort)1);
            writer.Write("US"u8);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)1252);
            writer.Write((byte)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((ushort)0);
            writer.Write((byte)0);
        }

        void Text(string value)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }

        Text(source);
        Text("");
        Text("");
        Text(translated);
        Text("");
    }
}
