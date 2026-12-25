using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Platform;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

// Issue 607. A teardown disposes the installed map or campaign and then clears its slot.
// A dispose that throws once still reaches the caller. The slot, the combat pointers and the
// owner are clear afterwards, and the next load, new campaign or battle installs a new object.
[Collection("Engine")]
[EngineState]
public sealed class MapSlotTeardownTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"open-aow-map-slot-{Guid.NewGuid():N}");
    private readonly IFileSystem _previous = RtlHost.Files;

    public MapSlotTeardownTests()
    {
        _ = Directory.CreateDirectory(Path.Combine(_root, "root", "MapSlot"));
        _ = Directory.CreateDirectory(Path.Combine(_root, "user"));
    }

    private void UseLayers() => RtlHost.Files = new LayeredFileSystem(Path.Combine(_root, "root"), userDirectory: Path.Combine(_root, "user"));

    // The first disposal throws. Later disposals of the same object do not.
    private static void FailOnDispose(GameMap map)
    {
        [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "MapDestroying passes sender and the event arguments, and this handler only throws.")]
        void Fail(object? sender, EventArgs args)
        {
            map.MapDestroying -= Fail;
            throw new InvalidOperationException("dispose failed");
        }

        map.MapDestroying += Fail;
    }

    public void Dispose()
    {
        RtlHost.Files = _previous;
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void LoadHsmClearsTheSlotWhenThePreviousMapDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("first.ohsm");
        string next = WriteTactical("next.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        EngineClass[] combat = [];
        GameMap? thrown = null;
        try
        {
            combat = RegisterCombat();
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            thrown = Engine.HexSpriteMap ?? throw new InvalidOperationException("The first load installed no map.");
            FailOnDispose(thrown);
            RequireEmptySlotThenLoad(thrown, message: "exception occurred during CloseHSM", next: next, release: () => Engine.LoadHsm(next, edit: true, progress: null, profile: GameProfile.TacticalMap));
        }
        finally
        {
            Release(previous, previousCombat: previousCombat, thrown: thrown, spare: null, combat: combat);
        }
    }

    [Fact]
    public void InstallReadMapClearsTheSlotWhenThePreviousMapDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("first.ohsm");
        string next = WriteTactical("next.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        EngineClass[] combat = [];
        GameMap? thrown = null;
        CombatMap? spare = null;
        try
        {
            combat = RegisterCombat();
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            thrown = Engine.HexSpriteMap ?? throw new InvalidOperationException("The first load installed no map.");
            FailOnDispose(thrown);
            // The spare constructor writes the combat pointers. Put them back on the thrown map so
            // this dispose is what clears them, and so the spare stays out of the slot.
            spare = new CombatMap(owner: null, holder: Engine);
            CombatMap thrownCombat = Assert.IsType<CombatMap>(thrown);
            Engine.CombatMap = thrownCombat;
            CombatMap.Current = thrownCombat;
            RequireEmptySlotThenLoad(thrown, message: "exception occurred during CloseHSM", next: next, release: () => Engine.InstallReadMap(spare));
        }
        finally
        {
            Release(previous, previousCombat: previousCombat, thrown: thrown, spare: spare, combat: combat);
        }
    }

    [Fact]
    public void NewHsmClearsTheSlotWhenThePreviousMapDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("first.ohsm");
        string next = WriteTactical("next.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        EngineClass[] combat = [];
        GameMap? thrown = null;
        try
        {
            combat = RegisterCombat();
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            thrown = Engine.HexSpriteMap ?? throw new InvalidOperationException("The first load installed no map.");
            FailOnDispose(thrown);
            RequireEmptySlotThenLoad(thrown, message: "dispose failed", next: next, release: () => _ = Engine.NewHsm(CombatMap.ClassId));
        }
        finally
        {
            Release(previous, previousCombat: previousCombat, thrown: thrown, spare: null, combat: combat);
        }
    }

    [Fact]
    public void CloseHsmClearsTheSlotWhenDisposeThrows()
    {
        UseLayers();
        string source = WriteTactical("first.ohsm");
        string next = WriteTactical("next.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        EngineClass[] combat = [];
        GameMap? thrown = null;
        try
        {
            combat = RegisterCombat();
            Engine.LoadHsm(source, edit: true, progress: null, profile: GameProfile.TacticalMap);
            thrown = Engine.HexSpriteMap ?? throw new InvalidOperationException("The first load installed no map.");
            FailOnDispose(thrown);
            RequireEmptySlotThenLoad(thrown, message: "exception occurred during CloseHSM", next: next, release: () => Engine.CloseHsm(null));
        }
        finally
        {
            Release(previous, previousCombat: previousCombat, thrown: thrown, spare: null, combat: combat);
        }
    }

    [Fact]
    public void CloseCampaignClearsTheSlotWhenDisposeThrows()
    {
        // The fixture engine does not copy the process-wide class table, so this case registers
        // the world map campaign when that id is absent and unregisters only what it added.
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredHere = !Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredHere)
        {
            Engine.RegisterEngineClasses([campaignClass]);
        }

        WorldMapCampaign? thrown = null;
        try
        {
            Engine.NewCampaign(campaignClass.ClassId);
            thrown = Engine.Campaign ?? throw new InvalidOperationException("NewCampaign installed no campaign.");
            FieldInfo streamField = MemberNames.Field(typeof(Campaign), name: "Stream") ?? throw new InvalidOperationException("Campaign.Stream has no backing field.");
            streamField.SetValue(thrown, value: new ThrowOnceStream());
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(Engine.CloseCampaign);
            Assert.Equal("dispose failed", error.Message);
            // The base keeps the half-disposed campaign, because the dispose throw skips the clear.
            Assert.Null(Engine.Campaign);
            Engine.NewCampaign(campaignClass.ClassId);
            Assert.NotNull(Engine.Campaign);
            Assert.NotSame(thrown, Engine.Campaign);
        }
        finally
        {
            if (thrown is not null && ReferenceEquals(Engine.Campaign, thrown))
            {
                Engine.CloseCampaign();
            }
            else if (thrown is not null)
            {
                Engine.CloseCampaign();
                thrown.Dispose();
            }

            if (registeredHere)
            {
                Engine.UnregisterEngineClasses([campaignClass]);
            }
        }
    }

    [Fact]
    public void ReleaseCombatMapClearsTheFieldWhenDisposeThrowsAndTheNextBattleStarts()
    {
        UseLayers();
        string battleFile = WriteTactical("battle.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        string previousStartup = Engine.StartupDirectory;
        EngineClass[] combat = [];
        StrategicMap? world = null;
        CombatMap? thrown = null;
        IDisposable? mapScope = null;
        try
        {
            combat = RegisterCombat();
            world = new StrategicMap(owner: null, holder: Engine);
            mapScope = EngineFixture.UseMap(world);
            world.SeatedPlayer = null;
            Engine.StartupDirectory = Path.GetDirectoryName(battleFile) + "\\";
            thrown = new CombatMap(owner: null, holder: Engine);
            world.CombatMap = thrown;
            FailOnDispose(thrown);
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(world.ReleaseCombatMap);
            Assert.Equal("dispose failed", error.Message);
            // The base keeps the field, the combat pointers and the owner, so the next battle returns at once.
            Assert.Null(world.CombatMap);
            Assert.Null(Engine.CombatMap);
            Assert.Null(CombatMap.Current);
            Assert.Null(thrown.Owner);
            bool started = world.InitializeCombatMap(null!, fileName: "battle.ohsm");
            Assert.True(started);
            Assert.NotSame(thrown, world.CombatMap);
            Assert.Contains("battle.ohsm", world.CombatMap?.FileName ?? "", comparisonType: StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (world is not null && ReferenceEquals(world.CombatMap, thrown))
            {
                world.CombatMap = null;
            }

            world?.Dispose();
            Engine.StartupDirectory = previousStartup;
            Engine.SetHexSpriteMapWithoutCurrentMap(previous);
            EngineFixture.SetCombatMap(previousCombat);
            mapScope?.Dispose();
            Engine.UnregisterEngineClasses(combat);
        }
    }

    [Fact]
    public void DestroyCombatClearsTheFieldWhenDisposeThrowsAndTheNextBattleStarts()
    {
        StrategicMap? world = null;
        Battle? thrown = null;
        IDisposable? mapScope = null;
        try
        {
            world = new StrategicMap(owner: null, holder: Engine);
            mapScope = EngineFixture.UseMap(world);
            thrown = world.CreateCombat(FastBattle.ClassId);
            OwningNode previousObjects = thrown.CombatData.CombatObjects;
            thrown.CombatData.CombatObjects = new ThrowOnceNode(owner: null);
            previousObjects.Dispose();
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(world.DestroyCombat);
            Assert.Equal("dispose failed", error.Message);
            // The base keeps the battle, so the next CreateCombat throws Combat already created.
            Assert.Null(world.Combat);
            Battle next = world.CreateCombat(FastBattle.ClassId);
            Assert.NotSame(thrown, next);
            Assert.Same(next, world.Combat);
        }
        finally
        {
            if (thrown is not null && world is not null && !ReferenceEquals(world.Combat, thrown))
            {
                thrown.Dispose();
            }

            world?.Dispose();
            mapScope?.Dispose();
        }
    }

    [Fact]
    public void ReleaseCombatMapClearsTheFieldWhenTheDestroyedSubscriberThrowsAndTheNextBattleStarts()
    {
        UseLayers();
        string battleFile = WriteTactical("battle.ohsm");
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        string previousStartup = Engine.StartupDirectory;
        EngineClass[] combat = [];
        StrategicMap? world = null;
        CombatMap? thrown = null;
        IDisposable? mapScope = null;
        try
        {
            combat = RegisterCombat();
            world = new StrategicMap(owner: null, holder: Engine);
            mapScope = EngineFixture.UseMap(world);
            world.SeatedPlayer = null;
            Engine.StartupDirectory = Path.GetDirectoryName(battleFile) + "\\";
            thrown = new CombatMap(owner: null, holder: Engine);
            world.CombatMap = thrown;
            world.CombatMapDestroyed += FailOnce;
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(world.ReleaseCombatMap);
            Assert.Equal("dispose failed", error.Message);
            // The base keeps the field, so the next call reports success against the same map.
            Assert.Null(world.CombatMap);
            bool started = world.InitializeCombatMap(null!, fileName: "battle.ohsm");
            Assert.True(started);
            Assert.NotSame(thrown, world.CombatMap);
            Assert.Contains("battle.ohsm", world.CombatMap?.FileName ?? "", comparisonType: StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            world?.CombatMapDestroyed -= FailOnce;
            if (world is not null && ReferenceEquals(world.CombatMap, thrown))
            {
                world.CombatMap = null;
            }

            world?.Dispose();
            Engine.StartupDirectory = previousStartup;
            Engine.SetHexSpriteMapWithoutCurrentMap(previous);
            EngineFixture.SetCombatMap(previousCombat);
            mapScope?.Dispose();
            Engine.UnregisterEngineClasses(combat);
        }

        [SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "CombatMapDestroyed passes sender and the event arguments, and this handler only throws.")]
        void FailOnce(object? sender, EventArgs args)
        {
            world!.CombatMapDestroyed -= FailOnce;
            throw new InvalidOperationException("dispose failed");
        }
    }

    [Fact]
    public void DestroyCombatClearsTheFieldWhenACombatObjectThrowsAndTheNextBattleStarts()
    {
        StrategicMap? world = null;
        Battle? thrown = null;
        IDisposable? mapScope = null;
        try
        {
            world = new StrategicMap(owner: null, holder: Engine);
            mapScope = EngineFixture.UseMap(world);
            thrown = world.CreateCombat(FastBattle.ClassId);
            thrown.Status |= CombatStatuses.Activated;
            ThrowOnceObject thrower = new(owner: null);
            thrown.CombatData.AddObject(thrower);
            // The battle passes over an object that never joined it (deviations.md section 260).
            thrower.Initialize(thrown);
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(world.DestroyCombat);
            Assert.Equal("deactivate failed", error.Message);
            // The base keeps the battle, so the next CreateCombat throws Combat already created.
            Assert.Null(world.Combat);
            Battle next = world.CreateCombat(FastBattle.ClassId);
            Assert.NotSame(thrown, next);
            Assert.Same(next, world.Combat);
        }
        finally
        {
            if (thrown is not null && world is not null && !ReferenceEquals(world.Combat, thrown))
            {
                thrown.Dispose();
            }

            world?.Dispose();
            mapScope?.Dispose();
        }
    }

    [Fact]
    public void DisposingAnOlderCombatMapLeavesTheNewerMapInBothPointers()
    {
        CombatMap? previousCombat = Engine.CombatMap;
        CombatMap? newer = null;
        try
        {
            CombatMap older = new(owner: null, holder: Engine);
            newer = new CombatMap(owner: null, holder: Engine);
            older.Dispose();
            // The base clears the static even though the newer map holds it.
            Assert.Same(newer, CombatMap.Current);
            Assert.Same(newer, Engine.CombatMap);
        }
        finally
        {
            newer?.Dispose();
            EngineFixture.SetCombatMap(previousCombat);
        }
    }

    [Fact]
    public void AnArmyBattleThrowLeavesTheGameOverLockClearAndTheLoserOut()
    {
        using BattleBoard board = new();
        using IDisposable swapped = SwapFastBattle();
        ArmyCombatMoveTokenEvent move = board.Attack(x: 2, y: 2);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(move.ExecuteCombat);
        Assert.Equal("dispose failed", error.Message);
        Assert.Equal(0, GameOverLockCount(board.Map));
        board.LoseLastCity(PlayerId.Player1);
    }

    [Fact]
    public void ASiteSearchThrowLeavesTheGameOverLockClearAndTheLoserOut()
    {
        using BattleBoard board = new();
        using IDisposable swapped = SwapFastBattle();
        OpenSite site = board.PlaceSite(x: 0, y: 0);
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => Assert.True(site.ExecuteSearch(CombatType.Fast)));
        Assert.Equal("dispose failed", error.Message);
        Assert.Equal(0, GameOverLockCount(board.Map));
        board.LoseLastCity(PlayerId.Player1);
    }

    // The tactical battle answers at once when the attackers cannot harm the defenders. The test pack has
    // no combat ability, so no unit harms another. The search then logs the battle and takes it off the
    // map, as it does after a fast battle.
    [Fact]
    public void ASiteSearchWhoseTacticalBattleEndsAtOnceLogsItAndLeavesNoBattle()
    {
        using BattleBoard board = new();
        EngineClass[] tactical = [EngineClass.Of<TacticalBattle>()];
        Engine.RegisterEngineClasses(tactical);
        using Cleanup unregister = new(() => Engine.UnregisterEngineClasses(tactical));
        OpenSite site = board.PlaceSite(x: 0, y: 0);
        EventLogbook logbook = board.Map.Players.GetPlayers(PlayerId.Player1).EventLogbook;
        int loggedCount = logbook.GetCount();

        Assert.True(site.ExecuteSearch(CombatType.Tactical));

        Assert.Null(board.Map.Combat);
        Assert.Equal(loggedCount + 1, logbook.GetCount());
        CombatEventLog log = Assert.IsType<CombatEventLog>(logbook[loggedCount]);
        Assert.StartsWith("site ", log.Logbook.FinalData.Header, comparisonType: StringComparison.Ordinal);
    }

    // Issue 624 (deviations.md section 213).
    [Theory]
    [InlineData(CombatType.Fast)]
    [InlineData(CombatType.Tactical)]
    public void ASiteBattleThatFailsLeavesNoBattleAndTheNextSearchRuns(CombatType combatType)
    {
        using BattleBoard board = new();
        EngineClass[] tactical = [EngineClass.Of<TacticalBattle>()];
        Engine.RegisterEngineClasses(tactical);
        using Cleanup unregister = new(() => Engine.UnregisterEngineClasses(tactical));
        OpenSite site = board.PlaceSite(x: 0, y: 0);
        site.IsFailing = true;
        Assert.Equal("setup failed", Assert.Throws<InvalidOperationException>(() => site.ExecuteSearch(combatType)).Message);
        Assert.Null(board.Map.Combat);
        _ = Assert.Single(site.GetDefenders().Units);

        site.IsFailing = false;
        Assert.True(site.ExecuteSearch(combatType));
        Assert.Null(board.Map.Combat);
    }

    [Fact]
    public void AHotSeatCallbackThatComesTwiceReleasesTheLocksOnce()
    {
        using BattleBoard board = new();
        ArmyCombatMoveTokenEvent move = board.Attack(x: 2, y: 2);
        board.Map.CurrentPlayer = PlayerId.Player1;
        int sync = SyncCount(board.Map);
        Assert.Equal(0, board.Map.AIExecutor.LockCount);
        board.Map.AIExecutor.Lock();
        GameOverEventLock held = board.Map.LockGameOverEvent();
        Assert.Equal(1, GameOverLockCount(board.Map));
        MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_hotSeatGameOverLock")!.SetValue(move, value: held);
        int shown = 0;
        board.Map.ExecutingEventLog += (_, _) => shown += 1;
        UserEventLog log = new(owner: null, holder: Engine);
        move.RestoreHotSeatModeCallback(log);
        move.RestoreHotSeatModeCallback(log);
        Assert.Equal(0, GameOverLockCount(board.Map));
        Assert.Equal(0, board.Map.AIExecutor.LockCount);
        Assert.Equal(sync, SyncCount(board.Map));
        Assert.Equal(1, shown);
        Assert.Equal(ArmyCombatMoveTokenEventMode.Moving, CombatMode(move));
    }

    [Fact]
    public void ASecondFailingTeardownStepIsLoggedWithItsName()
    {
        StepLog log = new();
        using IDisposable isolated = log.Isolate();
        GameMap? previous = Engine.HexSpriteMap;
        CombatMap? previousCombat = Engine.CombatMap;
        StrategicMap? world = null;
        CombatMap? thrown = null;
        IDisposable? mapScope = null;
        try
        {
            world = new StrategicMap(owner: null, holder: Engine);
            mapScope = EngineFixture.UseMap(world);
            thrown = new CombatMap(owner: null, holder: Engine);
            world.CombatMap = thrown;
            world.CombatMapDestroyed += FailSubscriber;
            thrown.MapDestroying += FailDispose;
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(world.ReleaseCombatMap);
            Assert.Equal("subscriber failed", error.Message);
            Assert.Contains(
                log.Lines,
                line => line.Text.Contains("dispose combat map", comparisonType: StringComparison.Ordinal) && line.Error is InvalidOperationException { Message: "second step failed" });
        }
        finally
        {
            world?.CombatMapDestroyed -= FailSubscriber;

            if (thrown is not null)
            {
                thrown.MapDestroying -= FailDispose;
                if (world is not null && ReferenceEquals(world.CombatMap, thrown))
                {
                    world.CombatMap = null;
                }
            }

            world?.Dispose();
            Engine.SetHexSpriteMapWithoutCurrentMap(previous);
            EngineFixture.SetCombatMap(previousCombat);
            mapScope?.Dispose();
        }

        void FailSubscriber(object? sender, EventArgs args)
        {
            world.CombatMapDestroyed -= FailSubscriber;
            throw new InvalidOperationException("subscriber failed");
        }

        void FailDispose(object? sender, EventArgs args)
        {
            thrown.MapDestroying -= FailDispose;
            throw new InvalidOperationException("second step failed");
        }
    }

    // The release throws the same exception it throws today. The slot is empty, and a later load installs a new map.
    private static void RequireEmptySlotThenLoad(GameMap thrown, string message, string next, Action release)
    {
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(release);
        Assert.Equal(message, error.Message);
        // The base keeps the half-disposed map in the hex slot, the combat pointers and the child list.
        Assert.Null(Engine.HexSpriteMap);
        Assert.Null(Engine.CombatMap);
        Assert.Null(CombatMap.Current);
        Assert.Null(thrown.Owner);
        Engine.LoadHsm(next, edit: true, progress: null, profile: GameProfile.TacticalMap);
        Assert.NotSame(thrown, Engine.HexSpriteMap);
        Assert.Contains("next.ohsm", Engine.HexSpriteMap?.FileName ?? "", comparisonType: StringComparison.OrdinalIgnoreCase);
    }

    // Dispose already detached the thrown map. Cleanup disposes a spare and a map this case installed, then restores the slots.
    private static void Release(GameMap? previousSlot, CombatMap? previousCombat, GameMap? thrown, GameMap? spare, EngineClass[] combat)
    {
        if (spare is not null && !ReferenceEquals(spare, Engine.HexSpriteMap))
        {
            spare.Dispose();
        }

        GameMap? installed = Engine.HexSpriteMap;
        if (installed is not null && !ReferenceEquals(installed, previousSlot) && !ReferenceEquals(installed, thrown))
        {
            installed.Dispose();
        }

        Engine.SetHexSpriteMapWithoutCurrentMap(previousSlot);
        EngineFixture.SetCombatMap(previousCombat);
        Engine.UnregisterEngineClasses(combat);
    }

    private string WriteTactical(string leaf)
    {
        string source = Path.Combine(_root, "root", "MapSlot", leaf);
        using Stream stream = RtlHost.Files.Open(source, mode: FileOpenMode.Create);
        byte[] bytes = GameFiles.Write(TacticalDocument());
        stream.Write(bytes);
        return source;
    }

    private static EngineClass[] RegisterCombat()
    {
        EngineClass[] combat = [.. new[] { EngineClass.Of<CombatMap>(), EngineClass.Of<CombatMapLevel>() }.Where(engineClass => !Engine.ClassTable.ContainsKey(engineClass.ClassId))];
        Engine.RegisterEngineClasses(combat);
        return combat;
    }

    private static GameEngine Engine => EngineFixture.Engine;

    private sealed class ThrowOnceStream : MemoryStream
    {
        private bool _armed = true;

        protected override void Dispose(bool disposing)
        {
            if (_armed && disposing)
            {
                _armed = false;
                throw new InvalidOperationException("dispose failed");
            }

            base.Dispose(disposing);
        }
    }

    // Battle.Deactivate calls this once. The first call throws and a later call finishes.
    private sealed class ThrowOnceObject(CustomNode? owner) : CombatObject(owner)
    {
        private bool _armed = true;

        public override void Deactivate()
        {
            if (_armed)
            {
                _armed = false;
                throw new InvalidOperationException("deactivate failed");
            }

            base.Deactivate();
        }
    }

    // CombatData.Dispose disposes this node. The first call throws and the second finishes.
    private sealed class ThrowOnceNode(CustomNode? owner) : OwningNode(owner)
    {
        private bool _armed = true;

        public override void Dispose()
        {
            if (_armed)
            {
                _armed = false;
                throw new InvalidOperationException("dispose failed");
            }

            base.Dispose();
        }
    }

    private static int GameOverLockCount(StrategicMap map)
        => (int)MemberNames.Field(typeof(StrategicMap), name: "_gameOverLockCount")!.GetValue(map)!;

    private static int SyncCount(StrategicMap map)
        => (int)MemberNames.Field(typeof(StrategicMap), name: "_synchronizeCount")!.GetValue(map)!;

    private static ArmyCombatMoveTokenEventMode CombatMode(ArmyCombatMoveTokenEvent move)
        => (ArmyCombatMoveTokenEventMode)MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatMode")!.GetValue(move)!;

    private static IDisposable SwapFastBattle()
    {
        EngineClass installed = Engine.ClassTable[FastBattle.ClassId] ?? throw new InvalidOperationException("Fast battle is not registered.");
        Engine.ClassTable[FastBattle.ClassId] = ThrowOnceBattle.Descriptor;
        return new RestoreClass(installed);
    }

    private sealed class Cleanup(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    private sealed class RestoreClass(EngineClass installed) : IDisposable
    {
        public void Dispose() => Engine.ClassTable[FastBattle.ClassId] = installed;
    }

    // The first disposal throws from DestroyCombat. A later disposal finishes.
    private sealed class ThrowOnceBattle(CustomNode? owner) : Battle(owner)
    {
        private bool _armed = true;

        internal static ThrowOnceBattle? Created { get; private set; }

        internal static void Forget() => Created = null;

        internal static EngineClass Descriptor => field ??= EngineClass.Register(classId: 607_607, create: static owner => Remember(owner));

        public override void Initialize()
        {
        }

        public override void Activate()
        {
        }

        public override void Deactivate()
        {
        }

#pragma warning disable CS0465 // Battle.Finalize keeps the Delphi name. The game project suppresses the same warning.
        public override void Finalize()
        {
        }

#pragma warning restore CS0465

        public override CombatResult Execute() => CombatResult.NoDefenders;

        public override void Dispose()
        {
            if (_armed)
            {
                _armed = false;
                throw new InvalidOperationException("dispose failed");
            }

            base.Dispose();
        }

        private static ThrowOnceBattle Remember(CustomNode? owner)
        {
            ThrowOnceBattle battle = new(owner);
            Created = battle;
            return battle;
        }
    }

    // Explored stays false so the search runs. The name does not read a resource.
    private sealed class OpenSite(CustomNode owner) : ExplorationSite(owner)
    {
        internal bool IsFailing { get; set; }

        public override bool Explored => false;

        public override string GetName() => "site";

        public override void SetupCombat(Battle combat, ArmyHexSprite army)
        {
            Army party = army.Army ?? throw new InvalidOperationException("The army is missing.");
            _ = combat.Setup(
                (byte)PlayerIdExtensions.ToOriginal(party.Player),
                attackerRelation: 0,
                army.HexX,
                army.HexY,
                attackerL: army.HexLevel,
                defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
                defenderRelation: 0,
                HexX,
                HexY,
                L: HexLevel,
                logActions: true);
            if (IsFailing)
            {
                throw new InvalidOperationException("setup failed");
            }
        }
    }

    private sealed class FixedTroop(CustomNode? owner) : Troop(owner)
    {
        public override int Moves => 40;

        public override int GetMovePoints() => 40;

        public override int GetHitPoints() => 16;

        public override int GetHits() => 16;

        public override int GetAttack() => 5;

        public override int GetDamage() => 5;

        public override MoveTypes GetMoveTypes() => MoveTypes.Walking;

        public override int GetAbilityLevel(AbilityId abilityId) => 0;

        public override int GetUnitMoraleValue(PlayerId? player, int independentRelation) => 0;
    }

    // A 3 by 3 grass map, two playing humans, and one army. The game has no last-city defeat.
    // Capturing the only city removes it. GameOver(Lost) is the defeat a stuck lock keeps out of the logbook.
    private sealed class BattleBoard : IDisposable
    {
        private readonly IDisposable _restore;
        private readonly SoundSystem? _sound;
        private readonly bool _tactical;
        private readonly bool _fixtureTactical;
        private readonly bool _synchronized;
        private bool _disposed;

        internal BattleBoard()
        {
            ThrowOnceBattle.Forget();
            Map = new StrategicMap(owner: null, holder: Engine);
            _restore = EngineFixture.UseMap(Map);
            _sound = AudioHost.SoundSystem;
            _tactical = HeadlessHooks.Tactical;
            _fixtureTactical = FrameFixtureInputs.Tactical;
            try
            {
                AudioHost.SoundSystem = null;
                HeadlessHooks.Tactical = false;
                FrameFixtureInputs.Tactical = false;
                Map.Status |= HexSpriteMapStatuses.Activated;
                Map.Day = 1;
                Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
                Player first = Map.Players.GetPlayers(PlayerId.Player1) ?? throw new InvalidOperationException("Player 1 is missing.");
                Player second = Map.Players.GetPlayers(PlayerId.Player2) ?? throw new InvalidOperationException("Player 2 is missing.");
                first.Status = PlayerStatus.Playing;
                second.Status = PlayerStatus.Playing;
                first.PlayerType = PlayerType.Human;
                second.PlayerType = PlayerType.Human;
                first.PlayerRace = 0;
                second.PlayerRace = 0;
                Map.CurrentPlayer = null;
                Map.SeatedPlayer = null;
                MapContainer container = new(owner: null) { Holder = Engine, Map = Map };
                MapLevel level = new(container);
                level.CreateMapFieldList(3, 3);
                container.Width = 3;
                container.Height = 3;
                container.LevelCount = 1;
                Map.MapContainer = container;
                IEngineAttachment.WalkAttachToEngine(level, engine: Engine);
                for (int x = 0; x < 3; x++)
                {
                    for (int y = 0; y < 3; y++)
                    {
                        container.GetField(x, y, level: 0).SetTerrain(TerrainType.Grass);
                    }
                }

                Map.SynchronizeBegin();
                _synchronized = true;
                Attacker = Place(PlayerId.Player1, x: 0, y: 0);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal StrategicMap Map { get; }

        internal ArmyHexSprite Attacker { get; }

        internal ArmyCombatMoveTokenEvent Attack(int x, int y)
        {
            MovePath path = [];
            _ = path.AddMapCoordinate(x, y, mapLevel: 0);
            _ = path.AddMapCoordinate(0, 0, mapLevel: 0);
            ArmyCombatMoveTokenEvent move = new(owner: null) { Holder = Engine };
            Assert.True(move.Setup(Attacker, selection: 1, path: path, mode: ArmyMoveModes.None));
            MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(move, value: CombatType.Fast);
            return move;
        }

        internal OpenSite PlaceSite(int x, int y)
        {
            MapContainer container = Map.MapContainer ?? throw new InvalidOperationException("The map has no container.");
            MapField field = container.GetField(x, y, level: 0);
            OpenSite site = new(owner: null!) { Holder = Engine };
            ExplorationSiteResource resource = new(owner: null!) { Holder = Engine };
            site.SetResource(resource);
            site.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(site, hexNumber: 0);
            DefendersArmy defenders = site.GetDefenders();
            defenders.SetPlayer(PlayerId.Player2);
            Assert.True(defenders.AddUnit(new FixedTroop(owner: null) { Holder = Engine }));
            return site;
        }

        internal void LoseLastCity(PlayerId player)
        {
            Resource resource = new(owner: null) { Holder = Engine };
            resource.TerrainList.SetTerrain(0, value: 1);
            IEngineAttachment.WalkAttachToEngine(resource, engine: Engine);
            City city = new(owner: null, holder: Engine);
            city.SetResource(resource);
            MapContainer container = Map.MapContainer ?? throw new InvalidOperationException("The map has no container.");
            MapField field = container.GetField(1, 1, level: 0);
            city.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(city, hexNumber: 0);
            city.SetPlayer(player);
            Player loser = Map.Players.GetPlayers(player) ?? throw new InvalidOperationException("The losing player is missing.");
            Assert.Equal(1, loser.Structures.Count);
            city.SetPlayer(PlayerId.Player2);
            Assert.Equal(0, loser.Structures.Count);
            Map.GameOver(player, status: GameOverStatus.Lost);
            Assert.Equal(GameOverStatus.Lost, loser.GameOverStatus);
            Assert.Equal(PlayerStatus.Terminated, loser.Status);
            EventLogbook book = loser.EventLogbook;
            bool recorded = false;
            for (int i = 0; i < book.GetCount(); i++)
            {
                if (book[i] is GameOverEventLog)
                {
                    recorded = true;
                }
            }

            Assert.True(recorded);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                // Clearing Activated keeps army teardown from calling GameOver over the test assertion.
                Map.Status &= ~HexSpriteMapStatuses.Activated;
                if (ThrowOnceBattle.Created is { } battle && !ReferenceEquals(Map.Combat, battle))
                {
                    battle.Dispose();
                }

                ThrowOnceBattle.Forget();
                if (_synchronized)
                {
                    Map.SynchronizeEnd();
                }

                Map.Dispose();
            }
            finally
            {
                AudioHost.SoundSystem = _sound;
                HeadlessHooks.Tactical = _tactical;
                FrameFixtureInputs.Tactical = _fixtureTactical;
                _restore.Dispose();
            }
        }

        private static ArmyHexSprite Place(PlayerId player, int x, int y)
        {
            ArmyHexSprite sprite = new(owner: null) { Holder = Engine };
            Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
            army.SetPlayer(player);
            Assert.True(army.AddUnit(new FixedTroop(owner: null) { Holder = Engine }));
            MapContainer container = StrategicMap.Current?.MapContainer ?? throw new InvalidOperationException("The map has no container.");
            MapField field = container.GetField(x, y, level: 0);
            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            return sprite;
        }
    }

    private sealed class StepLog : ILogger
    {
        public List<(string Text, Exception? Error)> Lines { get; } = [];

        public IDisposable Isolate() => RtlHost.IsolateLoggerFactory(new Factory(this));

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add((formatter(state, exception), exception));

        private sealed class Factory(StepLog log) : ILoggerFactory
        {
            public ILogger CreateLogger(string categoryName) => log;

            public void AddProvider(ILoggerProvider provider)
            {
            }

            public void Dispose()
            {
            }
        }
    }

    private static JsonObject TacticalDocument()
    {
        JsonArray rows = new();
        for (int y = 0; y < 2; y++)
        {
            JsonArray row = new();
            for (int x = 0; x < 3; x++)
            {
                _ = row.Add(new JsonObject().Add("FieldFlags", new JsonInteger((x * 10) + y + 1)));
            }

            _ = rows.Add(row);
        }

        JsonObject level = new JsonObject()
            .Add("$class", new JsonString("CombatMapLevel")).Add("$slot", new JsonInteger(0))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("Fields", rows).Add("Children", new JsonArray());
        JsonObject container = new JsonObject()
            .Add("$class", new JsonString("MapContainer")).Add("$slot", new JsonInteger(6))
            .Add("Width", new JsonInteger(3)).Add("Height", new JsonInteger(2)).Add("LevelCount", new JsonInteger(1))
            .Add("Children", new JsonArray().Add(level));
        JsonObject root = new JsonObject()
            .Add("$class", new JsonString("CombatMap")).Add("ViewPixelX", new JsonInteger(12)).Add("ViewPixelY", new JsonInteger(8))
            .Add("Children", new JsonArray().Add(container));
        return new JsonObject()
            .Add("$format", new JsonString(OwnFormat.FormatName)).Add("$version", new JsonInteger(OwnFormat.CurrentVersion)).Add("$kind", new JsonString("map"))
            .Add("$container", new JsonObject().Add("profile", new JsonString("tactical-hsm")).Add("compression", new JsonString("cfs")).Add("level", new JsonInteger(2)))
            .Add("root", root);
    }
}
