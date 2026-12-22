#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWTC.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw.Images;
using Aow.Game.World.Map;

namespace Aow.Game.Draw;

// Frame. OffsetX. OffsetY
public sealed class TacticalBattleBloodHexSprite(CustomNode owner) : SingleHexSprite(owner)
{
    public new const int ClassId = 2_228_487;

    public int Frame { get; set; }
    public int OffsetX { get; set; }
    public int OffsetY { get; set; }

    // AoWTC.pas:6393
    public override int Level => 26;

    // AoWTC.pas:6398
    public override int GetShowPriority()
    {
        int sum3 = TacticalArithmetic.Add(OffsetY << 13, right: 1_744_830_464, procedure: "TCBloodHS.GetShowPriority");
        int sum4 = TacticalArithmetic.Add(sum3, right: OffsetX, procedure: "TCBloodHS.GetShowPriority");
        return sum4;
    }

    // AoWTC.pas:6403
    public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
    {
        ImageSequence sequence = GamePack.Current.ImageSequences.ImageSequences[4];
        HexGeometry.HexToPixel(Owner.HexX, Owner.HexY, out int x, out int y);
        if (sequence is not null)
        {
            int frame = sequence.GetUnloopedFrameIndex(Frame);
            int difference2 = TacticalArithmetic.Subtract(y, right: pixelYSurface, procedure: "TCBloodHS.Show");
            int sum2 = TacticalArithmetic.Add(difference2, right: OffsetY, procedure: "TCBloodHS.Show");
            int difference = TacticalArithmetic.Subtract(x, right: pixelXSurface, procedure: "TCBloodHS.Show");
            int sum = TacticalArithmetic.Add(difference, right: OffsetX, procedure: "TCBloodHS.Show");
            ImageDraw.Required(sequence.ImageLibrary, index: frame).ShowClipped(sum, sum2, lockedSurface);
        }
    }

    // AoWTC.pas:6414
    public override void Activate() => base.Activate();

    // AoWTC.pas:6383
    public override void Deactivate() => base.Deactivate();
}
