using System.Reflection;
using Aow.Engine;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Events;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 343. Version 11 stores the group status and the orders a load cannot rebuild. A load keeps
// them aside until ApplyStoredLoad. The emulation switch omits them on a save and skips a present
// member on a load. Production controls are not stored. ApplyStoredLoad lines them up with the
// structures.
[Collection("Engine")]
[EngineState]
public sealed class StoredMemberLoadTests
{
    [Fact]
    public void AnEmptyGroupStoresStatusAndOmitsUnitOrder()
    {
        using AIGroup group = new(null) { Holder = EngineFixture.Engine };
        group.Status = AIGroupStatuses.Activated | AIGroupStatuses.Done;
        ObjectNode tree = TreeWriter.Write(group, factory: Factory());
        SetNode status = Assert.IsType<SetNode>(tree.Find("Status"));
        Assert.Equal("AIGroupStatusElement", status.TypeName);
        Assert.Equal(3UL, status.Mask);
        Assert.Null(tree.Find("UnitOrder"));
        using AIGroup loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        Assert.Equal(AIGroupStatuses.None, loaded.Status);
        loaded.ApplyStoredLoad();
        Assert.Equal(AIGroupStatuses.Activated | AIGroupStatuses.Done, loaded.Status);
    }

    [Fact]
    public void UnitOrderRoundTripsTheLiveIds()
    {
        AIGroup group = new(null) { Holder = EngineFixture.Engine };
        Unit first = UnitOf(4);
        Unit second = UnitOf(9);
        Assert.True(group.AddUnit(first));
        Assert.True(group.AddUnit(second));
        group.Status = AIGroupStatuses.Activated;
        ObjectNode tree = TreeWriter.Write(group, factory: Factory());
        DefaultListNode order = Assert.IsType<DefaultListNode>(tree.Find("UnitOrder"));
        Assert.Equal([4L, 9L], order.Items);
        // A bare read does not complete the unit children. Activation puts the units back, and the
        // fixup then applies the stored order. The read leaves that order pending.
        AIGroup loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        Assert.Equal(AIGroupStatuses.None, loaded.Status);
        Assert.Empty(Ids(loaded));
        Assert.True(loaded.AddUnit(UnitOf(9)));
        Assert.True(loaded.AddUnit(UnitOf(4)));
        loaded.ApplyStoredLoad();
        Assert.Equal(AIGroupStatuses.Activated, loaded.Status);
        Assert.Equal([4, 9], Ids(loaded));
    }

    [Fact]
    public void AnUnknownIdIsSkippedAndAnOmittedUnitStaysAtTheEnd()
    {
        AIGroup group = GroupOf(1, 2, 3);
        group.Status = AIGroupStatuses.Activated;
        group.StageStoredLoad(unitOrder: [99, 3, 1], hasStatus: true, status: AIGroupStatuses.Done);
        group.ApplyStoredLoad();
        Assert.Equal([3, 1, 2], Ids(group));
        Assert.Equal(AIGroupStatuses.Done, group.Status);
    }

    [Fact]
    public void AReorderWithoutStoredStatusDoesNotAddChanged()
    {
        AIGroup group = GroupOf(1, 2);
        group.Status = AIGroupStatuses.Activated;
        group.StageStoredLoad(unitOrder: [2, 1], hasStatus: false, status: AIGroupStatuses.Changed);
        group.ApplyStoredLoad();
        Assert.Equal([2, 1], Ids(group));
        Assert.Equal(AIGroupStatuses.Activated, group.Status);
    }

    [Fact]
    public void AnEmulatingSaveOmitsTheMembersAndAnEmulatingLoadSkipsThem()
    {
        AIGroup group = GroupOf(4);
        group.Status = AIGroupStatuses.Done;
        EnginePersistableFactory emulating = Emulating();
        ObjectNode omitted = TreeWriter.Write(group, factory: emulating);
        Assert.Null(omitted.Find("Status"));
        Assert.Null(omitted.Find("UnitOrder"));
        ObjectNode stored = TreeWriter.Write(group, factory: Factory());
        AIGroup loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(stored, objectValue: loaded, factory: emulating);
        loaded.ApplyStoredLoad();
        Assert.Equal(AIGroupStatuses.None, loaded.Status);
    }

