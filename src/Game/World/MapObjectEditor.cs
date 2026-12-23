// Translated from AoWE.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.World;

public sealed class MapObjectEditor(CustomNode? owner) : EngineObjectEditor(owner), IEngineObjectEditorClass
{

    // Army.PAS:5753
    public static new int EditorClassId => 65_878;

}
