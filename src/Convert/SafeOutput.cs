namespace Aow.Convert;

/// <summary>
/// Output rules of the CLI (own-formats.md 3.2): an existing destination is refused without
/// --overwrite, the input is never the output under any alias, directory trees do not overlap,
/// and a destination is replaced only after the complete serialization, through a sibling
/// temporary file.
/// </summary>
public static class SafeOutput
{
    // Canonical full paths compare ordinally outside Windows. Resolve puts each
    // part in its on-disk case first through its own listing walk, so the ordinal
    // rule holds on a case-insensitive macOS volume and on a case-sensitive one
    // alike, with no volume probe. Two names that differ in case and both exist
    // stay two files. The game ExpandPath shortcut returns a spelling that
    // exists as spelled, and on a case-insensitive volume an alias spelling
    // exists too, so it never lands in the case of the file on disk here.
    private static readonly StringComparison s_pathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The full path with every symbolic link along it resolved.</summary>
    public static string Resolve(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetPathRoot(full) ?? "";
        string current = root;
        foreach (string part in full[root.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, ListedName(current, part));
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if (info.Exists && info.LinkTarget is not null && info.ResolveLinkTarget(true) is { } target)
            {
                current = target.FullName;
            }
        }

        return current.TrimEnd(Path.DirectorySeparatorChar);
    }

    // The name of part in the listing of its parent: an entry with the exact
    // spelling first, then the first entry that matches in another case in
    // ordinal order. A parent that is missing or does not list keeps the
    // given spelling.
    private static string ListedName(string parent, string part)
    {
        if (!Directory.Exists(parent))
        {
            return part;
        }

        try
        {
            string? twin = null;
            foreach (string entry in Directory.EnumerateFileSystemEntries(parent).Order(comparer: StringComparer.Ordinal))
            {
                string name = Path.GetFileName(entry);
                if (string.Equals(name, part, comparisonType: StringComparison.Ordinal))
                {
                    return name;
                }

                if (twin is null && string.Equals(name, part, comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    twin = name;
                }
            }

            return twin ?? part;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return part;
        }
    }

    public static bool SamePath(string a, string b) => string.Equals(Resolve(a), Resolve(b), comparisonType: s_pathComparison);

    /// <summary>Whether one directory tree contains the other.</summary>
    public static bool Overlaps(string a, string b)
    {
        string x = Resolve(a) + Path.DirectorySeparatorChar, y = Resolve(b) + Path.DirectorySeparatorChar;
        return x.StartsWith(y, comparisonType: s_pathComparison) || y.StartsWith(x, comparisonType: s_pathComparison);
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
