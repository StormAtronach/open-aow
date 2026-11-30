// Storm damage totals summed across armies on map fields (#349 group M4: 0x1151).

namespace Aow.Game.Combat;

/// <summary>Friendly and enemy storm damage and value totals accumulated from one or more armies.</summary>
public readonly record struct StormDamage(int FriendlyValue, int EnemyValue, int FriendlyDamage, int EnemyDamage)
{
    /// <summary>Sums two storm damage totals.</summary>
    public static StormDamage operator +(StormDamage left, StormDamage right) => new(
        FriendlyValue: left.FriendlyValue + right.FriendlyValue,
        EnemyValue: left.EnemyValue + right.EnemyValue,
        FriendlyDamage: left.FriendlyDamage + right.FriendlyDamage,
        EnemyDamage: left.EnemyDamage + right.EnemyDamage);
}
