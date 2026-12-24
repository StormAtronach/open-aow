using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Aow.Rtl.Host;

public readonly record struct RtlFileEntry(string Name, int Size, int Attribute, DateTime Modified)
{
    // The DOS date and time of Modified, the time SYSUTILS.PAS FindFirst reports.
    public int FileDate => DelphiDateTime.FileDate(Modified);
}

// The host brief replaces these defaults through Rtl.Files and Rtl.Clock.
public interface IFileSystem
{
    string CurrentDirectory { get; }
    string VirtualDrive => Path.GetPathRoot(ExpandPath("."))?.TrimEnd('\\', '/') ?? "";

    string ExtractRelativePath(string baseFile, string destination)
    {
        // SysUtils: an empty base has no drive and no path, so the destination comes back unchanged.
        if (baseFile.Length == 0)
        {
            return destination;
        }

        string first = ExpandPath(baseFile), second = ExpandPath(destination);
        try
        {
            // Two spellings of one path enter here once. Later compares stay lexical.
            first = PhysicalFileSystem.Canonical(first, followFinalLink: false);
            second = PhysicalFileSystem.Canonical(second, followFinalLink: false);
        }
        catch (Exception error) when (PhysicalFileSystem.IsCanonicalFailure(error))
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        return !string.Equals(Path.GetPathRoot(first), Path.GetPathRoot(second), comparisonType: StringComparison.OrdinalIgnoreCase)
            ? destination
            : Path.GetRelativePath(Path.GetDirectoryName(first) ?? CurrentDirectory, path: second).Replace(Path.DirectorySeparatorChar, '\\');
    }

    bool SetCurrentDirectory(string path) => false;
    string ExpandPath(string path);
    Stream Open(string path, FileOpenMode mode);
    bool FileExists(string path);
    bool DirectoryExists(string path);
    bool DeleteFile(string path);
    bool RenameFile(string source, string target);
    // The replacement primitive of the game's file boundary (own-formats.md 4.2): moves a
    // finished, closed sibling temporary over the target in one step. A file service without it
    // refuses, so a save never truncates the old file first.
    bool ReplaceFile(string source, string target) => false;
    // Whether a stored name lies outside the host's writable layers, independent of its existence.
    bool IsExternalPath(string path) => false;
    // The layer a path resolves to, for file logs only.
    string Layer(string path) => "file";

    // The folder that holds the player's own files (saves, EmailIn, EmailOut) as the host names
    // it. A file service without a separate user folder returns null.
    string? UserDirectory => null;

