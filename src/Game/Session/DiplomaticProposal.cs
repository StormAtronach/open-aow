using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Session;

public abstract record DiplomaticProposal
{
    private static readonly Catalog<byte, Func<int, int, DiplomaticProposal>> s_kinds = new("diplomatic proposal");

    // The message lines (property 27): the default text of the kind, the sender's text, or the
    // reply's text once the target answers. The copies in the players' action lists hold none.
    public IReadOnlyList<string> Message { get; init; } = [];

    // The kind, gold and mana the original format stores.
    public abstract (byte Kind, int Gold, int Mana) ToFields();

    // The proposal the stored kind, gold and mana name. A kind no proposal registered reads as
    // UnknownProposal, which writes the three fields back unchanged.
    public static DiplomaticProposal FromFields(int kind, int gold, int mana)
        => s_kinds.TryGet((byte)kind, out Func<int, int, DiplomaticProposal>? create) ? create(gold, mana) : new UnknownProposal((byte)kind, gold, mana);

    // Registers the proposal of a kind. A second registration of a kind throws.
    internal static void Register(int kind, Func<int, int, DiplomaticProposal> create) => s_kinds.Add((byte)kind, create);

    // The kinds with a registered proposal.
    internal static bool IsRegistered(int kind) => s_kinds.TryGet((byte)kind, out _);

    // The message as TStrings.Text joins it.
    public string MessageText => string.Concat(Message.Select(static line => $"{line}\r\n"));

    // The lines of Text.
    public static IReadOnlyList<string> Lines(DelphiStringCollection text)
    {
        string[] lines = new string[text.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            lines[i] = text[i];
        }

        return lines;
    }

    // The lines TStrings.Text splits Text into.
    public static IReadOnlyList<string> Lines(string text)
    {
        DelphiStringList list = new()
        {
            Text = text
        };
        IReadOnlyList<string> lines = Lines(list);
        return lines;
    }

    public virtual bool Equals(DiplomaticProposal? other)
        => ReferenceEquals(this, other) || (other is not null && EqualityContract == other.EqualityContract && Message.SequenceEqual(other.Message));

    // GetHashCode throws so a hash of this record cannot take an identity hash of its Type
    // through EqualityContract on the game thread (issue 417). Equals stays.
    public override int GetHashCode()
        => throw new NotSupportedException("DiplomaticProposal does not support identity hashing on the game thread (issue 417).");

    // The proposal with the gold and mana the sender adds. A kind that carries none ignores them.
    public virtual DiplomaticProposal WithOffer(int gold, int mana) => this;

    // How the relations window composes and shows the proposal (AoWRelations.pas:811, E3EventDialogs.pas:194).
    public virtual ProposalView View => ProposalView.None;

    // The relations window's icon for the proposal, -1 for none.
    public virtual int Icon => -1;

    // The message claims to come from the other player, not from the source (AoWRelations.pas:768,
    // 882, E3EventDialogs.pas:194, Diplomacy.pas:1228, 1333).
    public virtual bool SignedAsOtherPlayer => false;

    // The line of the actions list (Diplomacy.pas:505).
    public virtual string Name(DiplomaticAction action) => "";

    // The logbook line (Diplomacy.pas:1265). A kind past 9 assigns the literal at 0x5572f768.
    public virtual string LogText(DiplomaticAction action) => "TDiplomaticActionEventLog";

    // The sample played when the proposal enters a logbook (Diplomacy.pas:1208).
    public virtual string LoggedSample => "SFX\\EVENTS\\MESSAGE.WAV";

    // The logbook's middle icon (Diplomacy.pas:1353).
    public virtual int MiddleIcon(DiplomaticAction action) => 0x16;

    // Fills Text with the kind's default message for Reaction (Diplomacy.pas:1420). Relation is
    // the relation of the source to the target.
    public virtual void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
    {
    }

    // The check the kind adds once the source can pay the offer (Diplomacy.pas:1055).
    public virtual bool CanSend(DiplomaticAction action, ref string errorText) => true;

    // What sending does once the offer sits in escrow (Diplomacy.pas:992).
    public virtual void Sent(DiplomaticAction action)
    {
    }

    // Whether the proposal, still unanswered when its source's turn comes round, lapses as
    // ignored (Diplomacy.pas:613).
    public virtual bool LapsesUnanswered(DiplomaticAction action) => false;

    // What acceptance does once the escrow went to the target and the race relations moved (Diplomacy.pas:826).
    public virtual void Accepted(DiplomaticAction action)
    {
    }

    // The reaction a rejection records (Diplomacy.pas:950).
    public virtual DiplomaticActionReaction RejectReaction(DiplomaticAction action) => DiplomaticActionReaction.Reject;

