#nullable enable
using Aow.Game.Commands;

using Aow.Game.Session;

using Aow.Game.World.Map;

namespace Aow.Game.Host;

public delegate void AIActionProcessedHandler(
    PlayerId? seat,
    bool ranGroupAction,
    bool ranStructureAction);

public delegate void AIActionSeedDrawnHandler(int actionKind, int draws);

/// <summary>
/// Fires inside <see cref="Player.MakeHeroEmerge"/> after a hero is placed near a player city,
/// reporting the seat, hero unit id and chosen city coordinates.
/// </summary>
public delegate void HeroEmergedHandler(PlayerId? seat, int heroUnitId, int hexX, int hexY, int hexLevel);

/// <summary>
/// Fires inside <c>PlayMoveSfx</c> after a move passes the seated-player or watching check and
/// finds a non-null animation sequence, before <c>GetFrameIndex</c> draws the animation frame.
/// </summary>
public delegate void MoveSfxOpportunityHandler(
    int seatedPlayerNumber,
    int viewHexX,
    int viewHexY,
    int viewWidthHex,
    int viewHeightHex,
    int viewMapLevel);

/// <summary>
/// Fires after a move-sound play. The second argument is the found sequence's child count.
/// A count above zero is a draw, the one case where the play calls <c>Random</c>. Headless
/// audio returns no sample after that draw, so the count is the outcome.
/// </summary>
public delegate void MoveSfxPlayedHandler(int sfxIndex, int childCount);

public static class HeadlessHooks
{
    /// <summary>
    /// The host drives each human seat with the AI for this run. The seat stays Human, so the
    /// seated player, the local human list, the turn timer and the campaign result stay on the
    /// paths the game already uses for a human. Turn and simultaneous player control hand that
    /// seat to the AI executor when its turn or day starts, and take it back when the turn ends,
    /// the same two calls a CPU seat gets. The host sets this before the map activates and clears
    /// it when the run ends. The handoff lives inside those methods, on the same stack as the turn
    /// change, so the host frame loop cannot do it on its own. A seat left in the executor keeps
    /// the executor's current player on the finished human.
    /// </summary>
    public static bool DriveHumanSeats { get; set; }

    /// <summary>
    /// Suppresses strategic AI processing, simultaneous AI token locking and tactical battle AI
    /// execution for every seat during injected replay (issue 343, step 2). Seat activation still
    /// runs so <see cref="AI.AIPlayerControl.DefenseStrengthMultiplier"/> stays exact, and
    /// rules-side AI branches (such as city migration, hero level-up upgrades and Wizard's Tower
    /// spell purchase on arrival) still run identically in recording and replay while seat types
    /// stay unchanged.
    /// </summary>
    public static bool SuppressAI { get; set; }

    /// <summary>
    /// True when this seat plays under AI rules. A CPU seat always does. A human seat does only
    /// while <see cref="DriveHumanSeats"/> is set.
    /// </summary>
    public static bool HandSeatToAI(PlayerType type) => type != PlayerType.Human || DriveHumanSeats;

    /// <summary>
    /// Called first in <see cref="Player.SetGameOverStatus"/> with the player and the requested
    /// status, before the game tests or changes anything (Player.PAS:425). The oracle's campaign
    /// victory run (issue 344) turns the campaign seat human here at its victory, so the game's
    /// own campaign branch runs FinishScenario and the transfer Retrieve. The native harness
    /// does the same at a breakpoint on the entry of TPlayer.SetGameOverStatus.
    /// </summary>
    public static Action<Player, GameOverStatus>? BeforeSetGameOverStatus { get; set; }

    /// <summary>
    /// Called first in <see cref="StrategicMap.StartLoadedMap"/>, after activation rebuilt the
    /// player lists and before the player control seats the first local human (AoWHSMap.PAS:2615,
    /// PlayerC.PAS:779). The oracle's campaign victory run (issue 344) makes the campaign seat a CPU
    /// player here, so the seat is still seated as the local human and plays its turn as the AI. The
    /// native harness does the same at a breakpoint on the entry of TAoWHSMap.StartLoadedMap.
    /// </summary>
    public static Action<StrategicMap>? BeforeStartLoadedMap { get; set; }

    /// <summary>
    /// Optional resumption hook called by <see cref="StrategicMap.StartLoadedMap"/> when replaying
    /// a segment saved inside <see cref="TurnPlayerControl.NewDay"/> (issue 343, step 3). Returns
    /// true when it completes the pending turn start in place of the default loaded-map path.
    /// </summary>
    public static Func<StrategicMap, bool>? TryResumeLoadedMap { get; set; }

    public static Action<PlayerControl>? AfterNewDay { get; set; }
    public static Action? BeforeAIPlayerProcess { get; set; }
    public static Action<int, int>? ProcessCost { get; set; }
    public static Action<MoveTokenEvent>? BeforeMove { get; set; }
    public static Action<MapCoordinate, int, int, int>? MoveLine { get; set; }
    public static MoveSfxOpportunityHandler? MoveSfxOpportunity { get; set; }
    public static MoveSfxPlayedHandler? MoveSfxPlayed { get; set; }
    public static AIActionProcessedHandler? AIActionProcessed { get; set; }
    public static AIActionSeedDrawnHandler? AIActionSeedDrawn { get; set; }
    public static int ActiveAIActionKind { get; set; }
    public static int ActiveAIActionSeedBefore { get; set; }
    public static HeroEmergedHandler? HeroEmerged { get; set; }

    /// <summary>Test-only load-fidelity trace. Null emits no output.</summary>
    public static Action<string>? LoadProbe { get; set; }
    public static int TacticalBattles { get; set; }
    public static bool Tactical { get; set; }
    public static int TacticalSelections { get; set; }
    public static int TacticalExecutions { get; set; }
}
