using System.ComponentModel;
using System.Diagnostics;

namespace Aow.Game.Tests;

/// <summary>
/// What a failed link creation means. <see cref="Skip"/> is a proven privilege refusal.
/// <see cref="Fail"/> fails the test.
/// </summary>
internal enum LinkCreateDecision
{
    Skip,
    Fail,
}

/// <summary>
/// What an inspection of a path means. <see cref="Failed"/> is not reported as "no link".
/// </summary>
internal enum LinkInspectionDecision
{
    Link,
    NotLink,
    Failed,
}

/// <summary>
/// Creates, inspects and removes directory links (NTFS junctions on Windows, symbolic links on
/// Linux and macOS) inside test directories. A skip is only a proven privilege refusal. Every
/// other creation failure fails the test with the exit code and stderr. A failed inspection is
/// not reported as "no link".
/// </summary>
internal static class DirectoryLinks
{
    // ERROR_PRIVILEGE_NOT_HELD. The number decides. The English sentences below are the fallback
    // when mklink does not surface that number.
    internal const int PrivilegeNotHeld = 1_314;

    private static readonly string[] PrivilegeRefusalTexts =
    [
        "A required privilege is not held by the client.",
        "You do not have sufficient privilege to perform this operation.",
    ];

    public static string SkipReason => OperatingSystem.IsWindows()
        ? "This account cannot create a directory junction in the test directory."
        : "This account cannot create a directory symbolic link in the test directory.";

    /// <summary>
    /// Decides a failed create. The Windows error wins when it is present. 1314 skips, and every
    /// other Windows error fails. With no Windows error, exit code 0 fails, and stderr skips only
    /// when it contains the English text of ERROR_PRIVILEGE_NOT_HELD. mklink uses exit code 1 for
    /// every failure, so the exit code alone is not a privilege refusal.
    /// </summary>
    internal static LinkCreateDecision DecisionForFailedCreate(int exitCode, string standardError, int? windowsError)
    {
        if (windowsError is int error)
        {
            return error == PrivilegeNotHeld
                ? LinkCreateDecision.Skip
                : LinkCreateDecision.Fail;
        }

        if (exitCode == 0)
        {
            return LinkCreateDecision.Fail;
        }

        foreach (string privilegeText in PrivilegeRefusalTexts)
        {
            if (standardError.Contains(privilegeText, comparisonType: StringComparison.Ordinal))
            {
                return LinkCreateDecision.Skip;
            }
        }

        return LinkCreateDecision.Fail;
    }

    /// <summary>
    /// A missing entry is not a link. Any other exception is a failed look, and the caller must
    /// not treat that path as "no link".
    /// </summary>
    internal static LinkInspectionDecision DecisionForInspection(Type? exceptionType, bool foundLink)
        => exceptionType is null
            ? foundLink ? LinkInspectionDecision.Link : LinkInspectionDecision.NotLink
            : exceptionType == typeof(FileNotFoundException) || exceptionType == typeof(DirectoryNotFoundException)
                ? LinkInspectionDecision.NotLink
                : LinkInspectionDecision.Failed;

    public static bool TryCreate(string link, string target)
    {
        if (OperatingSystem.IsWindows())
        {
            return TryCreateJunction(link, target: target);
        }

        try
        {
            _ = Directory.CreateSymbolicLink(link, pathToTarget: target);
        }
        catch (Exception error)
        {
            return DecisionForFailedCreate(exitCode: error.HResult, standardError: error.Message, windowsError: Win32Code(error)) == LinkCreateDecision.Skip
                ? false
                : throw new InvalidOperationException(
                    $"Creating the link failed with HRESULT {error.HResult}. {error.Message}",
                    innerException: error);
        }

        return IsLink(link)
            ? true
            : throw new InvalidOperationException($"The link {link} was created and then was not a link.");
    }

    public static bool IsLink(string path)
    {
        try
        {
            bool foundLink = new DirectoryInfo(path).LinkTarget is not null
                || (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
            return DecisionForInspection(exceptionType: null, foundLink: foundLink) == LinkInspectionDecision.Link;
        }
        catch (Exception error) when (DecisionForInspection(exceptionType: error.GetType(), foundLink: false) == LinkInspectionDecision.NotLink)
        {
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

    private static bool TryCreateJunction(string link, string target)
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
            throw new InvalidOperationException("mklink did not start.");
        }

        string standardOutput = process.StandardOutput.ReadToEnd();
        string standardError = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0)
        {
            return IsLink(link)
                ? true
                : throw new InvalidOperationException($"mklink exited 0 and {link} is not a link. stderr: {standardError}");
        }

        string evidence = standardError.Length > 0 ? standardError : standardOutput;
        return DecisionForFailedCreate(exitCode: process.ExitCode, standardError: evidence, windowsError: PrivilegeErrorNumber(evidence)) == LinkCreateDecision.Skip
            ? false
            : throw new InvalidOperationException($"mklink exited {process.ExitCode}. stderr: {standardError} stdout: {standardOutput}");
    }

    private static int? PrivilegeErrorNumber(string standardError)
    {
        if (standardError.Length == 0)
        {
            return null;
        }

        string privilege = new Win32Exception(PrivilegeNotHeld).Message;
        return privilege.Length > 0 && standardError.Contains(privilege, comparisonType: StringComparison.Ordinal)
            ? PrivilegeNotHeld
            : null;
    }

    private static int? Win32Code(Exception error)
    {
        const int facility = unchecked((int)0x8007_0000);
        return (error.HResult & 0xFFFF_0000) == facility
            ? error.HResult & 0xFFFF
            : null;
    }
}
