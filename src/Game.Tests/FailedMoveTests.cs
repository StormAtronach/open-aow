using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 657: moves that throw on the map of a played save. A group whose targets change can still move
/// (deviations.md section 153), and a search that throws does not lock the path finder (section 154).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FailedMoveTests
{
    // A field that throws whenever a path search asks for its cost.
    private sealed class ThrowingSprite() : HexSprite(null!)
    {
        public override void CanMoveOn(in HexSpriteMoveOnInfo info, ref HexSpriteMoveOnResult moveResult)
            => throw new InvalidOperationException("planted");
    }

    // The first two targets throw and the third one is good, as for a group that draws its target at random.
    [InstalledManifestFact(playedSave: true)]
    public void AGroupWhoseThirdTargetIsGoodMovesThere()
    {
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        PlayerId playerId = PlayerId.Player1;
        (ArmyHexSprite sprite, int unitIndex, MapCoordinate target) = InvariantFlowTests.FindSplittableArmyAndEmptyNeighbor(map, player: map.Players[playerId]);
        Troop troop = sprite.Army.Units[unitIndex];
        troop.SetMovePoints(troop.Moves);
        AIGroup group = map.AIGroupManager.CreateGroup(playerId, relation: -1, behavior: GroupBehavior.Aggressive);
        Assert.True(group.AddUnit(troop));
        using AIGroupControl groupControl = new(null) { Holder = session.Engine, Group = group };
        groupControl.Activate();
        AIMoveExecutor executor = groupControl.MoveExecutor;

        using (new ThrowingField(map, location: target, holder: session.Engine))
        {
            for (int failure = 0; failure < 2; failure++)
            {
                Plan(groupControl, target);
                Assert.True(executor.HasFailed);
                Assert.False(group.Status.Contains(AIGroupStatuses.Done));
                Assert.Equal(0, actual: groupControl.State);
            }
        }

        Plan(groupControl, target);
        for (int frame = 0; frame < 100 && executor.Process(); frame++)
        {
            session.DrainPlayer(playerId);
        }

        Assert.False(executor.HasFailed);
        Assert.Equal(target, actual: troop.GetLocation());
        Assert.Empty(session.Reported);
    }

    private static void Plan(AIGroupControl groupControl, MapCoordinate target)
    {
        groupControl.State = 5;
        groupControl.SetupME();
        groupControl.ExecuteME(target.X, target.Y, mapLevel: target.MapLevel);
    }

    // The original leaves the path finder locked, and every later search of the map fails.
    [InstalledManifestFact(playedSave: true)]
    public void ASearchThatThrowsLeavesThePathFinderFree()
    {
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        MoveControl moveControl = map.MoveControl;
        (ArmyHexSprite sprite, int unitIndex, MapCoordinate target) = InvariantFlowTests.FindSplittableArmyAndEmptyNeighbor(map, player: map.Players[PlayerId.Player1]);
        MapCoordinate source = sprite.Army.Location;

        MoveControlSettings NewSettings(MapCoordinate from)
        {
            MoveControlSettings settings = new(null) { Holder = sprite, Player = sprite.Army.Player, ArmyHexSprite = sprite, Selection = 1 << unitIndex };
            settings.SetSourcePosition(from);
            settings.SetDestinationPosition(target);
            settings.MovePointTable = sprite.Army.CreateMovePointTable(settings.Selection);
            return settings;
        }

        void AssertThrowsAndIsFree(Action<MoveControlSettings> search, MapCoordinate? from = null, bool isPlanted = true)
        {
            using (new ThrowingField(map, location: target, holder: session.Engine))
            {
                Exception exception = Assert.ThrowsAny<Exception>(() => search(NewSettings(from ?? source)));
                Assert.Equal(isPlanted, actual: exception.Message == "planted");
            }

            MoveControlSettings nextSettings = NewSettings(source);
            moveControl.ProcessMove(nextSettings);
            Assert.Equal(2, actual: nextSettings.Path.Count);
        }

        AssertThrowsAndIsFree(moveControl.ProcessMove);
        AssertThrowsAndIsFree(settings => moveControl.CanMove(settings, mode: CanMoveModes.Fast));
        AssertThrowsAndIsFree(settings => moveControl.CanMove(settings, mode: CanMoveModes.Exact));
        // The path starts at a field that no search reached.
        AssertThrowsAndIsFree(settings => moveControl.CalculatePath(settings, path: [], X: -5, Y: -5, L: 0), isPlanted: false);
        // The level of the source is not on the map.
        AssertThrowsAndIsFree(settings => moveControl.Activate(settings), from: source with { MapLevel = 50 }, isPlanted: false);
        // The target finder drives the path finder over several frames.
        AssertThrowsAndIsFree(settings =>
        {
            using AIMoveTargetSelector selector = new(null) { Holder = session.Engine };
            _ = selector.SetupArmy(sprite, selection: 1 << unitIndex);
            map.SynchronizeBegin();
            try
            {
                map.AIExecutor.UseProcessTime(-1_000);
                for (int step = 0; step < 10; step++)
                {
                    _ = selector.ProcessStates();
                }
            }
            finally
            {
                map.SynchronizeEnd();
            }
        });
    }

    private sealed class ThrowingField : IDisposable
    {
        private readonly MapField _field;
        private readonly int _fieldFlags;
        private readonly ThrowingSprite _sprite;

        public ThrowingField(StrategicMap map, MapCoordinate location, EngineObject holder)
        {
            _field = map.MapContainer.GetFieldMapCoordinate(location);
            _fieldFlags = _field.FieldFlags;
            _sprite = new ThrowingSprite { Holder = holder };
            _ = _field.AddHexSprite(_sprite, hexNumber: 0);
            _field.FieldFlags |= MapField.MoveOnFlag;
        }

        public void Dispose()
        {
            _ = _field.RemoveChild(_sprite);
            _sprite.Dispose();
            _field.FieldFlags = _fieldFlags;
        }
    }
}
