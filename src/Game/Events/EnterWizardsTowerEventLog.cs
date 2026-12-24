// Translated from WizardsTower.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Structures;

namespace Aow.Game.Events;

// tower
public partial class EnterWizardsTowerEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{
    // The tower sets it when it creates the log.
    public WizardsTower Tower { get; set; } = null!;
}
