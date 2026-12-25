using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Platform;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

// A field with no terrain stores -1. Each fact reaches a table index the original reads outside
// its tables. The index throws IndexOutOfRangeException before the fix.
[Collection("Engine")]
[EngineState]
public sealed class BlankTerrainIndexTests
{
    // GlobalTargetSpells.pas:1844. Terrain -1 with overlay -1 is byte offset -16 of the spell table.
    // AtOffset throws IndexOutOfRangeException before the fix. A blank field is not a warp candidate.
    [Fact]
    public void TornadoSpellTableCostRejectsABlankField()
    {
        MovePointTable table = default;
        table.Fill(1);
        Assert.Equal(-1, Tornado.SpellTableCost(table, terrainType: -1, overlayType: -1));
    }

    // GlobalTargetSpells.pas:1823. The walk starts at radius 10, so the first in-bounds hex is a
    // neighbour ring and not the army. That hex has no terrain. The cost read throws
    // IndexOutOfRangeException before the fix, and the walk finds no location.
    [Fact]
    public void TornadoWarpFindsNoLocationOnABlankMap()
    {
        using LevelMap map = LevelMap.Open(width: 30, height: 30);
        Tornado spell = new(null, holder: EngineFixture.Engine);
        ArmyHexSprite army = PlaceArmy(map.Field(15, 15));
        Assert.Equal(MapCoordinate.None, spell.CalculateWarpLocation(army, selection: 0));
    }

    // GlobalSpells.pas:660. The same army table is indexed with the field terrain. A blank hex on
    // the radius 10 ring throws IndexOutOfRangeException before the fix. The party finds no location.
    [Fact]
    public void WarpPartyFindsNoLocationOnABlankMap()
    {
        using LevelMap map = LevelMap.Open(width: 30, height: 30);
        WarpParty spell = new(null, holder: EngineFixture.Engine);
        ArmyHexSprite army = PlaceArmy(map.Field(15, 15));
        Assert.Equal(MapCoordinate.None, spell.CalculateWarpLocation(army));
    }

    // Cave.pas:269. The destination is the field one level down, left with no terrain. The move
    // point argument calls AtOffset on a negative offset and throws IndexOutOfRangeException
    // before the fix. A blank destination is not a candidate, so no move is added.
    [Fact]
    public void CaveMoveExclusiveSkipsABlankDestination()
    {
        using LevelMap map = LevelMap.Open(width: 3, height: 3, levels: 2);
        Cave cave = PlaceCave(map.Field(0, 0));
        MoveControl control = new(map.Map);
        try
        {
            HexSpriteSenderInfo info = new()
            {
                Sender = control,
                MapField = map.Field(0, 0),
                HexNumber = 0,
            };
            // The start is not the default coordinate. A move would replace it.
            control.Destination = new MapCoordinate(2, 2, 1);
            cave.MoveExclusive(info);
            Assert.Equal(new MapCoordinate(2, 2, 1), control.Destination);
        }
        finally
        {
            control.Dispose();
        }
    }

