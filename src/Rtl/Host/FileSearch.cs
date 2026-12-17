using System.IO.Enumeration;

namespace Aow.Rtl.Host;

public static class FileSearch
{
    // The entries of a directory whose names match the wildcard pattern at the end of the path,
    // as SYSUTILS.PAS FindFirst and FindNext list them, in the specified deterministic order:
    // the "." and ".." entries included, an entry left out when it has a hidden, system, volume
    // or directory attribute that the attributes do not include, sorted by the upper-cased name
    // and then by the name itself, so two names that differ only in case keep one order on
    // every host, whatever order the file system listed them in.
    // A missing or unreadable directory lists nothing. The list is taken in full before the
    // caller sees the first entry.
    public static IReadOnlyList<RtlFileEntry> FindEntries(this IFileSystem files, string path, int attributes)
    {
        path = path.Replace('/', '\\');
        string directory = DelphiPaths.ExtractFilePath(path);
        if (directory.Length == 0)
        {
            directory = files.CurrentDirectory;
        }

        string pattern = DelphiPaths.ExtractFileName(path);
        try
        {
            if (!files.DirectoryExists(directory))
            {
                return [];
            }

            List<RtlFileEntry> all = [.. files.Enumerate(directory)];
            all.Add(new(Name: ".", Size: 0, Attribute: DelphiFiles.faDirectory, Modified: RtlHost.Clock.Now));
            all.Add(new(Name: "..", Size: 0, Attribute: DelphiFiles.faDirectory, Modified: RtlHost.Clock.Now));
            string expression = FileSystemName.TranslateWin32Expression(pattern);
            return [.. all
                .Where(entry => FileSystemName.MatchesWin32Expression(expression, entry.Name, ignoreCase: true))
                .Where(entry => (entry.Attribute & ~attributes & 30) == 0)
                .OrderBy(entry => entry.Name.ToUpperInvariant(), comparer: StringComparer.Ordinal)
                .ThenBy(entry => entry.Name, comparer: StringComparer.Ordinal)];
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException or OverflowException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return [];
        }
    }
}
