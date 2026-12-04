// Map field combat strike target interface (#349 group M10).
using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

namespace Aow.Game.World.Map;

/// <summary>
/// A sprite on a combat map field that responds to area ability strikes, area spell strikes,
/// or combat fire damage during a <see cref="MapField"/> walk. Topmost implementers declare
/// handled members <c>public virtual</c> and subclasses override them.
/// </summary>
public interface ICombatStrikeTarget
{
    /// <summary>Applies an area ability strike from <paramref name="ability"/> on <paramref name="visit"/>.</summary>
    void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit) { }

    /// <summary>Applies an area spell strike from <paramref name="spell"/> on <paramref name="visit"/>.</summary>
    void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit) { }

    /// <summary>Applies combat fire turn damage on <paramref name="visit"/>.</summary>
    void TakeFireDamage(MapFieldVisit visit) { }
}