    // Cave.pas:300. MovePointCost indexes the destination terrain. Terrain -1 throws
    // IndexOutOfRangeException before the fix. No unit can enter, so the selection is 0.
    [Fact]
    public void CaveCanEnterSelectionRejectsABlankDestination()
    {
        using LevelMap map = LevelMap.Open(width: 3, height: 3, levels: 2);
        Cave cave = PlaceCave(map.Field(0, 0));
        Army army = new(null) { Holder = EngineFixture.Engine };
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine };
        try
        {
            Assert.True(army.AddUnit(troop));
            Assert.Equal(0, cave.CanEnterSelection(army.Units));
        }
        finally
        {
            army.Dispose();
        }
    }

    // Cave.pas:292. MoveOnMovePoints indexes the destination terrain. Terrain -1 throws
    // IndexOutOfRangeException before the fix. The enter cost is impassable.
    [Fact]
    public void CaveEnterMovePointsRejectsABlankDestination()
    {
        using LevelMap map = LevelMap.Open(width: 3, height: 3, levels: 2);
        Cave cave = PlaceCave(map.Field(0, 0));
        Army army = new(null) { Holder = EngineFixture.Engine };
        try
        {
            Assert.Equal(-1, cave.EnterMovePoints(army, selection: 0));
        }
        finally
        {
            army.Dispose();
        }
    }

    // AoWTC.pas:4194 stores each neighbour, and the replacement at 4197 leaves -1 in place.
    // The weight read at 4432 then indexes below 0 and throws IndexOutOfRangeException before
    // the fix. A neighbour with no terrain takes the battle field's own terrain.
    [InstalledManifestFact]
    public void RandomBattleNextToABlankFieldUsesTheBattleTerrain()
    {
        using BattleEngine battle = new();
        using RandomBattleMapGenerator generator = new(battle.Engine);
        CombatMap? generated = generator.RandomMap(null, x: 32, y: 32, mapLevel: 0);
        Assert.True(generated is not null, userMessage: FileBoundary.LastFailure?.ToJson() ?? "The tactical map load returned null.");
        sbyte[] samples = (sbyte[])MemberNames.Field(typeof(RandomBattleMapGenerator), name: "_terrain")!.GetValue(generator)!;
        Assert.Equal((sbyte)TerrainType.Grass, samples[0]);
        for (int neighbour = 1; neighbour <= 6; neighbour++)
        {
            Assert.Equal(samples[0], samples[neighbour]);
        }

        battle.Guard.Verify();
    }

    // AoWTC.pas:4192. The centre and every neighbour have no terrain, so each sample stays -1.
    // The weight read and the resource draw do not run. The loaded map terrain stays.
    [InstalledManifestFact]
    public void RandomBattleOnABlankCentreKeepsTheLoadedMap()
    {
        using BattleEngine battle = new(grassCentre: false);
        using RandomBattleMapGenerator generator = new(battle.Engine);
        CombatMap? generated = generator.RandomMap(null, x: 32, y: 32, mapLevel: 0);
        Assert.True(generated is not null, userMessage: FileBoundary.LastFailure?.ToJson() ?? "The tactical map load returned null.");
        sbyte[] samples = (sbyte[])MemberNames.Field(typeof(RandomBattleMapGenerator), name: "_terrain")!.GetValue(generator)!;
        for (int sample = 0; sample <= 6; sample++)
        {
            Assert.Equal((sbyte)-1, samples[sample]);
        }

        int[] painted = PlayableTerrains(battle.Engine);
        string fullName = FileBoundary.ReadName(battle.Engine.StartupDirectory + "TCMaps\\Blank000.HSM");
        Assert.NotNull(battle.Engine.LoadHsmMap(fullName, edit: false, progress: null, profile: GameProfile.TacticalMap));
        Assert.Equal(PlayableTerrains(battle.Engine), painted);
        battle.Guard.Verify();
    }

    // AoWTC.pas:4197. Every neighbour of the grass centre is blank. Each one takes the centre.
    [InstalledManifestFact]
    public void RandomBattleWithEveryNeighbourBlankCopiesTheCentre()
    {
        using BattleEngine battle = new();
        MapLevel level = battle.Map.MapContainer!.MapLevels[0];
        for (int neighbour = 1; neighbour <= 6; neighbour++)
        {
            int x = 0;
            int y = 0;
            HexGeometry.CenterHexNumberToHex(32, 32, hexNumber: neighbour, ref x, ref y);
            Assert.False(level.Field[x, y].TryGetTerrain(out _));
        }

        using RandomBattleMapGenerator generator = new(battle.Engine);
        CombatMap? generated = generator.RandomMap(null, x: 32, y: 32, mapLevel: 0);
        Assert.True(generated is not null, userMessage: FileBoundary.LastFailure?.ToJson() ?? "The tactical map load returned null.");
        sbyte[] samples = (sbyte[])MemberNames.Field(typeof(RandomBattleMapGenerator), name: "_terrain")!.GetValue(generator)!;
        Assert.Equal((sbyte)TerrainType.Grass, samples[0]);
        for (int neighbour = 1; neighbour <= 6; neighbour++)
        {
            Assert.Equal(samples[0], samples[neighbour]);
        }

        battle.Guard.Verify();
    }

    // A stored -1 is not a row of the image table. SetRazed writes that row and Show indexes it.
    // The image stays, and the draw does not read the list.
    [Fact]
    [Trait("Fold", "Before")]
    public void FarmSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Farm structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new Farm.Resource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void MineSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Mine structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new PlayerStructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void AltarSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Altar structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new PlayerStructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void TowerSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Tower structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new PlayerStructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void TeleportSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Teleport structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new StructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void PowerNodeSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        PowerNode structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new PlayerStructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    [Fact]
    [Trait("Fold", "Before")]
    public void ProductionPlaceSetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        ProductionPlace structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new PlayerStructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => structure.SetRazed(false));
    }

    // City.SetRazed(false) returns while the city is standing. SetRazed(true) reaches the image line
    // and the razed formula writes 22. The image the city already has stays.
    [Fact]
    [Trait("Fold", "Before")]
    public void CitySetRazedKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        City structure = new(null, holder: EngineFixture.Engine);
        Resource resource = new(null) { Holder = EngineFixture.Engine };
        resource.AttachToEngineAfterChildren(EngineFixture.Engine);
        KeepImage(structure, resource: resource, field: map.Field(0, 0), recompute: () => structure.SetRazed(true), sequenceAtZero: true);
    }

    // ExploreS.pas:333. Update copies the stored terrain into the image. Terrain -1 becomes the index.
    [Fact]
    [Trait("Fold", "Before")]
    public void ExplorationSiteUpdateKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        ExplorationSite structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new StructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () =>
        {
            _ = structure.BeginUpdate();
            structure.Update();
        });
    }

    // Structur.PAS:1414. BuildingDone clears the builder and then asks for the stored terrain's image.
    [Fact]
    [Trait("Fold", "Before")]
    public void BuildingDoneKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Structure structure = new(null) { Holder = EngineFixture.Engine };
        KeepImage(structure, resource: new StructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: structure.BuildingDone);
    }

    // Structur.PAS:1383. A razed structure under rebuild writes the stored terrain's image.
    [Fact]
    [Trait("Fold", "Before")]
    public void ExecuteRebuildKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        while (map.Map.Players.Count < 2)
        {
            Player added = new(null) { Holder = EngineFixture.Engine };
            added.SetOwner(map.Map.Players);
        }

        map.Map.Players[1].PlayerIndex = PlayerId.Player1;
        map.Map.Players[1].Status = PlayerStatus.Playing;
        map.Map.Players[1].SetGems(0);
        RazedStructure structure = new(null) { Holder = EngineFixture.Engine };
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        KeepImage(structure, resource: new StructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => Assert.True(structure.ExecuteRebuild(troop)));
    }

    // Structur.PAS:1400. ExecuteBuild writes the stored terrain's image after it records the builder.
    [Fact]
    [Trait("Fold", "Before")]
    public void ExecuteBuildKeepsTheImageOfABlankField()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        Structure structure = new(null) { Holder = EngineFixture.Engine };
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        KeepImage(structure, resource: new StructureResource(null) { Holder = EngineFixture.Engine }, field: map.Field(0, 0), recompute: () => Assert.True(structure.ExecuteBuild(troop, days: 1)));
    }

    // ILTer.pas:255. Activate stores the validated terrain and then its image. No terrain validates.
    [Fact]
    [Trait("Fold", "Before")]
    public void ActivateKeepsTheImageWhenNoTerrainValidates()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        ForcedBlankTerrain structure = new(null!) { Holder = EngineFixture.Engine };
        MapObjectResource resource = new(null) { Holder = EngineFixture.Engine };
        try
        {
            structure.SetResource(resource);
            structure.SetOwnerWithoutNotify(map.Field(0, 0));
            AttachSequences(resource, sequenceAtZero: false);
            SetTerrainImage(structure, terrain: -1, image: 4);
            structure.Activate();
            structure.Show(0, pixelYSurface: 0, lockedSurface: default);
            Assert.Equal(4, structure.ImageIndex);
        }
        finally
        {
            structure.Dispose();
            resource.Dispose();
        }
    }

    // CombatFire.pas:146. A penalty added to the impassable cost makes the blank hex passable.
    // Path finding does not enter it.
    [Fact]
    [Trait("Fold", "Before")]
    public void CombatFireOnABlankHexStaysImpassable()
    {
        using LevelMap map = LevelMap.Open(width: 5, height: 5);
        MapField source = map.Field(2, 2);
        source.SetTerrain(TerrainType.Grass);
        MapField fireField = map.Field(2, 1);
        fireField.FieldFlags |= MapField.MoveOnFlag;
        CombatFire fire = new(null!) { Holder = EngineFixture.Engine };
        TacticalBattleUnit unit = new(null) { Holder = EngineFixture.Engine };
        TacticalBattleUnitHexSprite sprite = new(null) { Holder = EngineFixture.Engine, Unit = unit };
        CombatMoveControl control = new(map.Map);
        MoveControlSettings settings = new(null) { Holder = EngineFixture.Engine };
        try
        {
            _ = fireField.AddHexSprite(fire, hexNumber: 0);
            settings.SetupMovePointData(width: 5, height: 5, levelCount: 1);
            settings.SetupLevel(0);
            settings.SetMovePoints(x: 2, y: 2, level: 0, value: 0);
            MovePointTable table = default;
            table.Fill(1);
            settings.MovePointTable = table;
            settings.SetSourcePosition(x: 2, y: 2, level: 0);
            settings.MovePointsLimit = 100;
            settings.Status = MoveControlSettingsStatus.Processed;
            Assert.True(control.Activate(settings));
            control.UnitHexSprite = sprite;
            int entered = control.CalculateMovePointLine(source, direction: 1, moveOverCode: 0);
            Assert.Equal(0, entered);
            Assert.Equal(16_777_215, settings.GetMovePoints(x: 2, y: 1, level: 0));
        }
        finally
        {
            control.Dispose();
            settings.Dispose();
            fire.Dispose();
            // The sprite was never activated. Deactivate reads Abilities and throws, so the fact leaves the sprite and the unit.
        }
    }

    // A byte copy of terrain -1 is 255. That row is in front of the table, and the cost is impassable.
    [Fact]
    public void CostOfRejectsByte255()
    {
        MovePointTable table = default;
        table.Fill(3);
        Assert.Equal(-1, table.CostOf(255, overlayIndex: 0));
        Assert.Equal(-1, table.CostOf(255, overlayIndex: 15));
    }

    // A terrain of 0 to 15 reads the same entry as the indexer, for every overlay column.
    [Fact]
    public void CostOfMatchesTheIndexer()
    {
        MovePointTable table = default;
        for (int terrain = 0; terrain <= 15; terrain++)
        {
            for (int overlay = 0; overlay <= 15; overlay++)
            {
                table[terrain][overlay] = (sbyte)(terrain + overlay);
            }
        }

        for (int terrain = 0; terrain <= 15; terrain++)
        {
            for (int overlay = 0; overlay <= 15; overlay++)
            {
                Assert.Equal(table[terrain][overlay], table.CostOf(terrain, overlayIndex: overlay));
            }
        }
    }

    // GlobalTargetSpells.pas:1823. The first in-bounds hex of the radius 10 ring is grass. The next
    // hex of that ring stays blank. The army holds one walking unit and the selection includes it.
    // An empty army fills its table with -1, so grass is a candidate only with that unit. The blank
    // field is not a candidate.
    [Fact]
    public void TornadoKeepsAGrassFieldBesideBlankFields()
    {
        using LevelMap map = LevelMap.Open(width: 30, height: 30);
        Tornado spell = new(null, holder: EngineFixture.Engine);
        ArmyHexSprite army = PlaceArmy(map.Field(15, 15));
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine };
        Assert.True(army.Army.AddUnit(troop));
        MapField grass = RingField(map, army: army, skip: 0);
        MapField blank = RingField(map, army: army, skip: 1);
        grass.SetTerrain(TerrainType.Grass);
        MovePointTable table = army.Army.CreateMovePointTable(1);
        Assert.Equal((sbyte)TerrainType.Grass, grass.TerrainNumber);
        Assert.NotEqual(-1, Tornado.SpellTableCost(table, terrainType: grass.TerrainNumber, overlayType: grass.OverlayType.ToOriginal()));
        Assert.Equal(-1, Tornado.SpellTableCost(table, terrainType: blank.TerrainNumber, overlayType: blank.OverlayType.ToOriginal()));
        Assert.True(spell.ValidWarpLocation(army, grass.HexX, grass.HexY, mapLevel: grass.HexLevel.TruncateToSByte()));
        Assert.Equal(grass.Location, spell.CalculateWarpLocation(army, selection: 1));
    }

    // GlobalSpells.pas:660. The same grass field sits on the Warp Party walk. The army holds one
    // walking unit, which the whole selection includes. The blank field does not.
    [Fact]
    public void WarpPartyKeepsAGrassFieldBesideBlankFields()
    {
        using LevelMap map = LevelMap.Open(width: 30, height: 30);
        WarpParty spell = new(null, holder: EngineFixture.Engine);
        ArmyHexSprite army = PlaceArmy(map.Field(15, 15));
        WalkingTroop troop = new(null) { Holder = EngineFixture.Engine };
        Assert.True(army.Army.AddUnit(troop));
        MapField grass = RingField(map, army: army, skip: 0);
        MapField blank = RingField(map, army: army, skip: 1);
        grass.SetTerrain(TerrainType.Grass);
        MovePointTable table = army.Army.CreateMovePointTable(255);
        Assert.Equal((sbyte)TerrainType.Grass, grass.TerrainNumber);
        Assert.NotEqual(-1, table.CostOf(grass.TerrainNumber, overlayIndex: grass.OverlayType.ToOriginal() - MovementTables.FirstOverlay));
        Assert.Equal(-1, table.CostOf(blank.TerrainNumber, overlayIndex: blank.OverlayType.ToOriginal() - MovementTables.FirstOverlay));
        Assert.True(spell.ValidTarget(army, grass.HexX, grass.HexY, mapLevel: grass.HexLevel.TruncateToSByte()));
        Assert.Equal(grass.Location, spell.CalculateWarpLocation(army));
    }

    // MoveT.PAS:299. The path cost reads the field terrain. Terrain -1 throws
    // IndexOutOfRangeException before the fix. A blank field is impassable.
    [Fact]
    public void MoveControlTreatsABlankFieldAsImpassable()
    {
        using LevelMap map = LevelMap.Open(width: 1, height: 1);
        MoveControl control = new(map.Map);
        try
        {
            Assert.Equal(-1, control.DefaultMoveOnMovePointProc(map.Field(0, 0), moveOverCode: 0));
        }
        finally
        {
            control.Dispose();
        }
    }

    private static int[] PlayableTerrains(GameEngine engine)
    {
        int[] terrains = new int[47 * 53];
        int index = 0;
        MapLevel level = engine.CombatMap.MapContainer.MapLevels[0];
        for (int row = 6; row <= 52; row++)
        {
            for (int column = 6; column <= 58; column++)
            {
                terrains[index] = level.Field[column, row].TerrainNumber;
                index++;
            }
        }

        return terrains;
    }

    private static void KeepImage(Structure structure, MapObjectResource resource, MapField field, Action recompute, bool sequenceAtZero = false)
    {
        try
        {
            structure.SetResource(resource);
            structure.SetOwnerWithoutNotify(field);
            AttachSequences(resource, sequenceAtZero: sequenceAtZero);
            SetTerrainImage(structure, terrain: -1, image: 4);
            recompute();
            structure.Show(0, pixelYSurface: 0, lockedSurface: default);
            Assert.Equal(4, structure.ImageIndex);
        }
        finally
        {
            structure.Dispose();
            resource.Dispose();
        }
    }

    private static void AttachSequences(MapObjectResource resource, bool sequenceAtZero)
    {
        ImageSequenceList sequences = new(null, imageLibrary: resource.ImageLibrary) { Count = 5 };
        if (sequenceAtZero)
        {
            sequences[0] = new ImageSequence(sequences);
        }

        resource.ImageSequenceList = sequences;
    }

    private static void SetTerrainImage(ImageLibraryTerrainMapObject structure, int terrain, int image)
    {
        MemberNames.Field(structure.GetType(), name: "TerrainType")!.SetValue(structure, value: terrain);
        MemberNames.Field(structure.GetType(), name: "ImageIndex")!.SetValue(structure, value: image);
    }

    // The radius 10 ring Tornado and Warp Party walk, counted only where the hex is on the map.
    private static MapField RingField(LevelMap map, ArmyHexSprite army, int skip)
    {
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, army.HexX, army.HexY, radius: 10);
        MapLevel level = map.Container.GetMapLevel(army.HexLevel);
        int seen = 0;
        while (walk.Radius < 15)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < level.Width && walk.Y < level.Height)
            {
                if (seen == skip)
                {
                    return level.GetField(walk.X, walk.Y);
                }

                seen++;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        throw new InvalidOperationException("The radius 10 ring does not have that hex.");
    }

    private static ArmyHexSprite PlaceArmy(MapField field)
    {
        ArmyHexSprite army = new(null) { Holder = EngineFixture.Engine };
        army.SetOwnerWithoutNotify(field);
        _ = field.AddHexSprite(army, hexNumber: 0);
        return army;
    }

    private static Cave PlaceCave(MapField field)
    {
        Cave cave = new(null) { Holder = EngineFixture.Engine };
        cave.SetOwnerWithoutNotify(field);
        return cave;
    }

    private sealed class LevelMap : IDisposable
    {
        private readonly IDisposable _restore;

        private LevelMap(StrategicMap map, MapContainer container, IDisposable restore)
        {
            Map = map;
            Container = container;
            _restore = restore;
        }

        public StrategicMap Map { get; }

        public MapContainer Container { get; }

        public static LevelMap Open(int width, int height, int levels = 1)
        {
            StrategicMap map = new(null, holder: EngineFixture.Engine);
            IDisposable restore = EngineFixture.UseMap(map);
            try
            {
                MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
                for (int level = 0; level < levels; level++)
                {
                    MapLevel mapLevel = new(container) { HexLevel = level };
                    mapLevel.CreateMapFieldList(width, height: height);
                    IEngineAttachment.WalkAttachToEngine(mapLevel, engine: EngineFixture.Engine);
                }

                container.Width = width;
                container.Height = height;
                container.LevelCount = levels;
                map.MapContainer = container;
                return new LevelMap(map, container, restore);
            }
            catch
            {
                restore.Dispose();
                throw;
            }
        }

        public MapField Field(int x, int y, int level = 0) => Container.GetField(x, y, level: level);

        public void Dispose()
        {
            try
            {
                Map.Dispose();
            }
            finally
            {
                _restore.Dispose();
            }
        }
    }

    // The fixture engine has no combat classes and its file host refuses the install, so the
    // generator's map load returns null there. This engine is the installed-game host the
    // presentation tests use, with a hand-built map whose centre is grass and whose neighbours
    // stay empty.
    private sealed class BattleEngine : IDisposable
    {
        private readonly IFileSystem _savedFiles = RtlHost.Files;
        private readonly string _savedCurrentDirectory = Directory.GetCurrentDirectory();
        private readonly string _savedExeName = LegacyApplication.Application.ExeName;
        private readonly string _savedImagePath = ImageLibraries.BaseImageLibraryPath;
        private readonly string _savedSoundPath = AudioHost.BaseSoundEnginePath;
        private readonly string _savedLocalizationDirectory = LocalizationRuntime.StartupDirectory;
        private readonly StrategicMap? _savedGlobalMap = EngineFixture.GlobalMap;
        private readonly GamePack? _savedGlobalPack = EngineFixture.GlobalPack;
        private readonly CombatMap? _savedGlobalCombatMap = EngineFixture.GlobalCombatMap;
        private readonly StrategicMap? _savedEngineMap = EngineFixture.Engine.StrategicMap;
        private readonly GamePack? _savedEnginePack = EngineFixture.Engine.GamePack;
        private readonly CombatMap? _savedEngineCombatMap = EngineFixture.Engine.CombatMap;
        private readonly bool _wasRandomizeSuppressed = DelphiRandom.SuppressRandomize;
        private readonly int _savedRandSeed = DelphiRandom.RandSeed;
        private readonly DirectoryInfo _user = Directory.CreateTempSubdirectory("openaow-g548-");
        private bool _disposed;

        public BattleEngine(bool grassCentre = true)
        {
            try
            {
                Guard = new InstalledGameGuard(InstalledSave.Root);
                LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: _user.FullName);
                _ = layered.SetCurrentDirectory(InstalledSave.Root);
                RtlHost.Files = layered;
                LegacyApplication.Application.ExeName = Path.Combine(InstalledSave.Root, "AoW.exe");
                Startup.InitializeAll();
                Engine = Startup.CreateEngine(PlayerInput.Unattended);
                CombatClasses.Register(Engine);
                Engine.Registry.SetAutoSave(false);
                Map = new StrategicMap(null, holder: Engine);
                Engine.StrategicMap = Map;
                StrategicMap.Current = Map;
                MapContainer container = new(null) { Holder = Engine, Map = Map };
                MapLevel level = new(container) { HexLevel = 0 };
                level.CreateMapFieldList(64, height: 64);
                IEngineAttachment.WalkAttachToEngine(level, engine: Engine);
                container.Width = 64;
                container.Height = 64;
                container.LevelCount = 1;
                Map.MapContainer = container;
                if (grassCentre)
                {
                    container.GetField(32, 32, level: 0).SetTerrain(TerrainType.Grass);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public GameEngine Engine { get; } = null!;

        public StrategicMap Map { get; } = null!;

        public InstalledGameGuard Guard { get; } = null!;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                Engine?.Dispose();
            }
            finally
            {
                _user.Delete(recursive: true);
                DelphiRandom.SuppressRandomize = _wasRandomizeSuppressed;
                DelphiRandom.RandSeed = _savedRandSeed;
                Directory.SetCurrentDirectory(_savedCurrentDirectory);
                RtlHost.Files = _savedFiles;
                LegacyApplication.Application.ExeName = _savedExeName;
                ImageLibraries.BaseImageLibraryPath = _savedImagePath;
                AudioHost.BaseSoundEnginePath = _savedSoundPath;
                LocalizationRuntime.StartupDirectory = _savedLocalizationDirectory;
                EngineFixture.Engine.StrategicMap = _savedEngineMap;
                StrategicMap.Current = _savedGlobalMap;
                EngineFixture.Engine.GamePack = _savedEnginePack;
                GamePack.Current = _savedGlobalPack;
                EngineFixture.Engine.CombatMap = _savedEngineCombatMap;
                CombatMap.Current = _savedGlobalCombatMap;
            }
        }
    }

    // A walking troop. CreateMovePointTable copies the walking table and then the cost indexes it.
    private sealed class WalkingTroop(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 10;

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

    // GetRazed stays true, so ExecuteRebuild reaches the image line. RebuildGold on a plain resource is 0.
    private sealed class RazedStructure(CustomNode? owner) : Structure(owner)
    {
        public override bool GetRazed() => true;
    }

    // GetValidTerrainType answers -1, so Activate stores a blank terrain.
    private sealed class ForcedBlankTerrain(CustomNode owner) : ImageLibraryTerrainMapObject(owner)
    {
        public override int GetValidTerrainType(MapLevel mapLevel, int hexX, int hexY) => -1;
    }
}
