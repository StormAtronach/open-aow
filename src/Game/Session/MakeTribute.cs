#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Session;

// Kind 5: the source pays the target a tribute.
public sealed record MakeTribute(int Gold = 0, int Mana = 0) : OfferProposal(Gold, Mana)
{
    public const byte Kind = 5;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, Gold, Mana);

    public override int Icon => 48;

    public override string Name(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: MakeTributeText);

    public override string LogText(DiplomaticAction action)
    {
        string subject = AbilityRules.TranslateResourceString(action.GetEngine(), S: TributeText);
        return Outcome(action, proposed: subject, subject, accepted: AcceptedLine(subject, engine: action.GetEngine()), otherwise: "");
    }

    public override string LoggedSample => "SFX\\EVENTS\\MESSAGE2.WAV";

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Exchange(reaction, proposedTextNumber: 118, acceptedTextNumber: 133, rejectedTextNumber: 136);

    public override bool CanSend(DiplomaticAction action, ref string errorText)
    {
        if (Gold == 0 && Mana == 0)
        {
            errorText = AbilityRules.TranslateResourceString(action.GetEngine(), S: NoGoldManaSpecifiedText);
            return false;
        }

        return true;
    }

    public override void Sent(DiplomaticAction action) => Deliver(action);

    public override bool LapsesUnanswered(DiplomaticAction action) => true;

    public override void Accepted(DiplomaticAction action) => ReturnToSource(action);

    public override void AnswerAI(DiplomaticAction action, PlayerId? player, DiplomaticRelation relation, List<byte> idealPeace, List<byte> idealWar)
    {
        string errorText = "";
        _ = relation is DiplomaticRelation.Peace or DiplomaticRelation.Alliance
            ? action.Accept(errorText)
            : action.GetEngine().StrategicMap.Random(200) + 50 < Gold + Mana ? action.Accept(errorText) : action.Reject(errorText);
    }

    internal static string MakeTributeText { get; } = "Make tribute";
    internal static string NoGoldManaSpecifiedText { get; } = "No gold/mana specified";
    internal static string TributeText { get; } = "Tribute";
}
