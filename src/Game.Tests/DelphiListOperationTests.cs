using Aow.Engine.Collections;
using Aow.Game.AI;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// The weighted pick and the Delphi quicksort that replace DoubleItemList.
[Collection("Engine")]
public sealed class DelphiListOperationTests
{
    [Fact]
    public void AnEmptyWeightedListReturnsMinusOneWithoutDrawing()
    {
        int seed = DelphiRandom.RandSeed;
        try
        {
            List<int> empty = [];
            Assert.Equal(-1, actual: empty.PickWeightedIndex(weight: value => value, bonus: 0));
            Assert.Equal(seed, actual: DelphiRandom.RandSeed);
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
        }
    }

    [Fact]
    public void WalkBDrawsTheSecondPositiveWeight()
    {
        int seed = DelphiRandom.RandSeed;
        try
        {
            // Seed 123_456_789 draws 1 from a total of 2. Walk B of weights 1, 0, 1 returns index 2.
            // One step of the generator is the only draw on this path.
            DelphiRandom.RandSeed = 123_456_789;
            List<int> weights = [1, 0, 1];
            Assert.Equal(2, actual: weights.PickWeightedIndex(weight: value => value, bonus: 0));
            Assert.Equal(unchecked((123_456_789 * 0x0808_8405) + 1), actual: DelphiRandom.RandSeed);
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
        }
    }

    [Fact]
    public void ABonusLiftsANonPositiveWeight()
    {
        int seed = DelphiRandom.RandSeed;
        try
        {
            DelphiRandom.RandSeed = 123_456_789;
            List<int> weights = [-1, 0];
            Assert.Equal(1, actual: weights.PickWeightedIndex(weight: value => value, bonus: 1));
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
        }
    }

    [Fact]
    public void ThePositiveTotalIsACheckedSum()
    {
        int seed = DelphiRandom.RandSeed;
        try
        {
            List<int> weights = [int.MaxValue, 1];
            _ = Assert.Throws<OverflowException>(() => weights.PickWeightedIndex(weight: value => value, bonus: 0));
            Assert.Equal(seed, actual: DelphiRandom.RandSeed);
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
        }
    }

    [Fact]
    public void ANonEmptyListWithNoPositiveWeightThrows()
    {
        int seed = DelphiRandom.RandSeed;
        try
        {
            List<int> weights = [0, -2, 0];
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(
                () => weights.PickWeightedIndex(weight: value => value, bonus: 0));
            Assert.Equal("A non-empty weighted list has no positive weight.", actual: error.Message);
            Assert.Equal(seed, actual: DelphiRandom.RandSeed);
        }
        finally
        {
            DelphiRandom.RandSeed = seed;
        }
    }

    [Fact]
    public void SortDelphiDescendingKeepsTheFrozenPermutation()
    {
        List<(int Payload, int Key)> items = [(0, 5), (1, 1), (2, 5), (3, 3), (4, 5), (5, 2)];
        items.SortDelphiDescending(key: item => item.Key);
        Assert.Equal([2, 4, 0, 3, 5, 1], actual: items.Select(item => item.Payload));
    }

    [Fact]
    public void SortDelphiAscendingKeepsTheFrozenPermutation()
    {
        List<(int Payload, int Key)> items = [(0, 5), (1, 1), (2, 5), (3, 3), (4, 5), (5, 2)];
        items.SortDelphiAscending(key: item => item.Key);
        Assert.Equal([1, 5, 3, 4, 0, 2], actual: items.Select(item => item.Payload));
    }

    [Fact]
    public void AOneItemSortRunsTheQuicksort()
    {
        int calls = 0;
        List<int> items = [7];
        items.SortDelphi((left, right) =>
        {
            calls++;
            return left.CompareTo(right);
        });
        Assert.Equal([7], actual: items);
        Assert.Equal(2, actual: calls);
    }