    // The host path a player finds a name at: the file where it is, else the place a write of it
    // lands. Text shown to the player names this path. The layered service returns the user-layer
    // place of a name it refuses. A service without a user layer returns the name as given.
    string HostPath(string path)
    {
        try
        {
            return ExpandPath(path);
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    // The game path of a folder inside the user directory, named by its host path or by a path
    // relative to the user directory. Any other folder, and a name the service refuses, is null.
    string? UserFolder(string path) => null;
    bool CreateDirectory(string path);
    bool RemoveDirectory(string path) => false;
    int GetAttributes(string path) => -1;
    int SetAttributes(string path, int attributes) => -1;
    DateTime? LastWriteTime(string path);
    IEnumerable<RtlFileEntry> Enumerate(string directory);
}

public sealed class PhysicalFileSystem : IFileSystem
{
    public string CurrentDirectory { get => field ?? Directory.GetCurrentDirectory(); private set; }

    public bool IsExternalPath(string path) => false;

    public bool SetCurrentDirectory(string path)
    {
        if (!TryExpand(path, out string full) || !Directory.Exists(full))
        {
            return false;
        }

        CurrentDirectory = full;
        return true;
    }

    // .NET accepts "ab:c" and "a?b" as path text. Windows still refuses a colon that is not the
    // drive mark, and the Win32 invalid name characters. Linux and macOS refuse only NUL and slash,
    // so those names stay real files there. A query of a refused name is the failure value.
    private bool TryExpand(string path, out string full)
    {
        if (HostRefuses(path))
        {
            full = "";
            return false;
        }

        try
        {
            full = ExpandPath(path);
            return true;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            full = "";
            return false;
        }
    }

    private static readonly SearchValues<char> s_invalidFileNameCharacters = SearchValues.Create(Path.GetInvalidFileNameChars());

    // "\\?\" is an extended-path prefix. The question mark in that prefix is not a character of the name.
    private static bool HostRefuses(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        int start = path.Length >= 4 && path[0] == '\\' && path[1] == '\\' && path[2] == '?' && path[3] == '\\' ? 4 : 0;
        for (int i = start; i < path.Length; i++)
        {
            char character = path[i];
            if (character is '\\' or '/')
            {
                continue;
            }

            // "C:" at the start, or "\\?\C:", is a drive mark. Any other colon is a refused name part.
            if (character == ':' && i == start + 1)
            {
                continue;
            }

            if (s_invalidFileNameCharacters.Contains(character))
            {
                return true;
            }
        }

        return false;
    }

    private static Exception OpenRefusal(string path, FileOpenMode mode)
    {
        bool writing = mode == FileOpenMode.Create || ((int)mode & 3) != 0;
        return writing
            ? new IOException($"The name cannot be written: {path}")
            : new FileNotFoundException($"No such file: {path}", fileName: path);
    }

    public string ExpandPath(string path)
    {
        string full = Path.GetFullPath(path.Length == 0 ? "." : path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar), basePath: CurrentDirectory);
        if (OperatingSystem.IsWindows())
        {
            return full;
        }

        // The directory listing is the case source. File.Exists is true for a
        // different spelling on a case-insensitive volume, so it is not an
        // exact-case test. A case-sensitive APFS volume and a case-insensitive
        // Linux mount both take the name the listing stores.
        string resolved = Resolve(full);
        return full.EndsWith(Path.DirectorySeparatorChar) && !resolved.EndsWith(Path.DirectorySeparatorChar)
            ? resolved + Path.DirectorySeparatorChar
            : resolved;
    }

    // The stored name of one part. Both sides fold to Unicode form C before the
    // ordinal compare, so canonically equivalent spellings are one name. The
    // names are one directory listing, so the operating system is not a guess
    // about case sensitivity. An exact spelling wins. Otherwise the ordinal-first
    // form C match wins, then the ordinal-first ignore-case twin. A part the
    // listing does not hold keeps the spelling the caller gave.
    internal static string ListedName(string part, IEnumerable<string?> names)
    {
        string foldedPart = FormC(part);
        string? composed = null;
        string? twin = null;
        foreach (string? name in names)
        {
            if (name is null)
            {
                continue;
            }

            if (string.Equals(name, part, comparisonType: StringComparison.Ordinal))
            {
                return name;
            }

            string folded = FormC(name);
            if (string.Equals(folded, foldedPart, comparisonType: StringComparison.Ordinal))
            {
                if (composed is null || string.CompareOrdinal(name, composed) < 0)
                {
                    composed = name;
                }
            }
            else if (string.Equals(folded, foldedPart, comparisonType: StringComparison.OrdinalIgnoreCase)
                && (twin is null || string.CompareOrdinal(name, twin) < 0))
            {
                twin = name;
            }
        }

        return composed ?? twin ?? part;
    }

    // Unicode form C. The process runs with invariant globalization, so
    // String.Normalize returns the text unchanged. The tables are Unicode 17.0.0.
    // A string whose units are all below U+0300 is already form C. That path
    // does not load the tables.
    public static string FormC(string text)
    {
        foreach (char unit in text)
        {
            if (unit >= '\u0300')
            {
                return FoldMarked(text);
            }
        }

        return text;
    }

    // A separate method, so an ASCII name does not initialize the form C tables.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string FoldMarked(string text) => UnicodeFormC.Fold(text);

    // The game writes its paths in the case of its data. The volume stores a
    // part in the case of its directory entry. Each part that exists takes
    // that case. A listing that fails keeps the given part, so a probe stays a
    // probe. The walk does not follow a symbolic link, so an ancestor such as
    // /var stays the path the caller gave.
    private string Resolve(string full)
    {
        string currentPath = Path.GetPathRoot(full)!;
        foreach (string part in full[currentPath.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string? stored = null;
            if (Directory.Exists(currentPath))
            {
                try
                {
                    stored = ListedName(part, names: Directory.EnumerateFileSystemEntries(currentPath).Select(Path.GetFileName));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or OverflowException)
                {
                    HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                    stored = null;
                }
            }

            currentPath = Path.Combine(currentPath, stored ?? part);
        }

        return currentPath;
    }

    // The canonical spelling of one path. Existing ancestors that are links are
    // resolved, and each part takes the name the listing stores. The final
    // component is followed only when followFinalLink is true. A dangling final
    // link then resolves by its target text, and the parts of that target go
    // back through the listing. More than 40 link steps is refused and the
    // original path is named. A cycle reaches that same bound. A listing that
    // fails keeps the given part.
    public static string Canonical(string path, bool followFinalLink)
    {
        string full = Path.GetFullPath(path);
        return Walk(full, followFinalLink: followFinalLink, origin: full, steps: 0);
    }

    // The file service expands to the stored spelling. Windows also resolves each listed part.
    // The platform case rule then distinguishes real case twins without folding a Windows name.
    public static bool SamePath(IFileSystem files, string first, string second)
    {
        string left = files.ExpandPath(first);
        string right = files.ExpandPath(second);
        if (OperatingSystem.IsWindows())
        {
            left = Canonical(left, followFinalLink: false);
            right = Canonical(right, followFinalLink: false);
        }

        return OperatingSystem.IsWindows()
            ? HostNameComparer.OrdinalIgnoreCase.Equals(left, y: right)
            : left == right;
    }

    // The failures a canonical walk turns into the lexical path. ListPart and
    // LinkText already catch OverflowException and keep the given part. Callers
    // still catch that exception, so a failure outside those two stays fail-closed.
    public static bool IsCanonicalFailure(Exception error)
        => error is IOException or UnauthorizedAccessException or ArgumentException
            or NotSupportedException or PathTooLongException or OverflowException;

    private const int MaxLinkSteps = 40;

    private static int NextLinkStep(int steps, string origin)
    {
        int next = steps + 1;
        return next > MaxLinkSteps
            ? throw new IOException($"The path follows more than 40 link steps: {origin}")
            : next;
    }

    private static string Walk(string full, bool followFinalLink, string origin, int steps)
    {
        string root = Path.GetPathRoot(full) ?? "";
        string currentPath = root;
        string[] parts = full.Length <= root.Length
            ? []
            : full[root.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            currentPath = Path.Combine(currentPath, ListPart(currentPath, part: parts[i]));
            string? link = LinkText(currentPath);
            if (link is null)
            {
                continue;
            }

            if (i == parts.Length - 1 && !followFinalLink)
            {
                break;
            }

            string parent = Path.GetDirectoryName(currentPath) ?? currentPath;
            string target = Path.IsPathFullyQualified(link) ? link : Path.GetFullPath(link, basePath: parent);
            // A missing target stays the link path when the caller asked for
            // ancestors only. The link remains in the path for the layer to refuse.
            if (!followFinalLink && !Directory.Exists(target))
            {
                continue;
            }

            steps = NextLinkStep(steps, origin);

            for (int j = i + 1; j < parts.Length; j++)
            {
                target = Path.Combine(target, parts[j]);
            }

            return Walk(Path.GetFullPath(target), followFinalLink: followFinalLink, origin: origin, steps: steps);
        }

        return currentPath.Length <= root.Length ? currentPath : currentPath.TrimEnd(Path.DirectorySeparatorChar);
    }

    private static string ListPart(string directory, string part)
    {
        try
        {
            return Directory.Exists(directory)
                ? ListedName(part, names: Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName))
                : part;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OverflowException)
        {
            return part;
        }
    }

    // LinkTarget reports the link itself, including a dangling link, and does
    // not require the target to exist.
    private static string? LinkText(string path)
    {
        try
        {
            string? target = new DirectoryInfo(path).LinkTarget ?? new FileInfo(path).LinkTarget;
            return string.IsNullOrEmpty(target) ? null : target;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OverflowException)
        {
            return null;
        }
    }

    // Follows links until the accumulated path equals one canonical root, then
    // appends the unconsumed parts to that root's stored spelling. Each of
    // those parts takes the listed name until a link, and the link plus the
    // parts after it stay as given. The first pair is the preferred root. A
    // link at the matched root is not followed. More than 40 link steps throws.
    // No matching root returns null.
    public static string? CanonicalUntilRoot(
        string path,
        string firstCanonical,
        string firstStored,
        string secondCanonical,
        string secondStored)
    {
        string full = Path.GetFullPath(path);
        return WalkUntilRoot(
            full,
            origin: full,
            steps: 0,
            firstCanonical: firstCanonical,
            firstStored: firstStored,
            secondCanonical: secondCanonical,
            secondStored: secondStored);
    }

    private static string? WalkUntilRoot(
        string full,
        string origin,
        int steps,
        string firstCanonical,
        string firstStored,
        string secondCanonical,
        string secondStored)
    {
        string root = Path.GetPathRoot(full) ?? "";
        string currentPath = root;
        string[] parts = full.Length <= root.Length
            ? []
            : full[root.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            currentPath = Path.Combine(currentPath, ListPart(currentPath, part: parts[i]));
            if (SameCanonical(currentPath, firstCanonical))
            {
                return AppendRest(firstStored, parts, start: i + 1);
            }

            if (SameCanonical(currentPath, secondCanonical))
            {
                return AppendRest(secondStored, parts, start: i + 1);
            }

            string? link = LinkText(currentPath);
            if (link is null)
            {
                continue;
            }

            string parent = Path.GetDirectoryName(currentPath) ?? currentPath;
            string target = Path.IsPathFullyQualified(link) ? link : Path.GetFullPath(link, basePath: parent);
            steps = NextLinkStep(steps, origin);

            for (int j = i + 1; j < parts.Length; j++)
            {
                target = Path.Combine(target, parts[j]);
            }

            return WalkUntilRoot(
                Path.GetFullPath(target),
                origin: origin,
                steps: steps,
                firstCanonical: firstCanonical,
                firstStored: firstStored,
                secondCanonical: secondCanonical,
                secondStored: secondStored);
        }

        return null;
    }

    private static bool SameCanonical(string left, string right)
        => string.Equals(
            FormC(Path.TrimEndingDirectorySeparator(left)),
            FormC(Path.TrimEndingDirectorySeparator(right)),
            comparisonType: StringComparison.OrdinalIgnoreCase);

    // The stored root spelling plus the listed name of each later part. A link
    // stops the listing. The link and everything after it stay in the path.
    public static string ListedWithin(string storedRoot, string path)
    {
        string[] given = SplitParts(path);
        return AppendRest(storedRoot, parts: given, start: SplitParts(storedRoot).Length);
    }

    private static string[] SplitParts(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        return path.Length <= root.Length
            ? []
            : path[root.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
    }

    private static string AppendRest(string stored, string[] parts, int start)
    {
        string currentPath = stored;
        for (int i = start; i < parts.Length; i++)
        {
            if (StopsListing(currentPath))
            {
                for (int j = i; j < parts.Length; j++)
                {
                    currentPath = Path.Combine(currentPath, parts[j]);
                }

                return currentPath;
            }

            currentPath = Path.Combine(currentPath, ListPart(currentPath, part: parts[i]));
        }

        return currentPath;
    }

    // A link is not a directory to list. LinkTarget covers a symbolic link and
    // a junction that has link text. Windows then reads the reparse bit, the
    // same check the layer uses for a reparse point with no link text.
    private static bool StopsListing(string path)
    {
        if (LinkText(path) is not null)
        {
            return true;
        }

        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        uint attributes = GetFileAttributesW(path);
        return attributes != 0xFFFF_FFFF && (attributes & 0b0100_0000_0000) != 0;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "GetFileAttributesW")]
    private static extern uint GetFileAttributesW(string fileName);

    // A drive root folds A through Z. Those letters are the case a root uses.
    private static bool SameRoot(string left, string right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (int i = 0; i < left.Length; i++)
        {
            int leftCode = left[i];
            int rightCode = right[i];
            if (leftCode is >= 'A' and <= 'Z')
            {
                leftCode += 32;
            }

            if (rightCode is >= 'A' and <= 'Z')
            {
                rightCode += 32;
            }

            if (leftCode != rightCode)
            {
                return false;
            }
        }

        return true;
    }

    public Stream Open(string path, FileOpenMode mode)
    {
        string opened = TryExpand(path, out string full) ? full : throw OpenRefusal(path, mode);
        return new FileStream(opened, mode: mode == FileOpenMode.Create ? FileMode.Create : FileMode.Open,
            access: mode == FileOpenMode.Create ? FileAccess.ReadWrite : ((int)mode & 3) switch { 0 => FileAccess.Read, 1 => FileAccess.Write, _ => FileAccess.ReadWrite },
            share: ((int)mode & 0xF0) == (int)FileOpenMode.ShareDenyWrite ? FileShare.Read : FileShare.ReadWrite);
    }

    public string ExtractRelativePath(string baseFile, string destination)
        => baseFile.Length == 0 || !TryExpand(baseFile, full: out string first) || !TryExpand(destination, full: out string second)
            || !SameRoot(Path.GetPathRoot(first) ?? "", right: Path.GetPathRoot(second) ?? "")
            ? destination
            : Path.GetRelativePath(Path.GetDirectoryName(first) ?? CurrentDirectory, path: second).Replace(Path.DirectorySeparatorChar, '\\');

    public bool FileExists(string path) => TryExpand(path, out string full) && File.Exists(full);
    public bool DirectoryExists(string path) => TryExpand(path, out string full) && Directory.Exists(full);
    public string Layer(string path) => TryExpand(path, full: out _) ? "file" : "none";

    private static bool Attempt(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return false;
        }
    }

