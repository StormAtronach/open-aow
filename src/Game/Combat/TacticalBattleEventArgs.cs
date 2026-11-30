namespace Aow.Game.Combat;

/// <summary>The tactical battle reported by CombatMap.BattleStarted or BattleEnding (issue 326).</summary>
public sealed class TacticalBattleEventArgs(TacticalBattle battle) : EventArgs
{
    public TacticalBattle Battle { get; } = battle;
}