    [Fact]
    public void HeroOrderRoundTripsAndReorders()
    {
        using HeroControl control = new(null) { Holder = EngineFixture.Engine };
        Hero first = HeroOf(4);
        Hero second = HeroOf(9);
        _ = control.Heroes.AddChild(first);
        _ = control.Heroes.AddChild(second);
        ObjectNode tree = TreeWriter.Write(control, factory: Factory());
        DefaultListNode order = Assert.IsType<DefaultListNode>(tree.Find("HeroOrder"));
        Assert.Equal([4L, 9L], order.Items);
        using HeroControl loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        loaded.ApplyStoredLoad();
        Assert.Equal(4, loaded[0].UnitId);
        Assert.Equal(9, loaded[1].UnitId);
        control.StageStoredLoad(heroOrder: [9, 4]);
        control.ApplyStoredLoad();
        Assert.Equal(9, control[0].UnitId);
        Assert.Equal(4, control[1].UnitId);
    }

    [Fact]
    public void AnEmptyHeroControlOmitsHeroOrder()
    {
        using HeroControl control = new(null) { Holder = EngineFixture.Engine };
        Assert.Null(TreeWriter.Write(control, factory: Factory()).Find("HeroOrder"));
    }

    [Fact]
    public void StructureOrderRoundTripsAndReorders()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        PlayerStructure first = StructureOf(3);
        PlayerStructure second = StructureOf(8);
        _ = player.Structures.AddChild(first);
        _ = player.Structures.AddChild(second);
        ObjectNode tree = TreeWriter.Write(player, factory: Factory());
        DefaultListNode order = Assert.IsType<DefaultListNode>(tree.Find("StructureOrder"));
        Assert.Equal([3L, 8L], order.Items);
        player.StageStoredLoad(structureOrder: [8, 99, 3]);
        player.ApplyStoredLoad();
        Assert.Equal(8, player.Structures[0].StructureId);
        Assert.Equal(3, player.Structures[1].StructureId);
        _ = scope;
    }

    [Fact]
    public void AnEmptyPlayerOmitsStructureOrder()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        ObjectNode tree = TreeWriter.Write(player, factory: Factory());
        Assert.Null(tree.Find("StructureOrder"));
        Assert.Null(tree.Find("GroupOrder"));
        Assert.Empty(Assert.IsType<DefaultListNode>(tree.Find("HeroesOrder")).Items);
        Assert.Null(tree.Find("ArmyOrder"));
        _ = scope;
    }

    // Issue 343. HeroesOrder is membership. An explicit empty list is a stored empty membership.
    // Hero.Activate rebuilds an Independent hero that play never added, and the fixup drops it.
    [Fact]
    public void AnExplicitEmptyHeroListLoadsWithNoIndependentHero()
    {
        using MapScope scope = new();
        Player independent = scope.Map.Players.GetPlayers(PlayerId.Independent)
            ?? throw new InvalidOperationException("Independent is missing.");
        ObjectNode tree = TreeWriter.Write(independent, factory: Factory());
        Assert.Empty(Assert.IsType<DefaultListNode>(tree.Find("HeroesOrder")).Items);
        using Player loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        Hero hero = HeroOf(252);
        int sources = loaded.MagicControl.PowerSources.GetCount();
        _ = loaded.Heroes.AddChild(hero);
        Assert.True(loaded.MagicControl.RegisterPowerSource(hero.PowerSource));
        loaded.ApplyStoredLoad();
        Assert.Equal(0, loaded.Heroes.Count);
        Assert.Equal(sources, loaded.MagicControl.PowerSources.GetCount());
        Assert.Equal(-1, loaded.MagicControl.PowerSources.FindChildIndex(hero.PowerSource));
    }

    // A map-placed Independent hero is in the stored list. The same rebuild keeps that hero.
    [Fact]
    public void ANamedIndependentHeroStaysInTheLoadedList()
    {
        using MapScope scope = new();
        Player independent = scope.Map.Players.GetPlayers(PlayerId.Independent)
            ?? throw new InvalidOperationException("Independent is missing.");
        Hero played = HeroOf(252);
        _ = independent.Heroes.AddChild(played);
        Assert.True(independent.MagicControl.RegisterPowerSource(played.PowerSource));
        ObjectNode tree = TreeWriter.Write(independent, factory: Factory());
        Assert.Equal([252L], Assert.IsType<DefaultListNode>(tree.Find("HeroesOrder")).Items);
        using Player loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        Hero rebuilt = HeroOf(252);
        int sources = loaded.MagicControl.PowerSources.GetCount();
        _ = loaded.Heroes.AddChild(rebuilt);
        Assert.True(loaded.MagicControl.RegisterPowerSource(rebuilt.PowerSource));
        loaded.ApplyStoredLoad();
        Assert.Equal(252, loaded.Heroes[0].UnitId);
        Assert.Equal(1, loaded.Heroes.Count);
        Assert.Equal(sources + 1, loaded.MagicControl.PowerSources.GetCount());
        Assert.NotEqual(-1, loaded.MagicControl.PowerSources.FindChildIndex(rebuilt.PowerSource));
    }

    [Fact]
    public void GroupHeroAndArmyOrdersRoundTripAndReorder()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        AIGroup firstGroup = new(null) { Holder = EngineFixture.Engine, GroupId = 4 };
        AIGroup secondGroup = new(null) { Holder = EngineFixture.Engine, GroupId = 9 };
        _ = player.AIGroups.AddChild(firstGroup);
        _ = player.AIGroups.AddChild(secondGroup);
        Hero firstHero = HeroOf(3);
        Hero secondHero = HeroOf(8);
        _ = player.Heroes.AddChild(firstHero);
        _ = player.Heroes.AddChild(secondHero);
        Army firstArmy = ArmyOf(unitId: 11);
        Army secondArmy = ArmyOf(unitId: 12);
        _ = player.Armies.AddChild(firstArmy);
        _ = player.Armies.AddChild(secondArmy);
        ObjectNode tree = TreeWriter.Write(player, factory: Factory());
        Assert.Equal([4L, 9L], Assert.IsType<DefaultListNode>(tree.Find("GroupOrder")).Items);
        Assert.Equal([3L, 8L], Assert.IsType<DefaultListNode>(tree.Find("HeroesOrder")).Items);
        Assert.Equal([11L, 12L], Assert.IsType<DefaultListNode>(tree.Find("ArmyOrder")).Items);
        player.StageStoredLoad(groupOrder: [9, 4], heroesOrder: [8, 3], armyOrder: [12, 11]);
        player.ApplyStoredLoad();
        Assert.Equal(9, player.AIGroups[0].GroupId);
        Assert.Equal(4, player.AIGroups[1].GroupId);
        Assert.Equal(8, player.Heroes[0].UnitId);
        Assert.Equal(3, player.Heroes[1].UnitId);
        Assert.Equal(12, player.Armies.GetArmy(0).Units[0].UnitId);
        Assert.Equal(11, player.Armies.GetArmy(1).Units[0].UnitId);
        _ = scope;
    }

    [Fact]
    public void UnitOrderRoundTripsTheRegistrationOrder()
    {
        using UnitControl control = new(null) { Holder = EngineFixture.Engine };
        control.RegisterUnit(UnitOf(4));
        control.RegisterUnit(UnitOf(9));
        ObjectNode tree = TreeWriter.Write(control, factory: Factory());
        Assert.Equal([4L, 9L], Assert.IsType<DefaultListNode>(tree.Find("UnitOrder")).Items);
        using UnitControl loaded = new(null) { Holder = EngineFixture.Engine };
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        loaded.RegisterUnit(UnitOf(9));
        loaded.RegisterUnit(UnitOf(4));
        loaded.ApplyStoredLoad();
        Assert.Equal(4, loaded.Units[0].UnitId);
        Assert.Equal(9, loaded.Units[1].UnitId);
    }

    [Fact]
    public void AnEmptyUnitControlOmitsUnitOrder()
    {
        using UnitControl control = new(null) { Holder = EngineFixture.Engine };
        Assert.Null(TreeWriter.Write(control, factory: Factory()).Find("UnitOrder"));
    }

    [Fact]
    public void EnchantmentOrderRoundTripsAndReorders()
    {
        using MapScope scope = new();
        PlayerMagicControl control = new(null) { Holder = EngineFixture.Engine };
        Enchantment first = EnchantmentOf(4);
        Enchantment second = EnchantmentOf(9);
        _ = control.Enchantments.AddChild(first);
        _ = control.Enchantments.AddChild(second);
        ObjectNode tree = TreeWriter.Write(control, factory: Factory());
        Assert.Equal([4L, 9L], Assert.IsType<DefaultListNode>(tree.Find("EnchantmentOrder")).Items);
        control.StageStoredLoad(enchantmentOrder: [9, 4]);
        control.ApplyStoredLoad();
        Assert.Equal(9, control.Enchantments[0].EnchantmentId);
        Assert.Equal(4, control.Enchantments[1].EnchantmentId);
        _ = scope;
    }

    [Fact]
    public void ProductionControlsFollowTheStructureOrder()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        City first = new(null, holder: EngineFixture.Engine);
        City second = new(null, holder: EngineFixture.Engine);
        _ = player.Structures.AddChild(first);
        _ = player.Structures.AddChild(second);
        _ = player.ProductionControls.Add(second.Production);
        _ = player.ProductionControls.Add(first.Production);
        player.ApplyStoredLoad();
        Assert.Same(first.Production, player.ProductionControls[0]);
        Assert.Same(second.Production, player.ProductionControls[1]);
        _ = scope;
    }

    [Fact]
    public void ProductionControlListKeepsSingleMembershipAndRemovesEveryDuplicate()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        City city = new(null, holder: EngineFixture.Engine);
        using (EmulatedOriginalBugs emulation = new(isOn: false))
        {
            Assert.Equal(0, player.ProductionControls.Add(city.Production));
            Assert.Equal(0, player.ProductionControls.Add(city.Production));
            Assert.Equal(1, player.ProductionControls.Count);
        }

        using (EmulatedOriginalBugs emulation = new(isOn: true))
        {
            Assert.Equal(1, player.ProductionControls.Add(city.Production));
            Assert.Equal(2, player.ProductionControls.Count);
            Assert.Equal(0, player.ProductionControls.Remove(city.Production));
            Assert.Equal(1, player.ProductionControls.Count);
        }

        using (EmulatedOriginalBugs emulation = new(isOn: false))
        {
            Assert.Equal(0, player.ProductionControls.Remove(city.Production));
            Assert.Equal(0, player.ProductionControls.Count);
        }

        _ = scope;
    }

    [Fact]
    public void ArmyIndependentRelationRoundTripsTheStoredValue()
    {
        Army army = ArmyOf(84);
        typeof(Army).GetField("<IndependentRelation>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(army, value: 6);
        ObjectNode tree = TreeWriter.Write(army, factory: Factory());
        Assert.Equal(6, Assert.IsType<IntegerNode>(tree.Find("IndependentRelation")).Value);
        Army loaded = ArmyOf(84);
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        loaded.ApplyStoredLoad();
        Assert.Equal(6, loaded.IndependentRelation);
        Assert.Equal(6, army.Copy<Army>(EngineFixture.Engine).IndependentRelation);
        Army assigned = ArmyOf(84);
        assigned.Assign(army, engine: EngineFixture.Engine);
        Assert.Equal(6, assigned.IndependentRelation);
        Assert.Null(TreeWriter.Write(ArmyOf(84), factory: Factory()).Find("IndependentRelation"));
        ObjectNode emulated = TreeWriter.Write(army, factory: Emulating());
        Assert.Null(emulated.Find("IndependentRelation"));
        Army skipped = ArmyOf(84);
        TreeReader.Read(tree, objectValue: skipped, factory: Emulating());
        skipped.ApplyStoredLoad();
        Assert.Equal(-1, skipped.IndependentRelation);
    }

    // Issue 670. The triggers are absent when the log opens on all three, as in a document written
    // before the member.
    [Fact]
    public void ArmyInfoLogTriggersRoundTripTheStoredValue()
    {
        const ExecuteTriggers All = ExecuteTriggers.Event | ExecuteTriggers.User | ExecuteTriggers.NewTurn;
        ArmyInfoEventLog log = new(null, holder: EngineFixture.Engine) { Triggers = ExecuteTriggers.User };
        ObjectNode tree = TreeWriter.Write(log, factory: Factory());
        SetNode stored = Assert.IsType<SetNode>(tree.Find("Triggers"));
        Assert.Equal("ExecuteTrigger", stored.TypeName);
        Assert.Equal(2UL, stored.Mask);
        ArmyInfoEventLog loaded = new(null, holder: EngineFixture.Engine);
        TreeReader.Read(tree, objectValue: loaded, factory: Factory());
        Assert.Equal(ExecuteTriggers.User, loaded.Triggers);
        ArmyInfoEventLog copy = log.Copy<ArmyInfoEventLog>(EngineFixture.Engine);
        Assert.Equal(ExecuteTriggers.User, copy.Triggers);

        ArmyInfoEventLog plain = new(null, holder: EngineFixture.Engine);
        ObjectNode plainTree = TreeWriter.Write(plain, factory: Factory());
        Assert.Null(plainTree.Find("Triggers"));
        TreeReader.Read(plainTree, objectValue: loaded, factory: Factory());
        Assert.Equal(All, loaded.Triggers);

        Assert.Null(TreeWriter.Write(log, factory: Emulating()).Find("Triggers"));
        TreeReader.Read(tree, objectValue: copy, factory: Emulating());
        Assert.Equal(All, copy.Triggers);
    }

    [Fact]
    public void ArmyAssignmentUsesTheDefaultWhenTheRelationIsAbsent()
    {
        Army source = ArmyOf(84);
        Army assigned = ArmyOf(84);
        typeof(Army).GetField("<IndependentRelation>k__BackingField", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(assigned, value: 6);

        assigned.Assign(source, engine: EngineFixture.Engine);

        Assert.Equal(-1, assigned.IndependentRelation);
    }

    [Fact]
    public void AnEmulatingPlayerSaveOmitsTheNewOrders()
    {
        using MapScope scope = new();
        Player player = new(null) { Holder = EngineFixture.Engine };
        _ = player.AIGroups.AddChild(new AIGroup(null) { Holder = EngineFixture.Engine, GroupId = 4 });
        ObjectNode tree = TreeWriter.Write(player, factory: Emulating());
        Assert.Null(tree.Find("GroupOrder"));
        Assert.Null(tree.Find("HeroesOrder"));
        Assert.Null(tree.Find("ArmyOrder"));
        Assert.Null(tree.Find("StructureOrder"));
        _ = scope;
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previous.Dispose();
        }
    }

    private static EnginePersistableFactory Factory() => new(EngineFixture.Engine);

    private static EnginePersistableFactory Emulating() => new(EngineFixture.Engine) { EmulateOriginalBugs = true };

    private static Unit UnitOf(int id) => new(null) { Holder = EngineFixture.Engine, UnitId = id };

    private static Hero HeroOf(int id) => new(null) { Holder = EngineFixture.Engine, UnitId = id };

    private static PlayerStructure StructureOf(int id) => new(null) { Holder = EngineFixture.Engine, StructureId = id };

    private static Army ArmyOf(int unitId)
    {
        Army army = new(null) { Holder = EngineFixture.Engine };
        _ = army.AddChild(UnitOf(unitId));
        return army;
    }

    private static Enchantment EnchantmentOf(int id) => new(null) { Holder = EngineFixture.Engine, EnchantmentId = id };

    private static AIGroup GroupOf(params int[] ids)
    {
        AIGroup group = new(null) { Holder = EngineFixture.Engine };
        foreach (int id in ids)
        {
            Assert.True(group.AddUnit(UnitOf(id)));
        }

        return group;
    }

    private static int[] Ids(AIGroup group)
    {
        int[] ids = new int[group.Units.Count];
        for (int index = 0; index < ids.Length; index++)
        {
            ids[index] = group.Units[index].UnitId;
        }

        return ids;
    }
}
