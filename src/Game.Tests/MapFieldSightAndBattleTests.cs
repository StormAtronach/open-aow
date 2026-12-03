using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 349 P4 step B part 2: pins all 13 converted MapField ids across groups M5 (sight) and M6
// (battle site), answer-flags cache helpers, PlayerId(-1) normalization, City conditional base
// skip on 0x110C, real Battle senders for 0x1109/0x1110/0x1123, real RetrieveBattleFieldInfo
// per-field Math.Max clamp on 0x1108, early-stop walks with trailing sprites, and real receivers
// (ArmyHexSprite, PlayerStructure, ReflectingPool, WatcherHexSprite).
[Collection("Engine")]
[EngineState]
public sealed class MapFieldSightAndBattleTests
{
    private sealed class RecordingViewerSprite(int priority, bool? sees = null, bool? trueSight = null) : HexSprite(null!), IFieldViewer
    {
        public int SeesCalls { get; private set; }
        public int TrueSightCalls { get; private set; }
        public int PlayerChangedCalls { get; private set; }
        public PlayerId? LastSeesPlayer { get; private set; }
        public PlayerId? LastTrueSightPlayer { get; private set; }
        public int LastRadius { get; private set; }

        public override int GetShowPriority() => priority;

        public bool? SeesFor(PlayerId? player, int radius, MapFieldVisit visit)
        {
            SeesCalls++;
            LastSeesPlayer = player;
            LastRadius = radius;
            return sees;
        }

        public bool? TrueSightFor(PlayerId? player, int radius, MapFieldVisit visit)
        {
            TrueSightCalls++;
            LastTrueSightPlayer = player;
            LastRadius = radius;
            return trueSight;
        }

        public void PlayerChanged(int radius, MapFieldVisit visit)
        {
            PlayerChangedCalls++;
            LastRadius = radius;
        }
    }

    private sealed class RecordingScannerIconSprite(int priority, int delta) : HexSprite(null!), IScannerIconSource
    {
        public int Calls { get; private set; }

        public override int GetShowPriority() => priority;

        public void AddScannerIcon(ScannerIconQuery query, MapFieldVisit visit)
        {
            Calls++;
            query.Value += delta;
        }
    }

    private sealed class RecordingCombatTerrainSprite(int priority, int? tag) : HexSprite(null!), ICombatTerrainSource
    {
        public int Calls { get; private set; }

        public override int GetShowPriority() => priority;

        public int? GetCombatTerrainTag(MapFieldVisit visit)
        {
            Calls++;
            return tag;
        }
    }

    private sealed class RecordingBattleStrengthSprite(int priority, int friendly, int strength) : HexSprite(null!), IBattleFieldInfoSource
    {
        public int Calls { get; private set; }

        public override int GetShowPriority() => priority;

        public BattleFieldStrength GetBattleFieldStrength(in BattleFieldInfo info, MapFieldVisit visit)
        {
            Calls++;
            return new BattleFieldStrength(FriendlyStrength: friendly, Strength: strength);
        }
    }

    private sealed class RecordingStructure(int priority, bool magicShield) : Structure(null)
    {
        public int FogChangedCalls { get; private set; }
        public int MagicShieldCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public override void FogChanged(MapFieldVisit visit) => FogChangedCalls++;

        public override bool IsMagicShieldActive(MapFieldVisit visit)
        {
            MagicShieldCalls++;
            return magicShield;
        }
    }

    private sealed class RecordingSmokeCloud(int priority, bool concealing) : SmokeCloud(null!)
    {
        public int Calls { get; private set; }

        public override int GetShowPriority() => priority;

        public override bool IsConcealing(MapFieldVisit visit)
        {
            Calls++;
            return concealing;
        }
    }

