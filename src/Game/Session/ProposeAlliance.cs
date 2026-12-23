#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;

using static Aow.Rtl.DelphiRandom;

namespace Aow.Game.Session;

// Kind 2: the source proposes an alliance to the target.
public sealed record ProposeAlliance(int Gold = 0, int Mana = 0) : OfferProposal(Gold, Mana)
{
    public const byte Kind = 2;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, Gold, Mana);

    public override int Icon => 10;

    public override string Name(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: ProposeAllianceText);

    public override string LogText(DiplomaticAction action)
    {
        string subject = AbilityRules.TranslateResourceString(action.GetEngine(), S: AllianceProposalText);
        return Outcome(accepted: action.Source == action.GetEngine().StrategicMap.SeatedPlayer ? AcceptedLine(subject, engine: action.GetEngine()) : AbilityRules.TranslateResourceString(action.GetEngine(), S: MadeAllianceText), action: action, proposed: subject, subject: subject, otherwise: subject);
    }

    public override string LoggedSample => "SFX\\EVENTS\\MESSAGE2.WAV";

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Exchange(reaction, proposedTextNumber: 106, acceptedTextNumber: 121, rejectedTextNumber: 124);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    public override bool LapsesUnanswered(DiplomaticAction action)
        => Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Alliance;

    public override void Accepted(DiplomaticAction action)
    {
        action.GetEngine().StrategicMap.Players.SetDiplomaticRelation(action.Source, otherPlayer: action.Target, relation: DiplomaticRelation.Alliance);
        Broadcast(action, excludedPlayerNumber: -1, viewer: action.Source);
        RemoveTargetLog(action);
    }

    public override DiplomaticActionReaction RejectReaction(DiplomaticAction action)
        => Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Alliance ? DiplomaticActionReaction.Reject : DiplomaticActionReaction.Ignore;

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
        string errorText = "";
        if (action.GetEngine().StrategicMap.Players.GetPlayers(action.Target).AIControl.CanProposeAlliance(action.Source))
        {
            StrategicMap strategicMap = action.GetEngine().StrategicMap;
            RandSeed = (strategicMap.InitialRandomSeed + strategicMap.Day + PlayerIdExtensions.ToOriginal(action.Source) + PlayerIdExtensions.ToOriginal(action.Target)) >>> 2;
            int chance = ((action.EscrowGold + action.EscrowMana) / 25) + 30;
            if (chance > 60)
            {
                chance = 60;
            }

            _ = Random(100) < chance ? action.Accept(errorText) : action.Reject(errorText);
        }
        else
        {
            _ = action.Reject(errorText);
        }
    }

    public override int RelationModifier(DiplomaticAction action, PlayerId? player, int raceIndex)
    {
        if (Relation(action.Source, second: action.Target, engine: action.GetEngine()!) != DiplomaticRelation.Alliance)
        {
            int modifier = Relation(action.Source, second: action.Target, engine: action.GetEngine()!) == DiplomaticRelation.War ? 30 : 20;
            if (player == action.Source)
            {
                return RaceModifier(action.Target, raceIndex: raceIndex, modifier: modifier, engine: action.GetEngine()!);
            }

            if (player == action.Target)
            {
                return RaceModifier(action.Source, raceIndex: raceIndex, modifier: modifier, engine: action.GetEngine()!);
            }
        }

        return 0;
    }

    internal static string ProposeAllianceText { get; } = "Propose alliance";
    internal static string AllianceProposalText { get; } = "Alliance proposal";
    internal static string MadeAllianceText { get; } = "Made alliance";
}
