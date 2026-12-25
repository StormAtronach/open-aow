using System.Globalization;
using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

/// <summary>
/// Counts the original stored in a byte stay inside a stated domain. A load refuses a value
/// outside that domain. A computed value outside it is clamped, and a step of a value inside it ends.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class QuantityWrapTests
{
    public const string FailBefore = "n558-fail-before";

    [Fact]
    [Trait("Category", FailBefore)]
    public void ResearchTime200WithAUnitAtLevel1Stores127AndCountsDown()
    {
        using (new GrassBoard())
        {
            using UnitResource resource = LegalUnit();
            using TimedResearch control = new(null) { Holder = EngineFixture.Engine };
            int index = AddProduction(control, resource: resource);
            ResearchSpell order = new(index);
            order.Execute(control);
            control.NewTurn(PlayerId.Player1);
            Assert.Equal(1, resource.Level);
            Assert.Equal(127, control.Settings.TurnsTotal);
            Assert.Equal(126, control.Settings.TurnsLeft);
            Assert.Equal(ProductionControlStatus.Producing, control.Status);
        }
    }

    [Fact]
    public void EmulatedResearchTime200KeepsTheSignedByte()
    {
        using (new GrassBoard())
        {
            using TimedResearch control = new(null) { Holder = EngineFixture.Engine };
            using EmulatedOriginalBugs emulation = new(isOn: true);
            ResearchSpell order = new(0);
            order.Execute(control);
            Assert.Equal(unchecked((sbyte)200), control.Settings.TurnsTotal);
        }
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void BuildOf300DaysStores255()
    {
        using Unit troop = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Structure structure = EngineClass.Of<Structure>().Create<Structure>(owner: null, holder: EngineFixture.Engine);
        try
        {
            try
            {
                _ = structure.ExecuteBuild(troop, days: 300);
            }
            catch (Exception error) when (error is NullReferenceException or InvalidOperationException)
            {
                // The day count is stored before an unplaced structure reads its map.
            }

            Assert.Equal(255, structure.BuildingDays);
        }
        finally
        {
            structure.Dispose();
        }
    }

    [Fact]
    public void BuildingDaysInsideTheDomainReachZero()
    {
        using Unit troop = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Structure structure = EngineClass.Of<Structure>().Create<Structure>(owner: null, holder: EngineFixture.Engine);
        try
        {
            try
            {
                _ = structure.ExecuteBuild(troop, days: 2);
            }
            catch (Exception error) when (error is NullReferenceException or InvalidOperationException)
            {
                // The day count is stored before an unplaced structure reads its map.
            }

            structure.NewTurn(PlayerId.Player1);
            Assert.Equal(1, structure.BuildingDays);
            try
            {
                structure.NewTurn(PlayerId.Player1);
            }
            catch (Exception error) when (error is NullReferenceException or InvalidOperationException)
            {
                // Reaching 0 finishes the build, and an unplaced structure has no map for that log.
            }

            Assert.Equal(0, structure.BuildingDays);
        }
        finally
        {
            structure.Dispose();
        }
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void DurationOf300Stores255()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine };
        DayDuration duration = new(EngineFixture.Engine);
        Assert.True(duration.Expand(owner));
        DurationAbilityData data = owner.GetAbilityData<DurationAbilityData>(AbilityId.Walking);
        Assert.Equal(255, data.Duration);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void CrusaderStepPastTheByteKeepsTheCount()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine };
        CrusaderAbility ability = new(null, holder: EngineFixture.Engine);
        DurationAbilityData data = DurationData(owner, abilityId: AbilityId.Crusader, duration: 257);
        ability.NewTurn(owner, player: PlayerId.Player1);
        Assert.Equal(256, data.Duration);
    }

    [Fact]
    public void CrusaderStepInsideTheDomainCountsDown()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine };
        CrusaderAbility ability = new(null, holder: EngineFixture.Engine);
        DurationAbilityData data = DurationData(owner, abilityId: AbilityId.Crusader, duration: 255);
        ability.NewTurn(owner, player: PlayerId.Player1);
        Assert.Equal(254, data.Duration);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void BurningStepPastTheByteKeepsTheCount()
    {
        using AbilityOwner owner = new(null) { Holder = EngineFixture.Engine };
        BurningAbility ability = new(null, holder: EngineFixture.Engine);
        DurationAbilityData data = DurationData(owner, abilityId: AbilityId.Burning, duration: 257);
        using OwnerCombat combat = new(owner);
        try
        {
            ability.NewCombatTurn(combat, player: PlayerId.Player1);
        }
        catch (NullReferenceException)
        {
            // A step that lands on 0 calls RemoveAbility. This owner has no ability control.
        }

        Assert.Equal(256, data.Duration);
    }

    [Fact]
    public void BurningStepInsideTheDomainCountsDown()
    {
        using AbilityOwner owner = new(null) { Holder = EngineFixture.Engine };
        BurningAbility ability = new(null, holder: EngineFixture.Engine);
        DurationAbilityData data = DurationData(owner, abilityId: AbilityId.Burning, duration: 1);
        using OwnerCombat combat = new(owner);
        try
        {
            ability.NewCombatTurn(combat, player: PlayerId.Player1);
        }
        catch (NullReferenceException)
        {
            // The step stores 0, then RemoveAbility asks the ability control. This owner has none.
        }

        Assert.Equal(0, data.Duration);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void EnchantmentOf300Stores127AndReads127()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine, UnitId = 1 };
        DayEnchantment enchantment = new(EngineFixture.Engine);
        Assert.True(enchantment.Expand(owner));
        UnitEnchantmentAbilityData data = owner.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Walking);
        Assert.Equal(127, data.EnchantmentDuration);
        Assert.Equal(127, enchantment.GetDuration(owner));
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void PermanentEnchantmentReadsAsMinusOne()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine };
        DayEnchantment enchantment = new(EngineFixture.Engine);
        UnitEnchantmentAbilityData data = new(null)
        {
            Holder = EngineFixture.Engine,
            EnchantmentDuration = -1,
            EnchantmentPlayerIndex = PlayerId.Player1,
            EnchantmentAbilityId = (ushort)AbilityId.Walking.Value,
        };
        owner.AddAbilityData(data);
        Assert.Equal(-1, enchantment.GetDuration(owner));
    }

    [Fact]
    public void EnchantmentInsideTheDomainCountsDown()
    {
        using Unit owner = new(null) { Holder = EngineFixture.Engine };
        DayEnchantment enchantment = new(EngineFixture.Engine);
        UnitEnchantmentAbilityData data = new(null)
        {
            Holder = EngineFixture.Engine,
            EnchantmentDuration = 2,
            EnchantmentPlayerIndex = PlayerId.Player1,
            EnchantmentAbilityId = (ushort)AbilityId.Walking.Value,
        };
        owner.AddAbilityData(data);
        enchantment.NewTurn(owner, player: PlayerId.Player1);
        Assert.Equal(1, data.EnchantmentDuration);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(200)]
    [Trait("Category", FailBefore)]
    public void HeroLevelOutside1To30IsRefused(int level)
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        JsonObject json = new JsonObject().Add("HeroName", new JsonString("Squire"));
        ConversionException error = Assert.Throws<ConversionException>(() => ReadLevel(json, className: "Hero", member: "Level", level, target: hero));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal(level.ToString(CultureInfo.InvariantCulture), error.Diagnostic.Value);
        Assert.Equal("1 to 30", error.Diagnostic.Constraint);
    }

    [Fact]
    public void HeroLevel5LoadsAndSetLevelClampsAt30()
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        Read(new JsonObject().Add("HeroName", new JsonString("Squire")).Add("Level", new JsonInteger(5)), className: "Hero", target: hero);
        Assert.Equal(5, hero.Level);
        hero.SetLevel(200);
        Assert.Equal(hero.LevelMax, hero.Level);
        Assert.InRange(hero.Level, low: 1, high: 30);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void SavedFireByte255IsRefused()
    {
        using ProbeResource linked = new();
        Fire fire = new(null) { Holder = EngineFixture.Engine };
        try
        {
            JsonObject json = new JsonObject().Add("ResourceId", new JsonInteger(linked.Id)).Add("TurnsLeft", new JsonInteger(-1));
            ConversionException error = Assert.Throws<ConversionException>(() => Read(json, className: "Fire", target: fire));
            Assert.Equal(Codes.Range, error.Diagnostic.Code);
            Assert.Equal("-1", error.Diagnostic.Value);
            Assert.Equal("0 to 127", error.Diagnostic.Constraint);
        }
        finally
        {
            fire.Dispose();
        }
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void FrozenWaterAtMinus128EndsInsteadOfWrapping()
    {
        using GrassBoard board = new();
        FrozenWaterHexSprite sprite = new(null) { Holder = EngineFixture.Engine, DaysRemaining = -128, CasterPlayer = PlayerId.Player1 };
        try
        {
            SetOwner(sprite, field: board.Field);
            sprite.NewTurn(PlayerId.Player1);
            Assert.Equal(-128, sprite.DaysRemaining);
            Assert.Null(sprite.Owner);
        }
        finally
        {
            sprite.Dispose();
        }
    }

    [Fact]
    public void FrozenWaterAtOneMelts()
    {
        using GrassBoard board = new();
        FrozenWaterHexSprite sprite = new(null) { Holder = EngineFixture.Engine, DaysRemaining = 1, CasterPlayer = PlayerId.Player1 };
        try
        {
            SetOwner(sprite, field: board.Field);
            sprite.NewTurn(PlayerId.Player1);
            Assert.Equal(0, sprite.DaysRemaining);
            Assert.Null(sprite.Owner);
        }
        finally
        {
            sprite.Dispose();
        }
    }

    [Fact]
    public void EmulatedFrozenWaterAtMinus128KeepsTheSignedByte()
    {
        using GrassBoard board = new();
        FrozenWaterHexSprite sprite = new(null) { Holder = EngineFixture.Engine, DaysRemaining = -128, CasterPlayer = PlayerId.Player1 };
        using EmulatedOriginalBugs emulation = new(isOn: true);
        try
        {
            SetOwner(sprite, field: board.Field);
            sprite.NewTurn(PlayerId.Player1);
            Assert.Equal(127, sprite.DaysRemaining);
            Assert.NotNull(sprite.Owner);
        }
        finally
        {
            sprite.Dispose();
        }
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void FloodRestoreAtMinus128EndsInsteadOfWrapping()
    {
        using FloodEnchantment flood = new(null, holder: EngineFixture.Engine)
        {
            Removed = true,
            DispelPlayer = PlayerId.Player1,
            RestoreDays = -128,
        };
        try
        {
            flood.CompleteTurnStartAfterChildren(PlayerId.Player1);
        }
        catch (Exception error) when (error is NullReferenceException or InvalidOperationException)
        {
            // Ending the flood restores the terrain. The day count is stored before that.
        }

        Assert.Equal(-128, flood.RestoreDays);
    }

    [Fact]
    public void FireAtZeroStaysAndFireAtOneEnds()
    {
        using GrassBoard board = new();
        Fire permanent = new(null) { Holder = EngineFixture.Engine, TurnsLeft = 0 };
        try
        {
            SetOwner(permanent, field: board.Field);
            permanent.NewTurnDone();
            Assert.NotNull(permanent.Owner);
            Assert.Equal(0, permanent.TurnsLeft);
        }
        finally
        {
            permanent.Dispose();
        }

        Fire ending = new(null) { Holder = EngineFixture.Engine, TurnsLeft = 1 };
        try
        {
            ending.NewTurnDone();
            Assert.Equal(0, ending.TurnsLeft);
            Assert.Null(ending.Owner);
        }
        finally
        {
            ending.Dispose();
        }
    }

    [Theory]
    [InlineData(11)]
    [InlineData(255)]
    [Trait("Category", FailBefore)]
    public void AltarRechargeOutside0To10IsRefused(int days)
    {
        using ProbeResource linked = new();
        Altar altar = new(null) { Holder = EngineFixture.Engine };
        try
        {
            JsonObject json = new JsonObject().Add("ResourceId", new JsonInteger(linked.Id)).Add("RechargeDays", new JsonInteger(days));
            ConversionException error = Assert.Throws<ConversionException>(() => Read(json, className: "Altar", target: altar));
            Assert.Equal(Codes.Range, error.Diagnostic.Code);
            Assert.Equal(days.ToString(CultureInfo.InvariantCulture), error.Diagnostic.Value);
            Assert.Equal("0 to 10", error.Diagnostic.Constraint);
        }
        finally
        {
            altar.Dispose();
        }
    }

    [Fact]
    public void AltarRechargeInsideTheDomainReachesTheTargetAndStops()
    {
        using ProbeResource linked = new();
        Altar altar = new(null) { Holder = EngineFixture.Engine };
        try
        {
            using (new GrassBoard())
            {
                Read(new JsonObject().Add("ResourceId", new JsonInteger(linked.Id)).Add("RechargeDays", new JsonInteger(9)), className: "Altar", target: altar);
                altar.NewDay();
                Assert.Equal(10, altar.RechargeDays);
                altar.NewDay();
                Assert.Equal(10, altar.RechargeDays);
            }
        }
        finally
        {
            altar.Dispose();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [Trait("Category", FailBefore)]
    public void UpgradeLevelOutside1To4IsRefused(int level)
    {
        using ProbeResource linked = new();
        using City city = new(null, holder: EngineFixture.Engine);
        JsonObject json = new JsonObject().Add("ResourceId", new JsonInteger(linked.Id)).Add("Name", new JsonString("Valley"));
        ConversionException error = Assert.Throws<ConversionException>(() => ReadLevel(json, className: "City", member: "UpgradeLevel", level, target: city));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal(level.ToString(CultureInfo.InvariantCulture), error.Diagnostic.Value);
        Assert.Equal("1 to 4", error.Diagnostic.Constraint);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void TurnTotal200IsRefused()
    {
        using ProductionSettings settings = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => Read(new JsonObject().Add("TurnsTotal", new JsonInteger(-56)), className: "ProductionSettings", target: settings));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("-56", error.Diagnostic.Value);
        Assert.Equal("-1 to 127", error.Diagnostic.Constraint);
    }

    [Fact]
    public void TradeSentinelMinusOneLoads()
    {
        using ProductionSettings settings = new(null) { Holder = EngineFixture.Engine };
        Read(new JsonObject().Add("TurnsLeft", new JsonInteger(1)).Add("TurnsTotal", new JsonInteger(-1)), className: "ProductionSettings", target: settings);
        Assert.Equal(1, settings.TurnsLeft);
        Assert.Equal(-1, settings.TurnsTotal);
    }

    [Fact]
    [Trait("Category", FailBefore)]
    public void SpherePicksMax300Stores255()
    {
        using Leader leader = new(null) { Holder = EngineFixture.Engine };
        leader.SetSpherePicksMax(300);
        Assert.Equal(255, leader.SpherePicksMax);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(128)]
    [InlineData(200)]
    public void UnitLevelOutside1To4IsRefused(int level)
    {
        using UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => Read(new JsonObject().Add("Name", new JsonString("Swordsman")).Add("Level", new JsonInteger(level)), className: "UnitResource", target: resource));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("1 to 4", error.Diagnostic.Constraint);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(300)]
    public void CitySizeOutside1To4IsRefused(int size)
    {
        using Resource resource = new(null) { Holder = EngineFixture.Engine };
        JsonArray pairs = new();
        for (int i = 0; i < size; i++)
        {
            _ = pairs.Add(new JsonArray().Add(new JsonInteger(0)).Add(new JsonInteger(-1)));
        }

        ConversionException error = Assert.Throws<ConversionException>(() => Read(new JsonObject().Add("Name", new JsonString("Valley")).Add("TerrainList", pairs), className: "Resource", target: resource));
        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal("1 to 4", error.Diagnostic.Constraint);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(0)]
    [Trait("Category", FailBefore)]
    public void AHeroLevelOutsideTheRangeIsRefusedAtTheFileBoundary(int level)
    {
        JsonObject hero = new JsonObject()
            .Add("$class", new JsonString("Hero"))
            .Add("HeroName", new JsonString("Squire"))
            .Add("Level", new JsonInteger(level));
        GameFileResult result = GameBoundary.PrepareLoad(
            GameFiles.Write(ListEnvelope(kind: "hero-list", profile: "hero-list", child: hero)),
            fileName: "probe.oahl",
            use: GameProfile.HeroList,
            validators: FormatMapping.Validators);
        Assert.Equal(Codes.Range, result.Report.Error?.Code);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, handler: $"Level {level}"), result.Report.Error!.Message);
        Assert.Equal("1 to 30", result.Report.Error.Constraint);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(0)]
    [Trait("Category", FailBefore)]
    public void AnUpgradeLevelOutsideTheRangeIsRefusedAtTheFileBoundary(int level)
    {
        JsonObject city = new JsonObject()
            .Add("$class", new JsonString("City"))
            .Add("Name", new JsonString("Valley"))
            .Add("UpgradeLevel", new JsonInteger(level));
        GameFileResult result = GameBoundary.PrepareLoad(
            GameFiles.Write(MapEnvelope(city)),
            fileName: "probe.ohsm",
            use: GameProfile.WorldMap,
            validators: FormatMapping.Validators);
        Assert.Equal(Codes.Range, result.Report.Error?.Code);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, handler: $"UpgradeLevel {level}"), result.Report.Error!.Message);
        Assert.Equal("1 to 4", result.Report.Error.Constraint);
    }

    // The level stands in the tree. A document leaves a 0 out, and the rules of the file refuse that document.
    private static void ReadLevel(JsonObject json, string className, string member, int level, EngineObject target)
    {
        FormatSchema schema = FormatSchema.Current;
        ObjectNode node = DocumentBackend.Read(json, classValue: schema.Get(className), schema: schema, engine: "game");
        node.Add(member, new IntegerNode(1, signed: false, value: level));
        TreeReader.Read(node, objectValue: target, factory: new EnginePersistableFactory(EngineFixture.Engine));
    }

    private static void Read(JsonObject json, string className, EngineObject target)
    {
        FormatSchema schema = FormatSchema.Current;
        ObjectNode node = DocumentBackend.Read(json, classValue: schema.Get(className), schema: schema, engine: "game");
        TreeReader.Read(node, objectValue: target, factory: new EnginePersistableFactory(EngineFixture.Engine));
    }

    private static JsonObject ListEnvelope(string kind, string profile, JsonObject child)
        => new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString(kind))
            .Add("$container", new JsonObject()
                .Add("profile", new JsonString(profile))
                .Add("compression", new JsonString("none")))
            .Add("root", new JsonObject().Add("Heroes", new JsonArray().Add(child)));

    private static JsonObject MapEnvelope(JsonObject city)
        => new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName))
            .Add("$version", new JsonInteger(OwnFormat.CurrentVersion))
            .Add("$kind", new JsonString("map"))
            .Add("$container", new JsonObject()
                .Add("profile", new JsonString("world-hsm"))
                .Add("compression", new JsonString("none")))
            .Add("root", new JsonObject()
                .Add("$class", new JsonString("StrategicMap"))
                .Add("Map", new JsonArray().Add(city).Add(new JsonObject()
                    .Add("$class", new JsonString("MapContainer")))));

    private static UnitResource LegalUnit()
    {
        UnitResource resource = new(null) { Holder = EngineFixture.Engine, Level = 1, ObtainValue = 0 };
        resource.SetOwner(EngineFixture.GamePack.UnitResources);
        return resource;
    }

    private static int AddProduction(ProductionControl control, UnitResource resource)
    {
        int unitIndex = resource.UnitResourceIndex();
        _ = new UnitProduction(control.UnitProductions) { UnitIndex = unitIndex };
        return control.UnitProductions.Count - 1;
    }

    private static DurationAbilityData DurationData(AbilityOwner owner, AbilityId abilityId, int duration)
    {
        DurationAbilityData data = new(null)
        {
            Holder = EngineFixture.Engine,
            Duration = duration,
            PlayerIndex = PlayerId.Player1,
            AbilityId = (ushort)abilityId.Value,
        };
        owner.AddAbilityData(data);
        return data;
    }

    private static void SetOwner(EngineObject sprite, MapField field)
    {
        FieldInfo? found = null;
        for (Type? current = sprite.GetType(); current is not null && found is null; current = current.BaseType)
        {
            found = current.GetField(name: "_owner", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        }

        found!.SetValue(sprite, value: field);
    }

    private sealed class ProbeResource : IDisposable
    {
        private readonly MapObjectResource _resource = new(null) { Holder = EngineFixture.Engine, ResourceId = 900_001 };

        internal ProbeResource()
            => _ = EngineFixture.Engine.GamePack.MapObjectResourceList.AddChild(_resource);

        internal int Id => _resource.ResourceId;

        public void Dispose()
        {
            _ = EngineFixture.Engine.GamePack.MapObjectResourceList.RemoveChild(_resource);
            _resource.Dispose();
        }
    }

    private sealed class TimedResearch(CustomNode? owner) : ProductionControl(owner)
    {
        public override int UnitResearchGold(int index) => 0;

        public override int UnitResearchTime(int index) => 200;

        public override PlayerId? GetPlayer() => PlayerId.Player1;
    }

    private sealed class DayDuration(EngineObject holder) : DurationAbility(null!, holder, abilityId: AbilityId.Walking)
    {
        public override int TotalDuration => 300;
    }

    private sealed class DayEnchantment(EngineObject holder) : UnitEnchantmentAbility(null, holder, abilityId: AbilityId.Walking)
    {
        public override int TotalDuration => 300;

        public override DurationMode GetDurationMode() => DurationMode.Day;
    }

    private sealed class OwnerCombat(AbilityOwner owner) : CombatObject(null)
    {
        public override AbilityOwner? AbilityOwner => owner;
    }

    private sealed class GrassBoard : IDisposable
    {
        private readonly IDisposable _mapScope;
        private readonly SoundSystem? _sound;

        internal GrassBoard()
        {
            _sound = AudioHost.SoundSystem;
            AudioHost.SoundSystem = null;
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            _mapScope = EngineFixture.UseMap(Map);
            Map.Status |= HexSpriteMapStatuses.Editting;
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
            MapLevel level = new(container);
            level.CreateMapFieldList(5, 5);
            container.Width = 5;
            container.Height = 5;
            container.LevelCount = 1;
            Map.MapContainer = container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            for (int x = 0; x < 5; x++)
            {
                for (int y = 0; y < 5; y++)
                {
                    bool edge = x is 0 or 4 || y is 0 or 4;
                    container.GetField(x, y, level: 0).SetTerrain(edge ? TerrainType.Border : TerrainType.Grass);
                }
            }

            Player = Map.Players[PlayerId.Player1];
            Player.Leader = Player.LeaderSetup;
            Player.SetGems(10_000);
            Player.MagicControl.SetMana(10_000);
            Field = container.GetField(2, 2, level: 0);
        }

        internal MapField Field { get; }

        public void Dispose()
        {
            _mapScope.Dispose();
            Map.Dispose();
            AudioHost.SoundSystem = _sound;
        }

        private StrategicMap Map { get; }

        private Player Player { get; }
    }
}
