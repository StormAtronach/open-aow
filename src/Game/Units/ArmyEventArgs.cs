namespace Aow.Game.Units;

/// <summary>The army reported by a strategic map event (issue 326).</summary>
public sealed class ArmyEventArgs(Army? army) : EventArgs
{
    public Army? Army { get; } = army;
}
