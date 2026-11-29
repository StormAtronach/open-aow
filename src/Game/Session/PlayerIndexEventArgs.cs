namespace Aow.Game.Session;

/// <summary>The player index reported by a turn or player lifecycle event (issue 326).</summary>
public sealed class PlayerIndexEventArgs(sbyte playerIndex) : EventArgs
{
    public sbyte PlayerIndex { get; } = playerIndex;
}
