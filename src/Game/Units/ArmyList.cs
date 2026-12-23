// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Session;

namespace Aow.Game.Units;

public sealed class ArmyList(CustomNode? owner) : ObservableEventList(owner)
{
    // The player constructor sets it right after it creates the list.
    public Player Player { get; set; } = null!;

    // Player.PAS:6
    public Army this[int index] => GetChild<Army>(index);
}
