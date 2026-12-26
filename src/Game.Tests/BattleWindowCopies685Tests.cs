using System.Globalization;
using System.Text;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 685, docs/specs/deviations.md section 260: the window of a quick battle shows copies of the units from the
/// logbook. Whatever the player does in it, the map stays as it is and the window closes. Nothing fails in these battles.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class BattleWindowCopies685Tests(ITestOutputHelper output)
{
    private const int FirstItemId = 910_001;

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(Casualty.Hero, Way.Replay, false)]
    [InlineData(Casualty.Hero, Way.JumpToTheEnd, false)]
    [InlineData(Casualty.Hero, Way.JumpAround, false)]
    [InlineData(Casualty.Leader, Way.Replay, false)]
    [InlineData(Casualty.Leader, Way.JumpToTheEnd, false)]
    [InlineData(Casualty.Leader, Way.JumpAround, false)]
    [InlineData(Casualty.Unit, Way.Replay, false)]
    [InlineData(Casualty.Unit, Way.JumpToTheEnd, false)]
    [InlineData(Casualty.Unit, Way.JumpAround, false)]
    [InlineData(Casualty.Hero, Way.Replay, true)]
    [InlineData(Casualty.Leader, Way.JumpToTheEnd, true)]
    [InlineData(Casualty.Unit, Way.JumpAround, true)]
    public void AWatchedBattleLeavesTheMapAsItIs(Casualty casualty, Way way, bool isLoaded)
    {
        using OneArmyPerHex682Tests.Board board = new(isTactical: false);
        Troop victim = NewVictim(board.Map, casualty, player: PlayerId.Player2);
        board.Prepare([.. Enumerable.Range(0, count: 6).Select(_ => board.NewUnit("Red Dragon"))], defenders: [victim, board.NewUnit("Human Swordsman")]);
        output.WriteLine(board.Attack(seed: 1));
        AssertDied(board.Map, victim, casualty);
        AssertItemsOnHex(board, casualty);
        if (isLoaded)
        {
            // The logbook of a network or an e-mail game comes out of a file.
            board.SaveAndLoad();
        }

        EventLogbook book = board.Map.Players.GetPlayers(PlayerId.Player1).EventLogbook;
        CombatLogbook logbook = Enumerable.Range(0, count: book.GetCount()).Select(index => book[index]).OfType<CombatEventLog>().Last().Logbook;
        Assert.InRange(logbook.Actions.Count, low: 3, high: 1_000);
        string before = DescribeMap(board.Map);

        // The window keeps its viewer and shows the same battle again.
        CombatViewer viewer = new(board.Map);
        List<string> problems = [];
        for (int showing = 1; showing <= 2; showing++)
        {
            Try("open", action: () => viewer.Initialize(logbook));
            Try("watch", action: () => Watch(viewer, way));
            Check("while it is open");
            Try("close", action: viewer.Finalize);
            Check("after it closed");
        }

        Try("dispose", action: viewer.Dispose);
        Check("at the end");
        problems.ForEach(output.WriteLine);
        Assert.Empty(problems);
        AssertItemsOnHex(board, casualty);

        void Try(string name, Action action)
        {
            try
            {
                action();
            }
            catch (Exception error)
            {
                problems.Add($"{name} threw {error}");
            }
        }

        void Check(string when)
        {
            string after = DescribeMap(board.Map);
            if (after != before)
            {
                problems.Add($"The map changed {when}: {string.Join(", ", values: after.Split('\n').Except(before.Split('\n')))}");
            }
        }
    }

    private static void Watch(CombatViewer viewer, Way way)
    {
        switch (way)
        {
            case Way.Replay:
                viewer.Play();
                for (int step = 0; step < 100_000 && viewer.Position != viewer.EndPosition; step++)
                {
                    viewer.Update();
                }

                break;
            case Way.JumpToTheEnd:
                viewer.SetPosition(viewer.EndPosition);
                break;
            case Way.JumpAround:
                foreach (int position in new[] { viewer.EndPosition - 1, 0, viewer.EndPosition, 1, viewer.EndPosition, viewer.EndPosition / 2, 0, viewer.EndPosition })
                {
                    viewer.SetPosition(position);
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(way));
        }

        Assert.Equal(viewer.EndPosition, viewer.Position);
    }

    private static void AssertItemsOnHex(OneArmyPerHex682Tests.Board board, Casualty casualty)
    {
        ItemHexSprite? ground = board.Field(board.Target).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
        int[] itemIds = ground?.ItemsOrNull is { } items ? [.. Enumerable.Range(0, count: items.Count).Select(index => items[index].ItemId).Order()] : [];
        Assert.Equal(casualty == Casualty.Unit ? [] : [FirstItemId, FirstItemId + 1], itemIds);
    }

    internal static void AssertDied(StrategicMap map, Troop victim, Casualty casualty)
    {
        if (victim is Hero hero)
        {
            Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        }
        else
        {
            Assert.True(victim.IsRetired || victim.IsDisposed);
        }

        if (casualty == Casualty.Leader)
        {
            Assert.Contains(map.Players.OfType<Player>(), static player => player.GameOverStatus == GameOverStatus.Lost);
        }
    }

    /// <summary>A unit with one hit point that can join an army of the player. A hero has one item in the hand and one in the pack.</summary>
    internal static Troop NewVictim(StrategicMap map, Casualty casualty, PlayerId player)
    {
        if (casualty == Casualty.Unit)
        {
            Unit unit = OneArmyPerHex682Tests.NewUnit(map, name: "Human Swordsman");
            unit.SetHitPoints(1);
            return unit;
        }

        Hero hero = casualty == Casualty.Leader ? new Leader(null) { Holder = map.GetEngine(), Player = player } : new Hero(null) { Holder = map.GetEngine() };
        hero.HeroName = $"{casualty} 685";
        hero.SetHeroResourceIndex(0);
        hero.SetLevel(5);
        hero.UpdateSettings();
        hero.SetHitPoints(1);
        hero.Activate();
        Item[] items = [.. Enumerable.Range(0, count: 2).Select(index => new Item(null) { Holder = map.GetEngine(), ItemId = FirstItemId + index, Name = $"Item {index} of 685" })];
        Assert.True(hero.AutoPlaceItem(items[0]));
        items[1].SetArrayOwner(hero.Inventory, index: 0);
        return hero;
    }

    /// <summary>Every army with its units, every item on the ground, the heroes and the players.</summary>
    internal static string DescribeMap(StrategicMap map)
    {
        StringBuilder text = new();
        MapContainer container = map.MapContainer;
        for (int level = 0; level < container.LevelCount; level++)
        {
            for (int y = 0; y < container.Height; y++)
            {
                for (int x = 0; x < container.Width; x++)
                {
                    MapField field = container.GetField(x, y, level);
                    foreach (ArmyHexSprite army in field.HexSpriteList.OfType<ArmyHexSprite>().Where(army => army.Owner == field))
                    {
                        _ = text.Append(CultureInfo.InvariantCulture, handler: $"{x},{y},{level} army of {army.Army.Player}: {string.Join(' ', values: army.Army.Units.Select(static unit => $"{unit.UnitId}/{unit.GetHitPoints()}/{unit.GetExperience()}"))}\n");
                    }

                    foreach (ItemHexSprite ground in field.HexSpriteList.OfType<ItemHexSprite>().Where(ground => ground.Owner == field))
                    {
                        _ = text.Append(CultureInfo.InvariantCulture, handler: $"{x},{y},{level} items: {string.Join(' ', values: Enumerable.Range(0, count: ground.ItemsOrNull?.Count ?? 0).Select(index => ground.Items[index].ItemId))}\n");
                    }
                }
            }
        }

        foreach (Player player in map.Players.OfType<Player>())
        {
            _ = text.Append(CultureInfo.InvariantCulture, handler: $"player {player.PlayerIndex}: {player.Status} {player.GameOverStatus} heroes {string.Join(' ', values: player.Heroes.OfType<Hero>().Select(static hero => $"{hero.UnitId}/{hero.HeroStatus}"))}\n");
        }

        return text.ToString();
    }

    public enum Casualty
    {
        /// <summary>A hero with two items.</summary>
        Hero,

        /// <summary>The leader of a player, with two items.</summary>
        Leader,

        /// <summary>A unit without items.</summary>
        Unit,
    }

    public enum Way
    {
        /// <summary>The battle plays to its end.</summary>
        Replay,

        /// <summary>The player asks for the end at once.</summary>
        JumpToTheEnd,

        /// <summary>The player moves the slider forth and back.</summary>
        JumpAround,
    }
}
