using System.Reflection;
using Aow.Platform;

namespace Aow.Game.Tests;

public sealed class TrackerLibraryPresenceTests
{
    private const string ReasonLibrary = "libopenmpt";
    private const string ReasonFile = "openmpt.dll";

    [Fact]
    public void AMissingLibraryNamesTheLibraryAndTheReadmeStep()
    {
        TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
            requireNative: false,
            loaded: false,
            fileFound: false,
            libraryName: ReasonLibrary,
            fileName: ReasonFile);

        Assert.Null(decision.Failure);
        Assert.NotNull(decision.Skip);
        Assert.Contains("libopenmpt", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("openmpt.dll", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Native libraries", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("README", decision.Skip, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ARequiredMissingLibraryFailsWithTheSameReason()
    {
        TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
            requireNative: true,
            loaded: false,
            fileFound: false,
            libraryName: ReasonLibrary,
            fileName: ReasonFile);

        Assert.Null(decision.Skip);
        Assert.NotNull(decision.Failure);
        Assert.Contains("libopenmpt", decision.Failure, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Native libraries", decision.Failure, comparisonType: StringComparison.Ordinal);
        Assert.Contains("README", decision.Failure, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ALoadedOrPresentLibraryRuns()
    {
        (bool RequireNative, bool Loaded, bool FileFound)[] rows =
        [
            (false, true, false),
            (true, true, false),
            (false, false, true),
            (true, false, true),
            (true, true, true),
        ];
        foreach ((bool requireNative, bool loaded, bool fileFound) in rows)
        {
            TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
                requireNative,
                loaded: loaded,
                fileFound: fileFound,
                libraryName: ReasonLibrary,
                fileName: ReasonFile);
            Assert.Null(decision.Skip);
            Assert.Null(decision.Failure);
        }
    }

    [Fact]
    public void OnlyTheValueOneRequiresTheNativeLibrary()
    {
        Assert.False(TrackerLibraryPresence.NativeIsRequired(value: null));
        Assert.False(TrackerLibraryPresence.NativeIsRequired(value: ""));
        Assert.False(TrackerLibraryPresence.NativeIsRequired(value: "0"));
        Assert.False(TrackerLibraryPresence.NativeIsRequired(value: "true"));
        Assert.True(TrackerLibraryPresence.NativeIsRequired(value: "1"));
    }

    [Fact]
    public void LdconfigCountsAListedFileThatIsThere()
    {
        const string output = """
            libmpg123.so.0 (libc6,x86-64) => /usr/lib/x86_64-linux-gnu/libmpg123.so.0
            libopenmpt.so.0 (libc6,x86-64) => /usr/lib/x86_64-linux-gnu/libopenmpt.so.0
            libopenmpt.so (libc6,x86-64) => /usr/lib/x86_64-linux-gnu/libopenmpt.so
            """;

        Assert.True(TrackerLibraryPresence.LdconfigLists(output, fileNames: ["libopenmpt.so.0", "libopenmpt.so"], fileExists: path => path.EndsWith("libopenmpt.so.0", comparisonType: StringComparison.Ordinal)));
        Assert.False(TrackerLibraryPresence.LdconfigLists(output, fileNames: ["libopenmpt.so.0"], fileExists: _ => false));
        Assert.False(TrackerLibraryPresence.LdconfigLists(output, fileNames: ["libmissing.so"], fileExists: _ => true));
    }

    [Fact]
    public void LdconfigVerboseNamesTheScannedDirectories()
    {
        const string output = """
            ldconfig: Path `/usr/lib/x86_64-linux-gnu' given more than once
            /usr/lib/x86_64-linux-gnu:
                    libopenmpt.so.0 -> libopenmpt.so.0.1.0
            /lib/x86_64-linux-gnu:
                    libc.so.6 -> libc.so.6
            """;

        Assert.Equal(["/usr/lib/x86_64-linux-gnu", "/lib/x86_64-linux-gnu"], TrackerLibraryPresence.LdconfigDirectories(output));
    }

    [Fact]
    public void MacLibraryFoldersIncludeTheUsualPlaces()
    {
        string[] folders = TrackerLibraryPresence.MacLibraryFolders();
        Assert.Contains("/usr/lib", collection: folders);
        Assert.Contains("/usr/local/lib", collection: folders);
        Assert.Contains("/opt/homebrew/lib", collection: folders);
        Assert.Contains("/opt/local/lib", collection: folders);
        Assert.Contains(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "lib"), collection: folders);
    }

    [Fact]
    public void TheLibraryNamesMatchThePlatform()
    {
        string[] names = TrackerSong.LibraryFileNames();
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(["openmpt.dll"], names);
        }
        else if (OperatingSystem.IsLinux())
        {
            Assert.Equal(["libopenmpt.so.0", "libopenmpt.so"], names);
        }
        else
        {
            Assert.Equal(["libopenmpt.0.dylib", "libopenmpt.dylib"], names);
        }
    }

    [Fact]
    public void EachGatedAudioTestCarriesTheGuard()
    {
        MethodInfo[] methods =
        [
            .. typeof(PlatformAudioTests)
                .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(method => method.GetCustomAttribute<TrackerLibraryFactAttribute>() is not null),
        ];
        Assert.Equal(3, methods.Length);
        foreach (MethodInfo method in methods)
        {
            Assert.NotNull(method.GetCustomAttribute<TrackerLibraryGuardAttribute>());
        }
    }
}