    public bool DeleteFile(string path) => FileExists(path) && Attempt(() => File.Delete(ExpandPath(path)));
    public bool RenameFile(string source, string target) => Attempt(() => File.Move(ExpandPath(source), destFileName: ExpandPath(target)));
    public bool ReplaceFile(string source, string target) => FileExists(source) && Attempt(() => File.Move(ExpandPath(source), destFileName: ExpandPath(target), overwrite: true));

    public bool CreateDirectory(string path)
        => TryExpand(path, full: out string full)
            && !Directory.Exists(full)
            && Directory.Exists(Path.GetDirectoryName(full))
            && Attempt(() => Directory.CreateDirectory(full));

    public bool RemoveDirectory(string path) => DirectoryExists(path) && Attempt(() => Directory.Delete(ExpandPath(path)));

    public int GetAttributes(string path)
    {
        if (!TryExpand(path, out string full))
        {
            return -1;
        }

        try
        {
            return (int)File.GetAttributes(full);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OverflowException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return -1;
        }
    }

    public int SetAttributes(string path, int attributes) => Attempt(() => File.SetAttributes(ExpandPath(path), fileAttributes: (FileAttributes)attributes)) ? 0 : -1;

    public DateTime? LastWriteTime(string path)
    {
        if (!FileExists(path))
        {
            return null;
        }

        try
        {
            return RtlFileTime.LastWriteTime(ExpandPath(path));
        }
        catch (OverflowException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return null;
        }
    }

