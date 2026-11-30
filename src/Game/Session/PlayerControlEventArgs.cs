namespace Aow.Game.Session;

/// <summary>The player control reported by StrategicMap.DayStarted (issue 326).</summary>
public sealed class PlayerControlEventArgs(PlayerControl playerControl) : EventArgs
{
    public PlayerControl PlayerControl { get; } = playerControl;
}
