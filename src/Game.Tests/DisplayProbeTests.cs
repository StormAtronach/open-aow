namespace Aow.Game.Tests;

/// <summary>
/// The macOS display decision. <see cref="DisplayProbe.DecisionFor"/> takes a CGError and returns
/// skip or run, and that function does not call CoreGraphics. The first access to
/// <see cref="DisplayProbe"/> runs the static probe. On macOS that probe calls
/// <c>CGGetOnlineDisplayList</c>. The call opens no window. The same facts run on Windows, Linux
/// and macOS.
/// </summary>
public sealed class DisplayProbeTests
{
    [Fact]
    public void TheNoDisplayErrorsAreTheDocumentedCodes()
    {
        Assert.Equal(1_002, DisplayProbe.WindowServerConnectionError);
        Assert.Equal(1_011, DisplayProbe.NoDisplayAvailableError);
        Assert.Equal(CoreGraphicsDisplayDecision.Skip, DisplayProbe.DecisionFor(DisplayProbe.WindowServerConnectionError));
        Assert.Equal(CoreGraphicsDisplayDecision.Skip, DisplayProbe.DecisionFor(DisplayProbe.NoDisplayAvailableError));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1_000, false)]
    [InlineData(1_001, false)]
    [InlineData(1_002, true)]
    [InlineData(1_003, false)]
    [InlineData(1_004, false)]
    [InlineData(1_005, false)]
    [InlineData(1_006, false)]
    [InlineData(1_007, false)]
    [InlineData(1_008, false)]
    [InlineData(1_010, false)]
    [InlineData(1_011, true)]
    [InlineData(-1, false)]
    public void OnlyAMissingDisplaySkips(int cgError, bool skip)
    {
        CoreGraphicsDisplayDecision expected = skip
            ? CoreGraphicsDisplayDecision.Skip
            : CoreGraphicsDisplayDecision.Run;
        Assert.Equal(expected, DisplayProbe.DecisionFor(cgError));
    }

    [Fact]
    public void AnSdlInitFailureNamesACoreGraphicsErrorThatStillRuns()
    {
        string named = SdlWindowTestHost.VideoInitFailure(sdlError: "no device", coreGraphicsError: 1_000);
        Assert.Contains("SDL video init failed: no device.", actualString: named, comparisonType: StringComparison.Ordinal);
        Assert.Contains("CGGetOnlineDisplayList returned CGError 1000.", actualString: named, comparisonType: StringComparison.Ordinal);

        string plain = SdlWindowTestHost.VideoInitFailure(sdlError: "no device", coreGraphicsError: null);
        Assert.Contains("SDL video init failed: no device.", actualString: plain, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("CGGetOnlineDisplayList", actualString: plain, comparisonType: StringComparison.Ordinal);
    }
}
