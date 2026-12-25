using Aow.Engine;
using Aow.Game.Combat;
using Aow.Game.World.Map;
using Xunit.Sdk;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class EngineFixtureTests
{
    [Fact]
    public void StartupAndTestServicesUseTheSameIsolatedRootAndGamePack()
    {
        Assert.Equal(EngineFixture.Root, RtlHost.Files.CurrentDirectory);
        Assert.Equal(Path.Combine(EngineFixture.Root, "AoW.exe"), LegacyApplication.Application.ExeName.Replace('\\', Path.DirectorySeparatorChar));
        // The stored executable name itself takes the Delphi form on every platform.
        Assert.Equal(EngineFixture.Root.Replace('/', '\\') + "\\AoW.exe", LegacyApplication.Application.ExeName);
        Assert.Equal(EngineFixture.Root, EngineFixture.Engine.StartupDirectory.Replace('\\', Path.DirectorySeparatorChar).TrimEnd('\\', '/'));
        Assert.Same(EngineFixture.GamePack, EngineFixture.Engine.GamePack);
        _ = Assert.Throws<TrueException>(() => RtlHost.Files.FileExists(Path.Combine(Path.GetTempPath(), "outside-fixture")));
    }

    [Fact]
    public void SlotScopesSetAndRestoreTheSlots()
    {
        StrategicMap? previousMap = EngineFixture.Engine.StrategicMap;
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using (EngineFixture.UseMap(map))
        {
            Assert.Same(map, EngineFixture.Engine.StrategicMap);
        }
        map.Dispose();
        Assert.Same(previousMap, EngineFixture.Engine.StrategicMap);

        GamePack previousPack = EngineFixture.Engine.GamePack;
        using (EngineFixture.UsePack(null))
        {
            Assert.Null(EngineFixture.Engine.GamePackOrNull);
        }
        Assert.Same(previousPack, EngineFixture.Engine.GamePack);

        CombatMap? previousCombat = EngineFixture.Engine.CombatMap;
        using (EngineFixture.UseCombatMap(null))
        {
            CombatMap combat = new(null, holder: EngineFixture.Engine);
            Assert.Same(combat, EngineFixture.Engine.CombatMap);
            combat.Dispose();
            Assert.Null(EngineFixture.Engine.CombatMap);
        }
        Assert.Same(previousCombat, EngineFixture.Engine.CombatMap);
    }

    [Fact]
    public void CombatMapSlotFollowsEveryConstructionRouteAndDisposalClearsOnlyThatMap()
    {
        static void Check(CombatMap map)
        {
            Assert.Same(map, EngineFixture.Engine.CombatMap);
            map.SetOwner(null);
            map.Dispose();
            Assert.Null(EngineFixture.Engine.CombatMap);
        }

        Check(Assert.IsType<CombatMap>(EngineClass.Of<CombatMap>().CreateInstance(null, holder: EngineFixture.Engine)));
        Check(new CombatMap(EngineFixture.Engine, holder: EngineFixture.Engine));
        Check(new CombatMap(null, holder: EngineFixture.Engine));

        CombatMap older = new(null, holder: EngineFixture.Engine);
        CombatMap newer = new(null, holder: EngineFixture.Engine);
        older.SetOwner(null);
        older.Dispose();
        Assert.Same(newer, EngineFixture.Engine.CombatMap);
        newer.SetOwner(null);
        newer.Dispose();
        Assert.Null(EngineFixture.Engine.CombatMap);
    }

    [Fact]
    public void ScopesRestoreTheSlotAfterAnException()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        EngineFixture.SetMap(map);
        void ThrowInMapScope()
        {
            using IDisposable scope = EngineFixture.UseMap(null);
            Assert.Null(EngineFixture.Engine.StrategicMapOrNull);
            throw new InvalidOperationException("map scope");
        }

        _ = Assert.Throws<InvalidOperationException>(ThrowInMapScope);
        Assert.Same(map, EngineFixture.Engine.StrategicMap);
        EngineFixture.SetMap(null);
        map.Dispose();

        GamePack pack = EngineFixture.Engine.GamePack;
        void ThrowInPackScope()
        {
            using IDisposable scope = EngineFixture.UsePack(null);
            Assert.Null(EngineFixture.Engine.GamePackOrNull);
            throw new InvalidOperationException("pack scope");
        }

        _ = Assert.Throws<InvalidOperationException>(ThrowInPackScope);
        Assert.Same(pack, EngineFixture.Engine.GamePack);

        CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        void ThrowInCombatMapScope()
        {
            using IDisposable scope = EngineFixture.UseCombatMap(null);
            Assert.Null(EngineFixture.Engine.CombatMapOrNull);
            throw new InvalidOperationException("combat scope");
        }

        _ = Assert.Throws<InvalidOperationException>(ThrowInCombatMapScope);
        Assert.Same(combatMap, EngineFixture.Engine.CombatMap);
        combatMap.SetOwner(null);
        combatMap.Dispose();
        Assert.Null(EngineFixture.Engine.CombatMapOrNull);
    }
}
