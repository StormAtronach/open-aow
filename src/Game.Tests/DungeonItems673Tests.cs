using Aow.Formats;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 673. Items that lie on the field when a battle in a dungeon ends. A won battle leaves them on
/// the hex of the dungeon. A lost battle leaves them in the dungeon, and the next battle there lays them
/// out (deviations.md section 171). The battles run on the installed data.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class DungeonItems673Tests(ITestOutputHelper output)
{
    private const int FirstItemId = 900_001;

    [InstalledManifestFact(playedSave: true)]
    public void AWonTacticalBattleLeavesTheItemsOnTheHexOfTheDungeon()
    {
        bool hasItemOnField = false;
        using SiegeBattleTests.Siege siege = new();
        Item sword = NewItem(siege.Map, itemId: FirstItemId);
        Dungeon dungeon = Prepare(siege);
        Fight(siege, dungeon, attackersWin: true, beforeFirstFrame: combatMap =>
        {
            Drop(combatMap, item: sword);
            hasItemOnField = true;
        });

        Assert.True(hasItemOnField);
        AssertOnHex(dungeon, sword);
    }

    [InstalledManifestFact(playedSave: true)]
    public void ALostTacticalBattleLeavesTheItemsForTheFieldOfTheNextOne()
    {
        using SiegeBattleTests.Siege siege = new();
        Item sword = NewItem(siege.Map, itemId: FirstItemId);
        Dungeon dungeon = Prepare(siege);
        Fight(siege, dungeon, attackersWin: false, beforeFirstFrame: combatMap => Drop(combatMap, item: sword));
        Assert.Same(dungeon.Prisoners.Items, sword.Owner);
        Assert.Null(HexItems(dungeon));

        List<Item> onField = [];
        Fight(siege, dungeon, attackersWin: true, beforeFirstFrame: combatMap => onField.AddRange(FieldItems(combatMap)));
        Assert.Equal([sword], onField);
        AssertOnHex(dungeon, sword);
    }

    [InstalledManifestFact(playedSave: true)]
    public void ANextBattleLaysOutMoreItemsThanTheFieldHasPlaces()
    {
        using SiegeBattleTests.Siege siege = new();
        Item[] items = [.. Enumerable.Range(start: FirstItemId, count: 20).Select(itemId => NewItem(siege.Map, itemId: itemId))];
        Dungeon dungeon = Prepare(siege);
        foreach (Item item in items)
        {
            item.SetOwner(dungeon.Prisoners.Items);
        }

        // The seed of the map and the place choose one of two battle maps. One has places for items and the other has none.
        HashSet<int> positionCounts = [];
        for (int battleCount = 0; battleCount < 30 && positionCounts.Count < 2; battleCount++)
        {
            siege.Map.InitialRandomSeed = battleCount;
            Fight(siege, dungeon, attackersWin: false, beforeFirstFrame: combatMap =>
            {
                _ = positionCounts.Add(combatMap.UnitPositions.Positions.Count);
                Assert.Equal(items.Length, actual: FieldItems(combatMap).Count);
            });
            Assert.Equal(items.Length, actual: dungeon.Prisoners.Items.Count);
        }

        Assert.Equal([16, 24], positionCounts.Order());
        Fight(siege, dungeon, attackersWin: true, beforeFirstFrame: static _ => { });
        Assert.All(items, item => Assert.False(item.IsDisposed));
        AssertOnHex(dungeon, items);
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(true)]
    [InlineData(false)]
    public void AFastVictoryAndASearchWithoutDefendersPutTheItemsOnTheHex(bool hasDefender)
    {
        using SiegeBattleTests.Siege siege = new();
        Item sword = NewItem(siege.Map, itemId: FirstItemId);
        Dungeon dungeon = Prepare(siege);
        sword.SetOwner(dungeon.Prisoners.Items);
        Arrange(siege, dungeon, attackersWin: true, hasDefender: hasDefender, isDefenderStrong: false);
        siege.Map.SynchronizeBegin();
        Assert.True(dungeon.ExecuteSearch(CombatType.Fast));
        siege.Map.SynchronizeEnd();
        AssertOnHex(dungeon, sword);
    }

    [InstalledManifestFact(playedSave: true)]
    public void ALostFastBattleKeepsTheItemsInTheDungeon()
    {
        using SiegeBattleTests.Siege siege = new();
        Item sword = NewItem(siege.Map, itemId: FirstItemId);
        Dungeon dungeon = Prepare(siege);
        sword.SetOwner(dungeon.Prisoners.Items);
        Arrange(siege, dungeon, attackersWin: false, hasDefender: true, isDefenderStrong: true);
        siege.Map.SynchronizeBegin();
        Assert.True(dungeon.ExecuteSearch(CombatType.Fast));
        siege.Map.SynchronizeEnd();
        Assert.Same(dungeon.Prisoners.Items, sword.Owner);
        Assert.Null(HexItems(dungeon));
    }

    // The items of a hero that dies in the dungeon lie on the hex of the dungeon after a won battle, whether the hero
    // falls in the fight or Decay ends it after the battle (deviations.md sections 171 and 221).
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void TheItemsOfADeadHeroLieOnTheHexOfTheDungeonAfterAWonBattle(bool isTactical, bool fallsInTheFight)
    {
        using SiegeBattleTests.Siege siege = new();
        Item inHand = NewItem(siege.Map, itemId: FirstItemId);
        Item inPack = NewItem(siege.Map, itemId: FirstItemId + 1);
        Dungeon dungeon = Prepare(siege);
        Hero hero = TakeHero(siege.Map);
        void Join()
        {
            Assert.True(dungeon.Owner.GetArmyHexSprite()!.Army.AddUnit(hero));
            Assert.True(hero.AutoPlaceItem(inHand));
            inPack.SetArrayOwner(hero.Inventory, index: 0);
            if (!fallsInTheFight)
            {
                _ = siege.Map.GetEngine().GamePack.AbilityControl[AbilityId.Decay].Expand(hero);
            }
        }

        if (isTactical)
        {
            Fight(siege, dungeon, attackersWin: true, beforeFirstFrame: _ =>
            {
                if (fallsInTheFight)
                {
                    CombatData data = siege.Map.Combat!.CombatData;
                    Enumerable.Range(0, count: data.GetCount()).Select(data.GetObjects).OfType<CombatUnit>().Single(unit => unit.TroopOrNull == hero).DestroyObject();
                }
            }, beforeSearch: Join);
        }
        else
        {
            Arrange(siege, dungeon, attackersWin: true, hasDefender: true, isDefenderStrong: false);
            Join();
            siege.Map.SynchronizeBegin();
            Assert.True(dungeon.ExecuteSearch(CombatType.Fast));
            siege.Map.SynchronizeEnd();
        }

        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        AssertOnHex(dungeon, inHand, inPack);
    }

    // A hero of the save that waits for an offer.
    private static Hero TakeHero(StrategicMap map)
    {
        Hero hero = Enumerable.Range(0, count: map.HeroControl.GetCount()).Select(index => map.HeroControl[index]).First(static hero => hero is not Leader && hero.Owner is null && !hero.HeroStatus.Contains(HeroStatuses.Died));
        hero.UpdateSettings();
        hero.SetHitPoints((sbyte)hero.GetHits());
        return hero;
    }

    // The save of a won battle from before the rule: no prisoners are left, so nobody searches the dungeon again.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedSaveKeepsItsItemsWithinReach(bool hasPrisoner)
    {
        using InvariantFlowTests.InstalledSession session = new();
        Dungeon dungeon = FindDungeon(session.Map);
        Empty(dungeon.Prisoners);
        if (hasPrisoner)
        {
            Assert.True(dungeon.Prisoners.AddUnit(NewUnit(session.Map, isStrong: false)));
        }

        MapCoordinate location = dungeon.MapCoordinate;
        NewItem(session.Map, itemId: FirstItemId).SetOwner(dungeon.Prisoners.Items);
        // The write lands in the user directory of the session.
        string saved = Path.Combine(InstalledSave.Root, "Save", $"dungeon{FileBoundary.WriteExtension(DocumentKind.Save)}");
        session.Engine.SaveHsm(saved, progress: null, profile: GameProfile.WorldMap);
        session.Engine.LoadHsm(saved, edit: false, progress: null!, profile: GameProfile.WorldMap);
        StrategicMap opened = (StrategicMap)session.Engine.HexSpriteMap!;
        opened.Activate();

        Dungeon loaded = opened.MapContainer.GetField(location.X, location.Y, location.MapLevel).FindNoneTransparentHexSprite<Dungeon>()!;
        List<Item> onHex = HexItems(loaded) ?? [];
        Item item = Assert.Single(hasPrisoner ? ItemsOf(loaded.Prisoners.Items) : onHex);
        Assert.Equal(hasPrisoner ? 0 : 1, onHex.Count);
        Assert.Equal(hasPrisoner ? 1 : 0, loaded.Prisoners.Items.Count);
        Assert.Equal("Item 900001", item.Name);
        Assert.Same(item, opened.ItemControl.FindItem(item.ItemId));
    }

    private static Item NewItem(StrategicMap map, int itemId) => new(null) { Holder = map.GetEngine(), ItemId = itemId, Name = $"Item {itemId}" };

    // Every unit dies, as in a battle, and leaves its AI group.
    private static void Empty(Army army)
    {
        army.Kill(255);
        Assert.Empty(army.Units);
    }

    private static Dungeon FindDungeon(StrategicMap map)
    {
        for (int i = 0; i < map.StructureControl.GetCount(); i++)
        {
            if (map.StructureControl[i] is Dungeon dungeon && dungeon.Owner is MapField field && field.GetArmyHexSprite() is null)
            {
                return dungeon;
            }
        }

        throw new InvalidOperationException("The played save has no free dungeon.");
    }

    private static Dungeon Prepare(SiegeBattleTests.Siege siege)
    {
        Dungeon dungeon = FindDungeon(siege.Map);
        Assert.Null(HexItems(dungeon));
        return dungeon;
    }

    // The weak unit is a fighter still.
    private static Unit NewUnit(StrategicMap map, bool isStrong)
    {
        UnitResourceList resources = map.GetEngine().GamePack.UnitResources;
        List<Unit> candidates = [];
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources.GetUnitResource(i) is { } resource)
            {
                Unit candidate = new(null) { Holder = map.GetEngine() };
                candidate.SetUnitResource(resource);
                if (candidate.GetMoveTypes().Contains(MoveTypes.Walking) && !candidate.GetTransporter() && candidate.GetAttack() >= 3 && candidate.GetDamage() >= 2 && !candidate.GetAbilityEnabled(AbilityId.Construct))
                {
                    candidates.Add(candidate);
                }
            }
        }

        candidates.Sort((left, right) => Strength(left).CompareTo(Strength(right)));
        return candidates[isStrong ? candidates.Count - 1 : 0];

        static int Strength(Unit unit) => (unit.GetAttack() + unit.GetDamage() + unit.GetDefense()) * unit.GetHits();
    }

    // Puts one army of player 1 on the dungeon, one defender (or none) inside, and one prisoner.
    private static void Arrange(SiegeBattleTests.Siege siege, Dungeon dungeon, bool attackersWin, bool hasDefender, bool isDefenderStrong)
    {
        StrategicMap map = siege.Map;
        MapField field = dungeon.Owner;
        if (field.GetArmyHexSprite() is { } former)
        {
            former.MainRemove();
        }

        map.Players.GetPlayers(PlayerId.Player1).Status = PlayerStatus.Playing;
        Empty(dungeon.GetDefenders());
        Empty(dungeon.Prisoners);
        Assert.True(dungeon.Prisoners.AddUnit(NewUnit(map, isStrong: false)));
        if (hasDefender)
        {
            Assert.True(dungeon.GetDefenders().AddUnit(NewUnit(map, isStrong: isDefenderStrong)));
        }

        ArmyHexSprite sprite = new(null) { Holder = map.GetEngine() };
        Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
        army.SetPlayer(PlayerId.Player1);
        for (int i = 0; i < (attackersWin ? 4 : 1); i++)
        {
            Unit unit = NewUnit(map, isStrong: attackersWin);
            Assert.True(army.AddUnit(unit));
            unit.SetMovePoints(unit.Moves);
        }

        sprite.SetOwnerWithoutNotify(field);
        _ = field.AddHexSprite(sprite, hexNumber: 0);
        field.UpdateMapField();
    }

    private void Fight(SiegeBattleTests.Siege siege, Dungeon dungeon, bool attackersWin, Action<CombatMap> beforeFirstFrame, Action? beforeSearch = null)
    {
        // Both sides are strong, so the battle starts, and the losing side dies before its first turn.
        Arrange(siege, dungeon, attackersWin: true, hasDefender: true, isDefenderStrong: true);
        beforeSearch?.Invoke();
        StrategicMap map = siege.Map;
        map.SynchronizeBegin();
        Assert.True(dungeon.ExecuteSearch(CombatType.Tactical));
        Battle battle = Assert.IsType<TacticalBattle>(map.Combat);
        beforeFirstFrame(map.CombatMap ?? throw new InvalidOperationException("No battle map."));
        CombatSide losers = battle.Sides[(int)(attackersWin ? CombatSideIndex.Defender : CombatSideIndex.Attacker)];
        for (int i = losers.GetCount() - 1; i >= 0; i--)
        {
            losers.GetObjects(i).DestroyObject();
        }

        battle.CheckTerminate();
        int frames = 0;
        while (map.CombatMap is not null && frames < SiegeBattleTests.FrameLimit)
        {
            map.NewFrame();
            frames++;
        }

        map.SynchronizeEnd();
        output.WriteLine($"{battle.CombatResult} after {frames} frames");
        Assert.Null(map.CombatMap);
        Assert.Equal(attackersWin, actual: battle.CombatResult == CombatResult.Victory);
    }

    // As CombatMap.DropHeroItem does for a hero that falls in the battle.
    private static void Drop(CombatMap combatMap, Item item)
    {
        TacticalBattleItemHexSprite sprite = new(null) { Holder = combatMap.GetEngine() };
        Assert.True(combatMap.PlaceHex(sprite, 32, 29, L: 0));
        item.SetOwner(sprite.Items);
    }

    private static List<Item> FieldItems(CombatMap combatMap)
    {
        List<Item> items = [];
        MapContainer container = combatMap.MapContainer;
        for (int y = 0; y < container.Height; y++)
        {
            for (int x = 0; x < container.Width; x++)
            {
                if (container.GetField(x, y, level: 0).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId) is { } sprite)
                {
                    items.AddRange(ItemsOf(sprite.Items));
                }
            }
        }

        return items;
    }

    private static List<Item> ItemsOf(ItemList? list) => list is null ? [] : [.. Enumerable.Range(start: 0, count: list.GetCount()).Select(index => list.GetItem(index)!)];

    private static List<Item>? HexItems(Dungeon dungeon)
        => dungeon.Owner.FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId) is { } sprite ? ItemsOf(sprite.Items) : null;

    private static void AssertOnHex(Dungeon dungeon, params Item[] items)
    {
        Assert.Equal(0, dungeon.Prisoners.Items.Count);
        Assert.Equal(items.Select(static item => item.ItemId).Order(), (HexItems(dungeon) ?? []).Select(static item => item.ItemId).Order());
    }
}
