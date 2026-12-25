using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// Issue 334: an item ends at one explicit Dispose. IsSpawned is the free-pool test generation
// used to read as a reference count of 1, flipped. Use after the end throws.
[Collection("Engine")]
[EngineState]
public sealed class ItemLifetimeTests
{
    [Fact]
    public void RegistryOnlyItemIsNotSpawnedAndEndsWithTheRegistry()
    {
        using MapScope scope = new();
        Item item = NewItem(ItemType.Ring, name: "Pool ring");
        scope.Items.RegisterItem(item);

        Assert.False(item.IsSpawned);
        Assert.True(item.Status.Contains(ItemStatuses.Registered));
        Assert.Same(item, scope.Items.GenerateItem(ItemTypes.Ring, minValue: 0, maxValue: 100));

        scope.Items.Dispose();

        Assert.False(item.Status.Contains(ItemStatuses.Registered));
        AssertEnded(item);
    }

    [Fact]
    public void RegisterItemReplacesAnEqualRegistryOnlyItemAndKeepsASpawnedOne()
    {
        using MapScope scope = new();
        ItemControl control = scope.Items;
        Item pool = NewItem(ItemType.Ring, name: "Twin");
        pool.ItemId = 40;
        control.RegisterItem(pool);
        Item replacement = NewItem(ItemType.Ring, name: "Twin");
        replacement.ItemId = 40;

        Assert.True(pool.Compare(replacement, engine: EngineFixture.Engine));
        control.RegisterItem(replacement);

        AssertEnded(pool);
        Assert.False(replacement.IsSpawned);
        Assert.True(replacement.Status.Contains(ItemStatuses.Registered));
        Assert.Same(replacement, control.FindItem(40));

        ItemList bag = new(null) { Holder = EngineFixture.Engine };
        Item worn = NewItem(ItemType.Ring, name: "Held");
        worn.ItemId = 41;
        worn.SetOwner(bag);
        control.RegisterItem(worn);
        Item incoming = NewItem(ItemType.Ring, name: "Held");
        incoming.ItemId = 41;
        Assert.True(worn.Compare(incoming, engine: EngineFixture.Engine));

        control.RegisterItem(incoming);

        Assert.True(worn.IsSpawned);
        Assert.False(worn.IsDisposed);
        Assert.Same(worn, control.FindItem(41));
        Assert.False(incoming.IsDisposed);
        Assert.NotEqual(41, incoming.ItemId);
        bag.Dispose();
    }

    [Fact]
    public void MapBagItemIsSpawnedAndReturnsToThePoolWhenTheBagLetsGo()
    {
        using MapScope scope = new();
        ItemControl control = scope.Items;
        Item item = NewItem(ItemType.Head, name: "Bag helm");
        control.RegisterItem(item);
        ItemHSList bag = new(null) { Holder = EngineFixture.Engine };
        item.SetOwner(bag);

        Assert.True(item.IsSpawned);
        Assert.Null(control.GenerateItem(ItemTypes.Head, minValue: 0, maxValue: 100));

        bag.Clear();

        Assert.False(item.IsDisposed);
        Assert.False(item.IsSpawned);
        Assert.Null(item.Owner);
        Assert.Same(item, control.GenerateItem(ItemTypes.Head, minValue: 0, maxValue: 100));
        control.Dispose();
        AssertEnded(item);
        bag.Dispose();
    }

    [Fact]
    public void HeroWornSlotAndInventoryAreSpawnedUntilTheHolderLetsGo()
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        Item helm = NewItem(ItemType.Head, name: "Helm");
        Assert.True(hero.AutoPlaceItem(helm));
        Assert.Same(hero.HeroItems, helm.Owner);
        Assert.True(helm.IsSpawned);
        helm.DisposeIfUnheld();
        Assert.False(helm.IsDisposed);

        Item scroll = NewItem(ItemType.Scroll, name: "Page");
        scroll.SetArrayOwner(hero.Inventory, index: 0);
        Assert.Same(hero.Inventory, scroll.Owner);
        Assert.True(scroll.IsSpawned);
        scroll.DisposeIfUnheld();
        Assert.False(scroll.IsDisposed);

