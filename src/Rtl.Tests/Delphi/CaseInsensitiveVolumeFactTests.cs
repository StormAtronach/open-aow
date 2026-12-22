namespace Aow.Rtl.Tests;

/// <summary>
/// The case-volume decision. The function takes the host and the probe result and returns skip,
/// run, or a probe failure. It does not touch the disk, so the same facts run on Windows, Linux
/// and macOS.
/// </summary>
public sealed class CaseInsensitiveVolumeFactTests
{
    [Theory]
    [InlineData(true, null, null, "skip")]
    [InlineData(false, 1, null, "run")]
    [InlineData(false, 2, null, "skip")]
    [InlineData(false, 3, null, "skip")]
    [InlineData(false, 0, null, "run")]
    [InlineData(false, null, "IOException: disk full", "failed")]
    [InlineData(false, 2, "IOException: disk full", "failed")]
    [InlineData(true, null, "IOException: disk full", "skip")]
    public void OnlyTwoStoredSpellingsOrWindowsSkip(bool windowsHost, int? storedSpellingCount, string? probeError, string decision)
    {
        VolumeProbeDecision expected = decision switch
        {
            "skip" => VolumeProbeDecision.Skip,
            "run" => VolumeProbeDecision.Run,
            "failed" => VolumeProbeDecision.ProbeFailed,
            _ => throw new ArgumentOutOfRangeException(nameof(decision)),
        };
        Assert.Equal(
            expected,
            CaseInsensitiveVolumeFactAttribute.DecisionForVolume(
                windowsHost,
                storedSpellingCount: storedSpellingCount,
                probeError: probeError));
    }
}
