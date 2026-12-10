// Translated from ItemExpS.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.Events;

// ItemIds, Messages, Title, Location
public partial class ItemExplorationSiteEventLog(CustomNode owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    // ItemExpS.pas:201
    public new const int ClassId = 132_085;

    public List<int> ItemIds { get; } = [];

    /// <summary>The stored default of <see cref="ItemIds"/>, 0 from the constructor. A load keeps a different one.</summary>
    public int ItemIdsDefault { get; set; }

    public DelphiStringList Messages { get; } = [];

    public string Title { get; set; } = "";

    public MapCoordinate Location { get; internal init; }

    // ItemExpS.pas:194
    public override void Dispose() => base.Dispose();

    // ItemExpS.pas:204
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ItemIdsDefault = persister.Int32List(name: "ItemIds", list: ItemIds, defaultValue: ItemIdsDefault);
        persister.Lines(name: "Messages", lines: Messages);
        Title = persister.String("Title", value: Title);
    }
}
