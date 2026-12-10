#nullable disable warnings
// Translated from AoWVideoDlg.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.UI.Dialogs;
using Aow.Rtl;

namespace Aow.Game.Session;

// image library, path text, description, position, paths, pages, map kind
public sealed class WorldMapCampaignScenario : CampaignScenario
{
    // AoWVideoDlg.pas:304
    public new const int ClassId = 2_248_705;

    public string ImageLibrary { get; private set; } = "";
    public string PathDescription { get; private set; } = "";
    public string Description { get; private set; } = "";

    public int MapX { get; private set; }
    public int MapY { get; private set; }

    /// <summary>The scenario ids of the paths out of this scenario, in stored order (path 3 is the one taken after a path).</summary>
    public List<int> Paths { get; }

    /// <summary>
    /// The stored default of <see cref="Paths"/> (Delphi <c>TIntegerList.Default</c>), -1 from the
    /// constructor. A path past the stored ones reads it, and a write past the end fills the gap with it.
    /// </summary>
    public int PathsDefault { get; private set; } = -1;
    public WMCampaignScenarioPageList IntroPages { get; }
    public WMCampaignScenarioPageList OutroPages { get; }

    public int MapKind { get; private set; }

    // AoWVideoDlg.pas:295
    public override void Dispose()
    {
        IntroPages?.Dispose();
        OutroPages?.Dispose();
        base.Dispose();
    }

    // AoWVideoDlg.pas:308
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        // The original ReadWrite leaves out the image library under text only (the translate stream).
        if (!persister.Translating())
        {
            ImageLibrary = persister.String("ImageLibrary", value: ImageLibrary);
        }

        PathDescription = persister.String("PathDescription", value: PathDescription);
        Description = persister.String("Description", value: Description);
        // Delphi TWMCampaignScenario.F_WMCampaignScenario_20 (id 15) is always false (omitted) and never read.
        persister.Skip("UnknownFlag");
        MapX = persister.Int32("MapX", value: MapX);
        MapY = persister.Int32("MapY", value: MapY);
        persister.Object("IntroPages", objectValue: IntroPages);
        persister.Object("OutroPages", objectValue: OutroPages);
        PathsDefault = persister.Int32List(name: "Paths", list: Paths, defaultValue: PathsDefault);
        MapKind = persister.RawByte("MapKind", value: MapKind.TruncateToByte());
    }

    // AoWVideoDlg.pas:278
    public WorldMapCampaignScenario(CustomNode? owner) : base(owner)
    {
        IntroPages = new WMCampaignScenarioPageList(null) { Holder = CreationHolder() };
        OutroPages = new WMCampaignScenarioPageList(null) { Holder = CreationHolder() };
        for (int i = 0; i <= 9; i++)
        {
            _ = new CampaignScenarioPage(IntroPages);
            _ = new CampaignScenarioPage(OutroPages);
        }

        Paths = [];
    }

    /// <summary>
    /// The path at <paramref name="index"/>. A scenario that stores fewer paths reads
    /// <see cref="PathsDefault"/> past them, as <c>TIntegerList.Get</c> does.
    /// </summary>
    public int GetPath(int index) => Paths.ItemOrDefault(index, defaultValue: PathsDefault);

    /// <summary>
    /// Sets the path at <paramref name="index"/>. A write past the stored paths grows the list and
    /// fills the gap with <see cref="PathsDefault"/>, as <c>TIntegerList.Put</c> does.
    /// </summary>
    public void SetPath(int index, int value) => Paths.SetGrowing(index, value: value, fill: PathsDefault);
}
