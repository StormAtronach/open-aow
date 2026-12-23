// Translated from CombatStructure.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.World.Terrain;

public class CombatStructureResource(CustomNode? owner) : CombatFixedImageLibraryTerrain.Resource(owner)
{

    // CombatStructure.pas:256
    public new const int ClassId = 2_229_511;

    // CombatStructure.pas:262
    public override int ResourceUserClassId() => 2_229_510;

    // CombatStructure.pas:259
    public override string ResourceEditName() => "Combat Structure";

}
