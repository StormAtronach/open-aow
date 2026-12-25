// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Session;

namespace Aow.Game.Events;

// player, text, mode, dialog style
public partial class NewTurnEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{
    public PlayerId? TurnPlayer { get; set; } = PlayerId.Independent;
    public string Text { get; set; } = "";
    public NewTurnEventLogMode Mode { get; set; }
    public NewTurnEventLogDialogStyles DialogStyle { get; set; }

    // The window only says whose turn it is, and its callback seats that player.
    public override bool ReopensAfterBattle => false;

    public override bool IsDueAfterBattle(PlayerId? seat, bool hasFallen) => true;
}

public enum NewTurnEventLogMode : byte
{
    Dialog = 0, Close = 1
}
