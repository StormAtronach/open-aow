using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// A fresh strategic map installed as the engine's map for one test, with a unit table the test
/// fills. Disposing it restores the previous map and disposes this one.
/// </summary>
internal sealed class UnitMapScope : IDisposable
{
    private readonly IDisposable _previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

    public UnitMapScope()
    {
        Map = new StrategicMap(null, holder: EngineFixture.Engine);
        EngineFixture.SetMap(Map);
    }

    public StrategicMap Map { get; }

    /// <summary>Registers <paramref name="troop"/> in the map's unit table and returns it.</summary>
    public T Register<T>(T troop) where T : Troop
    {
        Map.UnitControl.RegisterUnit(troop);
        return troop;
    }

    public void Dispose()
    {
        _previousScope.Dispose();
        Map.Dispose();
    }
}
