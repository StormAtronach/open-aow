// Translated from HSEngine.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.World;

// FdXImage, FdYImage (the image offset, ids 12 and 13), FdXmainP, FdYmainP (the main point, ids
// 14 and 15, part of the show priority offset)
public class MultiHexMapObjectResource : MapObjectResource
{
    public new const int ClassId = 65_877;

    public MultiHexMapObjectResource(CustomNode? owner) : base(owner)
    {
        SetMainPointOffsetX(16);
        SetMainPointOffsetY(32);
    }

    private int _mainPointOffsetX;
    private int _mainPointOffsetY;

    // MAPOBJ.PAS:1256
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ImageOffsetX = persister.Int32("ImageOffsetX", value: ImageOffsetX);
        ImageOffsetY = persister.Int32("ImageOffsetY", value: ImageOffsetY);
        _mainPointOffsetX = persister.Int32("MainPointOffsetX", value: _mainPointOffsetX);
        _mainPointOffsetY = persister.Int32("MainPointOffsetY", value: _mainPointOffsetY);
    }

    // MAPOBJ.PAS:1244
    public virtual void SetMainPointOffsetX(int offsetX)
    {
        _mainPointOffsetX = offsetX;
        CalculateShowPriorityOffset(_mainPointOffsetX, _mainPointOffsetY, Level);
    }

    // MAPOBJ.PAS:1250
    public virtual void SetMainPointOffsetY(int offsetY)
    {
        _mainPointOffsetY = offsetY;
        CalculateShowPriorityOffset(_mainPointOffsetX, _mainPointOffsetY, Level);
    }

    public int ImageOffsetX { get; private set; }
    public int ImageOffsetY { get; private set; }
    public int MainPointOffsetX { get => _mainPointOffsetX; set => SetMainPointOffsetX(value); }
    public int MainPointOffsetY { get => _mainPointOffsetY; set => SetMainPointOffsetY(value); }
}
