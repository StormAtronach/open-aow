// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;

using Aow.Game.World.Structures;

namespace Aow.Game.AI.Groups;

public sealed class AIGroupProduction(CustomNode? owner) : EngineObject(owner)
{
    // The list of productions sets both in the initializer.
    public Troop Troop { get; init; } = null!;
    public ProductionControl Control { get; init; } = null!;
}
