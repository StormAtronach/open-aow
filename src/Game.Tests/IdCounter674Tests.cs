using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Magic;
using Aow.Game.Units;

namespace Aow.Game.Tests;

/// <summary>
/// The counters of the unit ids and of the enchantment ids (deviations.md section 276). An id is
/// given once, and an enchantment never has the id 0. Under the switch for the bugs of the original
/// both counters keep their old rule.
/// </summary>
[Collection("Engine")]
public sealed class IdCounter674Tests
{
    [Theory]
    [InlineData(false, 1, 2)]
    [InlineData(true, 1, 1)]
    public void TheIdOfADeadUnitIsNotGivenAgain(bool emulate, int first, int second)
        => WithSwitch(emulate, run: () =>
        {
            using UnitControl control = new(null) { Holder = EngineFixture.Engine };
            using Unit dead = NewUnit();
            using Unit next = NewUnit();
            control.RegisterUnit(dead);
            control.UnregisterUnit(dead);
            control.RegisterUnit(next);
            Assert.Equal((first, second), (dead.UnitId, next.UnitId));
        });

    // A file of the original, or one saved under the switch, can hold a counter that the ids passed.
    [Theory]
    [InlineData(false, 8)]
    [InlineData(true, 7)]
    public void ALoadedUnitMovesACounterThatIsTooLow(bool emulate, int expected)
        => WithSwitch(emulate, run: () =>
        {
            using UnitControl control = new(null) { Holder = EngineFixture.Engine };
            Load(control, member: "NextUnitId", value: 7);
            using Unit loaded = NewUnit(unitId: 7);
            using Unit next = NewUnit();
            control.RegisterUnit(loaded);
            control.UnregisterUnit(loaded);
            control.RegisterUnit(next);
            Assert.Equal(expected, next.UnitId);
        });

    [Fact]
    public void ALoadedUnitBelowTheCounterLeavesIt()
    {
        using UnitControl control = new(null) { Holder = EngineFixture.Engine };
        Load(control, member: "NextUnitId", value: 40);
        using Unit loaded = NewUnit(unitId: 7);
        using Unit next = NewUnit();
        control.RegisterUnit(loaded);
        control.RegisterUnit(next);
        Assert.Equal(40, next.UnitId);
    }

    // The original starts again at 1 after this id.
    [Fact]
    public void TheCounterStartsAgainAfterTheHighestId()
    {
        using UnitControl control = new(null) { Holder = EngineFixture.Engine };
        using Unit loaded = NewUnit(unitId: 268_435_455);
        using Unit next = NewUnit();
        control.RegisterUnit(loaded);
        control.RegisterUnit(next);
        Assert.Equal(1, next.UnitId);
    }

    [Theory]
    [InlineData(false, 1, 2)]
    [InlineData(true, 0, 1)]
    public void AMapWithoutACounterNumbersItsFirstEnchantmentWithOne(bool emulate, int first, int next)
        => WithSwitch(emulate, run: () =>
        {
            using GlobalMagicControl control = new(null) { Holder = EngineFixture.Engine };
            Load(control, member: null, value: 0);
            using GlobalEnchantment enchantment = new(null) { Holder = EngineFixture.Engine };
            Assert.True(control.ValidateEnchantmentId(enchantment));
            Assert.Equal((first, next), (enchantment.EnchantmentId, control.NextEnchantmentId));
        });

    [Fact]
    public void AStoredCounterOfEnchantmentsStays()
    {
        using GlobalMagicControl control = new(null) { Holder = EngineFixture.Engine };
        Load(control, member: "NextEnchantmentId", value: 9);
        Assert.Equal(9, control.NextEnchantmentId);
    }

    private static Unit NewUnit(int unitId = -1) => new(null) { Holder = EngineFixture.Engine, UnitId = unitId };

    /// <summary>Loads a control from an original image that holds one number, or none.</summary>
    private static void Load(EngineObject control, string? member, int value)
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get(factory.ClassName(control));
        ObjectNode tree = new(className: null, slot: null);
        if (member is not null)
        {
            tree.Add(member, new IntegerNode(4, signed: true, value));
        }

        byte[] image = OriginalBackend.Write(tree, classValue, schema, engine: "game");
        TreeReader.Read(OriginalBackend.Read(image, classValue, schema, engine: "game"), objectValue: control, factory);
    }

    private static void WithSwitch(bool emulate, Action run)
    {
        string? previous = Environment.GetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable);
        try
        {
            Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: emulate ? "1" : null);
            GateSwitches.Enter(nameof(IdCounter674Tests), arguments: []);
            run();
        }
        finally
        {
            Environment.SetEnvironmentVariable(GateSwitches.EmulateOriginalBugsVariable, value: previous);
            GateSwitches.Enter(nameof(IdCounter674Tests), arguments: []);
        }
    }
}
