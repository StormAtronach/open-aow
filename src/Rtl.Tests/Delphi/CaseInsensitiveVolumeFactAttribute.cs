namespace Aow.Rtl.Tests;

// Windows keeps the spelling the caller gave, and this attribute skips there.
// On any other host it asks the directory listing. One stored name means the
// volume is case-insensitive and the fact runs. Two stored names mean the
// volume tells case apart, and the fact skips. The skip text names that
// absence. A probe that fails does not skip. The fact then fails with the
// probe's error. The constructor does not throw, because a throw breaks
// discovery. ListedName covers the lookup with a listing that differs in case.
public sealed class CaseInsensitiveVolumeFactAttribute : FactAttribute
{
    internal const string WindowsSkipText = "Windows keeps the given spelling. This host has no non-Windows case-insensitive volume. ListedName covers a listing that differs in case.";

    internal const string TwoSpellingsSkipText = "This volume stores both spellings of one name. A case-insensitive volume is not available on this host. ListedName covers a listing that differs in case.";

    internal static string? ProbeError { get; private set; }

    public CaseInsensitiveVolumeFactAttribute()
    {
        try
        {
            VolumeProbe probe = ReadProbe();
            Apply(
                DecisionForVolume(windowsHost: OperatingSystem.IsWindows(), storedSpellingCount: probe.StoredSpellingCount, probeError: probe.Error),
                probeError: probe.Error);
        }
        catch (Exception error)
        {
            ProbeError = $"{error.GetType().Name}: {error.Message}";
        }
    }

    /// <summary>
    /// Skip, run, or surface a probe error. Windows skips without a probe. A probe error does
    /// not skip, even when a count of two was also observed. Two or more stored spellings are
    /// the found absence and the only other skip. One stored spelling, or none, runs the fact.
    /// </summary>
    internal static VolumeProbeDecision DecisionForVolume(bool windowsHost, int? storedSpellingCount, string? probeError)
        => windowsHost
            ? VolumeProbeDecision.Skip
            : probeError is not null
                ? VolumeProbeDecision.ProbeFailed
                : storedSpellingCount >= 2
                    ? VolumeProbeDecision.Skip
                    : VolumeProbeDecision.Run;

    private void Apply(VolumeProbeDecision decision, string? probeError)
    {
        if (decision == VolumeProbeDecision.ProbeFailed)
        {
            ProbeError = probeError;
            return;
        }

        ProbeError = null;
        if (decision == VolumeProbeDecision.Skip)
        {
            Skip = OperatingSystem.IsWindows() ? WindowsSkipText : TwoSpellingsSkipText;
        }
    }

    private static VolumeProbe ReadProbe()
    {
        if (OperatingSystem.IsWindows())
        {
            return new VolumeProbe(StoredSpellingCount: null, Error: null);
        }

        string root = Path.Combine(AppContext.BaseDirectory, "case-probe-" + Guid.NewGuid().ToString("N"));
        string first = Path.Combine(root, "MiXeD");
        string second = Path.Combine(root, "mixed");
        try
        {
            _ = Directory.CreateDirectory(first);
            _ = Directory.CreateDirectory(second);
            int count = 0;
            foreach (string entry in Directory.EnumerateFileSystemEntries(root))
            {
                string? name = Path.GetFileName(entry);
                if (name is not null && name.Equals("mixed", comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }

            return new VolumeProbe(StoredSpellingCount: count, Error: null);
        }
        catch (Exception error)
        {
            return new VolumeProbe(StoredSpellingCount: null, Error: $"{error.GetType().Name}: {error.Message}");
        }
        finally
        {
            TryDeleteDirectory(second);
            TryDeleteDirectory(first);
            TryDeleteDirectory(root);
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget is null)
            {
                Directory.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private readonly record struct VolumeProbe(int? StoredSpellingCount, string? Error);
}

/// <summary>
/// What the case probe means for the fact. <see cref="ProbeFailed"/> lets the fact run and then
/// fail with the probe's error. The attribute constructor does not throw.
/// </summary>
internal enum VolumeProbeDecision
{
    Run,
    Skip,
    ProbeFailed,
}
