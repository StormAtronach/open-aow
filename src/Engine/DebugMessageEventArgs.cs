namespace Aow.Engine;

/// <summary>A debug message written by the game engine (issue 326).</summary>
public sealed class DebugMessageEventArgs(EngineDebugNotification.DebugInfo info) : EventArgs
{
    public EngineDebugNotification.DebugInfo Info { get; } = info;
}
