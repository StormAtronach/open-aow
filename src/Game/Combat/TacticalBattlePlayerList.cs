// Translated from AoWTC.pas.

namespace Aow.Game.Combat;

// Players
public sealed class TacticalBattlePlayerList
{
    public CombatPlayerList? Players { get; set; }

    // AoWTC.pas:6426
    public int GetCount() => Players is not null ? Players.GetCount() : 0;

    // AoWTC.pas:6431
    // The combat map sets the players with its battle, and only a battle has players to ask for.
    public TacticalBattlePlayer GetPlayers(sbyte index) => Players!.GetPlayers<TacticalBattlePlayer>(index);

}
