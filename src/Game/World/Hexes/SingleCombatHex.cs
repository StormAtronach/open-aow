// Translated from SingleCombatHex.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.World.Hexes;

public class SingleCombatHex(CustomNode? owner) : AbstractHexagon(owner)
{

    // SingleCombatHex.pas:41
    public new const int ClassId = 2_229_534;

    // SingleCombatHex.pas:47
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
        int difference = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TSingleCombatHexagon.Show");
        int difference2 = TacticalArithmetic.Subtract(difference, right: 8, procedure: "TSingleCombatHexagon.Show");
        x = difference2;
        TacticalArithmetic.SubtractFrom(ref y, amount: pixelYSurface, procedure: "TSingleCombatHexagon.Show");
        // The hexagon resources of the game set all have image sequences, and the first slot holds one.
        ImageSequence sequence = base.Resource.ImageSequenceList!.GetImageSequence(0)!;
        ImageDraw.Required(sequence.ImageLibrary, index: sequence.ImageIndex).Show(x, y, lockedSurface);
    }

    // SingleCombatHex.pas:44
    public override MapObjectResourceList GetResourceList(GameEngine engine) => engine.GamePack.CombatResources;

    public new class Resource(CustomNode? owner) : AbstractHexagonResource(owner)
    {
        // SingleCombatHex.pas:76
        public override void PlaceOptionsAfterChildren(PlaceOptionsQuery query)
        {
            base.PlaceOptionsAfterChildren(query);
            query.Options = PlaceOptions.Brush | PlaceOptions.DropWhileDown;
        }

        // SingleCombatHex.pas:59
        public new const int ClassId = 2_229_535;

        // SingleCombatHex.pas:79
        public override int ResourceUserClassId() => SingleCombatHex.ClassId;

        // SingleCombatHex.pas:65
        public override void SetLevel(int value) => base.SetLevel(0);

        // SingleCombatHex.pas:70
        public override HexControl? HexControl => null;

        // SingleCombatHex.pas:62
        public override string ResourceEditName() => "Combat Single Hexagon";

    }
}
