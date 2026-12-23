using System.Globalization;
using Aow.Game.Magic.Spells;
using Aow.Game.Recording;
using Aow.Game.Session;
using Aow.Rtl.Host;

namespace Aow.Headless;

/// <summary>The play command. Persistence measurement stays on its own flag in Program.</summary>
internal sealed record HostRequest
{
    // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
    public override int GetHashCode()
        => throw new NotSupportedException("HostRequest does not support identity hashing on the game thread (issue 417).");

    public static string? DefaultRoot => ConfiguredPaths.ConfiguredGameRoot;

    public required string Input { get; init; }

    public required string Output { get; init; }

    public string Root { get; init; } = DefaultRoot ?? "";

    // The spell sweep test and the host default both pass this seed. A manual --seed replaces it.
    public const int ShippedSeed = 123_456_789;

    public int Seed { get; init; } = ShippedSeed;

    public int Turns { get; init; }

    public string? Settings { get; init; }

    public string MovementSpeed { get; init; } = "normal";

    public bool Tactical { get; init; }

    public bool ExerciseItems { get; init; }

    public int TacticalBattles { get; init; }

    public SpellId? GlobalSpell { get; init; } = null;

    public SpellId? Dispel { get; init; } = null;

    public string? EndEnchantment { get; init; }

    /// <summary>The leader the directed input sends alone against the army of a unit.</summary>
    public LeaderAttackTarget? LeaderAttack { get; init; }

    /// <summary>The CPU player type the campaign seat plays as after the transfer. Null keeps the human seat.</summary>
    public PlayerType? CampaignSeatType { get; init; }

    /// <summary>The campaign seat of a started campaign map turns human at its victory (CampaignVictory).</summary>
    public bool CampaignVictory { get; init; }

    /// <summary>The player whose remaining victory locations SetPlayer captures on that player's turn. 0 leaves them.</summary>
    public int CaptureLocations { get; init; }

    public string? RandomTracePath { get; init; }

    public string? FileLogPath { get; init; }

    public bool TraceMovement { get; init; }

    /// <summary>The run records its token events in events.jsonl and trace.jsonl in the output folder (issue 343).</summary>
    public bool RecordTokens { get; init; }

    /// <summary>Each recorded add names the code that added the event. Implies <see cref="RecordTokens"/>.</summary>
    public bool RecordSites { get; init; }

    /// <summary>
    /// Diagnostic mode (issue 417): writes <c>RuntimeHelpers.GetHashCode(new object())</c>, sampled
    /// on the game thread, into each trace line. Implies <see cref="RecordTokens"/>.
    /// </summary>
    public bool RecordHashSamples { get; init; }

    /// <summary>Replays recorded input events from this <c>events.jsonl</c> (issue 343, step 2). Implies <see cref="RecordTokens"/>.</summary>
    public string? ReplayTokensPath { get; init; }

    /// <summary>Whether replay suppresses AI (<see cref="TokenReplayMode.Injected"/>) or lets CPU AI play (<see cref="TokenReplayMode.LiveAI"/>).</summary>
    public TokenReplayMode ReplayMode { get; init; } = TokenReplayMode.Injected;

    /// <summary>When replaying a merged PBEM <c>events.jsonl</c>, selects only this step number.</summary>
    public int? ReplayStep { get; init; }

    /// <summary>Resumes a recorded day segment from its saved state and start metadata (issue 343, step 3).</summary>
    public string? ResumeSegmentPath { get; init; }

    public int AnimationFps { get; init; } = 30;

    public int ViewportWidth { get; init; } = 1_600;

    public int ViewportHeight { get; init; } = 937;

    /// <summary>The AI plays every human seat. The seat stays Human. Off, a seated human still blocks.</summary>
    public bool CpuHumans { get; init; }

    /// <summary>The next scenario node of a campaign that is between maps.</summary>
    public string? NextScenario { get; init; }

    /// <summary>
    /// The run plays one human turn of a play by email game and ends at the send of the next
    /// seat's turn file (PbemTurn). The turn limit does not apply.
    /// </summary>
    public bool Pbem { get; init; }

    /// <summary>The PBEM seat's directed order before it ends its turn. Null for a plain handoff.</summary>
    public PbemOrder? PbemAttack { get; init; }

    /// <summary>
    /// The button the host presses in the send dialog for the next seat (PbemTurn). Null ends the
    /// run at the dialog without a choice.
    /// </summary>
    public PbemSendChoice? PbemSend { get; init; }

    /// <summary>
    /// Whether the invariant checker runs (issue 404). On by default. Only a measurement of the
    /// checker's cost turns it off.
    /// </summary>
    public bool ChecksInvariants { get; init; } = true;

