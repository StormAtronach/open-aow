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
    public void AFileOnTheLoaderPathRunsEvenWhenAnotherFolderIsNamed()
    {
        TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
            requireNative: false,
            loaded: false,
            fileFound: true,
            libraryName: ReasonLibrary,
            fileName: "libopenmpt.0.dylib",
            unsearchedFolder: "/opt/homebrew/lib");

        Assert.Null(decision.Skip);
        Assert.Null(decision.Failure);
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
    public void LdconfigVerboseAcceptsAGlibc241DirectoryLine()
    {
        // glibc 2.41 prints the conf origin after the colon. A line without that origin still names the directory.
        const string output = """
            ldconfig: Path `/usr/lib/x86_64-linux-gnu' given more than once
            (from /etc/ld.so.conf.d/x86_64-linux-gnu.conf:3 and <builtin>:0)
            /lib/x86_64-linux-gnu: (from /etc/ld.so.conf.d/x86_64-linux-gnu.conf:3)
                    libopenmpt.so.0 -> libopenmpt.so.0.1.0
            /usr/lib: (from <builtin>:0)
            /usr/local/lib:
            """;

        Assert.Equal(
            ["/lib/x86_64-linux-gnu", "/usr/lib", "/usr/local/lib"],
            TrackerLibraryPresence.LdconfigDirectories(output));
    }

    [Fact]
    public void LinuxLibraryFoldersIncludeTheFixedDirectoriesAndMultiarch()
    {
        string[] folders = TrackerLibraryPresence.LinuxLibraryFolders();
        Assert.Contains("/lib", collection: folders);
        Assert.Contains("/usr/lib", collection: folders);
        Assert.Contains("/lib64", collection: folders);
        Assert.Contains("/usr/lib64", collection: folders);
        Assert.Contains("/usr/local/lib", collection: folders);
        Assert.Contains(Path.Combine("/lib", "x86_64-linux-gnu"), collection: folders);
        Assert.Contains(Path.Combine("/usr/lib", "x86_64-linux-gnu"), collection: folders);
        Assert.Contains(Path.Combine("/lib", "aarch64-linux-gnu"), collection: folders);
        Assert.Contains(Path.Combine("/usr/lib", "aarch64-linux-gnu"), collection: folders);
        Assert.Contains(Path.Combine("/usr/local/lib", "aarch64-linux-gnu"), collection: folders);
    }

    [Fact]
    public void LdconfigIsStartedByAbsolutePathWhenTheBareNameIsMissing()
        => Assert.Equal(["ldconfig", "/sbin/ldconfig", "/usr/sbin/ldconfig"], TrackerLibraryPresence.LdconfigFileNames());

    [Fact]
    public void MacLoaderFoldersAreWhereDlopenLooks()
    {
        string[] folders = TrackerLibraryPresence.MacLoaderFolders();
        Assert.Contains("/usr/lib", collection: folders);
        Assert.Contains("/usr/local/lib", collection: folders);
        Assert.Contains(AppContext.BaseDirectory, collection: folders);
        Assert.Contains(Environment.CurrentDirectory, collection: folders);
        Assert.DoesNotContain("/opt/homebrew/lib", collection: folders);
        Assert.DoesNotContain("/opt/local/lib", collection: folders);
        Assert.Equal(["DYLD_LIBRARY_PATH", "DYLD_FALLBACK_LIBRARY_PATH"], TrackerLibraryPresence.MacLibraryVariableNames());
        Assert.Equal(["/opt/homebrew/lib", "/opt/local/lib"], TrackerLibraryPresence.MacUnsearchedFolders());
    }

    [Fact]
    public void ALibraryOnlyInAFolderTheLoaderSkipsNamesTheFileAndTheReadme()
    {
        TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
            requireNative: false,
            loaded: false,
            fileFound: false,
            libraryName: ReasonLibrary,
            fileName: "libopenmpt.0.dylib",
            unsearchedFolder: "/opt/homebrew/lib");

        Assert.Null(decision.Failure);
        Assert.NotNull(decision.Skip);
        Assert.Contains("libopenmpt.0.dylib", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("/opt/homebrew/lib", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("loader does not look", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("README", decision.Skip, comparisonType: StringComparison.Ordinal);
        Assert.Contains("macOS", decision.Skip, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ARequiredLibraryOutsideTheLoaderPathFailsWithTheSameReason()
    {
        TrackerLibraryDecision decision = TrackerLibraryPresence.Decide(
            requireNative: true,
            loaded: false,
            fileFound: false,
            libraryName: ReasonLibrary,
            fileName: "libopenmpt.0.dylib",
            unsearchedFolder: "/opt/local/lib");

        Assert.Null(decision.Skip);
        Assert.NotNull(decision.Failure);
        Assert.Contains("libopenmpt.0.dylib", decision.Failure, comparisonType: StringComparison.Ordinal);
        Assert.Contains("loader does not look", decision.Failure, comparisonType: StringComparison.Ordinal);
        Assert.Contains("README", decision.Failure, comparisonType: StringComparison.Ordinal);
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
