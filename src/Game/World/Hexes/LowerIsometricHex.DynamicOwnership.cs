
namespace Aow.Game.World.Hexes;

public partial class LowerIsometricHex
{
    public override void UpdateTransitions() => UpdateTransitionCore(typeof(LowerIsometricHex), isWater: false);
}
