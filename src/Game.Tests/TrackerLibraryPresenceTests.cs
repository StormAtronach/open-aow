using Aow.Platform;

namespace Aow.Game.Tests;

public sealed class TrackerLibraryPresenceTests
{
    private static readonly string[] WindowsNames = ["openmpt.dll"];
    private static readonly string[] LinuxNames = ["libopenmpt.so.0", "libopenmpt.so"];

    [Fact]
    public void AMissingLibraryNamesTheLibraryAndTheReadmeStep()
    {
        string? reason = TrackerLibraryPresence.MissingLibraryReason(
            new TrackerLibrarySight(TrackerLoadOutcome.NotFound, CandidateFileExists: false, MessageNamesADifferentLibrary: false),
            libraryName: "libopenmpt",
            fileName: "openmpt.dll");

        Assert.NotNull(reason);
        Assert.Contains("libopenmpt", reason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("openmpt.dll", reason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Native libraries", reason, comparisonType: StringComparison.Ordinal);
        Assert.Contains("README", reason, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void APresentOrBrokenLibraryRuns()
    {
        (TrackerLoadOutcome Outcome, bool CandidateFileExists, bool MessageNamesADifferentLibrary)[] rows =
        [
            (TrackerLoadOutcome.Loaded, false, false),
            (TrackerLoadOutcome.OtherFailure, false, false),
            (TrackerLoadOutcome.NotFound, true, false),
            (TrackerLoadOutcome.NotFound, false, true),
        ];
        foreach ((TrackerLoadOutcome outcome, bool candidateFileExists, bool messageNamesADifferentLibrary) in rows)
        {
            string? reason = TrackerLibraryPresence.MissingLibraryReason(
                new TrackerLibrarySight(outcome, CandidateFileExists: candidateFileExists, MessageNamesADifferentLibrary: messageNamesADifferentLibrary),
                libraryName: "libopenmpt",
                fileName: "openmpt.dll");
            Assert.Null(reason);
        }
    }

    [Fact]
    public void AWindowsMessageThatNamesOnlyTheRequestedLibraryIsNotADependency()
    {
        const string message = "Unable to load DLL 'openmpt.dll' or one of its dependencies: The specified module could not be found. (0x8007007E)";

        Assert.False(TrackerLibraryPresence.NamesADifferentLibrary(message, requestedNames: WindowsNames));
    }

    [Fact]
    public void ALinuxMessageThatNamesOnlyTheRequestedLibraryIsNotADependency()
    {
        const string message = "Unable to load shared library 'libopenmpt.so.0' or one of its dependencies. libopenmpt.so.0: cannot open shared object file: No such file or directory";

        Assert.False(TrackerLibraryPresence.NamesADifferentLibrary(message, requestedNames: LinuxNames));
    }

    [Fact]
    public void AMessageThatNamesAnotherSharedLibraryIsADependency()
    {
        const string message = "Unable to load shared library 'libopenmpt.so.0' or one of its dependencies. libmpg123.so.0: cannot open shared object file: No such file or directory";

        Assert.True(TrackerLibraryPresence.NamesADifferentLibrary(message, requestedNames: LinuxNames));
    }

    [Fact]
    public void AMacMessageThatNamesAnotherDylibIsADependency()
    {
        const string message = "Library not loaded: @rpath/libmpg123.0.dylib";

        Assert.True(TrackerLibraryPresence.NamesADifferentLibrary(message, requestedNames: ["libopenmpt.0.dylib", "libopenmpt.dylib"]));
    }

    [Fact]
    public void AnEmptyMessageNamesNoOtherLibrary()
    {
        Assert.False(TrackerLibraryPresence.NamesADifferentLibrary(message: null, requestedNames: WindowsNames));
        Assert.False(TrackerLibraryPresence.NamesADifferentLibrary(message: "", requestedNames: WindowsNames));
    }
}
