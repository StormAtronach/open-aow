#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Session;

// Kind 9: the source asks the target to declare war on the other player.
public sealed record SuggestWarDeclaration(int Gold = 0, int Mana = 0) : OfferProposal(Gold, Mana)
{
    public const byte Kind = 9;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, Gold, Mana);

    public override int Icon => 47;

    public override string Name(DiplomaticAction action)
    {
        string name = action.GetEngine().StrategicMap.Players.GetPlayers(action.OtherPlayer).GetName();
        return AbilityRules.Format(AbilityRules.TranslateResourceString(action.GetEngine(), S: s_suggestWarFormat), arguments: [name]);
    }

    public override string LogText(DiplomaticAction action)
    {
        string subject = AbilityRules.TranslateResourceString(action.GetEngine(), S: GameText.DeclareWarText);
        return Outcome(action, proposed: AbilityRules.TranslateResourceString(action.GetEngine(), S: DeclareWarSuggestionText), subject, accepted: AcceptedLine(subject, engine: action.GetEngine()), otherwise: "");
    }

    public override int MiddleIcon(DiplomaticAction action)
        => action.Reaction == DiplomaticActionReaction.Accept ? 0x15 : 0x16;

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Exchange(reaction, proposedTextNumber: 157, acceptedTextNumber: 145, rejectedTextNumber: 148, mentionsOther: true);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    public override bool LapsesUnanswered(DiplomaticAction action)
        => Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.War;

    public override void Accepted(DiplomaticAction action)
    {
        if (Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.War)
        {
            StrategicMap strategicMap = action.GetEngine().StrategicMap;
            strategicMap.Players.GetPlayers(action.OtherPlayer).PlayerSeen(PlayerId.FromOriginal((sbyte)(byte)PlayerIdExtensions.ToOriginal(action.Target)));
            strategicMap.Players.SetDiplomaticRelation(action.Target, otherPlayer: action.OtherPlayer, relation: DiplomaticRelation.War);
            DiplomaticAction? war = action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).CreateDiplomaticAction(new DeclareWar(), target: action.OtherPlayer, other: null);
            if (war is not null)
            {
                RefCountedInitialization.HandOffAndRelease(war, handOff: () => Broadcast(war, excludedPlayerNumber: PlayerIdExtensions.ToOriginal(action.Source), viewer: action.OtherPlayer));
            }
        }

        ReturnToSource(action);
    }

    public override DiplomaticActionReaction RejectReaction(DiplomaticAction action)
        => Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.War ? DiplomaticActionReaction.Reject : DiplomaticActionReaction.Ignore;

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
        string errorText = "";
        _ = Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) == DiplomaticRelation.War
            ? action.Accept(errorText)
            : idealWar.IndexOf((byte)PlayerIdExtensions.ToOriginal(action.OtherPlayer)) != -1
                ? action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).AIControl.CanDeclareWar(action.OtherPlayer)
                    ? action.GetEngine().StrategicMap.Random(5) == 1 && action.GetEngine().StrategicMap.Random(550) + 250 < action.EscrowGold + action.EscrowMana
                        ? action.Accept(errorText)
                        : action.Reject(errorText)
                    : action.Reject(errorText)
                : action.Reject(errorText);
    }

    public override int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex)
    {
        return player == action.Target && Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) != DiplomaticRelation.War
? RaceModifier(modifier: Relation(action.Target, second: action.OtherPlayer, engine: action.GetEngine()!) == DiplomaticRelation.Alliance
                ? -60
                : -20, other: action.OtherPlayer, raceIndex: raceIndex, engine: action.GetEngine()!)
            : 0;
    }

    private static readonly string s_suggestWarFormat = "Suggest war with %s";

    internal static string DeclareWarSuggestionText { get; } = "Declare war suggestion";
}