    // The AI target's answer (Diplomacy.pas:722). Relation is the relation of the source to the
    // target, IdealPeace and IdealWar the target's ideal partners.
    public virtual void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
    }

    // The AI source's step once the target rejected or ignored the proposal (Diplomacy.pas:722).
    public virtual void RefusedAI(DiplomaticAction action)
    {
    }

    // How the proposal moves the relation of Race to Player (Diplomacy.pas:527).
    public virtual int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex) => 0;

    // Modifier, scaled by how Race regards the race of Other, or Modifier itself for Other's own race.
    protected static int RaceModifier(PlayerId? other, int raceIndex, int modifier, GameEngine engine)
    {
        StrategicMap strategicMap = engine.StrategicMap;
        if (strategicMap.Players.GetPlayers(other).PlayerRace != raceIndex)
        {
            Player? otherPlayer = strategicMap.Players.GetPlayers(other);
            return Round((strategicMap.Races.GetRace(raceIndex).GetRelationValue(otherPlayer.PlayerRace) - 50) * modifier * 0.01);
        }

        return modifier;
    }

    // The relation of First to Second.
    protected static DiplomaticRelation Relation(PlayerId? first, PlayerId? second, GameEngine engine)
        => engine.StrategicMap.Players.GetDiplomaticRelation(first, otherPlayer: second);

    // Shows Log at once when Player is seated.
    protected static void ShowTo(EventLog log, PlayerId? player)
    {
        if (player == log.GetEngine().StrategicMap.SeatedPlayer)
        {
            _ = log.Execute(false, trigger: ExecuteTrigger.Event, done: null);
        }
    }

    // Announces the action to every player who knows both sides but Exclude, and shows it to Viewer.
    protected static void Broadcast(DiplomaticAction action, int excludedPlayerNumber, PlayerId? viewer)
    {
        DiplomaticActionEventLog log = action.CreateEventLog();
        RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
        {
            BroadcastDiplomaticEvent(log, excludedPlayerNumber);
            ShowTo(log, player: viewer);
        });
    }

    // Delivers the proposal to the target's logbook (Diplomacy.pas:992, the arm of the kinds that wait for an answer).
    protected static void Deliver(DiplomaticAction action)
    {
        StrategicMap strategicMap = action.GetEngine().StrategicMap;
        strategicMap.Players.GetPlayers(action.Target).PlayerSeen(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(action.Source)));
        if (action.Source == strategicMap.SeatedPlayer)
        {
            string messageSent = AbilityRules.TranslateResourceString(action.GetEngine(), S: s_messageSentText);
            action.GetEngine().StrategicMap.ShowMessage(messageSent);
        }

        DiplomaticActionEventLog log = action.CreateEventLog();
        RefCountedInitialization.HandOffAndRelease(log, handOff: () =>
        {
            action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).EventLogbook.AddEvent(log);
            ShowTo(log, player: action.Target);
        });
        action.GetEngine().StrategicMap.OnDiplomaticRelationsChanged(action);
    }

    // Drops the target's logbook entry of the answered proposal.
    protected static void RemoveTargetLog(DiplomaticAction action)
    {
        DiplomaticActionEventLog? log = action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).EventLogbook.FindId<DiplomaticActionEventLog>(action.EventLogId);
        log?.SetOwner(null);
    }

    // Moves the target's logbook entry, now holding the answer, to the source and shows it there.
    protected static void ReturnToSource(DiplomaticAction action)
    {
        // As in the original the log is read without a test. The target answers from the log that holds the proposal.
        DiplomaticActionEventLog log = action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).EventLogbook.FindId<DiplomaticActionEventLog>(action.EventLogId)!;
        log.SetDiplomaticAction(action);
        action.GetEngine().StrategicMap.Players.GetPlayers(action.Source).EventLogbook.AddEvent(log);
        ShowTo(log, player: action.Source);
    }

    // The logbook line of an answered kind: Proposed while unanswered, else the answer about Subject.
    protected static string Outcome(DiplomaticAction action, string proposed, string subject, string accepted, string otherwise) => action.Reaction switch
    {
        DiplomaticActionReaction.None => proposed,
        DiplomaticActionReaction.Reject => AbilityRules.Format(AbilityRules.TranslateResourceString(action.GetEngine(), S: RejectedFormat), arguments: [subject]),
        DiplomaticActionReaction.Accept => accepted,
        DiplomaticActionReaction.Ignore => AbilityRules.Format(AbilityRules.TranslateResourceString(action.GetEngine(), S: IgnoredFormat), arguments: [subject]),
        _ => otherwise,
    };

    // The accepted line about Subject.
    protected static string AcceptedLine(string subject, GameEngine? engine) => AbilityRules.Format(AbilityRules.TranslateResourceString(engine, S: AcceptedFormat), arguments: [subject]);

    private static readonly string s_messageSentText = "Message sent";

    internal static string RejectedFormat { get; } = "%s rejected";
    internal static string AcceptedFormat { get; } = "%s accepted";
    internal static string IgnoredFormat { get; } = "%s ignored";

    private static void BroadcastDiplomaticEvent(DiplomaticActionEventLog log, int excludedPlayerNumber)
    {
        int playerNumber = 0;
        for (int lastPlayerNumber = log.GetEngine().StrategicMap.Players.Count - 1; playerNumber <= lastPlayerNumber; playerNumber++)
        {
            StrategicMap strategicMap = log.GetEngine().StrategicMap;
            Player? player = strategicMap.Players.GetPlayers(playerNumber);
            if (player.Status == PlayerStatus.Playing && playerNumber != excludedPlayerNumber && (playerNumber == PlayerIdExtensions.ToOriginal(log.Action.Source) || playerNumber == PlayerIdExtensions.ToOriginal(log.Action.Target) || (strategicMap.Players.GetPlayers(playerNumber).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(log.Action.Source))) != -1 && strategicMap.Players.GetPlayers(playerNumber).GetFirstDaySeen(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(log.Action.Target))) != -1)))
            {
                EventLog eventLog = log.Copy<EventLog>(log.GetEngine());
                RefCountedInitialization.HandOffAndRelease(eventLog, handOff: () => player.EventLogbook.AddEvent(eventLog));
            }
        }
    }
}