    /// <summary>Cast every registered spell once and print a line for each (issue 487). The turn loop does not run.</summary>
    public bool SpellSweep { get; init; }

    /// <summary>The first cast index of a spell sweep. A restarted child continues after a hung spell.</summary>
    public int SpellFrom { get; init; }

    /// <summary>Cast Terror once as the player and once as the battle AI, and print who panicked (issue 617).</summary>
    public bool TerrorCheck { get; init; }

    public static HostRequest Parse(string[] arguments)
    {
        HostRequest request = new()
        {
            Input = "",
            Output = "",
        };
        for (int i = 0; i < arguments.Length; i++)
        {
            string Value() => ++i < arguments.Length ? arguments[i] : throw new ArgumentException("missing option value");
            switch (arguments[i])
            {
                case "--load":
                    request = request with { Input = Path.GetFullPath(Value()) };
                    break;
                case "--out":
                    request = request with { Output = Path.GetFullPath(Value()) };
                    break;
                case "--seed":
                    string seedText = Value();
                    long seedValue = seedText.StartsWith("0x", comparisonType: StringComparison.OrdinalIgnoreCase)
                        ? long.Parse(seedText.AsSpan(start: 2), style: NumberStyles.HexNumber, provider: CultureInfo.InvariantCulture)
                        : long.Parse(seedText, provider: CultureInfo.InvariantCulture);
                    if (seedValue is < int.MinValue or > uint.MaxValue)
                    {
                        throw new ArgumentOutOfRangeException(paramName: "seed");
                    }

                    request = request with { Seed = unchecked((int)seedValue) };
                    break;
                case "--turns":
                    request = request with { Turns = int.Parse(Value(), provider: CultureInfo.InvariantCulture) };
                    break;
                case "--game-root":
                    request = request with { Root = Path.GetFullPath(Value()) };
                    break;
                case "--settings":
                    request = request with { Settings = Value() };
                    break;
                case "--movement-speed":
                    request = request with { MovementSpeed = Value() };
                    break;
                case "--tactical":
                    request = request with { Tactical = true };
                    break;
                case "--exercise-items":
                    request = request with { ExerciseItems = true };
                    break;
                case "--tactical-battles":
                    request = request with { TacticalBattles = int.Parse(Value(), provider: CultureInfo.InvariantCulture) };
                    break;
                case "--global-spell":
                    string globalSpellText = Value();
                    if (!int.TryParse(globalSpellText, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int globalSpellValue)
                        || SpellId.FromRawOrNull(globalSpellValue) is not SpellId globalSpellId)
                    {
                        throw new ArgumentException($"--global-spell takes a positive spell id, got '{globalSpellText}'");
                    }

                    request = request with { GlobalSpell = globalSpellId };
                    break;
                case "--dispel":
                    string dispelText = Value();
                    if (!int.TryParse(dispelText, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out int dispelValue)
                        || SpellId.FromRawOrNull(dispelValue) is not SpellId dispelId)
                    {
                        throw new ArgumentException($"--dispel takes a positive spell id (Disjunction, spell {SpellId.Disjunction}), got '{dispelText}'");
                    }

                    if (dispelId != SpellId.Disjunction)
                    {
                        throw new ArgumentException($"the dispel input casts Disjunction (spell {SpellId.Disjunction})");
                    }

                    request = request with { Dispel = dispelId };
                    break;
                case "--end-enchantment":
                    string endEnchantment = Value();
                    if (endEnchantment is not "remove" and not "upkeep")
                    {
                        throw new ArgumentException("--end-enchantment must be remove or upkeep");
                    }

                    request = request with { EndEnchantment = endEnchantment };
                    break;
                case "--leader-attack":
                    request = request with { LeaderAttack = LeaderAttackTarget.Parse(Value()) };
                    break;
                case "--campaign-seat-type":
                    // The stored TPlayerType values of the CPU levels (Player.PAS).
                    PlayerType seatType = Value() switch
                    {
                        "1" => PlayerType.Cpu1,
                        "2" => PlayerType.Cpu2,
                        "3" => PlayerType.Cpu3,
                        "6" => PlayerType.Cpu4,
                        "7" => PlayerType.Cpu5,
                        _ => throw new ArgumentException("--campaign-seat-type takes a CPU player type (1, 2, 3, 6 or 7)"),
                    };
                    request = request with { CampaignSeatType = seatType };
                    break;
                case "--campaign-victory":
                    request = request with { CampaignVictory = true };
                    break;
                case "--capture-locations":
                    int capturePlayerNumber = int.Parse(Value(), provider: CultureInfo.InvariantCulture);
                    if (capturePlayerNumber <= 0)
                    {
                        throw new ArgumentException("--capture-locations takes a player");
                    }

                    request = request with { CaptureLocations = capturePlayerNumber };
                    break;
                case "--trace-random":
                    request = request with { RandomTracePath = Path.GetFullPath(Value()) };
                    break;
                case "--trace-movement":
                    request = request with { TraceMovement = true };
                    break;
                case "--record-tokens":
                    request = request with { RecordTokens = true };
                    break;
                case "--record-sites":
                    request = request with { RecordTokens = true, RecordSites = true };
                    break;
                case "--record-hash-samples":
                    request = request with { RecordTokens = true, RecordHashSamples = true };
                    break;
                case "--replay-tokens":
                    request = request with { ReplayTokensPath = Path.GetFullPath(Value()), RecordTokens = true };
                    break;
                case "--replay-mode":
                    string replayModeText = Value();
                    request = request with
                    {
                        ReplayMode = replayModeText switch
                        {
                            "injected" => TokenReplayMode.Injected,
                            "live-ai" => TokenReplayMode.LiveAI,
                            _ => throw new ArgumentException($"--replay-mode must be injected or live-ai, got '{replayModeText}'"),
                        },
                    };
                    break;
                case "--replay-step":
                    int replayStep = int.Parse(Value(), provider: CultureInfo.InvariantCulture);
                    if (replayStep <= 0)
                    {
                        throw new ArgumentException("--replay-step takes a positive step number");
                    }

                    request = request with { ReplayStep = replayStep };
                    break;
                case "--resume-segment":
                    request = request with { ResumeSegmentPath = Path.GetFullPath(Value()) };
                    break;
                case "--file-log":
                    request = request with { FileLogPath = Path.GetFullPath(Value()) };
                    break;
                case "--animation-fps":
                    request = request with { AnimationFps = int.Parse(Value(), provider: CultureInfo.InvariantCulture) };
                    break;
                case "--viewport":
                    string[] dimensions = Value().Split('x');
                    request = request with
                    {
                        ViewportWidth = int.Parse(dimensions[0], provider: CultureInfo.InvariantCulture),
                        ViewportHeight = int.Parse(dimensions[1], provider: CultureInfo.InvariantCulture),
                    };
                    break;
                case "--cpu-humans":
                    request = request with { CpuHumans = true };
                    break;
                case "--pbem":
                    request = request with { Pbem = true };
                    break;
                case "--no-invariant-checks":
                    request = request with { ChecksInvariants = false };
                    break;
                case "--spell-sweep":
                    request = request with { SpellSweep = true };
                    break;
                case "--terror-check":
                    request = request with { TerrorCheck = true };
                    break;
                case "--spell-from":
                    int spellFrom = int.Parse(Value(), provider: CultureInfo.InvariantCulture);
                    if (spellFrom < 0)
                    {
                        throw new ArgumentException("--spell-from takes an index of 0 or more");
                    }

                    request = request with { SpellFrom = spellFrom };
                    break;
                case "--pbem-attack":
                    request = request with { PbemAttack = PbemOrder.Parse(Value()) };
                    break;
                case "--pbem-send":
                    request = request with { PbemSend = PbemSendChoices.Parse(Value()) };
                    break;
                case "--next-scenario":
                    string nextScenario = Value();
                    if (nextScenario.Length == 0)
                    {
                        throw new ArgumentException("--next-scenario names a scenario node");
                    }

                    request = request with { NextScenario = nextScenario };
                    break;
                default:
                    throw new ArgumentException($"unknown option: {arguments[i]}");
            }
        }

        return request.PbemSend is not null && !request.Pbem
            ? throw new ArgumentException("--pbem-send needs --pbem")
            : request.Input.Length == 0 || request.Output.Length == 0 || request.Turns < 0
            ? throw new ArgumentException("--load <save> --seed <n> --turns <n> --out <dir> [--game-root <dir>] [--cpu-humans] [--next-scenario <node>] [--tactical] [--global-spell <id>] [--dispel 51] [--end-enchantment remove|upkeep] [--leader-attack <player>:<unit>[:army]] [--campaign-seat-type <cpu type>] [--campaign-victory] [--capture-locations <player>] [--pbem [--pbem-attack <unit>:<target>] [--pbem-send exit|manual|automated]] [--file-log <path>] [--record-tokens] [--record-sites] [--record-hash-samples] [--replay-tokens <events.jsonl> [--replay-mode injected|live-ai] [--replay-step <n>]] [--resume-segment <segment.json>] [--no-invariant-checks] [--spell-sweep [--spell-from <index>]] [--terror-check]")
            : request.Root.Length == 0
                ? throw new ArgumentException(ConfiguredPaths.MissingGameRootOptionMessage)
                : request;
    }
}
