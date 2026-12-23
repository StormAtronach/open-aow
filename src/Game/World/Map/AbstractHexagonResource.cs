// Translated from HSEngine.pas.
using Aow.Engine.Nodes;

namespace Aow.Game.World.Map;

public class AbstractHexagonResource : MapObjectResource
{

    public AbstractHexagonResource(CustomNode? owner) : base(owner) => SetLevel(0);

    // MAPOBJ.PAS:781
    public override void RegisterWithControlsAfterChildren()
    {
        base.RegisterWithControlsAfterChildren();
        HexControl?.RegisterResource(this);
    }

    // MAPOBJ.PAS:776. Null for a resource that registers with no control.
    public virtual HexControl? HexControl => Engine.GamePack.HexControl;

    public override MapObjectResourceTerrainControl? TerrainControl => HexControl;

}