    public IEnumerable<RtlFileEntry> Enumerate(string directory)
    {
        if (!DirectoryExists(directory))
        {
            yield break;
        }

        using IEnumerator<string> enumerator = OpenEntries(ExpandPath(directory));
        while (MoveNextEntry(enumerator, out string path))
        {
            if (TryReadEntry(path, out RtlFileEntry entry))
            {
                yield return entry;
            }
        }
    }

    private static IEnumerator<string> OpenEntries(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).GetEnumerator();
        }
        catch (OverflowException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            return Enumerable.Empty<string>().GetEnumerator();
        }
    }

    private static bool MoveNextEntry(IEnumerator<string> enumerator, out string path)
    {
        try
        {
            if (!enumerator.MoveNext())
            {
                path = "";
                return false;
            }

            path = enumerator.Current;
            return true;
        }
        catch (OverflowException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            path = "";
            return false;
        }
    }

    private static bool TryReadEntry(string path, out RtlFileEntry entry)
    {
        try
        {
            FileAttributes attribute = File.GetAttributes(path);
            int byteCount = (attribute & FileAttributes.Directory) != 0 ? 0 : unchecked((int)new FileInfo(path).Length);
            entry = new(Path.GetFileName(path), Size: byteCount, Attribute: (int)attribute, Modified: RtlFileTime.LastWriteTime(path));
            return true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            entry = default;
            return false;
        }
        catch (OverflowException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            entry = default;
            return false;
        }
    }
}
