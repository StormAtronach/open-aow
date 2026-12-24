using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// Skips a libopenmpt test when the game root or the native library is absent.
/// The reason names the missing library and the README install step.
/// A library that is present and fails to load still runs the test, and that failure stays a failure.
/// </summary>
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

        TrackerLibraryProbeResult found = TrackerLibraryProbe.Inspect();
        bool different = found.Outcome == TrackerLoadOutcome.NotFound
            && TrackerLibraryPresence.NamesADifferentLibrary(found.Message, requestedNames: found.FileNames);
        Skip = TrackerLibraryPresence.MissingLibraryReason(
            new TrackerLibrarySight(found.Outcome, CandidateFileExists: found.CandidateFileExists, MessageNamesADifferentLibrary: different),
            libraryName: "libopenmpt",
            fileName: found.FileName);
    }
}

internal readonly record struct TrackerLibrarySight(
    TrackerLoadOutcome Outcome,
    bool CandidateFileExists,
    bool MessageNamesADifferentLibrary);

/// <summary>
/// The skip decision for a libopenmpt probe. A present file, a successful load, any failure other
/// than a missing library, and a message that names a different shared library all run the test.
/// </summary>
internal static class TrackerLibraryPresence
{
    internal static string? MissingLibraryReason(TrackerLibrarySight sight, string libraryName, string fileName)
        => sight.Outcome != TrackerLoadOutcome.NotFound || sight.CandidateFileExists || sight.MessageNamesADifferentLibrary
            ? null
            : $"{libraryName} is missing. {fileName} was not found next to the test program or on the library search path. Install it with the Native libraries steps in the README.";

    internal static bool NamesADifferentLibrary(string? message, IReadOnlyList<string> requestedNames)
    {
        if (string.IsNullOrEmpty(message))
        {
            return false;
        }

        for (int index = 0; index < message.Length; index++)
        {
            if (!IsNameCharacter(message[index]))
            {
                continue;
            }

            int end = index;
            while (end < message.Length && IsNameCharacter(message[end]))
            {
                end++;
            }

            string token = message[index..end];
            if (IsSharedLibraryName(token) && !IsRequested(token, requestedNames))
            {
                return true;
            }

            index = end;
        }

        return false;
    }

    private static bool IsRequested(string token, IReadOnlyList<string> requestedNames)
    {
        foreach (string name in requestedNames)
        {
            if (token.Equals(name, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsNameCharacter(char value)
        => char.IsAsciiLetterOrDigit(value) || value is '_' or '+' or '.' or '-';

    private static bool IsSharedLibraryName(string token)
    {
        if (HasSuffix(token, suffix: ".dll") || HasSuffix(token, suffix: ".dylib"))
        {
            return true;
        }

        int so = token.LastIndexOf(".so", comparisonType: StringComparison.OrdinalIgnoreCase);
        if (so <= 0)
        {
            return false;
        }

        if (so + 3 == token.Length)
        {
            return true;
        }

        if (token[so + 3] != '.' || so + 4 >= token.Length)
        {
            return false;
        }

        for (int index = so + 4; index < token.Length; index++)
        {
            if (!char.IsAsciiDigit(token[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasSuffix(string token, string suffix)
        => token.Length > suffix.Length && token.EndsWith(suffix, comparisonType: StringComparison.OrdinalIgnoreCase);
}
