using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Original;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class SlotIdentityTests
{
    private static EnginePersistableFactory Factory => new(EngineFixture.Engine);

    [Theory]
    [InlineData("LevelAbilityId")]
    [InlineData("AbilityId")]
    [InlineData("EnchantmentAbilityId")]
    public void AnAbilityIdMustMatchItsStoredSlot(string member)
    {
        using AbilityOwner owner = new(null) { Holder = EngineFixture.Engine };
        AbilityData data = member switch
        {
            "LevelAbilityId" => new MultiLevelAbilityData(null) { Holder = EngineFixture.Engine, LevelAbilityId = 2 },
            "AbilityId" => new DurationAbilityData(null) { Holder = EngineFixture.Engine, AbilityId = 2 },
            "EnchantmentAbilityId" => new UnitEnchantmentAbilityData(null) { Holder = EngineFixture.Engine, EnchantmentAbilityId = 2 },
            _ => throw new InvalidOperationException(member),
        };
        owner.AddAbilityData(data);
        owner.SetAbilityCount(3);
        ObjectNode root = TreeWriter.Write(owner, Factory);
        ObjectNode stored = (ObjectNode)((SlotListNode)root.Find("AbilityData")!).Entries[0].Value;
        _ = stored.Remove(member);
        stored.Add(member, new IntegerNode(2, signed: false, value: 7));

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: owner, factory: Factory));

        Assert.Equal(Codes.Range, error.Diagnostic.Code);
        Assert.Equal($"root.AbilityData[2].{member}", error.Diagnostic.Path);
        Assert.Equal("7", error.Diagnostic.Value);
        Assert.Equal("slot 2", error.Diagnostic.Constraint);
    }

    [Fact]
    public void APlayerIndexMustMatchItsStoredSlot()
    {
        using PlayerCollection players = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(new Player(null) { Holder = EngineFixture.Engine, PlayerIndex = PlayerId.FromOriginal(1) }, slot: 0);

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: players, factory: Factory));

        Assert.Equal("root.Children[0].PlayerIndex", error.Diagnostic.Path);
        Assert.Equal("1", error.Diagnostic.Value);
        Assert.Equal("slot 0", error.Diagnostic.Constraint);
    }

    [Fact]
    public void ARaceIndexMustMatchItsStoredSlot()
    {
        using RaceList races = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(new Race(null) { Holder = EngineFixture.Engine, RaceIndex = 1 }, slot: 0);

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: races, factory: Factory));

        Assert.Equal("root.Children[0].RaceIndex", error.Diagnostic.Path);
        Assert.Equal("1", error.Diagnostic.Value);
        Assert.Equal("slot 0", error.Diagnostic.Constraint);
    }

    [Fact]
    public void ACombatPartyPositionMustMatchItsStoredSlot()
    {
        CombatPartyList parties = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(new CombatParty(null) { Holder = EngineFixture.Engine, Position = 1 }, slot: 0);

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: parties, factory: Factory));

        Assert.Equal("root.Children[0].Position", error.Diagnostic.Path);
        Assert.Equal("1", error.Diagnostic.Value);
        Assert.Equal("slot 0", error.Diagnostic.Constraint);
    }

    [Fact]
    public void AHeroInventoryHasNineSlots()
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        using Item item = new(null) { Holder = EngineFixture.Engine };
        item.SetArrayOwner(hero.Inventory, index: 8);
        ObjectNode root = TreeWriter.Write(hero, Factory);
        List<DroppedObject> dropped = [];
        using Hero loaded = new(null) { Holder = EngineFixture.Engine };

        TreeReader.Read(root, objectValue: loaded, factory: Factory, dropped: dropped);
        ObjectNode saved = TreeWriter.Write(loaded, Factory);

        Assert.Empty(dropped);
        ObjectNode inventory = (ObjectNode)saved.Find("Inventory")!;
        ObjectNode itemNode = Assert.Single(((ChildListNode)inventory.Find("Children")!).Children);
        Assert.Equal(8, itemNode.Slot);
    }

    [Fact]
    public void AnOversizedInventorySlotRefusesTheWholeFile()
    {
        using HeroInventory inventory = new(null) { Holder = EngineFixture.Engine };
        using Item item = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(item, slot: 999_999);
        List<DroppedObject> dropped = [];

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: inventory, factory: Factory, dropped: dropped));

        Assert.Empty(dropped);
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Children[999999].$slot", error.Diagnostic.Path);
        Assert.Equal("999999", error.Diagnostic.Value);
    }

    [Fact]
    public void AnOversizedRaceSlotRefusesTheWholeFile()
    {
        using RaceList races = new(null) { Holder = EngineFixture.Engine };
        using Race race = new(null) { Holder = EngineFixture.Engine, RaceIndex = 127 };
        ObjectNode root = Root(race, slot: 999_999);
        List<DroppedObject> dropped = [];

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: races, factory: Factory, dropped: dropped));

        Assert.Empty(dropped);
        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Children[999999].$slot", error.Diagnostic.Path);
        Assert.Equal("999999", error.Diagnostic.Value);
    }

    [Fact]
    public void WornItemsHaveOnlySixSlots()
    {
        using HeroItems items = new(null) { Holder = EngineFixture.Engine };
        using Item item = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(item, slot: 6);

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: items, factory: Factory));

        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Children[6].$slot", error.Diagnostic.Path);
        Assert.Equal("6", error.Diagnostic.Value);
    }

    [Fact]
    public void APlayerCollectionHasOnlyThirteenSlots()
    {
        using PlayerCollection players = new(null) { Holder = EngineFixture.Engine };
        ObjectNode root = Root(new Player(null) { Holder = EngineFixture.Engine, PlayerIndex = PlayerId.Independent }, slot: 13);

        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(root, objectValue: players, factory: Factory));

        Assert.Equal(Codes.Limit, error.Diagnostic.Code);
        Assert.Equal("root.Children[13].$slot", error.Diagnostic.Path);
        Assert.Equal("13", error.Diagnostic.Value);
    }

    private static ObjectNode Root(IPersistable value, int slot)
    {
        EnginePersistableFactory factory = Factory;
        ObjectNode body;
        if (value is Player player)
        {
            body = new ObjectNode(null, slot: null);
            body.Add("PlayerIndex", new IntegerNode(1, signed: true, value: PlayerIdExtensions.ToOriginal(player.PlayerIndex), mapping: IntegerMapping.TwosComplement));
        }
        else
        {
            body = TreeWriter.Write(value, factory);
        }
        ObjectNode child = new(factory.ClassName(value), slot);
        foreach ((string name, TreeValue member) in body.Members)
        {
            child.Add(name, member);
        }
        ObjectNode root = new(null, slot: null);
        root.Add("Children", new ChildListNode([child]));
        return root;
    }
}
