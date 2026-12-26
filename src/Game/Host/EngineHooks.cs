using Aow.Game.Commands;
using Aow.Game.Invariants;
using Aow.Game.Net;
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

/// <summary>
/// What a host, a fixture or a test hooks into one engine: the seats it drives, the callbacks at the points
/// where a native run stops, the inputs of a frame capture, the token event stream and the invariant checks.
/// Each engine has its own, so a run in one engine leaves another engine alone. Ordinary play sets nothing.
/// </summary>
public sealed class EngineHooks
{
    /// <summary>The invariant checks of this engine and what they found.</summary>
    public InvariantChecks Invariants { get; } = new();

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
    public bool DriveHumanSeats { get; set; }

    /// <summary>
    /// Suppresses strategic AI processing, simultaneous AI token locking and tactical battle AI
    /// execution for every seat during injected replay (issue 343, step 2). Seat activation still
    /// runs so <see cref="AI.AIPlayerControl.DefenseStrengthMultiplier"/> stays exact, and
    /// rules-side AI branches (such as city migration, hero level-up upgrades and Wizard's Tower
    /// spell purchase on arrival) still run identically in recording and replay while seat types
    /// stay unchanged.
    /// </summary>
    public bool SuppressAI { get; set; }

    /// <summary>
    /// True when this seat plays under AI rules. A CPU seat always does. A human seat does only
    /// while <see cref="DriveHumanSeats"/> is set.
    /// </summary>
    public bool HandSeatToAI(PlayerType type) => type != PlayerType.Human || DriveHumanSeats;

    /// <summary>
    /// Called first in <see cref="Player.SetGameOverStatus"/> with the player and the requested
    /// status, before the game tests or changes anything (Player.PAS:425). The oracle's campaign
    /// victory run (issue 344) turns the campaign seat human here at its victory, so the game's
    /// own campaign branch runs FinishScenario and the transfer Retrieve. The native harness
    /// does the same at a breakpoint on the entry of TPlayer.SetGameOverStatus.
    /// </summary>
    public Action<Player, GameOverStatus>? BeforeSetGameOverStatus { get; set; }

    /// <summary>
    /// Called first in <see cref="StrategicMap.StartLoadedMap"/>, after activation rebuilt the
    /// player lists and before the player control seats the first local human (AoWHSMap.PAS:2615,
    /// PlayerC.PAS:779). The oracle's campaign victory run (issue 344) makes the campaign seat a CPU
    /// player here, so the seat is still seated as the local human and plays its turn as the AI. The
    /// native harness does the same at a breakpoint on the entry of TAoWHSMap.StartLoadedMap.
    /// </summary>
    public Action<StrategicMap>? BeforeStartLoadedMap { get; set; }

    /// <summary>
    /// Optional resumption hook called by <see cref="StrategicMap.StartLoadedMap"/> when replaying
    /// a segment saved inside <see cref="TurnPlayerControl.NewDay"/> (issue 343, step 3). Returns
    /// true when it completes the pending turn start in place of the default loaded-map path.
    /// </summary>
    public Func<StrategicMap, bool>? TryResumeLoadedMap { get; set; }

    public Action<PlayerControl>? AfterNewDay { get; set; }
    public Action? BeforeAIPlayerProcess { get; set; }
    public Action<int, int>? ProcessCost { get; set; }
    public Action<MoveTokenEvent>? BeforeMove { get; set; }
    public Action<MapCoordinate, int, int, int>? MoveLine { get; set; }
    public MoveSfxOpportunityHandler? MoveSfxOpportunity { get; set; }
    public MoveSfxPlayedHandler? MoveSfxPlayed { get; set; }
    public AIActionProcessedHandler? AIActionProcessed { get; set; }
    public AIActionSeedDrawnHandler? AIActionSeedDrawn { get; set; }
    public int ActiveAIActionKind { get; set; }
    public int ActiveAIActionSeedBefore { get; set; }
    public HeroEmergedHandler? HeroEmerged { get; set; }

