// Translated from AoWSetup.pas.
using Aow.Engine.Nodes;

using Aow.Game.Units;

namespace Aow.Game.Session;

public sealed class CustomizeLeaderControl(CustomNode? owner) : LeaderSetupControl(owner)
{
    // The setup sets it when it creates the control.
    public SetupControl SetupControl { get; set; } = null!;
    public PlayerId? PlayerIndex { get; set; } = PlayerId.Independent;

    // AoWSetup.pas:427
    public override bool Done()
    {
        SetupControl.LeaderCustomized(this);
        return true;
    }
}