    [Fact]
    public void AnAllEqualSortKeepsTheEqualSwapPermutation()
    {
        List<(int Payload, int Key)> items = [(0, 7), (1, 7), (2, 7), (3, 7), (4, 7), (5, 7)];
        items.SortDelphiDescending(key: item => item.Key);
        Assert.Equal([3, 4, 5, 0, 1, 2], actual: items.Select(item => item.Payload));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrappedSortExtremeKeysFollowTheSwitch(bool emulateOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        List<(int Payload, int Key)> ascending = [(0, int.MaxValue), (1, int.MinValue)];
        ascending.SortDelphiAscending(key: item => item.Key);
        Assert.Equal(emulateOriginalBugs ? [0, 1] : [1, 0], actual: ascending.Select(item => item.Payload));

        List<(int Payload, int Key)> descending = [(0, int.MaxValue), (1, int.MinValue)];
        descending.SortDelphiDescending(key: item => item.Key);
        Assert.Equal(emulateOriginalBugs ? [1, 0] : [0, 1], actual: descending.Select(item => item.Payload));
    }

    // Map day 0 and declare-war days 2147483619 and 2147483618 wrap to priorities int.MaxValue and
    // int.MinValue. The seated player stays at 999. Wrapped descending order puts player 3 in peace.
    // CompareTo puts player 2 in peace.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WrappedSortDeclareWarDaysSplitPeaceAndWar(bool emulateOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        IDisposable restore = EngineFixture.UseMap(map);
        AIPlayerControl? control = null;
        try
        {
            while (map.Races.Count < 12)
            {
                Race race = new(map.Races);
                race.SetRace(map.Races.Count - 1);
            }

            map.Players.SetNumberOfPlayers(3);
            Player seated = map.Players.GetPlayers(1) ?? throw new InvalidOperationException("The seated player is missing.");
            Player playerA = map.Players.GetPlayers(2) ?? throw new InvalidOperationException("Player 2 is missing.");
            Player playerB = map.Players.GetPlayers(3) ?? throw new InvalidOperationException("Player 3 is missing.");
            seated.Status = PlayerStatus.Playing;
            playerA.Status = PlayerStatus.Playing;
            playerB.Status = PlayerStatus.Playing;
            playerA.PlayerRace = 11;
            playerB.PlayerRace = 11;
            DiplomaticActionList actions = seated.DiplomaticActionsOrNull ?? throw new InvalidOperationException("The action list is missing.");
            _ = new DiplomaticAction(actions)
            {
                Holder = EngineFixture.Engine,
                Source = PlayerId.FromInt32(2),
                Target = seated.PlayerIndex,
                Day = 2_147_483_619,
                Reaction = DiplomaticActionReaction.None,
                Proposal = new DeclareWar(),
            };
            _ = new DiplomaticAction(actions)
            {
                Holder = EngineFixture.Engine,
                Source = PlayerId.FromInt32(3),
                Target = seated.PlayerIndex,
                Day = 2_147_483_618,
                Reaction = DiplomaticActionReaction.None,
                Proposal = new DeclareWar(),
            };

            control = new AIPlayerControl(null) { Holder = EngineFixture.Engine, Player = seated };
            List<byte> peace = [];
            List<byte> war = [];
            control.ListIdealPeaceWarPlayers(peace, war: war);
            byte[] expectedPeace = emulateOriginalBugs ? [3] : [2, 1];
            byte[] expectedWar = emulateOriginalBugs ? [1, 2] : [3];
            Assert.Equal(expectedPeace, actual: peace);
            Assert.Equal(expectedWar, actual: war);
        }
        finally
        {
            control?.Dispose();
            map.Dispose();
            restore.Dispose();
        }
    }

    [Fact]
    public void AnEmptySortDoesNotCallTheComparison()
    {
        List<int> empty = [];
        empty.SortDelphi((left, right) => throw new InvalidOperationException("sorted an empty list"));
        Assert.Empty(empty);
    }
}

// Remember keeps each player's page. The emulation switch drops higher pages, as the original count did.
[Collection("Engine")]
public sealed class PlayerSpellPageTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANeverStoredPlayerRecallsTheGlobalPage(bool emulateOriginalBugs)
    {
        using EmulatedOriginalBugs emulation = new(emulateOriginalBugs);
        PlayerSpellPages pages = new();
        PlayerSpellPages.PlayerSpellPage page = pages.Recall(3);
        Assert.Equal(SpellType.Global, actual: page.SpellType);
        Assert.Equal(0, actual: page.Page);
    }

    [Fact]
    public void RememberKeepsAHigherPlayersPage()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        PlayerSpellPages pages = new();
        pages.Remember(0, spellType: SpellType.Combat, page: 2);
        pages.Remember(2, spellType: SpellType.Unit, page: 4);
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Combat, Page: 2), actual: pages.Recall(0));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 0), actual: pages.Recall(1));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Unit, Page: 4), actual: pages.Recall(2));
        pages.Remember(0, spellType: SpellType.Global, page: 1);
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 1), actual: pages.Recall(0));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Unit, Page: 4), actual: pages.Recall(2));
    }

    [Fact]
    public void EmulationForgetsHigherPagesWhenALowerPlayerIsStored()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        PlayerSpellPages pages = new();
        pages.Remember(2, spellType: SpellType.Unit, page: 4);
        pages.Remember(0, spellType: SpellType.Combat, page: 1);
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Combat, Page: 1), actual: pages.Recall(0));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 0), actual: pages.Recall(1));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 0), actual: pages.Recall(2));
    }

    [Fact]
    public void EmulationRefillsAForgottenPage()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);
        PlayerSpellPages pages = new();
        pages.Remember(2, spellType: SpellType.Unit, page: 4);
        pages.Remember(0, spellType: SpellType.Combat, page: 1);
        pages.Remember(2, spellType: SpellType.Global, page: 7);
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Combat, Page: 1), actual: pages.Recall(0));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 0), actual: pages.Recall(1));
        Assert.Equal(new PlayerSpellPages.PlayerSpellPage(SpellType.Global, Page: 7), actual: pages.Recall(2));
    }
}
