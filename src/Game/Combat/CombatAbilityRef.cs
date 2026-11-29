// Translated from AoWTC.pas.

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat;

// { ot=1 }
public class CombatAbilityRef
{
    public AbilityId Ability { get; set; }
    public SpellId? Spell { get; set; } = null;
}
