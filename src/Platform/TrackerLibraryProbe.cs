using System.Runtime.InteropServices;

namespace Aow.Platform;

internal enum TrackerLoadOutcome
{
    Loaded,
    NotFound,
    OtherFailure,
}

internal readonly record struct TrackerLibraryProbeResult(
    TrackerLoadOutcome Outcome,
    bool CandidateFileExists,
    string? Message,
    string FileName,
    IReadOnlyList<string> FileNames);

/// <summary>
/// Reports whether libopenmpt can be loaded with the same file names as <see cref="TrackerSong"/>.
/// A file on the search path counts as present when the load fails. The music player does not call this.
/// </summary>
internal static class TrackerLibraryProbe
{
    private static readonly Lock s_gate = new();
    private static bool s_known;
    private static TrackerLibraryProbeResult s_result;

    internal static TrackerLibraryProbeResult Inspect()
    {
        lock (s_gate)
        {
            if (!s_known)
            {
                s_result = Decide();
                s_known = true;
            }

            return s_result;
        }
    }

    private static TrackerLibraryProbeResult Decide()
    {
        string[] files = LibraryFileNames();
        bool candidate = false;
        foreach (string file in files)
        {
            if (CandidateExists(file))
            {
                candidate = true;
                break;
            }
        }

        if (candidate)
        {
            return new TrackerLibraryProbeResult(
                TrackerLoadOutcome.NotFound,
                CandidateFileExists: true,
                Message: null,
                FileName: files[0],
                FileNames: files);
        }

        string? message = null;
        TrackerLoadOutcome outcome = TrackerLoadOutcome.NotFound;
        foreach (string file in files)
        {
            outcome = LoadBare(file, message: out string? loadMessage);
            if (outcome != TrackerLoadOutcome.NotFound)
            {
                message = loadMessage;
                break;
            }

            message ??= loadMessage;
        }

        return new TrackerLibraryProbeResult(
            outcome,
            CandidateFileExists: false,
            Message: message,
            FileName: files[0],
            FileNames: files);
    }

    private static string[] LibraryFileNames()
        => OperatingSystem.IsWindows()
            ? ["openmpt.dll"]
            : OperatingSystem.IsLinux()
                ? ["libopenmpt.so.0", "libopenmpt.so"]
                : ["libopenmpt.0.dylib", "libopenmpt.dylib"];

    private static bool CandidateExists(string fileName)
    {
        if (ExistsIn(AppContext.BaseDirectory, fileName) || ExistsIn(Environment.CurrentDirectory, fileName))
        {
            return true;
        }

        bool onPath = ExistsOnList(Environment.GetEnvironmentVariable("PATH"), fileName);
        bool onLoaderPath = !OperatingSystem.IsWindows()
            && ExistsOnList(Environment.GetEnvironmentVariable("LD_LIBRARY_PATH"), fileName);
        bool onMacPath = !OperatingSystem.IsWindows()
            && !OperatingSystem.IsLinux()
            && ExistsOnList(Environment.GetEnvironmentVariable("DYLD_LIBRARY_PATH"), fileName);
        return onPath || onLoaderPath || onMacPath;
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

    private static TrackerLoadOutcome LoadBare(string fileName, out string? message)
    {
        try
        {
            nint handle = NativeLibrary.Load(fileName);
            NativeLibrary.Free(handle);
            message = null;
            return TrackerLoadOutcome.Loaded;
        }
        catch (DllNotFoundException error)
        {
            message = error.Message;
            return TrackerLoadOutcome.NotFound;
        }
        catch (BadImageFormatException error)
        {
            message = error.Message;
            return TrackerLoadOutcome.OtherFailure;
        }
    }
}
