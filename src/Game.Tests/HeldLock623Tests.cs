using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;
using Microsoft.Extensions.Logging;
using ErrorList = Aow.Game.Tests.TokenEventFailureTests.ErrorList;
using NetworkWorld = Aow.Game.Tests.NetworkTroopHoldTests.NetworkWorld;

namespace Aow.Game.Tests;

// Issue 623 (docs/specs/deviations.md sections 270 to 274). The step between a raised count and its lower throws.
// The count is back after the failure, and the next use works.
[Collection("Engine")]
[EngineState]
public sealed class HeldLock623Tests
{
    private const string Failure = "The step in between failed.";

    [Fact]
    public void AHolderGivesItsCountBackOnce()
    {
        int count = 1;
        HeldLock held = new("test", release: () => count -= 1);

        held.Dispose();
        held.Dispose();

        Assert.Equal(0, count);
    }

    [Fact]
    public void AReleaseThatThrowsIsLoggedAndTheFirstErrorLeaves()
    {
        ErrorList errors = new(LogLevel.Warning);
        using ILoggerFactory factory = LoggerFactory.Create(builder => builder.AddProvider(errors));
        using IDisposable loggerScope = RtlHost.IsolateLoggerFactory(factory);

        InvalidOperationException first = Assert.Throws<InvalidOperationException>(FailTwice);

        Assert.Equal(Failure, first.Message);
        Assert.Contains(errors.Entries, static entry => entry.Error is NotSupportedException);
        // Without another error, the error of the release leaves.
        _ = Assert.Throws<NotSupportedException>(static () => new HeldLock("test", release: static () => throw new NotSupportedException()).Dispose());

        static void FailTwice()
        {
            using HeldLock held = new("test", release: static () => throw new NotSupportedException("The release failed."));
            throw new InvalidOperationException(Failure);
        }
    }

