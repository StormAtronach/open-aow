using Assert = Xunit.Assert;

namespace Aow.Rtl.Tests;

public sealed class HostTests
{
    [Fact]
    public void RandomTracingRecordsSeedWritesAndBothDrawsWithoutChangingTheStream()
    {
        DelphiRandomGenerator generator = new();
        List<RandomTraceEvent> events = [];
        generator.Trace = events.Add;
        generator.Seed = 123456789;
        int integer = generator.Next(20);
        double fraction = generator.NextDouble();
        int after = generator.Seed;
        generator.Trace = null;
        generator.Seed = 123456789;
        Assert.Equal(integer, generator.Next(20));
        Assert.Equal(fraction, generator.NextDouble());
        Assert.Equal(after, generator.Seed);
        Assert.Equal(3, events.Count);
        Assert.Equal("seed", events[0].Kind);
        Assert.Equal(123456789, events[0].After);
        Assert.Equal(new RandomTraceEvent("random", Argument: 20, Result: integer, Before: 123456789, events[1].After), events[1]);
        Assert.Equal(new RandomTraceEvent("random", Argument: null, Result: fraction, Before: events[1].After, after), events[2]);
    }

    [Fact]
    public void SeededRandomizeLeavesTheCurrentStreamAlone()
    {
        DelphiRandomGenerator generator = new() { Seed = 123_456_789, IsRandomizeSuppressed = true };
        int first = generator.Next(1000);
        int afterFirst = generator.Seed;
        generator.Randomize();
        Assert.Equal(afterFirst, generator.Seed);
        int next = generator.Next(1000);
        generator.Seed = 123456789;
        Assert.Equal(first, generator.Next(1000));
        Assert.Equal(next, generator.Next(1000));
    }

    [Fact]
    public void SeedAssignedFiresOnlyOnExplicitSeedWritesAndIsolatesHandlerFaults()
    {
        DelphiRandomGenerator generator = new();
        int writes = 0;
        generator.SeedAssigned = () => writes++;
        generator.Seed = 123_456_789;
        _ = generator.Next(20);
        _ = generator.NextDouble();
        Assert.Equal(1, writes);

        generator.SeedAssigned = () => throw new InvalidOperationException("seed hook fault");
        generator.Seed = 987_654_321;
        Assert.Equal(987_654_321, generator.Seed);
    }

    [Theory]
    [InlineData(4, 6)]
    [InlineData(0x104, 7)]
    [InlineData(0x203, 2)]
    [InlineData(0x102, 4)]
    public void DialogDefaultButtonUsesWindowsResultCodes(int flags, int expected)
    {
        IDialogService? previous = RtlHost.Dialogs;
        try
        {
            RtlHost.Dialogs = new Defaults();
            Assert.Equal(expected, RtlHost.MessageBox(0, text: "message", caption: "caption", flags));
        }
        finally
        {
            RtlHost.Dialogs = previous;
        }
    }

    private sealed class Defaults : IDialogService
    {
        public int Show(DialogRequest request) => request.DefaultResult;
    }
}
