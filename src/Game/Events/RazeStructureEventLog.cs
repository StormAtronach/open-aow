// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Structures;

namespace Aow.Game.Events;

// structure
public class RazeStructureEventLog(CustomNode? owner, EngineObject holder) : MessageEventLog(owner, holder)
{
    // The structure sets it when it creates the log.
    public Structure Structure { get; set; } = null!;

    // Structur.PAS:3086
    // (Structure)
    public override bool Yes()
    {
        _ = Structure.RazeWithoutConfirmation(GetEngine().StrategicMap.SeatedPlayer);
        return true;
    }
}
