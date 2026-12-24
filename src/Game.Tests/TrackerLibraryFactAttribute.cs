using System.Diagnostics;
using System.Reflection;
using Aow.Platform;
using Xunit.Sdk;

namespace Aow.Game.Tests;

/// <summary>
/// Skips a libopenmpt test when the game root is absent or the native library is not on the loader path.
/// On macOS a file that is only in Homebrew or MacPorts skips, and the reason says the loader does not look there.
/// A file on the loader path that fails to load still runs the test.
/// AOW_REQUIRE_NATIVE=1 does not skip. The guard fails that test with the same reason.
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
/// Fails a libopenmpt test when AOW_REQUIRE_NATIVE=1 and the library is not on the loader path.
/// The same fact attribute leaves the test to run when the file is on that path.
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
/// The skip decision for libopenmpt.
/// A loaded library and a file on the loader path both run the test.
/// Linux looks in the fixed library folders and LD_LIBRARY_PATH, then adds ldconfig.
/// macOS counts only the folders dlopen searches for a bare name, plus the resolver folder.
/// AOW_REQUIRE_NATIVE=1 never skips.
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

    internal static TrackerLibraryDecision Decide(
        bool requireNative,
        bool loaded,
        bool fileFound,
        string libraryName,
        string fileName,
        string? unsearchedFolder = null)
    {
        if (loaded || fileFound)
        {
            return new TrackerLibraryDecision(Skip: null, Failure: null);
        }

        string reason = unsearchedFolder is null
            ? $"{libraryName} is missing. {fileName} was not found next to the test program or on the library search path. Install it with the Native libraries steps in the README."
            : $"{fileName} is in {unsearchedFolder}. The loader does not look there. See the macOS section of the README.";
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

    // A glibc 2.41 directory line is "/lib/x86_64-linux-gnu: (from /etc/ld.so.conf.d/x86_64-linux-gnu.conf:3)".
    // The origin after the colon is optional.
    internal static List<string> LdconfigDirectories(string verboseOutput)
    {
        List<string> directories = [];
        foreach (string raw in verboseOutput.Split('\n'))
        {
            string line = raw.Trim().TrimEnd('\r');
            if (line.Length == 0 || line[0] != '/')
            {
                continue;
            }

            int colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            string directory = line[..colon].Trim();
            if (directory.Length > 1)
            {
                directories.Add(directory);
            }
        }

        return directories;
    }

    // The bare name uses PATH. A login PATH has neither sbin directory, so the absolute paths follow.
    // A missing ldconfig is not an error.
    internal static string[] LdconfigFileNames()
        => ["ldconfig", "/sbin/ldconfig", "/usr/sbin/ldconfig"];

    internal static string[] LinuxLibraryFolders()
    {
        string[] roots = ["/lib", "/usr/lib", "/lib64", "/usr/lib64", "/usr/local/lib"];
        string[] multiarch =
        [
            "x86_64-linux-gnu",
            "aarch64-linux-gnu",
            "i386-linux-gnu",
            "arm-linux-gnueabihf",
            "arm-linux-gnueabi",
            "powerpc64le-linux-gnu",
            "s390x-linux-gnu",
            "riscv64-linux-gnu",
        ];
        List<string> folders = [.. roots];
        foreach (string root in roots)
        {
            foreach (string arch in multiarch)
            {
                folders.Add(Path.Combine(root, arch));
            }
        }

        return [.. folders];
    }

    internal static string[] MacLoaderFolders()
    {
        string? assemblyDirectory = AssemblyDirectory();
        return assemblyDirectory is null
            ? [AppContext.BaseDirectory, Environment.CurrentDirectory, "/usr/local/lib", "/usr/lib"]
            : [AppContext.BaseDirectory, assemblyDirectory, Environment.CurrentDirectory, "/usr/local/lib", "/usr/lib"];
    }

    internal static string[] MacLibraryVariableNames()
        => ["DYLD_LIBRARY_PATH", "DYLD_FALLBACK_LIBRARY_PATH"];

    internal static string[] MacUnsearchedFolders()
        => ["/opt/homebrew/lib", "/opt/local/lib"];

    private static TrackerLibraryDecision Inspect()
    {
        string[] names = TrackerSong.LibraryFileNames();
        bool loaded = TrackerSong.TryLoad(typeof(TrackerSong).Assembly, path: null, release: true, handle: out _);
        bool found = loaded || FileIsPresent(names);
        (string Folder, string FileName)? offPath = found ? null : UnsearchedFile(names);
        return Decide(
            NativeIsRequired(Environment.GetEnvironmentVariable("AOW_REQUIRE_NATIVE")),
            loaded: loaded,
            fileFound: found,
            libraryName: "libopenmpt",
            fileName: offPath?.FileName ?? names[0],
            unsearchedFolder: offPath?.Folder);
    }

    private static bool FileIsPresent(IReadOnlyList<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            if (ResolverHas(fileName))
            {
                return true;
            }
        }

        if (OperatingSystem.IsWindows())
        {
            return WindowsLoaderHas(fileNames);
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxDirectoriesHave(fileNames)
                || ListHasAny(Environment.GetEnvironmentVariable("LD_LIBRARY_PATH"), fileNames)
                || LinuxSystemHas(fileNames);
        }

        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }

        foreach (string fileName in fileNames)
        {
            if (MacLoaderHas(fileName))
            {
                return true;
            }
        }

        return false;
    }

    private static bool WindowsLoaderHas(IReadOnlyList<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            if (ExistsIn(Environment.CurrentDirectory, fileName)
                || ExistsOnList(Environment.GetEnvironmentVariable("PATH"), fileName))
            {
                return true;
            }
        }

        return false;
    }

    private static bool LinuxDirectoriesHave(IReadOnlyList<string> fileNames)
    {
        foreach (string folder in LinuxLibraryFolders())
        {
            foreach (string fileName in fileNames)
            {
                if (ExistsIn(folder, fileName))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool MacLoaderHas(string fileName)
    {
        foreach (string folder in MacLoaderFolders())
        {
            if (ExistsIn(folder, fileName))
            {
                return true;
            }
        }

        foreach (string variable in MacLibraryVariableNames())
        {
            if (ExistsOnList(Environment.GetEnvironmentVariable(variable), fileName))
            {
                return true;
            }
        }

        return false;
    }

    private static (string Folder, string FileName)? UnsearchedFile(IReadOnlyList<string> fileNames)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        foreach (string folder in MacUnsearchedFolders())
        {
            foreach (string fileName in fileNames)
            {
                if (ExistsIn(folder, fileName))
                {
                    return (folder, fileName);
                }
            }
        }

        return null;
    }

    private static bool LinuxSystemHas(IReadOnlyList<string> fileNames)
    {
        string? listed = RunLdconfig(arguments: ["-p"]);
        if (listed is not null && LdconfigLists(listed, fileNames, fileExists: static path => File.Exists(path)))
        {
            return true;
        }

        string? verbose = RunLdconfig(arguments: ["-N", "-v"]);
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

    private static string? RunLdconfig(string[] arguments)
    {
        foreach (string fileName in LdconfigFileNames())
        {
            ToolStart start = Run(fileName, arguments);
            if (start.Started)
            {
                return start.Output;
            }
        }

        return null;
    }

    private static bool ResolverHas(string fileName)
    {
        if (ExistsIn(AppContext.BaseDirectory, fileName))
        {
            return true;
        }

        string? assemblyDirectory = AssemblyDirectory();
        return assemblyDirectory is not null && ExistsIn(assemblyDirectory, fileName);
    }

    private static string? AssemblyDirectory()
    {
        string location = typeof(TrackerSong).Assembly.Location;
        return location.Length == 0 ? null : Path.GetDirectoryName(location);
    }

    private static bool ListHasAny(string? list, IReadOnlyList<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            if (ExistsOnList(list, fileName))
            {
                return true;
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

    private readonly record struct ToolStart(bool Started, string? Output);

    private static ToolStart Run(string fileName, string[] arguments)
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
                return new ToolStart(Started: false, Output: null);
            }

            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(milliseconds: 5_000))
            {
                process.Kill(entireProcessTree: true);
                return new ToolStart(Started: true, Output: null);
            }

            string text = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
            return new ToolStart(Started: true, Output: text.Length == 0 ? null : text);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return new ToolStart(Started: false, Output: null);
        }
    }
}
