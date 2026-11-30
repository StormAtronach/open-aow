namespace Aow.Game.Combat;

/// <summary>The battle reported by StrategicMap.CombatTriggered (issue 326).</summary>
public sealed class BattleEventArgs(Battle battle) : EventArgs
{
    public Battle Battle { get; } = battle;
}
