// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Rtl;

namespace Aow.Game.Net;

public sealed class EmailGameList(CustomNode? owner) : OwningNode(owner), IChildList<EmailGame>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only an EmailGame, so the read never fails.
    public EmailGame this[int index] => GetChild<EmailGame>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is EmailGame;

    int IChildSink<EmailGame>.AddChild(EmailGame child) => AddChild(child);

    // Diplomacy.pas:2475
    public EmailGame GetEmailGames(int index) => this[index];

    // Diplomacy.pas:2478
    public int IndexOfUniqueLocalId(int id) => this.FindLastIndex(game => game.UniqueLocalId == id);
}
