#nullable disable warnings
// Translated from AoWTC.pas.
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Combat;

// MoveType. Ability. Spell. Value. GroupValue. UnitHexSprite. Target. X. Y
public class BattleAIMove
{
    public BattleAIMoveType MoveType { get; init; }
    public AbilityId Ability { get; init; }
    public SpellId? Spell { get; init; } = null;
    public int Value { get; set; }
    public int GroupValue { get; set; }
    public TacticalBattleUnitHexSprite? UnitHexSprite { get; init; }
    public CombatObject? Target { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
}
