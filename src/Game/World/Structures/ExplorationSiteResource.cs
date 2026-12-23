// Translated from ExploreS.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Units;

namespace Aow.Game.World.Structures;

// FDefenderCollections, the available defender army compositions
public class ExplorationSiteResource : StructureResource
{
    public ExplorationSiteResource(CustomNode? owner) : base(owner)
    {
        DefenderCollections = new UnitIndexListCollection();
        TerrainBound = false;
    }

    // ExploreS.pas:373
    public new const int ClassId = 132_034;

    public UnitIndexListCollection DefenderCollections { get; }

    // ExploreS.pas:364
    public override void Dispose()
    {
        DefenderCollections.Dispose();
        base.Dispose();
    }

    // ExploreS.pas:376
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.UnitIndexListCollection(name: "DefenderCollections", collection: DefenderCollections);
    }

    // ExploreS.pas:382
    public override int ResourceUserClassId() => ExplorationSite.ClassId;

    // ExploreS.pas:370
    public override string ResourceEditName() => "";

}
