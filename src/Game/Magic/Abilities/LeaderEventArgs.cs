namespace Aow.Game.Magic.Abilities;

/// <summary>The leader reported by StrategicMap.LeaderChanged (issue 326).</summary>
public sealed class LeaderEventArgs(Leader leader) : EventArgs
{
    public Leader Leader { get; } = leader;
}
