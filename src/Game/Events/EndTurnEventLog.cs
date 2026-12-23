// Translated from EventLog.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Events;

public class EndTurnEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    // EventLog.pas:753
    public new const int ClassId = 131_811;

    // EventLog.pas:750
    public override bool Visible => false;

    // EventLog.pas:756
    public override bool Execute(bool immediate, ExecuteTrigger trigger, ExecuteDoneEvent? done) => false;

}
