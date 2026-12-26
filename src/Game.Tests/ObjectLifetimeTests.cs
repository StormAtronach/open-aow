using System.Runtime.CompilerServices;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Spells;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

// The units once stored object references as integer ids, and the id table kept every mapped object
// alive until Free. The lists and phases now hold or read the object
// itself, so an object its owner releases becomes garbage with no Free.
[Collection("Engine")]
[EngineState]
public sealed class ObjectLifetimeTests
{
    private static void Collect()
    {
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    // One predicted round: the attacker lists the target in FTargets, copies it to its round
    // targets and hits it. The owner frees the attacker and nothing frees the target.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Attacker, WeakReference Target) PredictRound()
    {
        CombatPredictorUnit attacker = new() { Enabled = 1, Targets = [] };
        CombatPredictorUnit target = new() { Enabled = 1, HitPoints = 10, CpuId = 7 };
        attacker.Targets.Add(new PredictorTarget(target, CombatValue: 4, CpuId: target.CpuId, Priority: 0));
        attacker.SetupRoundTargets(0);
        attacker.SortRoundTargets();
        Assert.Same(target, attacker.RoundTargets[0].Unit);
        Assert.Equal(4, target.IncomingCombatValue);
        Assert.True(attacker.ExecuteRound());
        Assert.Equal(6, target.HitPoints);
        (WeakReference, WeakReference) result = (new WeakReference(attacker), new WeakReference(target));
        attacker.Dispose();
        return result;
    }

    [Fact]
    public void PredictorUnitsAreCollectibleOnceTheirOwnerReleasesThem()
    {
        (WeakReference? attacker, WeakReference? target) = PredictRound();
        Collect();
        Assert.False(attacker.IsAlive);
        Assert.False(target.IsAlive);
    }

    // AddTarget records each side in the other's list. The owner frees the attacker and lets the
    // target go without Free.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Attacker, WeakReference Target) Target()
    {
        using OwningNode owner = new(null) { Holder = EngineFixture.Engine };
        CombatObject attacker = new(owner);
        CombatObject target = new(owner);
        attacker.AddTarget(target, combatValue: 5, wallCombatValue: 0, damageValue: 2);
        Assert.Equal(0, attacker.Targets.FindIndex(target, match: static (sought, entry) => ReferenceEquals(entry.Target, sought)));
        Assert.Equal(0, target.TargetedBy.FindIndex(attacker, match: static (sought, entry) => ReferenceEquals(entry.Attacker, sought)));
        Assert.Equal(5, target.IncomingCombatValue);
        attacker.RemoveTarget(target);
        Assert.Equal(-1, target.TargetedBy.FindIndex(attacker, match: static (sought, entry) => ReferenceEquals(entry.Attacker, sought)));
        attacker.AddTarget(target, combatValue: 3, wallCombatValue: 0, damageValue: 1);
        (WeakReference, WeakReference) result = (new WeakReference(attacker), new WeakReference(target));
        attacker.Dispose();
        target.SetOwner(null);
        Assert.Equal(0, owner.Count);
        return result;
    }

    [Fact]
    public void CombatObjectsAreCollectibleOnceTheirOwnerReleasesThem()
    {
        (WeakReference? attacker, WeakReference? target) = Target();
        Collect();
        Assert.False(attacker.IsAlive);
        Assert.False(target.IsAlive);
    }

    // The particle reads its instance number as the brightness phase while it draws. The Earth
    // Mastery spell has no cast images under the test host, so the draw stops after the phase and
    // blits nothing. The particle goes with no Free.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowParticle()
    {
        WorldEffectHexSprite particle = new(null) { Holder = EngineFixture.Engine, EffectType = WorldEffectType.EMParticle, Frame = 0 };
        particle.Path.Add(new Point3D { X = 1, Y = 2, Z = 3 });
        RtlHost.Dialogs = null;
        particle.Show(0, 0, lockedSurface: default);
        return new WeakReference(particle);
    }

    // The review of issue 335. The map and the battle leave their slots of the engine when they end. A sprite
    // that is disposed after that, or a second time, asks for neither of them.
    [Fact]
    public void ASecondDisposalAfterTheEndOfTheBattleAndTheMapThrowsNothing()
    {
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        CombatMap battle = new(null, holder: engine);
        BattleEffectSprite battleEffect = battle.AddEffect(BattleEffectType.CloudPuff);
        WorldEffectHexSprite worldEffect = map.AddEffect(WorldEffectType.EMParticle);
        TacticalBattleCorpseHexSprite corpse = new(null) { Holder = engine };
        TacticalBattleItemHexSprite items = new(null) { Holder = engine };
        BirdsViewHexSprite birdsView = new(null) { Holder = engine };
        ConcealAreaHexSprite concealArea = new(null) { Holder = engine };
        WatcherHexSprite watcher = new(null) { Holder = engine };
        battle.Dispose();
        map.Dispose();
        EngineFixture.SetMap(null);
        Assert.Null(engine.CombatMapOrNull);
        Assert.Null(engine.StrategicMapOrNull);

        for (int i = 0; i < 2; i++)
        {
            battleEffect.Dispose();
            worldEffect.Dispose();
            corpse.Dispose();
            items.Dispose();
            birdsView.StopAnimation();
            concealArea.StopAnimation();
            watcher.StopAnimation();
            watcher.Dispose();
        }

        Assert.Null(items.ItemsOrNull);
    }

    // The objects of a battle map can be disposed after their battle has left its slot of the engine.
    [Fact]
    public void ABattleMapObjectThatIsDisposedAfterItsBattleThrowsNothing()
    {
        GameEngine engine = EngineFixture.Engine;
        CombatMap battle = new(null, holder: engine);
        FleeLocation fleeLocation = new(null) { Holder = engine };
        CenterViewLocation centerView = new(null) { Holder = engine };
        fleeLocation.Activate();
        centerView.Activate();
        Assert.Same(centerView, battle.CenterViewLocation);
        battle.Dispose();
        Assert.Null(engine.CombatMapOrNull);

        fleeLocation.Dispose();
        centerView.Dispose();

        Assert.False(fleeLocation.Status.Contains(MapObjectStatuses.Activated));
        Assert.False(centerView.Status.Contains(MapObjectStatuses.Activated));
    }

    [Fact]
    public void APoolThatEndsItsTourAfterTheMapThrowsNothing()
    {
        GameEngine engine = EngineFixture.Engine;
        StrategicMap map = new(null, holder: engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        ReflectingPool pool = new(null) { Holder = engine };
        pool.ActivatePoolCentering();
        map.Dispose();
        EngineFixture.SetMap(null);
        Assert.Null(engine.StrategicMapOrNull);

        pool.DeactivatePoolCentering();
        pool.DeactivatePoolCentering();
    }

    [Fact]
    public void DrawnEffectsAreCollectibleOnceDropped()
    {
        SpellControl control = EngineFixture.Engine.GamePack.SpellControl;
        EarthMastery spell = new(null, holder: EngineFixture.Engine);
        control.RegisterSpell(spell);
        WeakReference particle;
        try
        {
            Assert.Null(control[SpellId.EarthMastery].CastImages.GetImageSequence(0));
            particle = ShowParticle();
        }
        finally
        {
            control.UnregisterSpell(spell);
            spell.Dispose();
        }
        Collect();
        Assert.False(particle.IsAlive);
    }
}
