using Aow.Rtl.Host;

namespace Aow.Convert;

/// <summary>
/// Output rules of the CLI (own-formats.md 3.2): an existing destination is refused without
/// --overwrite, the input is never the output under any alias, directory trees do not overlap,
/// and a destination is replaced only after the complete serialization, through a sibling
/// temporary file.
/// </summary>
public static class SafeOutput
{
    // Resolved paths take the listed spelling of each existing part. Two names
    // that both exist and differ in case stay two files. A tail that no listing
    // holds compares ignoring case on every host, so two new outputs that differ
    // only in case are one output. On a case-sensitive volume that refusal is
    // wider than the volume. A precomposed name and a canonically equivalent
    // decomposed name are one name. The walk follows a link and then lists the
    // parts of the target, including a link above the first real directory. A
    // dangling final link resolves by its target text. More than 40 link steps
    // is refused and the path is named. A cycle reaches that same bound. On
    // macOS and on iOS, /var is a link to /private/var, and a path under
    // /var/folders or /var/mobile/Containers comes back under /private. That
    // canonical path is what makes an output that is the input under another
    // name collide.
    /// <summary>The full path with every symbolic link along it resolved.</summary>
    public static string Resolve(string path) => PhysicalFileSystem.Canonical(path, followFinalLink: true);

    public static bool SamePath(string a, string b) => Compare(Resolve(a), right: Resolve(b), whole: true);

    private static string Fold(string path) => PhysicalFileSystem.FormC(path);

    /// <summary>Whether one directory tree contains the other.</summary>
    public static bool Overlaps(string a, string b) => Compare(Resolve(a), right: Resolve(b), whole: false);

    private static bool Compare(string left, string right, bool whole)
    {
        if (!string.Equals(Fold(Path.GetPathRoot(left) ?? ""), Fold(Path.GetPathRoot(right) ?? ""), comparisonType: StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string[] leftParts = Parts(left);
        string[] rightParts = Parts(right);
        if (whole && leftParts.Length != rightParts.Length)
        {
            return false;
        }

        int count = whole ? leftParts.Length : Math.Min(leftParts.Length, rightParts.Length);
        int leftUnlisted = FirstUnlisted(left, parts: leftParts);
        int rightUnlisted = FirstUnlisted(right, parts: rightParts);
        for (int i = 0; i < count; i++)
        {
            StringComparison comparison = i >= leftUnlisted || i >= rightUnlisted
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!string.Equals(Fold(leftParts[i]), Fold(rightParts[i]), comparisonType: comparison))
            {
                return false;
            }
        }

        return true;
    }

    private static string[] Parts(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        return path.Length <= root.Length
            ? []
            : path[root.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
    }

    private static int FirstUnlisted(string resolved, string[] parts)
    {
        string current = Path.GetPathRoot(resolved) ?? "";
        for (int i = 0; i < parts.Length; i++)
        {
            if (!ListingHolds(current, part: parts[i]))
            {
                return i;
            }

            current = Path.Combine(current, parts[i]);
        }

        return parts.Length;
    }

    private static bool ListingHolds(string directory, string part)
    {
        if (!Directory.Exists(directory))
        {
            return false;
        }

        try
        {
            foreach (string? name in Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName))
            {
                if (name is not null && string.Equals(PhysicalFileSystem.FormC(name), Fold(part), comparisonType: StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception error) when (PhysicalFileSystem.IsCanonicalFailure(error))
        {
            return false;
        }
    }

    public static string? CheckFile(string input, string output, bool overwrite)
    {
        return SamePath(input, output)
            ? $"The output {output} is the input file."
            : Directory.Exists(output)
            ? $"The output {output} is a directory."
            : File.Exists(output) && !overwrite ? $"The output {output} exists. Use --overwrite to replace it." : null;
    }

    /// <summary>Writes a sibling temporary, then moves it over the destination in one step.</summary>
    public static void Replace(string output, byte[] bytes)
    {
        string full = Path.GetFullPath(output);
        string directory = Path.GetDirectoryName(full) ?? ".";
        _ = Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Path.GetFileName(full)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (FileStream stream = new(temporary, mode: FileMode.CreateNew, access: FileAccess.Write, share: FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temporary, destFileName: full, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }
}
