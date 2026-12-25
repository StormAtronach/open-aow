using System.Reflection;
using Aow.Game.AI;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 343. A played-save load does not invent a savings budget the list lacks. A new map, play
// and the emulation switch still construct one. A budget the list already holds stays that object.
[Collection("Engine")]
[EngineState]
public sealed class SavingsBudgetLoadTests
{
    [Fact]
    public void PlayedSaveLoadLeavesAMissingBudgetNull()
    {
        using MapScope scope = new();
        scope.Map.Day = 4;
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using LoadStatus status = new(loading: true);
        using Player player = Cpu();

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        Assert.Null(player.AIBudget.DefaultBudgetOrNull);
        Assert.Equal(0, player.AIBudget.Budgets.GetCount());
    }

    [Fact]
    public void PlayedSaveLoadKeepsTheLoadedBudget()
    {
        using MapScope scope = new();
        scope.Map.Day = 4;
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using LoadStatus status = new(loading: true);
        using Player player = Cpu();
        AISavingsBudget savings = new(null) { Holder = EngineFixture.Engine };
        savings.SetOwner(player.AIBudget.Budgets);

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        Assert.Same(savings, player.AIBudget.DefaultBudget);
        Assert.Equal(1, player.AIBudget.Budgets.GetCount());
    }

    [Fact]
    public void DayZeroLoadConstructsABudget()
    {
        using MapScope scope = new();
        scope.Map.Day = 0;
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using LoadStatus status = new(loading: true);
        using Player player = Cpu();

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        _ = Assert.IsType<AISavingsBudget>(player.AIBudget.DefaultBudget);
        Assert.Equal(1, player.AIBudget.Budgets.GetCount());
    }

    [Fact]
    public void PlayConstructsABudget()
    {
        using MapScope scope = new();
        scope.Map.Day = 4;
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using LoadStatus status = new(loading: false);
        using Player player = Cpu();

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        _ = Assert.IsType<AISavingsBudget>(player.AIBudget.DefaultBudget);
    }

    [Fact]
    public void EmulatingLoadConstructsABudget()
    {
        using MapScope scope = new();
        scope.Map.Day = 4;
        using EmulatedOriginalBugs emulation = new(isOn: true);
        using LoadStatus status = new(loading: true);
        using Player player = Cpu();

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        _ = Assert.IsType<AISavingsBudget>(player.AIBudget.DefaultBudget);
    }

    [Fact]
    public void AHumanAttachConstructsNothing()
    {
        using MapScope scope = new();
        scope.Map.Day = 0;
        using EmulatedOriginalBugs emulation = new(isOn: false);
        using LoadStatus status = new(loading: false);
        using Player player = new(null) { Holder = EngineFixture.Engine, PlayerType = PlayerType.Human };

        player.AIBudget.AttachToEngineAfterChildren(EngineFixture.Engine);

        Assert.Null(player.AIBudget.DefaultBudgetOrNull);
        Assert.Equal(0, player.AIBudget.Budgets.GetCount());
    }

    private static Player Cpu() => new(null) { Holder = EngineFixture.Engine, PlayerType = PlayerType.Cpu1 };

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previous.Dispose();
        }
    }

    private sealed class LoadStatus : IDisposable
    {
        private readonly FieldInfo _field = MemberNames.Field(typeof(GameEngine), name: "Status")
            ?? throw new InvalidOperationException("GameEngine has no Status field.");

        private readonly object? _previous;

        public LoadStatus(bool loading)
        {
            _previous = _field.GetValue(EngineFixture.Engine);
            HexSpriteEngineStatuses status = loading ? HexSpriteEngineStatuses.LoadingHsm : HexSpriteEngineStatuses.None;
            _field.SetValue(EngineFixture.Engine, value: status);
        }

        public void Dispose() => _field.SetValue(EngineFixture.Engine, value: _previous);
    }
}
