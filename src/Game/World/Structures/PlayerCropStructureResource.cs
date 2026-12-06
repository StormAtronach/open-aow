#nullable disable warnings
// Translated from Crops.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Game.World.Map;

namespace Aow.Game.World.Structures;

// CropLocations
public class PlayerCropStructureResource(CustomNode owner) : PlayerStructureResource(owner)
{

    // Crops.pas:599
    public new const int ClassId = 131_919;

    public UInt16List? CropLocations { get; private set; }

    // Crops.pas:592
    public override void Dispose()
    {
        CropLocations = null;
        base.Dispose();
    }

    // Crops.pas:605
    public override void AttachToEngineAfterChildren(GameEngine engine)
    {
        base.AttachToEngineAfterChildren(engine);
        CropLocations = TerrainList.CreateSurroundingHexNumberTable();
    }

    // Crops.pas:602
    public override int ResourceUserClassId() => PlayerCropStructure.ClassId;

}
