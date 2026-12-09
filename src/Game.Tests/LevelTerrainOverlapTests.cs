using Aow.Game.Draw.Animations;
using Aow.Game.World;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Level Terrain plays its cast animation on the target field, then asks a mountain whether that
// field can take another mountain. The field list holds every hex sprite, and the animation is one.
public sealed class LevelTerrainOverlapTests
{
    [Fact]
    public void ValidMountainOverlapSkipsAnAnimationChild()
    {
        MapField field = new(null);
        ImageSequenceAnimation animation = new(null);
        _ = field.AddHexSprite(animation, hexNumber: 0);
        MountainMapObject mountain = new(null!);
        bool valid = mountain.ValidMountainOverlap(field, overlay: 0);
        Assert.True(valid);
    }
}
