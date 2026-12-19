using System.Diagnostics;

namespace Aow.Game.Tests;

/// <summary>
/// Creates, inspects and removes directory links (NTFS junctions on Windows, symbolic links on
/// Linux and macOS) inside test directories.
/// </summary>
internal static class DirectoryLinks
{
    public static string SkipReason => OperatingSystem.IsWindows()
        ? "This account cannot create a directory junction in the test directory."
        : "This account cannot create a directory symbolic link in the test directory.";

    public static bool TryCreate(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using Process process = new();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/d /c mklink /J \"{link}\" \"{target}\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                if (!process.Start())
                {
                    return false;
                }

                _ = process.StandardOutput.ReadToEnd();
                _ = process.StandardError.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode == 0 && IsLink(link);
            }

            _ = Directory.CreateSymbolicLink(link, pathToTarget: target);
            return IsLink(link);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException or NotSupportedException)
        {
            // The account or platform refused link creation.
            return false;
        }
    }

    public static bool IsLink(string path)
    {
        try
        {
            return new DirectoryInfo(path).LinkTarget is not null
                || (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            // A missing entry is not a link.
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OverflowException)
        {
            // An entry the host refuses to inspect is treated as no link.
            return false;
        }
    }

    public static bool Remove(string path)
    {
        if (!IsLink(path))
        {
            return true;
        }

        try
        {
            Directory.Delete(path);
            return !IsLink(path);
        }
        catch (DirectoryNotFoundException)
        {
            // The link is already gone.
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The host refused to remove the link, so the caller leaves the parent directory intact.
            return false;
        }
    }
}
