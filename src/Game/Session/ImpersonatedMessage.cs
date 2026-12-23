#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.

using Aow.Game.Magic.Abilities;

namespace Aow.Game.Session;

// Kind 7: the source writes to the target in the name of the other player, offered between human
// players to a source of race 5 whose hero emerges (Player.PAS:1226).
public sealed record ImpersonatedMessage : DiplomaticProposal
{
    public const byte Kind = 7;

    public override (byte Kind, int Gold, int Mana) ToFields() => (Kind, 0, 0);

    public override ProposalView View => ProposalView.Message;

    public override bool SignedAsOtherPlayer => true;

    public override string Name(DiplomaticAction action)
    {
        string name = action.GetEngine().StrategicMap.Players.GetPlayers(action.OtherPlayer).GetName();
        return AbilityRules.Format(AbilityRules.TranslateResourceString(action.GetEngine(), S: s_sendMessageFormat), arguments: [name]);
    }

    public override string LogText(DiplomaticAction action) => AbilityRules.TranslateResourceString(action.GetEngine(), S: GameText.MessageText);

    public override void Sent(DiplomaticAction action) => Deliver(action);

    private static readonly string s_sendMessageFormat = "Send message as %s";
}