        hero.HeroItems.Clear();
        hero.Inventory.Clear();
        AssertEnded(helm);
        AssertEnded(scroll);
    }

    [Fact]
    public void ExplorationSiteMaskNeverDrawsAPooledScroll()
    {
        using MapScope scope = new();
        Item scroll = NewItem(ItemType.Scroll, name: "Pooled scroll");
        Item ring = NewItem(ItemType.Ring, name: "Pooled ring");
        scope.Items.RegisterItem(scroll);
        scope.Items.RegisterItem(ring);
        FieldInfo maskField = typeof(ItemExplorationSite).GetField(name: "s_itAll", bindingAttr: BindingFlags.NonPublic | BindingFlags.Static)!;
        ItemTypes mask = (ItemTypes)maskField.GetValue(null)!;

        Assert.False(mask.HasFlag(ItemTypes.Scroll));
        Assert.Same(ring, scope.Items.GenerateItem(mask, minValue: 0, maxValue: 65_535));
        Assert.False(scroll.IsSpawned);
    }

    [Fact]
    public void EachHolderKindSetsIsSpawnedAndAnUnregisteredItemEndsWithTheHolder()
    {
        AssertHolderEnds(new ItemList(null) { Holder = EngineFixture.Engine });
        AssertHolderEnds(new ItemHSList(null) { Holder = EngineFixture.Engine });
        AssertHolderEnds(new HeroItems(null) { Holder = EngineFixture.Engine });
        AssertHolderEnds(new HeroInventory(null) { Holder = EngineFixture.Engine });
        AssertHolderEnds(new ItemLibrary(null) { Holder = EngineFixture.Engine });
        AssertHolderEnds(new ExplorationSiteItemList(null) { Holder = EngineFixture.Engine });
    }

    [Fact]
    public void LibraryTemplateIsSpawnedAndEndsWhenTheLibraryClears()
    {
        using ItemLibrary library = new(null) { Holder = EngineFixture.Engine, Name = "Test library" };
        Item template = library.CreateItem();

        Assert.True(template.IsSpawned);
        Assert.Same(library, template.Owner);
        Assert.False(template.Status.Contains(ItemStatuses.Registered));
        template.DisposeIfUnheld();
        Assert.False(template.IsDisposed);

        library.Clear();

        AssertEnded(template);
    }

    [Fact]
    public void FailedAutoPlaceCopyEndsOnceAndAPlacedCopyStaysUntilItsHolderLetsGo()
    {
        using Hero hero = new(null) { Holder = EngineFixture.Engine };
        Item rejected = NewItem(ItemType.Scroll, name: "Extra");
        Assert.False(hero.AutoPlaceItem(rejected));
        Assert.False(rejected.IsSpawned);
        Assert.Null(rejected.Owner);
        rejected.DisposeIfUnheld();
        AssertEnded(rejected);

        Item placed = NewItem(ItemType.Head, name: "Kept");
        Assert.True(hero.AutoPlaceItem(placed));
        Assert.True(placed.IsSpawned);
        placed.DisposeIfUnheld();
        Assert.False(placed.IsDisposed);
        hero.HeroItems.Clear();
        AssertEnded(placed);
    }

    [Fact]
    public void RetrieveCopyStaysOnTheTransferListUntilThatListClears()
    {
        using CampaignTransferSettings transfer = new(null) { Holder = EngineFixture.Engine };
        Item source = NewItem(ItemType.Ring, name: "Signet");
        Item copy = source.Copy<Item>(EngineFixture.Engine);
        copy.SetOwner(transfer.Items);
        copy.ItemId = 9;
        copy.DisposeIfUnheld();

        Assert.True(copy.IsSpawned);
        Assert.Same(transfer.Items, copy.Owner);
        Assert.False(copy.IsDisposed);

        transfer.Items.Clear();

        AssertEnded(copy);
    }

    [Fact]
    public void MissingLibrarySourceEndsAnOwnerlessItemOnce()
    {
        Item item = NewItem(ItemType.Use, name: "Lost");
        item.LibraryId = 1_000_000;
        item.LibraryName = "no-such-library";

        item.UpdateFromLibrary();

        AssertEnded(item);
        _ = Assert.Throws<ObjectDisposedException>(item.UpdateFromLibrary);
    }

    [Fact]
    public void ScrollExecuteUseEndsTheHeldItemOnce()
    {
        using MapScope scope = new();
        scope.Map.SeatedPlayer = PlayerId.Player2;
        using Hero hero = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Item scroll = NewItem(ItemType.Scroll, name: "Research");
        scroll.SetArrayOwner(hero.Inventory, index: 0);
        MemberNames.Field(typeof(Item), name: "_spellId")!.SetValue(obj: scroll, value: SpellId.FromInt32(1));

        Assert.True(scroll.ExecuteUse(hero));

        Assert.Null(hero.Inventory.Items.GetItem(0));
        AssertEnded(scroll);
    }

    [Fact]
    public void RawSlotClearEndsAnOwnerlessUnregisteredItem()
    {
        using ItemList list = new(null) { Holder = EngineFixture.Engine };
        Item item = NewItem(ItemType.Defense, name: "Loose");
        _ = list.AddChild(item);

        Assert.Null(item.Owner);
        Assert.False(item.IsSpawned);

        list.Clear();

        AssertEnded(item);
    }

    [Fact]
    public void AddRefAndReleaseThrowNotSupported()
    {
        Item item = NewItem(ItemType.Ring, name: "Counted");
        _ = Assert.Throws<NotSupportedException>(() => item.AddRef());
        _ = Assert.Throws<NotSupportedException>(() => item.Release());
        item.Dispose();
    }

    [Fact]
    public void ExecuteSelectionMissingLibraryLeftoverEndsAndCreatesNoBag()
    {
        using MapScope scope = new();
        MapLevel level = AttachGrassField(scope.Map);
        using Leader leader = new(null) { Holder = EngineFixture.Engine };
        using Army army = new(null) { Holder = EngineFixture.Engine };
        leader.SetOwner(army);
        army.Location = new MapCoordinate(0, 0, 0);
        army.Status = ArmyStatuses.Activated;
        Player player = scope.Map.Players.GetPlayers(2) ?? throw new InvalidOperationException("The map has no player 2.");
        player.Leader = leader;
        scope.Items.Activate();
        Assert.Equal(0, scope.Map.Day);

        using CampaignTransferSettings transfer = new(null) { Holder = EngineFixture.Engine };
        Item source = NewItem(ItemType.Ring, name: "Lost ring");
        source.LibraryId = 1_000_000;
        source.LibraryName = "no-such-library";
        source.SetOwner(transfer.Items);
        transfer.SelectedItems.Add(0);

        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredCampaign = !EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredCampaign)
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }

        EngineFixture.Engine.NewCampaign(campaignClass.ClassId);
        try
        {
            transfer.ExecuteSelection();
        }
        finally
        {
            EngineFixture.Engine.CloseCampaign();
            if (registeredCampaign)
            {
                EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            }
        }

        Assert.Equal(1, SynchronizeDepth(scope.Map));
        Assert.Equal(0, scope.Items.GetCount());
        Assert.Null(level.GetField(0, 0).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId));
        Assert.False(source.IsDisposed);
        Assert.Same(transfer.Items, source.Owner);
    }

    [Fact]
    public void LoadEndsLooseAndUnregisteredChildrenAndKeepsTheLoadedItem()
    {
        Item kept = NewItem(ItemType.Ring, name: "Kept");
        using ItemList source = new(null) { Holder = EngineFixture.Engine };
        kept.SetOwner(source);
        byte[] image = EngineFixture.Engine.WriteObjectImage(source, progress: null, classTable: "game");

        using ItemList destination = new(null) { Holder = EngineFixture.Engine };
        Item loose = NewItem(ItemType.Head, name: "Loose");
        _ = destination.AddChild(loose);
        Item held = NewItem(ItemType.Torso, name: "Held");
        held.SetOwner(destination);

        EngineFixture.Engine.ReadObjectImage(image, objectValue: destination, progress: null, classTable: "game");

        AssertEnded(loose);
        AssertEnded(held);
        Assert.Equal(1, destination.Count);
        Item loaded = destination.GetItem(0)!;
        Assert.False(loaded.IsDisposed);
        Assert.Same(destination, loaded.Owner);
        Assert.Equal("Kept", loaded.Name);
    }

    [Fact]
    public void GenerateItemsEndsAnUnregisteredBagItemAndPlacesAPoolItem()
    {
        using MapScope scope = new();
        Item pool = NewItem(ItemType.Ring, name: "Pool ring");
        scope.Items.RegisterItem(pool);
        using ItemHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        MemberNames.Field(typeof(ItemHexSprite), name: "_generateMode")!.SetValue(obj: sprite, value: ItemHexSpriteGenerateMode.Low);
        Item authored = NewItem(ItemType.Head, name: "Authored");
        authored.SetOwner(sprite.Items);

        sprite.GenerateItems();

        AssertEnded(authored);
        Assert.False(pool.IsDisposed);
        Assert.True(pool.IsSpawned);
        Assert.Same(sprite.Items, pool.Owner);
        Assert.Equal(1, sprite.Items!.Count);
    }

    private static int SynchronizeDepth(StrategicMap map)
        => (int)MemberNames.Field(typeof(StrategicMap), name: "_synchronizeCount")!.GetValue(obj: map)!;

    private static MapLevel AttachGrassField(StrategicMap map)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(1, 1);
        container.Width = 1;
        container.Height = 1;
        container.LevelCount = 1;
        map.MapContainer = container;
        level.GetField(0, 0).SetTerrain(TerrainType.Grass);
        return level;
    }

    private static void AssertHolderEnds(CustomNode holder)
    {
        Item item = NewItem(ItemType.Torso, name: holder.GetType().Name);
        item.SetOwner(holder);
        Assert.True(item.IsSpawned);
        Assert.Same(holder, item.Owner);
        holder.Clear();
        AssertEnded(item);
        holder.Dispose();
    }

    private static void AssertEnded(Item item)
    {
        Assert.True(item.IsDisposed);
        Assert.Null(item.Owner);
        ItemList sink = new(null) { Holder = EngineFixture.Engine };
        _ = Assert.Throws<ObjectDisposedException>(() => item.SetOwner(sink));
        item.Dispose();
        Assert.True(item.IsDisposed);
        sink.Dispose();
    }

    private static Item NewItem(ItemType itemType, string name)
        => new(null) { Holder = EngineFixture.Engine, ItemType = itemType, Name = name };

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
            Map.SynchronizeBegin();
        }

        public StrategicMap Map { get; }

        public ItemControl Items => Map.ItemControl ?? throw new InvalidOperationException("The map has no item registry.");

        public void Dispose()
        {
            Map.SynchronizeEnd();
            Map.Dispose();
            _previous.Dispose();
        }
    }
}