    private sealed class RecordingPlayerStructure(
        int priority,
        string? combatText = null,
        int? wallType = null) : PlayerStructure(null)
    {
        public string? CombatText { get; set; } = combatText;
        public int CombatTextCalls { get; private set; }
        public int FinalizeCalls { get; private set; }
        public int WallTypeCalls { get; private set; }

        public override int GetShowPriority() => priority;

        public override string? GetCombatResultText(Battle battle, MapFieldVisit visit)
        {
            CombatTextCalls++;
            return CombatText;
        }

        public override void FinalizeCombat(Battle battle, MapFieldVisit visit) => FinalizeCalls++;

        public override int? GetWallType(MapField field, MapFieldVisit visit)
        {
            WallTypeCalls++;
            return wallType;
        }
    }

    private sealed class RecordingCity(int priority, bool initializeReturnsTrue) : City(null!, holder: EngineFixture.Engine)
    {
        public int InitializeCalls { get; private set; }
        public Battle? LastBattle { get; private set; }
        public ArmyHexSprite? LastAttacker { get; private set; }

        public override int GetShowPriority() => priority;

        public override sbyte? GetIndependentRelation(MapFieldVisit visit) => null;

        public override bool? InitializeCombat(Battle battle, ArmyHexSprite attacker, MapFieldVisit visit)
        {
            InitializeCalls++;
            LastBattle = battle;
            LastAttacker = attacker;
            return initializeReturnsTrue ? true : null;
        }
    }

    private sealed class TestCombatMoveTokenEvent : ArmyCombatMoveTokenEvent
    {
        public TestCombatMoveTokenEvent(ArmyHexSprite attacker, MapCoordinate destination) : base(null)
        {
            Holder = EngineFixture.Engine;
            ArmyHexSprite = attacker;
            _ = Path.Add(new PathStep(destination, MoveCost: 0));
        }
    }

    private sealed class TestStructureResource : PlayerStructureResource
    {
        public TestStructureResource() : base(null!)
        {
            Holder = EngineFixture.Engine;
            TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class TestCityResource : Resource
    {
        public TestCityResource(bool coverHex0, bool coverHex1) : base(null!)
        {
            Holder = EngineFixture.Engine;
            if (coverHex0)
            {
                TerrainList.SetTerrain(0, value: 1);
            }

            if (coverHex1)
            {
                TerrainList.SetTerrain(1, value: 1);
            }

            EngineMessage.InitializeMessage(out EngineMessage attach, messageId: 0x2000_0008, sender: this);
            attach.Payload = EngineFixture.Engine;
            MessageProc(ref attach, sender: this);
        }
    }

    private sealed class ScannerTestCity(TestCityResource resource) : City(null!, holder: EngineFixture.Engine)
    {
        public override int GetShowPriority() => 5;

        public void AttachResource()
        {
            Holder = EngineFixture.Engine;
            SetResource(resource);
        }
    }

    private static MapField CreateField() => new(null) { Holder = EngineFixture.Engine };

    private static (StrategicMap Map, MapLevel Level, IDisposable Restore) CreateSmallStrategicMap(int side = 5)
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        IDisposable restore = EngineFixture.UseMap(map);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container) { Holder = EngineFixture.Engine };
        level.CreateMapFieldList(side, side);
        container.Width = side;
        container.Height = side;
        container.LevelCount = 1;
        map.MapContainer = container;
        return (map, level, restore);
    }

    private static Player AddPlayer(StrategicMap map, sbyte race)
    {
        Player player = new(null) { Holder = EngineFixture.Engine, PlayerRace = race };
        _ = map.Players.AddChild(player);
        return player;
    }

    [Fact]
    public void FogChangedVisitsEveryStructureOnField()
    {
        MapField field = CreateField();
        RecordingStructure first = new(priority: 1, magicShield: false);
        RecordingStructure second = new(priority: 2, magicShield: false);
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 0);

        field.FogChanged();