    /// <summary>Test-only load-fidelity trace. Null emits no output.</summary>
    public Action<string>? LoadProbe { get; set; }
    public int TacticalBattles { get; set; }

    /// <summary>A test mode or a capture asks for tactical battles where the game resolves them fast.</summary>
    public bool Tactical { get; set; }
    public int TacticalSelections { get; set; }
    public int TacticalExecutions { get; set; }

    /// <summary>Called after a tactical battle is set up. A capture prepares its scene here.</summary>
    public Action? TacticalInitialized { get; set; }

    /// <summary>The phase a capture gives every looped animation, or null for the address of each object.</summary>
    public int? AddressAnimationPhase { get; set; }

    /// <summary>The texture phase a capture gives to water and the raised terrain beside it, or null.</summary>
    public int? WaterVariantPhase { get; set; }

    /// <summary>The frame rate a capture reports to the strategic map, or null for the measured rate.</summary>
    public int? MeasuredFrameRate { get; set; }

    // Unit tests pin one address here. A capture leaves this empty and reads the address stand-in.
    internal int? PinnedAddress { get; set; }

    /// <summary>
    /// A token event entered a token control, the system events or the executing batch of the
    /// sending executor. An event added while <see cref="TokenExecutor.Executing"/> is true comes from the
    /// execution of another event.
    /// </summary>
    public event EventHandler<TokenEventAddedEventArgs>? TokenEventAdded;

    /// <summary>Raised before each execution of a token event, before <see cref="TokenExecutor.Executing"/> is set.</summary>
    public event EventHandler<TokenEventExecutingEventArgs>? TokenEventExecuting;

    /// <summary>Raised after each execution of a token event, after <see cref="TokenExecutor.Executing"/> is cleared.</summary>
    public event EventHandler<TokenEventExecutedEventArgs>? TokenEventExecuted;

    /// <summary>
    /// An executing event validated itself and acts on the result: a move and a multiple move at
    /// their first execution (MoveT.PAS:2027 and 3309), a structure event at its first execution
    /// (Structur.PAS:3077) and a negotiation at its one execution (Diplomacy.pas:247).
    /// </summary>
    public event EventHandler<TokenEventValidatedEventArgs>? TokenEventValidated;

    /// <summary>Raised once before each <see cref="TokenExecutor.Process"/> call begins.</summary>
    public event EventHandler? ProcessStarting;

    /// <summary>Raised once after each <see cref="TokenExecutor.Process"/> call completes.</summary>
    public event EventHandler? ProcessCompleted;

    internal void RaiseTokenEventAdded(TokenExecutor executor, TokenEvent tokenEvent, TokenEventQueue queue, PlayerId? player)
        => TokenEventAdded?.Invoke(executor, new TokenEventAddedEventArgs { TokenEvent = tokenEvent, Queue = queue, Player = player });

    internal void RaiseTokenEventExecuting(TokenExecutor executor, TokenEvent tokenEvent)
        => TokenEventExecuting?.Invoke(executor, new TokenEventExecutingEventArgs { TokenEvent = tokenEvent });

    internal void RaiseTokenEventExecuted(TokenExecutor executor, TokenEvent tokenEvent, ExecuteResult result)
        => TokenEventExecuted?.Invoke(executor, new TokenEventExecutedEventArgs { TokenEvent = tokenEvent, Result = result });

    internal void RaiseTokenEventValidated(TokenExecutor executor, TokenEvent tokenEvent, bool isValid)
        => TokenEventValidated?.Invoke(executor, new TokenEventValidatedEventArgs { TokenEvent = tokenEvent, IsValid = isValid });

    internal void RaiseProcessStarting(TokenExecutor executor) => ProcessStarting?.Invoke(executor, e: EventArgs.Empty);

    internal void RaiseProcessCompleted(TokenExecutor executor) => ProcessCompleted?.Invoke(executor, e: EventArgs.Empty);
}
