// Translated from EventLog.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.Events;

public partial class UserEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{
    // Nothing in the port sets it.
    public object? Data { get; set; }
}
