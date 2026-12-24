using System.Diagnostics;
using System.Reflection;
using Aow.Platform;
using Xunit.Sdk;

namespace Aow.Game.Tests;

/// <summary>
/// Skips a libopenmpt test when the game root or the native library is absent.
/// The reason names the missing library and the README install step.
/// A library file that is present and fails to load still runs the test.
/// AOW_REQUIRE_NATIVE=1 does not skip a missing library. The guard fails that test with the same reason.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TrackerLibraryFactAttribute : FactAttribute
{
    public TrackerLibraryFactAttribute()
    {
        if (InstalledContent.Missing(
                InstalledSave.ConfiguredRoot,
                shipped: [],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) is string installed)
        {
            Skip = installed;
            return;
        }

        TrackerLibraryDecision decision = TrackerLibraryPresence.Current();
        if (decision.Failure is null)
        {
            Skip = decision.Skip;
        }
    }
}

/// <summary>
/// Fails a libopenmpt test when AOW_REQUIRE_NATIVE=1 and the library file is absent.
/// The same fact attribute leaves the test to run when the file is present.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TrackerLibraryGuardAttribute : BeforeAfterTestAttribute
{
    public override void Before(MethodInfo methodUnderTest)
    {
        string? failure = TrackerLibraryPresence.Current().Failure;
        if (failure is not null)
        {
            throw new InvalidOperationException(failure);
        }
    }
}

internal readonly record struct TrackerLibraryDecision(string? Skip, string? Failure);

/// <summary>
/// The skip decision for libopenmpt. A loaded library and a file that is present both run the test.
/// The file search includes the system library folders. AOW_REQUIRE_NATIVE=1 never skips.
/// </summary>
internal static class TrackerLibraryPresence
{
    private static readonly Lock s_gate = new();
    private static bool s_known;
    private static TrackerLibraryDecision s_decision;

    internal static TrackerLibraryDecision Current()
    {
        lock (s_gate)
        {
            if (!s_known)
            {
                s_decision = Inspect();
                s_known = true;
            }

            return s_decision;
        }
    }

    internal static bool NativeIsRequired(string? value) => value == "1";

    internal static TrackerLibraryDecision Decide(bool requireNative, bool loaded, bool fileFound, string libraryName, string fileName)
    {
        if (loaded || fileFound)
        {
            return new TrackerLibraryDecision(Skip: null, Failure: null);
        }

        string reason = $"{libraryName} is missing. {fileName} was not found next to the test program or on the library search path. Install it with the Native libraries steps in the README.";
        return new TrackerLibraryDecision(Skip: requireNative ? null : reason, Failure: requireNative ? reason : null);
    }

    internal static bool LdconfigLists(string output, IReadOnlyList<string> fileNames, Func<string, bool> fileExists)
    {
        foreach (string raw in output.Split('\n'))
        {
            string line = raw.Trim().TrimEnd('\r');
            int arrow = line.IndexOf("=>", comparisonType: StringComparison.Ordinal);
            if (arrow < 0)
            {
                continue;
            }

            string path = line[(arrow + 2)..].Trim();
            if (path.Length == 0 || !fileExists(path) || !NameIsListed(Path.GetFileName(path), fileNames))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    internal static List<string> LdconfigDirectories(string verboseOutput)
    {
        List<string> directories = [];
        foreach (string raw in verboseOutput.Split('\n'))
        {
            string line = raw.Trim().TrimEnd('\r');
            if (line.Length > 1 && line[0] == '/' && line[^1] == ':')
            {
                directories.Add(line[..^1]);
            }
        }

        return directories;
    }

    internal static string[] MacLibraryFolders()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return
        [
            "/usr/lib",
            "/usr/local/lib",
            "/opt/homebrew/lib",
            "/opt/local/lib",
            Path.Combine(home, "lib"),
        ];
    }

    private static TrackerLibraryDecision Inspect()
    {
        string[] names = TrackerSong.LibraryFileNames();
        bool loaded = TrackerSong.TryLoad(typeof(TrackerSong).Assembly, path: null, release: true, handle: out _);
        bool found = loaded || FileIsPresent(names);
        return Decide(
            NativeIsRequired(Environment.GetEnvironmentVariable("AOW_REQUIRE_NATIVE")),
            loaded: loaded,
            fileFound: found,
            libraryName: "libopenmpt",
            fileName: names[0]);
    }

    private static bool FileIsPresent(IReadOnlyList<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            if (ExistsIn(AppContext.BaseDirectory, fileName)
                || ExistsIn(Environment.CurrentDirectory, fileName)
                || ExistsOnList(Environment.GetEnvironmentVariable("PATH"), fileName))
            {
                return true;
            }

            if (!OperatingSystem.IsWindows() && ExistsOnList(Environment.GetEnvironmentVariable("LD_LIBRARY_PATH"), fileName))
            {
                return true;
            }

            if (!OperatingSystem.IsMacOS())
            {
                continue;
            }

            if (ExistsOnList(Environment.GetEnvironmentVariable("DYLD_LIBRARY_PATH"), fileName)
                || ExistsOnList(Environment.GetEnvironmentVariable("DYLD_FALLBACK_LIBRARY_PATH"), fileName))
            {
                return true;
            }

            foreach (string folder in MacLibraryFolders())
            {
                if (ExistsIn(folder, fileName))
                {
                    return true;
                }
            }
        }

        return OperatingSystem.IsLinux() && LinuxSystemHas(fileNames);
    }

    private static bool LinuxSystemHas(IReadOnlyList<string> fileNames)
    {
        string? listed = Run(fileName: "ldconfig", arguments: ["-p"]);
        if (listed is not null && LdconfigLists(listed, fileNames, fileExists: static path => File.Exists(path)))
        {
            return true;
        }

        string? verbose = Run(fileName: "ldconfig", arguments: ["-N", "-v"]);
        if (verbose is null)
        {
            return false;
        }

        foreach (string directory in LdconfigDirectories(verbose))
        {
            foreach (string fileName in fileNames)
            {
                if (ExistsIn(directory, fileName))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool NameIsListed(string listed, IReadOnlyList<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            if (listed.Equals(fileName, comparisonType: StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ExistsOnList(string? list, string fileName)
    {
        if (string.IsNullOrEmpty(list))
        {
            return false;
        }

        foreach (string entry in list.Split(Path.PathSeparator, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string directory = entry.Trim().Trim('"');
            if (directory.Length > 0 && ExistsIn(directory, fileName))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ExistsIn(string directory, string fileName)
    {
        try
        {
            return File.Exists(Path.Combine(directory, fileName));
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static string? Run(string fileName, string[] arguments)
    {
        try
        {
            using Process process = new();
            process.StartInfo.FileName = fileName;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            foreach (string argument in arguments)
            {
                process.StartInfo.ArgumentList.Add(argument);
            }

            if (!process.Start())
            {
                return null;
            }

            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(milliseconds: 5_000))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            string text = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
            return text.Length == 0 ? null : text;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
