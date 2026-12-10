#nullable disable warnings

using Aow.Game.Draw;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Army.PAS:3316. A direction past the sequence count calls System.@Assert at 0x55791523.
// The file is D:\AoWDev\AoWE\inc\Army.PAS, the message is Invalid Unit Index, and the line is 67561.
[Collection("Engine")]
[EngineState]
public sealed class ArmyHexSpriteShowTests
{
    [Fact]
    public void DirectionPastTheSequenceCountCallsTheBinaryAssert()
    {
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: engine);
        MapField field = new(null) { Holder = engine };
        ArmyHexSprite sprite = new(field) { Holder = engine };
        try
        {
            sprite.UnitGraphicsResource = new UnitGraphicsResource(null) { Holder = engine };
            sprite.Direction = 8;
            field.SetFogCount(1);
            using IDisposable scope = EngineFixture.UseMap(map);
            AssertionFailedException error = Assert.Throws<AssertionFailedException>(
                () => sprite.Show(0, pixelYSurface: 0, lockedSurface: default));
            Assert.Equal(@"Invalid Unit Index (D:\AoWDev\AoWE\inc\Army.PAS, line 67561)", error.Message);
        }
        finally
        {
            StrategicMap? previous = engine.StrategicMap;
            StrategicMap destroying = new(null, holder: engine) { Status = HexSpriteMapStatuses.Destroying };
            EngineFixture.SetMap(destroying);
            UnitGraphicsResource resource = sprite.UnitGraphicsResource;
            sprite.SetOwner(null);
            sprite.Dispose();
            resource?.Dispose();
            field.Dispose();
            map.Dispose();
            EngineFixture.SetMap(previous);
            destroying.Dispose();
        }
    }
}
