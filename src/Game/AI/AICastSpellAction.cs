// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Spells;

namespace Aow.Game.AI;

public sealed class AICastSpellAction(CustomNode? owner) : EngineObject(owner)
{
    public int SourceUnitId { get; set; }
    public SpellId SpellId { get; set; }
    public int Priority { get; set; }
}
