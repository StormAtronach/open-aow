using Aow.Headless;

namespace Aow.Game.Tests;

public sealed class RunOutcomeTests
{
    [Fact]
    public void ADroppedObjectFailsTheRunAndNamesPartialLoad()
    {
        Assert.False(RunOutcome.Succeeds(complete: true, failed: false, droppedChildren: true));
        Assert.Equal(RunOutcome.PartialLoad, RunOutcome.Name(complete: true, droppedChildren: true, betweenMaps: false));
    }

    [Fact]
    public void ACleanRunKeepsItsSuccessAndOutcome()
    {
        Assert.True(RunOutcome.Succeeds(complete: true, failed: false, droppedChildren: false));
        Assert.Equal(RunOutcome.Played, RunOutcome.Name(complete: true, droppedChildren: false, betweenMaps: false));
        Assert.Equal(RunOutcome.BetweenMaps, RunOutcome.Name(complete: false, droppedChildren: false, betweenMaps: true));
    }
}
