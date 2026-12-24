// Translated from AoWTC.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

using Aow.Game.World.Map;

namespace Aow.Game.Combat;

// Inherited world-map level layout
public sealed class CombatMapLevel(CustomNode? owner) : MapLevel(owner)
{

    // AoWTC.pas:2173
    public new const int ClassId = 2_228_482;

    // AoWTC.pas:2178
    public override EngineClass MapFieldClass()
        // { Original uses the world-map field class. }
        => EngineClass.Of<MapField>();

}
