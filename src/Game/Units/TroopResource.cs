#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

// UnitGraphicsResourceIndex
public class TroopResource(CustomNode? owner) : EngineResource(owner), IEditorDropTarget, IEditorPlacement
{
    public int UnitGraphicsResourceIndex { get; private set; }

    // UnitRes.PAS:37
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        UnitGraphicsResourceIndex = persister.Int32("UnitGraphicsResourceIndex", value: UnitGraphicsResourceIndex);
    }

    // UnitRes.PAS:69
    public virtual void EditDropAfterChildren(EditorDrop drop) => EditDrop(drop);

    // UnitRes.PAS:70
    public virtual void PlaceOptionsAfterChildren(PlaceOptionsQuery query) => query.Options = PlaceOptions.ShowPlaceHexSprite;

    // UnitRes.PAS:48
    public void EditDrop(EditorDrop drop)
    {
        MapContainer map = drop.Map;
        int hexLevel = drop.Level;
        HexGeometry.PixelToHex(drop.PixelX, vertical: drop.PixelY, out int hexX, out int hexY);
        drop.IsPlaced = hexX >= 0 && hexY >= 0 && hexX < map.Width && hexY < map.Height && DropUnit(hexX, hexY, hexLevel);
    }

    // UnitRes.PAS:29
    public virtual LibraryImage? GetCellImage() => GetPreviewImage();

    // UnitRes.PAS:44
    public virtual bool DropUnit(int hexX, int hexY, int hexLevel) => false;

    // UnitRes.PAS:19
    public virtual LibraryImage? GetPreviewImage()
    {
        UnitGraphicsResource? resource = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(UnitGraphicsResourceIndex);
        return resource?.GetCellImage();
    }

    // UnitRes.PAS:9
    public virtual LibraryImage? GetFace()
    {
        UnitGraphicsResource? resource = GetEngine().GamePack.UnitGraphicsResources.GetUnitGraphicsResource(UnitGraphicsResourceIndex);
        return resource?.GetFaceImage();
    }

    // UnitRes.PAS:5
    public virtual int GetObtainValue() => 0;

    // UnitRes.PAS:33
    public void SetUnitGraphicsResourceIndex(int value) => UnitGraphicsResourceIndex = value;

    // UnitRes.PAS:62
    public override string ResourceEditName() => "Unit";

}
