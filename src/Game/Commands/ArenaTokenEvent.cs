// Translated from Arena.pas.
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Commands;

// UnitIds
public class ArenaTokenEvent(CustomNode? owner) : StructureTokenEvent(owner)
{

    // Arena.pas:86
    public new const int ClassId = 133_294;

    public List<int> UnitIds { get; } = [];

    /// <summary>The stored default of <see cref="UnitIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int UnitIdsDefault { get; private set; }

    // Arena.pas:80
    public override void Dispose() => base.Dispose();

    // Arena.pas:89
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        UnitIdsDefault = persister.Int32List(name: "UnitIds", list: UnitIds, defaultValue: UnitIdsDefault);
    }
}
