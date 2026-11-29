namespace Aow.Game.Events;

/// <summary>The message reported by GameMap.ShowingMessage (issue 326).</summary>
public sealed class ShowMessageEventArgs(ShowMessageInfo info) : EventArgs
{
    public ShowMessageInfo Info { get; } = info;
}
