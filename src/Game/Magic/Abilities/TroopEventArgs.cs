namespace Aow.Game.Magic.Abilities;

/// <summary>The troop reported by StrategicMap.UnitChanged or UnitDestroyed (issue 326).</summary>
public sealed class TroopEventArgs(Troop? troop) : EventArgs
{
    public Troop? Troop { get; } = troop;
}
