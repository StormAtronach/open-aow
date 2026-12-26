using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 682, point 2. A hero that dies at the end of a battle has no place on any map, and its items lie on
/// the hex of the battle (deviations.md section 221). The battles run on the installed data.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class HeroItems682Tests(ITestOutputHelper output)
{
    private const int FirstItemId = 900_001;

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AHeroThatDecaysAfterTheBattleLeavesItsItemsOnTheHexOfTheBattle(bool isTactical, bool emulatesOriginalBugs)
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical);
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Hero hero = board.TakeHero();
        Item[] items = GiveItems(board, hero: hero);
        board.Prepare([hero, board.NewUnit("Red Dragon"), board.NewUnit("Red Dragon")], defenders: [board.NewUnit("Human Swordsman")]);
        _ = board.Map.GetEngine().GamePack.AbilityControl[AbilityId.Decay].Expand(hero);
        output.WriteLine(board.Attack(seed: 1));
        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        AssertOnHex(board, items: emulatesOriginalBugs ? [] : items);
    }

    // The passengers of a ship have no place on the battlefield. The fast battle knows their hex.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AHeroBelowDeckOfALostShipLeavesItsItemsOnTheHexOfTheBattle(bool isTactical)
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical, ground: TerrainType.Water);
        Hero hero = board.TakeHero();
        Item[] items = GiveItems(board, hero: hero);
        Unit ship = board.NewUnit(static unit => unit.GetTransporter() && !unit.GetAbilityEnabled(AbilityId.Flying));
        ship.SetHitPoints(1);
        board.Prepare([ship, hero], defenders: [.. Enumerable.Range(0, count: 4).Select(_ => board.NewUnit("Red Dragon"))]);
        output.WriteLine(board.Attack(seed: 1));
        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        AssertOnHex(board, items: items);
    }

    // The battle of an exploration site returns the items of its field to the site.
    [InstalledManifestFact(playedSave: true)]
    public void AnItemThatIsLeftInTheBattleOfASiteGoesToTheSite()
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical: false);
        Item[] items = GiveItems(board, hero: board.TakeHero());
        ItemList site = new(null) { Holder = board.Map.GetEngine() };
        Battle battle = board.Map.CreateCombat(FastBattle.ClassId);
        battle.ExplorationSite = 1;
        battle.Items = site;
        battle.LeaveItem(items[0]);
        Assert.Same(site, items[0].Owner);
        board.Map.DestroyCombat();
    }

    // One item in the hand and one in the pack.
    private static Item[] GiveItems(OneArmyPerHex682Tests.Board board, Hero hero)
    {
        Item[] items = [.. Enumerable.Range(0, count: 2).Select(index => new Item(null) { Holder = board.Map.GetEngine(), ItemId = FirstItemId + index, Name = $"Carried {index}" })];
        Assert.True(hero.AutoPlaceItem(items[0]));
        items[1].SetArrayOwner(hero.Inventory, index: 0);
        return items;
    }

    private static void AssertOnHex(OneArmyPerHex682Tests.Board board, Item[] items)
    {
        ItemHexSprite? ground = board.Field(board.Target).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
        List<Item> onHex = [.. Enumerable.Range(0, count: ground?.ItemsOrNull?.GetCount() ?? 0).Select(index => ground!.Items.GetItem(index)!)];
        Assert.Equal(items, onHex.OrderBy(static item => item.ItemId));
    }
}