        Assert.Equal(1, first.FogChangedCalls);
        Assert.Equal(1, second.FogChangedCalls);
    }

    [Fact]
    public void SeesForAndTrueSightForRespectViewerFlagNormalizeMinusOneAndStopOnFirstAnswer()
    {
        MapField field = CreateField();
        RecordingViewerSprite low = new(priority: 1, sees: true, trueSight: true);
        RecordingViewerSprite high = new(priority: 2, sees: true, trueSight: true);
        _ = field.AddHexSprite(low, hexNumber: 0);
        _ = field.AddHexSprite(high, hexNumber: 0);

        // Without ViewerFlag, neither viewer runs.
        Assert.False(field.SeesFor(new PlayerId(1), radius: 2));
        Assert.False(field.TrueSightFor(new PlayerId(1), radius: 2));
        Assert.Equal(0, high.SeesCalls);
        Assert.Equal(0, high.TrueSightCalls);

        // With ViewerFlag, reverse-priority walk stops after high answers, and PlayerId(-1) normalizes to null.
        field.FieldFlags |= MapField.ViewerFlag;
        Assert.True(field.SeesFor(new PlayerId(-1), radius: 3));
        Assert.Equal(1, high.SeesCalls);
        Assert.Equal(0, low.SeesCalls);
        Assert.Null(high.LastSeesPlayer);
        Assert.Equal(3, high.LastRadius);

        Assert.True(field.TrueSightFor(new PlayerId(-1), radius: 4));
        Assert.Equal(1, high.TrueSightCalls);
        Assert.Equal(0, low.TrueSightCalls);
        Assert.Null(high.LastTrueSightPlayer);
        Assert.Equal(4, high.LastRadius);
    }

    [Fact]
    public void ArmyGetConcealedForPlayerNormalizesMinusOneToFalse()
    {
        Army army = new(null) { Holder = EngineFixture.Engine };

        Assert.False(army.GetConcealedForPlayer(null));
        Assert.False(army.GetConcealedForPlayer(new PlayerId(-1)));
    }

    [Fact]
    public void NotifyPlayerChangedRespectsPlayerChangeListenerFlag()
    {
        MapField field = CreateField();
        RecordingViewerSprite first = new(priority: 1);
        RecordingViewerSprite second = new(priority: 2);
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 0);

        field.NotifyPlayerChanged(radius: 5);
        Assert.Equal(0, first.PlayerChangedCalls);
        Assert.Equal(0, second.PlayerChangedCalls);

        field.FieldFlags |= MapField.PlayerChangeListenerFlag;
        field.NotifyPlayerChanged(radius: 5);
        Assert.Equal(1, first.PlayerChangedCalls);
        Assert.Equal(1, second.PlayerChangedCalls);
        Assert.Equal(5, first.LastRadius);
    }

    [Fact]
    public void GetScannerIconVisitsAllSourcesAndCitySkipsBaseOnHexZeroWithTerrain()
    {
        (_, MapLevel level, IDisposable restore) = CreateSmallStrategicMap();
        using (restore)
        {
            MapField field = level.GetField(2, 2);
            RecordingScannerIconSprite first = new(priority: 1, delta: 10);
            RecordingScannerIconSprite second = new(priority: 2, delta: 20);
            _ = field.AddHexSprite(first, hexNumber: 0);
            _ = field.AddHexSprite(second, hexNumber: 0);

            Assert.Equal(30, field.GetScannerIcon());
            Assert.Equal(1, first.Calls);
            Assert.Equal(1, second.Calls);

            // On hex 0 with non-null terrain, City adds its own icon (851_968 + (Size - 1) * 4_194_304)
            // and skips base.AddScannerIcon on PlayerStructure (which adds +3_328 for independent).
            using TestCityResource coveredResource = new(coverHex0: true, coverHex1: false);
            using ScannerTestCity coveredCity = new(coveredResource) { Player = PlayerId.Independent };
            coveredCity.AttachResource();
            typeof(Structure).GetProperty(nameof(Structure.Fogged))!.SetValue(coveredCity, value: false);
            int expectedCityOnly = 851_968 + ((coveredCity.Size - 1) * 4_194_304);

            ScannerIconQuery coveredQuery = new();
            coveredCity.AddScannerIcon(coveredQuery, visit: new MapFieldVisit(field, HexNumber: 0));
            Assert.Equal(expectedCityOnly, coveredQuery.Value);

            // On hex 0 with null terrain, City takes the else branch and delegates to base.AddScannerIcon
            // without adding the City icon bits.
            using TestCityResource uncoveredResource = new(coverHex0: false, coverHex1: false);
            using ScannerTestCity uncoveredCity = new(uncoveredResource) { Player = PlayerId.Independent };
            uncoveredCity.AttachResource();

            ScannerIconQuery uncoveredQuery = new();
            uncoveredCity.AddScannerIcon(uncoveredQuery, visit: new MapFieldVisit(field, HexNumber: 0));
            Assert.Equal(0, uncoveredQuery.Value);
        }
    }

    [Fact]
    public void GetConcealmentActiveAndGetMagicShieldActiveVisitEverySpriteWithoutShortCircuit()
    {
        MapField field = CreateField();
        RecordingSmokeCloud lowCloud = new(priority: 1, concealing: false);
        RecordingSmokeCloud highCloud = new(priority: 2, concealing: true);
        _ = field.AddHexSprite(lowCloud, hexNumber: 0);
        _ = field.AddHexSprite(highCloud, hexNumber: 0);

        Assert.True(field.GetConcealmentActive());
        Assert.Equal(1, highCloud.Calls);
        Assert.Equal(1, lowCloud.Calls);

        RecordingStructure lowStruct = new(priority: 1, magicShield: false);
        RecordingStructure highStruct = new(priority: 2, magicShield: true);
        _ = field.AddHexSprite(lowStruct, hexNumber: 0);
        _ = field.AddHexSprite(highStruct, hexNumber: 0);

        Assert.True(field.GetMagicShieldActive());
        Assert.Equal(1, highStruct.MagicShieldCalls);
        Assert.Equal(1, lowStruct.MagicShieldCalls);
    }

    [Fact]
    public void GetCombatTerrainTagContinuesWhenFirstSpriteReturnsNullForZeroTag()
    {
        MapField field = CreateField();
        RecordingCombatTerrainSprite trailing = new(priority: 1, tag: 99);
        RecordingCombatTerrainSprite midAnswer = new(priority: 2, tag: 42);
        RecordingCombatTerrainSprite highZero = new(priority: 3, tag: null);
        _ = field.AddHexSprite(trailing, hexNumber: 0);
        _ = field.AddHexSprite(midAnswer, hexNumber: 0);
        _ = field.AddHexSprite(highZero, hexNumber: 0);

        Assert.Equal(42, field.GetCombatTerrainTag());
        Assert.Equal(1, highZero.Calls);
        Assert.Equal(1, midAnswer.Calls);
        Assert.Equal(0, trailing.Calls);

        // Verify real Structure returns null when ScannerIcon == 0.
        using TestStructureResource zeroResource = new();
        using Structure structure = new(null) { Holder = EngineFixture.Engine };
        structure.SetResource(zeroResource);
        Assert.Equal(0, zeroResource.ScannerIcon);
        Assert.Null(structure.GetCombatTerrainTag(new MapFieldVisit(field, HexNumber: 0)));
    }

    [Fact]
    public void GetWallTypeAndInitializeCombatStopBeforeTrailingSprites()
    {
        MapField field = CreateField();
        RecordingPlayerStructure trailingWall = new(priority: 1, wallType: 1);
        RecordingPlayerStructure midWall = new(priority: 2, wallType: 2);
        RecordingPlayerStructure highWall = new(priority: 3, wallType: null);
        _ = field.AddHexSprite(trailingWall, hexNumber: 0);
        _ = field.AddHexSprite(midWall, hexNumber: 0);
        _ = field.AddHexSprite(highWall, hexNumber: 0);

        Assert.Equal(WallType.Stone, field.GetWallType());
        Assert.Equal(1, highWall.WallTypeCalls);
        Assert.Equal(1, midWall.WallTypeCalls);
        Assert.Equal(0, trailingWall.WallTypeCalls);

        (StrategicMap map, MapLevel level, IDisposable restore) = CreateSmallStrategicMap();
        using (restore)
        {
            _ = AddPlayer(map, race: 0);
            _ = AddPlayer(map, race: 1);

            MapField attackerField = level.GetField(1, 2);
            ArmyHexSprite attackerSprite = new(attackerField) { Holder = EngineFixture.Engine };
            attackerSprite.Army!.Player = new PlayerId(1);
            _ = attackerField.AddHexSprite(attackerSprite, hexNumber: 0);

            MapField targetField = level.GetField(2, 2);
            RecordingCity trailingCity = new(priority: 4, initializeReturnsTrue: true);
            RecordingCity midCity = new(priority: 5, initializeReturnsTrue: true);
            RecordingCity highCity = new(priority: 6, initializeReturnsTrue: false);
            _ = targetField.AddHexSprite(trailingCity, hexNumber: 0);
            _ = targetField.AddHexSprite(midCity, hexNumber: 0);
            _ = targetField.AddHexSprite(highCity, hexNumber: 0);

            using TestCombatMoveTokenEvent combatMove = new(attackerSprite, destination: new MapCoordinate(2, 2, 0));
            _ = combatMove.ProbeCombatParties();

            Assert.Equal(1, highCity.InitializeCalls);
            Assert.Equal(1, midCity.InitializeCalls);
            Assert.Equal(0, trailingCity.InitializeCalls);
            Assert.NotNull(midCity.LastBattle);
            Assert.Same(attackerSprite, midCity.LastAttacker);

            attackerSprite.SetOwner(null);
            attackerSprite.Dispose();
        }
    }

    [Fact]
    public void BattleSendersExerciseCombatResultTextFinalizeAndAddEmptyArmy()
    {
        (StrategicMap map, MapLevel level, IDisposable restore) = CreateSmallStrategicMap();
        using (restore)
        {
            _ = AddPlayer(map, race: 0);
            _ = AddPlayer(map, race: 1);

            MapField field = level.GetField(2, 2);
            // Reverse sprite walk visits highFirstWriter, then midLastWriter, then trailing.
            RecordingPlayerStructure trailing = new(priority: 1, combatText: null, wallType: 1);
            RecordingPlayerStructure midLastWriter = new(priority: 2, combatText: "", wallType: 2);
            RecordingPlayerStructure highFirstWriter = new(priority: 3, combatText: "first", wallType: null);
            _ = field.AddHexSprite(trailing, hexNumber: 0);
            _ = field.AddHexSprite(midLastWriter, hexNumber: 0);
            _ = field.AddHexSprite(highFirstWriter, hexNumber: 0);

            using Battle battle = new(null) { Holder = EngineFixture.Engine };
            battle.CombatData.Location = new MapCoordinate(2, 2, 0);

            // Real Battle.GetCombatResultText: midLastWriter returns "" after highFirstWriter returns
            // "first", so the last non-null writer wins and GetCombatResultText falls back to default text.
            string fallbackText = battle.GetCombatResultText();
            Assert.Equal("Battle Drawn", fallbackText);
            Assert.Equal(1, highFirstWriter.CombatTextCalls);
            Assert.Equal(1, midLastWriter.CombatTextCalls);
            Assert.Equal(1, trailing.CombatTextCalls);

            midLastWriter.CombatText = "citadel taken";
            Assert.Equal("citadel taken", battle.GetCombatResultText());

            // Real Battle.AddEmptyArmy: sends 0x1123 GetWallType and stops at midLastWriter (Wall = 2).
            battle.CombatData.AttackerPlayer = (sbyte)battle.AddCombatPlayer(1, independentRelation: 0, side: CombatSideIndex.Attacker);
            battle.CombatData.DefenderPlayer = (sbyte)battle.AddCombatPlayer(0, independentRelation: 0, side: CombatSideIndex.Defender);
            battle.AddEmptyArmy(player: 1, independentRelation: 0, 2, 2, L: 0);
            Assert.Equal(2, battle.CombatData.Parties[0].Wall);
            Assert.Equal(1, highFirstWriter.WallTypeCalls);
            Assert.Equal(1, midLastWriter.WallTypeCalls);
            Assert.Equal(0, trailing.WallTypeCalls);

            // Real Battle.Finalize: sends 0x1110 FinalizeCombat to every PlayerStructure on the site.
            battle.Status = CombatStatuses.Executing;
            battle.Finalize();
            Assert.Equal(1, highFirstWriter.FinalizeCalls);
            Assert.Equal(1, midLastWriter.FinalizeCalls);
            Assert.Equal(1, trailing.FinalizeCalls);
        }
    }

    [Fact]
    public void RetrieveBattleFieldInfoClampsNegativePerFieldTotalsAndRespectsFlag()
    {
        (StrategicMap map, MapLevel level, IDisposable restore) = CreateSmallStrategicMap();
        using (restore)
        {
            MapField center = level.GetField(2, 2);
            RecordingBattleStrengthSprite centerSprite = new(priority: 1, friendly: 10, strength: 20);
            _ = center.AddHexSprite(centerSprite, hexNumber: 0);
            center.FieldFlags |= MapField.BattleFieldInfoFlag;

            MapField neighborNegative = level.GetField(2, 1);
            RecordingBattleStrengthSprite negativeSprite = new(priority: 1, friendly: -4, strength: -9);
            _ = neighborNegative.AddHexSprite(negativeSprite, hexNumber: 0);
            neighborNegative.FieldFlags |= MapField.BattleFieldInfoFlag;

            MapField neighborUnflagged = level.GetField(3, 2);
            RecordingBattleStrengthSprite unflaggedSprite = new(priority: 1, friendly: 50, strength: 60);
            _ = neighborUnflagged.AddHexSprite(unflaggedSprite, hexNumber: 0);

            BattleFieldInfo info = default;
            map.RetrieveBattleFieldInfo(2, 2, level: 0, radius: 1, info: ref info);

            // Center adds (10, 20), negative neighbor is clamped by Math.Max so totals stay (10, 20),
            // and the unflagged neighbor is skipped.
            Assert.Equal(10, info.FriendlyStrength);
            Assert.Equal(20, info.Strength);
            Assert.Equal(1, centerSprite.Calls);
            Assert.Equal(1, negativeSprite.Calls);
            Assert.Equal(0, unflaggedSprite.Calls);
        }
    }

    [Fact]
    public void RealReceiversHandleSightAndBattleQueries()
    {
        (StrategicMap map, MapLevel level, IDisposable restore) = CreateSmallStrategicMap();
        using (restore)
        {
            map.Players.GetPlayers(new PlayerId(1))!.PlayerRace = 2;
            MapField field = level.GetField(2, 2);
            MapFieldVisit hex0 = new(field, HexNumber: 0);
            MapFieldVisit hex1 = new(field, HexNumber: 1);

            // Real PlayerStructure: SeesFor, TrueSightFor, and AddScannerIcon.
            using TestStructureResource structureResource = new();
            using PlayerStructure structure = new(null) { Holder = EngineFixture.Engine, Player = new PlayerId(1) };
            structure.SetResource(structureResource);
            structure.SetOwner(field);
            typeof(Structure).GetProperty(nameof(Structure.Fogged))!.SetValue(structure, value: false);
            Assert.True(structure.SeesFor(new PlayerId(1), radius: 0, visit: hex0));
            Assert.True(structure.TrueSightFor(new PlayerId(1), radius: 0, visit: hex0));
            Assert.Null(structure.SeesFor(PlayerId.Independent, radius: 0, visit: hex0));
            Assert.False(map.VisibleForPlayer(2, 2, level: 0, player: new PlayerId(-1)));

            ScannerIconQuery structureQuery = new();
            structure.AddScannerIcon(structureQuery, visit: hex0);
            Assert.Equal((2 + 1) * 256, structureQuery.Value);

            // Real ReflectingPool: null terrain on hex 1 delegates to base.SeesFor (true), while
            // non-null terrain on hex 0 runs ReflectingPool's own pool-vision check without base.
            using ReflectingPool pool = new(null) { Holder = EngineFixture.Engine, Player = new PlayerId(1) };
            pool.SetResource(structureResource);
            pool.SetOwner(field);
            Assert.True(pool.SeesFor(new PlayerId(1), radius: 0, visit: hex1));
            Assert.Null(pool.SeesFor(new PlayerId(1), radius: 0, visit: hex0));

            // Real ArmyHexSprite: hex 0 answers sight and true sight, hex 1 returns null/default.
            ArmyHexSprite armySprite = new(field) { Holder = EngineFixture.Engine };
            armySprite.Army!.Player = new PlayerId(1);
            Assert.True(armySprite.SeesFor(new PlayerId(1), radius: 0, visit: hex0));
            Assert.True(armySprite.TrueSightFor(new PlayerId(1), radius: 0, visit: hex0));
            Assert.Null(armySprite.SeesFor(new PlayerId(1), radius: 0, visit: hex1));
            BattleFieldInfo info = default;
            Assert.Equal(default, armySprite.GetBattleFieldStrength(in info, visit: hex1));
            armySprite.SetOwner(null);
            armySprite.Dispose();

            // Real WatcherHexSprite: inactive returns null, active answers SeesFor and TrueSightFor within range.
            WatcherHexSprite watcher = new(field) { Holder = EngineFixture.Engine };
            watcher.Enchantment.PlayerIndex = new PlayerId(1);
            Assert.Null(watcher.SeesFor(new PlayerId(1), radius: 0, visit: hex0));
            Assert.Null(watcher.TrueSightFor(new PlayerId(1), radius: 0, visit: hex0));
            MemberNames.Field(typeof(SingleHexSprite), name: "_status")!.SetValue(watcher, value: 0b1000);
            Assert.True(watcher.Activated());
            Assert.True(watcher.SeesFor(new PlayerId(1), radius: 8, visit: hex0));
            Assert.True(watcher.TrueSightFor(new PlayerId(1), radius: 8, visit: hex0));
            Assert.Null(watcher.SeesFor(new PlayerId(1), radius: 9, visit: hex0));
            watcher.Dispose();
        }
    }

    [Fact]
    public void AnswerFlagsCacheHelpersReflectBitsAndUpdateMapFieldClearsOnlyMoveFlags()
    {
        MapField field = CreateField();
        Assert.False(field.HasOwner);
        Assert.False(field.HasBattleFieldInfo);
        Assert.False(field.HasAITarget);

        field.FieldFlags = MapField.OwnerFlag | MapField.BattleFieldInfoFlag | MapField.AITargetFlag | MapField.MoveFlags;
        Assert.True(field.HasOwner);
        Assert.True(field.HasBattleFieldInfo);
        Assert.True(field.HasAITarget);

        // UpdateMapField clears MoveFlags while preserving sticky OwnerFlag/BattleFieldInfoFlag/AITargetFlag.
        field.UpdateMapField();
        Assert.Equal(0, field.FieldFlags & MapField.MoveFlags);
        Assert.True(field.HasOwner);
        Assert.True(field.HasBattleFieldInfo);
        Assert.True(field.HasAITarget);
    }
}