    [Fact]
    public void ATurnStartThatFailsKeepsTheMapAndTheVisibilityAlive()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        using HeldLock synchronized = map.Synchronize();
        map.TurnStarted += Fail;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => map.PlayerControl.NewTurn(PlayerId.Player1));

        Assert.Equal(Failure, error.Message);
        AssertFree(map);
        map.TurnStarted -= Fail;
        FailingNode node = new(map) { Holder = EngineFixture.Engine };
        map.PlayerControl.NewTurn(PlayerId.Player1);
        AssertFree(map);
        node.VisibilityCount = 0;
        map.UpdateVisibility();
        Assert.Equal(1, node.VisibilityCount);
    }

    [Fact]
    public void ATurnEndThatFailsKeepsTheRelationsAlive()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        using HeldLock synchronized = map.Synchronize();
        map.TurnEnded += Fail;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => map.PlayerControl.EndTurn(PlayerId.Player1));

        Assert.Equal(Failure, error.Message);
        AssertFree(map);
        map.TurnEnded -= Fail;
        AssertRelationsAreReported(map);
        map.PlayerControl.EndTurn(PlayerId.Player1);
        AssertFree(map);
    }

    [Fact]
    public void ADayThatFailsKeepsTheIncomeTheLogbookAndTheRelationsAlive()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        using HeldLock synchronized = map.Synchronize();
        Player player = map.Players[PlayerId.Player1];
        map.DayLimit = map.Day + 1;
        map.ExecutingEventLog += Fail;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(map.PlayerControl.NewDay);

        Assert.Equal(Failure, error.Message);
        AssertFree(map);
        map.ExecutingEventLog -= Fail;
        map.DayLimit = 0;
        AssertRelationsAreReported(map);
        int logbookCount = 0;
        int upkeepCount = 0;
        player.LogbookChanged += (_, _) => logbookCount += 1;
        player.UpkeepChanged += (_, _) => upkeepCount += 1;
        map.PlayerControl.NewDay();
        Assert.NotEqual(0, logbookCount);
        Assert.NotEqual(0, upkeepCount);
        AssertFree(map);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartWindowThatEndsAtOnceLetsTheComputerPlayersGo(bool isFailing)
    {
        using NetworkWorld world = new(PlayMode.Simultaneous, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        map.ConnectionType = PlayerConnectionType.Local;
        SimultaneousPlayerControl control = Assert.IsType<SimultaneousPlayerControl>(map.PlayerControl);
        map.ExecutingEventLog += Show;

        Exception? error = Record.Exception(control.ContinueLoadedMap);

        Assert.Equal(isFailing ? Failure : null, error?.Message);
        Assert.Equal(0, map.AIExecutor.LockCount);

        void Show(object? sender, ExecuteEventLogEventArgs arguments)
        {
            // The computer players wait while the window is open.
            Assert.Equal(1, map.AIExecutor.LockCount);
            if (isFailing)
            {
                throw new InvalidOperationException(Failure);
            }

            arguments.Info.Done!(arguments.Info.Log);
        }
    }

    [Fact]
    public void AVisibilityUpdateThatFailsKeepsTheMapDrawing()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        FailingNode node = new(map) { Holder = EngineFixture.Engine, IsFailing = true };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(map.UpdateVisibility);

        Assert.Equal(Failure, error.Message);
        AssertFree(map);
        node.IsFailing = false;
        AssertMapIsDrawn(map, change: map.UpdateVisibility);
    }

    [Fact]
    public void ATerrainChangeThatFailsReportsItsHexesAndTheNextOneWorks()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        FailingSprite sprite = new() { Holder = EngineFixture.Engine, IsFailing = true };
        MapField field = world.Field(2, 2);
        sprite.SetOwner(field);
        _ = field.AddHexSprite(sprite, hexNumber: 0);
        int reportCount = 0;
        map.TerrainChanged += (_, _) => reportCount += 1;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Change(TerrainType.Desert));

        Assert.Equal(Failure, error.Message);
        Assert.Equal(0, Count(map, name: "_terrainChangedLockCounter"));
        Assert.Equal(1, reportCount);
        sprite.IsFailing = false;
        Assert.Equal(1, Change(TerrainType.Steppe));
        Assert.Equal(2, reportCount);

        int Change(TerrainType terrain) => map.ChangeTerrain(mapObject: null, X: 2, Y: 2, L: 0, radius: 0, terrainType: terrain.ToOriginal());
    }

    [Fact]
    public void AFloodThatFailsKeepsTheMapDrawing()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        // No terrain was stored, so the restore reads past the empty list.
        FloodControl flood = new(null) { Holder = EngineFixture.Engine };

        Exception? error = Record.Exception(flood.Restore);

        Assert.NotNull(error);
        AssertFree(map);
        flood.Setup();
        AssertMapIsDrawn(map, change: flood.Restore);
        flood.Dispose();
    }

    [Fact]
    public void AChoiceThatFailsToStartGivesTheKeyboardAndTheMouseBack()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        TargetSelectionControl selection = map.TargetSelection;
        selection.Changed += FailAtStart;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(selection.Activate);

        Assert.Equal(Failure, error.Message);
        AssertNoChoice(map);
        selection.Changed -= FailAtStart;
        AssertKeyWorks(map);
        selection.Activate();
        Assert.Equal(1, map.Keyboard.LockCount);
        Assert.Same(selection, map.Mouse.Capture);
        selection.Deactivate();
        AssertNoChoice(map);

        static void FailAtStart(object? sender, TargetSelectionChangedEventArgs arguments)
        {
            if (arguments.Change == TargetSelectionChange.Activated)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }

    [Fact]
    public void AChoiceThatFailsToEndGivesTheKeyboardBack()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        StrategicMap map = world.Map;
        TargetSelectionControl selection = map.TargetSelection;
        List<TargetSelectionChange> changes = [];
        selection.Changed += (_, arguments) => changes.Add(arguments.Change);
        selection.Activate();
        map.Mouse.CaptureChanged += Fail;

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(selection.Deactivate);

        Assert.Equal(Failure, error.Message);
        AssertNoChoice(map);
        Assert.Equal([TargetSelectionChange.Activated, TargetSelectionChange.Deactivated], changes);
        map.Mouse.CaptureChanged -= Fail;
        AssertKeyWorks(map);
        selection.Activate();
        Assert.Same(selection, map.Mouse.Capture);
        selection.Deactivate();
        AssertNoChoice(map);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGroupControlThatFailsIsNotKept(bool isLoop)
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        ProbeGroup group = new(null) { Holder = EngineFixture.Engine, IsFailing = true, Player = PlayerId.Player2 };
        _ = group.AddRef();
        AIPlayerAction action = isLoop
            ? new GroupControlLoopAIPlayerAction(null) { Holder = EngineFixture.Engine }
            : new GroupControlAIPlayerAction(null) { Holder = EngineFixture.Engine };
        Action<AIGroup> activate = isLoop ? ((GroupControlLoopAIPlayerAction)action).ActivateGroupControl : ((GroupControlAIPlayerAction)action).ActivateGroupControl;
        Action deactivate = isLoop ? ((GroupControlLoopAIPlayerAction)action).DeactivateGroupControl : ((GroupControlAIPlayerAction)action).DeactivateGroupControl;

        // The start fails.
        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => activate(group)).Message);
        Assert.Equal([1], group.DisposeCounts);

        // The next group starts, and its end fails.
        group.IsFailing = false;
        activate(group);
        group.IsFailing = true;
        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(deactivate).Message);
        Assert.Equal([1, 1], group.DisposeCounts);

        // The one after it starts and ends.
        group.IsFailing = false;
        activate(group);
        deactivate();
        Assert.Equal([1, 1, 1], group.DisposeCounts);
        action.Dispose();
        _ = group.Release();
    }

    [Fact]
    public void AMoveControlThatFailsIsNotKept()
    {
        using NetworkWorld world = new(PlayMode.Turn, seatedPlayer: PlayerId.Player1);
        AIMoveExecutor executor = world.Map.Players[PlayerId.Player2].AIControl.MoveExecutor;
        ProbeMoveControl failing = new(null) { Holder = EngineFixture.Engine, IsFailing = true };

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => executor.ActivateMoveExecutorControl(() => failing)).Message);
        Assert.Null(executor.Control);
        Assert.Equal(1, failing.DisposeCount);

        ProbeMoveControl next = new(null) { Holder = EngineFixture.Engine };
        executor.ActivateMoveExecutorControl(() => next);
        Assert.Same(next, executor.Control);
        next.IsFailing = true;
        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(executor.DeactivateMoveExecutorControl).Message);
        Assert.Null(executor.Control);
        Assert.Equal(1, next.DisposeCount);
    }

    [Fact]
    public void ALobbyUpdateThatFailsLetsTheNextOneThrough()
    {
        using SetupControl control = new(new SetupEvents(new UIContext(EngineFixture.Engine)));
        int updateCount = 0;
        control.SettingChanged += Fail;
        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(control.UpdateSettings).Message);
        control.SettingChanged -= Fail;
        control.SettingChanged += _ => updateCount += 1;

        control.UpdateSettings();

        Assert.Equal(1, updateCount);

        static void Fail(object? sender) => throw new InvalidOperationException(Failure);
    }

    [Fact]
    public void AMapThatFailsToEndLeavesNoControlBehind()
    {
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        map.MapDestroying += Fail;

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(map.Dispose).Message);

        Assert.Null(map.TokenManagerOrNull);
        Assert.Null(map.UnitControlOrNull);
        Assert.Null(map.StructureControlOrNull);
        Assert.Equal(0, map.MapChangedLockCount);
    }

    [Fact]
    public void AChildThatFailsToLeaveDoesNotKeepItsPlace()
    {
        ProbeChild previous = new() { IsFailing = true };
        ProbeOwner node = new() { Holder = EngineFixture.Engine };
        node.SetChild(0, child: previous);
        previous.SetOwnerWithoutNotify(node);
        ProbeChild next = new();

        Assert.Equal(Failure, Assert.Throws<InvalidOperationException>(() => node.SetChild(0, child: next)).Message);

        Assert.Same(next, node.GetChild(0));
        node.Dispose();
    }

    private static void Fail(object? sender, EventArgs arguments) => throw new InvalidOperationException(Failure);

    private static int Count(StrategicMap map, string name) => (int)MemberNames.Field(typeof(StrategicMap), name: name)!.GetValue(map)!;

    // Every count that a turn, a day or a map event raises is back at zero.
    private static void AssertFree(StrategicMap map)
    {
        Assert.Equal(0, map.MapChangedLockCount);
        Assert.Equal(0, Count(map, name: "_updateVisibilityLockCount"));
        Assert.Equal(0, Count(map, name: "_relationsChangedLockCount"));
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player player = map.Players[i];
            Assert.Equal(0, (int)MemberNames.Field(typeof(Player), name: "_updateCount")!.GetValue(player)!);
            Assert.Equal(0, player.Structures.UpdateCount);
        }
    }

    private static void AssertRelationsAreReported(StrategicMap map)
    {
        int reportCount = 0;
        map.PlayerChanged += Report;
        // The map reports only while it is activated.
        map.Status |= HexSpriteMapStatuses.Activated;
        map.TriggerRelationsChanged();
        map.Status &= ~HexSpriteMapStatuses.Activated;
        map.PlayerChanged -= Report;
        Assert.Equal(1, reportCount);

        void Report(object? sender, EventArgs arguments) => reportCount += 1;
    }

    private static void AssertMapIsDrawn(StrategicMap map, Action change)
    {
        int drawCount = 0;
        map.MapChanged += Draw;
        map.Status |= HexSpriteMapStatuses.Activated;
        change();
        map.Status &= ~HexSpriteMapStatuses.Activated;
        map.MapChanged -= Draw;
        Assert.NotEqual(0, drawCount);
        AssertFree(map);

        void Draw(object? sender, EventArgs arguments) => drawCount += 1;
    }

    private static void AssertNoChoice(StrategicMap map)
    {
        Assert.False(map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated));
        Assert.Equal(0, map.Keyboard.LockCount);
        Assert.Null(map.Mouse.Capture);
    }

    // The key O turns the moves of the independent armies on and off.
    private static void AssertKeyWorks(StrategicMap map)
    {
        bool isShown = map.ShowIndependentMoves;
        map.Keyboard.KeyDown(79, shift: default);
        Assert.Equal(!isShown, actual: map.ShowIndependentMoves);
    }

    private sealed class FailingNode(CustomNode? owner) : EngineObject(owner), ISeatedPlayerView
    {
        public bool IsFailing { get; set; }

        public int VisibilityCount { get; set; }

        public NodeWalk UpdateVisibilityBeforeChildren()
        {
            VisibilityCount += 1;
            return IsFailing ? throw new InvalidOperationException(Failure) : NodeWalk.Continue;
        }
    }

    private sealed class FailingSprite() : HexSprite(null!)
    {
        public bool IsFailing { get; set; }

        public override void TerrainChanged(in HexSpriteTerrainInfo info)
        {
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }

    private sealed class ProbeGroup(CustomNode? owner) : AIGroup(owner)
    {
        private readonly List<ProbeGroupControl> _controls = [];

        public bool IsFailing { get; set; }

        public IEnumerable<int> DisposeCounts => _controls.Select(static control => control.DisposeCount);

        public override AIGroupControl CreateGroupControl()
        {
            ProbeGroupControl control = new(this) { Holder = EngineFixture.Engine };
            _ = AddRef();
            control.Group = this;
            _controls.Add(control);
            return control;
        }
    }

    private sealed class ProbeGroupControl(ProbeGroup group) : AIGroupControl(null)
    {
        public int DisposeCount { get; private set; }

        public override void Activate()
        {
            base.Activate();
            FailOnRequest();
        }

        public override void Deactivate()
        {
            base.Deactivate();
            FailOnRequest();
        }

        public override void Dispose()
        {
            DisposeCount += 1;
            base.Dispose();
        }

        private void FailOnRequest()
        {
            if (group.IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }

    private sealed class ProbeMoveControl(CustomNode? owner) : AIMoveExecutorControl(owner)
    {
        public bool IsFailing { get; set; }

        public int DisposeCount { get; private set; }

        public override void Activate(AIMoveExecutor executor)
        {
            base.Activate(executor);
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }

        public override void Deactivate()
        {
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }

        public override void Dispose()
        {
            DisposeCount += 1;
            base.Dispose();
        }
    }

    private sealed class ProbeOwner() : OwningNode(null);

    private sealed class ProbeChild() : EngineObject(null)
    {
        public bool IsFailing { get; init; }

        public override void Dispose()
        {
            base.Dispose();
            if (IsFailing)
            {
                throw new InvalidOperationException(Failure);
            }
        }
    }
}
