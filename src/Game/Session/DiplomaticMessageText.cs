
using Aow.Game.Magic.Abilities;

using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.Session;

// The default message being written (Diplomacy.pas:1420): the text control, the source's
// alignment row and the plural race names of source, target and other player.
public sealed class DiplomaticMessageText(TextControl textControl, int alignment, string sourceRace, string targetRace, string otherRace, DelphiStringCollection text)
{
    // Text Number of the alignment row, the source's races first.
    public void Proposing(int textNumber, bool mentionsOther = false)
    {
        textControl.RetrieveText(alignment + textNumber, text);
        text.Text = mentionsOther
            ? AbilityRules.Format(text.Text, arguments: [sourceRace, targetRace, otherRace])
            : AbilityRules.Format(text.Text, arguments: [sourceRace, targetRace]);
    }

    // Text Number of the alignment row, the target's races first.
    public void Replying(int textNumber, bool mentionsOther = false)
    {
        textControl.RetrieveText(alignment + textNumber, text);
        text.Text = mentionsOther
            ? AbilityRules.Format(text.Text, arguments: [targetRace, sourceRace, otherRace])
            : AbilityRules.Format(text.Text, arguments: [targetRace, sourceRace]);
    }

    // The proposal's text while unanswered, the reply's once accepted or rejected, none once ignored.
    public void Exchange(DiplomaticActionReaction reaction, int proposedTextNumber, int acceptedTextNumber, int rejectedTextNumber, bool mentionsOther = false)
    {
        if (reaction == DiplomaticActionReaction.None)
        {
            Proposing(proposedTextNumber, mentionsOther);
        }
        else if (reaction == DiplomaticActionReaction.Accept)
        {
            Replying(acceptedTextNumber, mentionsOther);
        }
        else if (reaction == DiplomaticActionReaction.Reject)
        {
            Replying(rejectedTextNumber, mentionsOther);
        }
    }
}
