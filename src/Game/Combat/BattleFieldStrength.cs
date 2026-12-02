// Battle field strength totals summed across armies and cities on map fields (#349 group M6: 0x1108).

namespace Aow.Game.Combat;

/// <summary>Friendly and enemy strength totals accumulated from one or more sprites on a map field.</summary>
public readonly record struct BattleFieldStrength(int FriendlyStrength, int Strength)
{
    /// <summary>Sums two battle field strength totals.</summary>
    public static BattleFieldStrength operator +(BattleFieldStrength left, BattleFieldStrength right) => new(
        FriendlyStrength: left.FriendlyStrength + right.FriendlyStrength,
        Strength: left.Strength + right.Strength);
}
