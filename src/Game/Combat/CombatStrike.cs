// Combat strike context passed across sprites during a tactical battle strike (#349 group M10).
namespace Aow.Game.Combat;

/// <summary>
/// Carries the attacking unit and shared impact-sound state across one or more
/// <see cref="World.Map.MapField"/> visits during a combat strike.
/// </summary>
public sealed class CombatStrike(CombatUnit attacker, bool singleImpactSound = false)
{
    /// <summary>Attacking unit that triggered the strike.</summary>
    public CombatUnit Attacker { get; } = attacker;

    /// <summary>True when only the first wall or structure hit plays an impact sound (Tremors).</summary>
    public bool SingleImpactSound { get; } = singleImpactSound;

    /// <summary>Set after the first wall, structure, or destructible terrain handles a single-sound strike.</summary>
    public bool SoundPlayed { get; set; }
}
