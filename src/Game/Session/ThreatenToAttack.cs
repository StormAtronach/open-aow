#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Session;

// Kind 4: the source threatens to attack the target.
public sealed record ThreatenToAttack : DiplomaticProposal
{
    public const byte Kind = 4;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, 0, 0);

    public override ProposalView View => ProposalView.Threat;

    public override int Icon => 46;

    public override string Name(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: ThreatenToAttackText);

    public override string LogText(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: ThreatText);

    public override void DefaultMessage(DiplomaticMessageText text, DiplomaticActionReaction reaction, DiplomaticRelation relation)
        => text.Proposing(112);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    internal static string ThreatenToAttackText { get; } = "Threaten to attack";
    internal static string ThreatText { get; } = "Threat";
}
