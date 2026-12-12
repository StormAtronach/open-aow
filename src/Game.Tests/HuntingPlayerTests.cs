using Aow.Game.AI.Groups;
using Aow.Game.Session;
using Aow.Game.Units;

namespace Aow.Game.Tests;

/// <summary>
/// A hunt group hunts a player when any live target belongs to that player (issue 507). The
/// original overwrites its result on every target, so index 0 alone decides.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class HuntingPlayerTests
{
    private static Unit NewUnit(int unitId, PlayerId player) => new(null) { Holder = EngineFixture.Engine, UnitId = unitId, Player = player };

    private static HuntAIGroup Group(params int[] targetUnitIds)
    {
        HuntAIGroup group = new(null!) { Holder = EngineFixture.Engine };
        group.TargetUnitIds.AddRange(targetUnitIds);
        return group;
    }

    [Fact]
    public void ALaterTargetOfThePlayerCounts()
    {
        using UnitMapScope scope = new();
        _ = scope.Register(NewUnit(unitId: 11, player: PlayerId.Player1));
        _ = scope.Register(NewUnit(unitId: 12, player: PlayerId.Player2));
        HuntAIGroup group = Group(11, 12);

        // The original reads index 0 last and answers false for player 2.
        Assert.True(group.HuntingPlayer(PlayerId.Player2));
        Assert.True(group.HuntingPlayer(PlayerId.Player1));
        Assert.False(group.HuntingPlayer(PlayerId.Player3));
    }

    [Fact]
    public void AGoneFirstTargetLeavesALaterMatch()
    {
        using UnitMapScope scope = new();
        _ = scope.Register(NewUnit(unitId: 12, player: PlayerId.Player2));
        HuntAIGroup group = Group(99, 12);

        Assert.True(group.HuntingPlayer(PlayerId.Player2));
    }

    // Tornado gives a new group one target. A raze defender group holds attackers of one player,
    // and both rules agree while its first target lives. With one target they always agree.
    [Fact]
    public void OneTargetAnswersAsTheOriginal()
    {
        using UnitMapScope scope = new();
        _ = scope.Register(NewUnit(unitId: 11, player: PlayerId.Player1));

        Assert.True(Group(11).HuntingPlayer(PlayerId.Player1));
        Assert.False(Group(11).HuntingPlayer(PlayerId.Player2));
        Assert.False(Group(99).HuntingPlayer(PlayerId.Player1));
        Assert.False(Group().HuntingPlayer(PlayerId.Player1));
    }
}
