using Aow.Game.Draw;
namespace Aow.Game.Combat;

/// <summary>The combat unit sprite reported by CombatMap.UnitChanged (issue 326).</summary>
public sealed class TacticalBattleUnitEventArgs(TacticalBattleUnitHexSprite? unitSprite) : EventArgs
{
    public TacticalBattleUnitHexSprite? UnitSprite { get; } = unitSprite;
}
