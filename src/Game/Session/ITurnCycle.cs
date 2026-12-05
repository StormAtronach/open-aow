using Aow.Engine.Nodes;

namespace Aow.Game.Session;

/// <summary>
/// Day and turn notices that walk the engine tree, owned children only (#349 group E4). A node
/// handles a notice before the nodes below it, and decides whether the walk goes below it, or
/// after them. The defaults pass the walk on and do nothing. The player of a turn notice is the
/// value the original message carried, and a receiver decodes it as its original did.
/// </summary>
public interface ITurnCycle
{
    /// <summary>A new day starts (0x20020001, PlayerC.PAS:108).</summary>
    static EngineNotice StartDayNotice { get; } = new("StartDay", ownedOnly: true);

    /// <summary>A player's turn starts (0x20020002, PlayerC.PAS:199).</summary>
    static EngineNotice StartTurnNotice { get; } = new("StartTurn", ownedOnly: true);

    /// <summary>A player's turn start completes (0x20020003, PlayerC.PAS:203).</summary>
    static EngineNotice CompleteTurnStartNotice { get; } = new("CompleteTurnStart", ownedOnly: true);

    /// <summary>A player's turn ends (0x20020007, PlayerC.PAS:170 and 1334).</summary>
    static EngineNotice EndTurnNotice { get; } = new("EndTurn", ownedOnly: true);

    /// <summary>A tactical battle turn starts (0x20021001, AoWTC.pas:2331).</summary>
    static EngineNotice StartCombatTurnNotice { get; } = new("StartCombatTurn", ownedOnly: true);

    /// <summary>Handles the new day before the nodes below this one.</summary>
    NodeWalk StartDayBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the new day after the nodes below this one.</summary>
    void StartDayAfterChildren()
    {
    }

    /// <summary>Handles the turn start of <paramref name="player"/> before the nodes below this one.</summary>
    NodeWalk StartTurnBeforeChildren(PlayerId? player) => NodeWalk.Continue;

    /// <summary>Handles the turn start of <paramref name="player"/> after the nodes below this one.</summary>
    void StartTurnAfterChildren(PlayerId? player)
    {
    }

    /// <summary>Handles the completed turn start of <paramref name="player"/> before the nodes below this one.</summary>
    NodeWalk CompleteTurnStartBeforeChildren(PlayerId? player) => NodeWalk.Continue;

    /// <summary>Handles the completed turn start of <paramref name="player"/> after the nodes below this one.</summary>
    void CompleteTurnStartAfterChildren(PlayerId? player)
    {
    }

    /// <summary>Handles the turn end of <paramref name="player"/> before the nodes below this one.</summary>
    NodeWalk EndTurnBeforeChildren(PlayerId? player) => NodeWalk.Continue;

    /// <summary>Handles the turn end of <paramref name="player"/> after the nodes below this one.</summary>
    void EndTurnAfterChildren(PlayerId? player)
    {
    }

    /// <summary>Handles the tactical battle turn start before the nodes below this one.</summary>
    NodeWalk StartCombatTurnBeforeChildren() => NodeWalk.Continue;

    /// <summary>Handles the tactical battle turn start after the nodes below this one.</summary>
    void StartCombatTurnAfterChildren()
    {
    }

    /// <summary>Starts a new day below <paramref name="root"/>.</summary>
    static void WalkStartDayBelow(EngineObject root) => EngineWalk.WalkBelow<ITurnCycle>(
        root,
        notice: StartDayNotice,
        before: static receiver => receiver.StartDayBeforeChildren(),
        after: static receiver => receiver.StartDayAfterChildren());

    /// <summary>Starts the turn of <paramref name="player"/> below <paramref name="root"/>.</summary>
    static void WalkStartTurnBelow(EngineObject root, PlayerId? player) => EngineWalk.WalkBelow<ITurnCycle>(
        root,
        notice: StartTurnNotice,
        before: receiver => receiver.StartTurnBeforeChildren(player),
        after: receiver => receiver.StartTurnAfterChildren(player));

    /// <summary>Completes the turn start of <paramref name="player"/> below <paramref name="root"/>.</summary>
    static void WalkCompleteTurnStartBelow(EngineObject root, PlayerId? player) => EngineWalk.WalkBelow<ITurnCycle>(
        root,
        notice: CompleteTurnStartNotice,
        before: receiver => receiver.CompleteTurnStartBeforeChildren(player),
        after: receiver => receiver.CompleteTurnStartAfterChildren(player));

    /// <summary>Ends the turn of <paramref name="player"/> below <paramref name="root"/>.</summary>
    static void WalkEndTurnBelow(EngineObject root, PlayerId? player) => EngineWalk.WalkBelow<ITurnCycle>(
        root,
        notice: EndTurnNotice,
        before: receiver => receiver.EndTurnBeforeChildren(player),
        after: receiver => receiver.EndTurnAfterChildren(player));

    /// <summary>Starts a tactical battle turn below <paramref name="root"/>.</summary>
    static void WalkStartCombatTurnBelow(EngineObject root) => EngineWalk.WalkBelow<ITurnCycle>(
        root,
        notice: StartCombatTurnNotice,
        before: static receiver => receiver.StartCombatTurnBeforeChildren(),
        after: static receiver => receiver.StartCombatTurnAfterChildren());
}
