#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Session;

// Kind 8: the source asks the target to end its alliance with the other player.
public sealed record SuggestAllianceBreak(int Gold = 0, int Mana = 0) : OfferProposal(Gold, Mana)
{
    public const byte Kind = 8;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, Gold, Mana);

    public override int Icon => 47;

    public override string Name(DiplomaticAction action)
    {
        string name = action.GetEngine().StrategicMap.Players.GetPlayers(action.OtherPlayer).GetName();
        return AbilityRules.Format(AbilityRules.TranslateResourceString(action.GetEngine(), S: s_suggestAllianceBreakFormat), arguments: [name]);
    }

    public override string LogText(DiplomaticAction action)
    {
        string subject = AbilityRules.TranslateResourceString(action.GetEngine(), S: GameText.BreakAllianceText);
        return Outcome(action, proposed: AbilityRules.TranslateResourceString(action.GetEngine(), S: BreakAllianceSuggestionText), subject, accepted: AcceptedLine(subject, engine: action.GetEngine()), otherwise: "");
    }

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Exchange(reaction, proposedTextNumber: 160, acceptedTextNumber: 139, rejectedTextNumber: 142, mentionsOther: true);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    public override bool LapsesUnanswered(DiplomaticAction action)
        => Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.Alliance;

    public override void Accepted(DiplomaticAction action)
    {
        if (Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) == DiplomaticRelation.Alliance)
        {
            action.GetEngine().StrategicMap.Players.SetDiplomaticRelation(action.Target, otherPlayer: action.OtherPlayer, relation: DiplomaticRelation.Peace);
            DiplomaticAction? broken = action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).CreateDiplomaticAction(new BreakAlliance(), target: action.OtherPlayer, other: null);
            if (broken is not null)
            {
                RefCountedInitialization.HandOffAndRelease(broken, handOff: () => Broadcast(broken, excludedPlayerNumber: PlayerIdExtensions.ToOriginal(action.Source), viewer: action.OtherPlayer));
            }
        }

        ReturnToSource(action);
    }

    public override DiplomaticActionReaction RejectReaction(DiplomaticAction action)
        => Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) == DiplomaticRelation.Alliance ? DiplomaticActionReaction.Reject : DiplomaticActionReaction.Ignore;

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
        string errorText = "";
        _ = Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.Alliance
            ? action.Accept(errorText)
            : action.Reject(errorText);
    }

    public override int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex)
        => player == action.Target && Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) == DiplomaticRelation.Alliance
            ? RaceModifier(action.OtherPlayer, raceIndex: raceIndex, modifier: -40, engine: action.GetEngine()!)
            : 0;

    private static readonly string s_suggestAllianceBreakFormat = "Suggest alliance break with %s";

    internal static string BreakAllianceSuggestionText { get; } = "Break alliance suggestion";
}
