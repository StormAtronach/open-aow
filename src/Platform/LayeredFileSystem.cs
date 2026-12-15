using System.Runtime.InteropServices;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Platform;

/// <summary>
/// The install is a snapshot. All mutations target the user layer. A user path is resolved
/// live. Two names that differ only in case have one winner, the ordinal-first entry, including
/// an exact spelling of the other name. A lookup and a listing pick that same name. The extra
/// listing runs only for a directory that can hold both spellings. The user layer's listings
/// are not cached.
/// </summary>
public sealed class LayeredFileSystem : IFileSystem
{
    private readonly Dictionary<string, string> _rootTree = [with(StringComparer.OrdinalIgnoreCase)];
    private string _current = "";
    private readonly string[] _userOnly;

    public LayeredFileSystem(string gameRoot, string userDirectory, IEnumerable<string>? userOnlyDirectories = null)
    {
        _userOnly = userOnlyDirectories?.Select(p => p.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)).ToArray() ?? [];
        GameRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot));
        UserDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(userDirectory));
        if (!Directory.Exists(GameRoot))
        {
            throw new DirectoryNotFoundException(GameRoot);
        }

        RejectLink(GameRoot);
        if (!Same(GameRoot, UserDirectory) && (Within(GameRoot, child: UserDirectory) || Within(UserDirectory, child: GameRoot)))
        {
            throw new ArgumentException("The two layers must be separate directories or the same directory.");
        }

        Snapshot(GameRoot, relative: "");
        EnsureDirectory(UserDirectory);
    }

    public string GameRoot { get; }
    public string UserDirectory { get; }
    public string VirtualDrive => OperatingSystem.IsWindows() ? Path.GetPathRoot(GameRoot)![..2] : "C:";
    public string CurrentDirectory => PublicPath(_current);

    private string PublicPath(string relative) => OperatingSystem.IsWindows() ? Path.Combine(GameRoot, relative) : $"{VirtualDrive}\\{relative.Replace(Path.DirectorySeparatorChar, '\\')}";
    private static bool Same(string a, string b) => string.Equals(a, b, comparisonType: StringComparison.OrdinalIgnoreCase);
    private static bool Within(string parent, string child) => child.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar, comparisonType: StringComparison.OrdinalIgnoreCase);

    // A link inside a layer is refused, and so is a layer root that is itself a link.
    // An ancestor of the root is the operating system's layout. On macOS and on
    // iOS, /var is a link to /private/var, and a layer under /var/folders or
    // /var/mobile/Containers is a normal directory.
    private static void RejectLink(string path)
    {
        if (IsLink(path))
        {
            throw new UnauthorizedAccessException($"Links are outside the virtual drive: {path}");
        }
    }

    // Windows reports every reparse point. Off Windows, LinkTarget reads the
    // link with readlink and does not stat it. File.GetAttributes stats the
    // node and checks the group, and that check throws OverflowException for
    // a root-owned directory on the iOS simulator.
    private static bool IsLink(string path)
        => OperatingSystem.IsWindows()
            ? (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0
            : new FileInfo(path).LinkTarget is not null;

    private void EnsureDirectory(string path)
    {
        string? parent = Path.GetDirectoryName(path);
        if (parent is not null)
        {
            EnsureDirectory(parent);
        }

        if (Directory.Exists(path))
        {
            if (LiesInLayer(path))
            {
                RejectLink(path);
            }

            return;
        }

        _ = Directory.CreateDirectory(path);
    }

    private bool LiesInLayer(string path)
        => Same(path, GameRoot) || Within(GameRoot, child: path)
            || Same(path, UserDirectory) || Within(UserDirectory, child: path);

    private void Snapshot(string directory, string relative)
    {
        _rootTree[relative] = directory;
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            if (IsLink(entry))
            {
                continue;
            }

            string key = Path.Combine(relative, Path.GetFileName(entry));
            if (_userOnly.Any(p => Same(p, key)))
            {
                continue;
            }

            if (!_rootTree.TryAdd(key, entry))
            {
                throw new IOException($"Ambiguous install name: {key}");
            }

            if (Directory.Exists(entry))
            {
                Snapshot(entry, relative: key);
            }
        }
    }

    private string Relative(string path)
    {
        path = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        if (Same(path, GameRoot))
        {
            return "";
        }

        if (Within(GameRoot, child: path))
        {
            path = path[(GameRoot.Length + 1)..];
        }
        else if (Same(path, UserDirectory))
        {
            return "";
        }
        else if (Within(UserDirectory, child: path))
        {
            path = path[(UserDirectory.Length + 1)..];
        }
        else if (path.Length >= 2 && path[1] == ':')
        {
            if (!Same(path[..2], VirtualDrive))
            {
                throw new UnauthorizedAccessException("Unknown virtual drive.");
            }

            path = path[2..].TrimStart(Path.DirectorySeparatorChar);
        }
        else
        {
            path = Path.IsPathRooted(path) ? path.TrimStart(Path.DirectorySeparatorChar) : Path.Combine(_current, path);
        }

        List<string> parts = [];
        foreach (string part in path.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }

                continue;
            }
            if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.Contains(':'))
            {
                throw new ArgumentException("Invalid path component.");
            }

            parts.Add(part);
        }
        return Path.Combine([.. parts]);
    }

    // A malformed component or a foreign drive is a missing name. The query callers want the
    // failure value, the same answer Win32 gave, and they do not want the exception.
    private bool TryRelative(string path, out string relative)
    {
        try
        {
            relative = Relative(path);
            return true;
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException)
        {
            relative = "";
            return false;
        }
    }

    private static Exception OpenRefusal(string path, FileOpenMode mode)
    {
        bool writing = mode == FileOpenMode.Create || ((int)mode & 3) != 0;
        return writing
            ? new IOException($"The name cannot be written: {path}")
            : new FileNotFoundException($"No such file: {path}", fileName: path);
    }

    public string ExpandPath(string path) => PublicPath(Relative(path));

    public string ExtractRelativePath(string baseFile, string destination)
    {
        // SysUtils: an empty base has no drive and no path, so the destination comes back unchanged.
        // A name this service refuses comes back unchanged too.
        if (baseFile.Length == 0 || !TryRelative(baseFile, relative: out string baseRelative) || !TryRelative(destination, relative: out string destinationRelative))
        {
            return destination;
        }

        static bool DirectoryPath(string path) => path.EndsWith('\\') || path.EndsWith('/');
        string[] first = baseRelative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        string[] second = destinationRelative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        int baseCount = DirectoryPath(baseFile) ? first.Length : Math.Max(0, first.Length - 1);
        int destinationCount = DirectoryPath(destination) ? second.Length : Math.Max(0, second.Length - 1);
        int common = 0;
        while (common < baseCount && common < destinationCount && Same(first[common], second[common]))
        {
            common++;
        }

        IEnumerable<string> parts = Enumerable.Repeat("..", count: baseCount - common).Concat(second.Skip(common).Take(destinationCount - common));
        if (!DirectoryPath(destination) && second.Length > 0)
        {
            parts = parts.Append(second[^1]);
        }

        string result = string.Join("\\", values: parts);
        return DirectoryPath(destination) && result.Length > 0 ? $"{result}\\" : result;
    }

    public bool SetCurrentDirectory(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return false;
        }

        try
        {
            string? found = ReadLocation(relative);
            if (found is null || !Directory.Exists(found))
            {
                return false;
            }

            _current = relative;
            return true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Each part is the ordinal-first spelling. A case-sensitive directory is listed even after an
    // exact hit, so the other twin cannot win by being the spelling the caller typed.
    private string? UserLocation(string relative)
    {
        string location = UserDirectory;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string? match = ExistingPart(location, part: part);
            if (match is null)
            {
                return null;
            }

            RejectLink(match);
            location = match;
        }

        return location;
    }

    private static string? ExistingPart(string directory, string part)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        string exact = Path.Combine(directory, part);
        bool exactExists = File.Exists(exact) || Directory.Exists(exact);
        bool caseSensitive = DirectoryCanHoldCaseTwins(directory);
        IEnumerable<string?> names = caseSensitive || !exactExists
            ? Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName)
            : [];
        string? found = ChooseExistingName(caseSensitive: caseSensitive, part: part, exactExists: exactExists, listedNames: names);
        return found is null ? null : Path.Combine(directory, found);
    }

    // The ordinal-first name when two spellings can exist. An exact hit on a case-insensitive
    // directory is that spelling, and the directory is not listed.
    private static string? ChooseExistingName(bool caseSensitive, string part, bool exactExists, IEnumerable<string?> listedNames)
        => exactExists && !caseSensitive
            ? part
            : OrdinalFirstMatch(listedNames, part: part) ?? (exactExists ? part : null);

    // Windows asks the directory whether it can hold two spellings. A case-insensitive Windows
    // directory keeps the caller's spelling. Every other host lists the directory and takes the
    // stored name, on a case-sensitive volume and on a case-insensitive one. The operating system
    // is not a guess about the volume. The answer is not cached, so a later change is seen on
    // the next lookup. A failed Windows query is treated as able to hold twins, so the
    // ordinal-first rule still holds.
    private static bool DirectoryCanHoldCaseTwins(string directory)
        => !OperatingSystem.IsWindows() || WindowsDirectoryIsCaseSensitive(directory);

    private static bool WindowsDirectoryIsCaseSensitive(string directory)
    {
        IntPtr handle = CreateFileW(directory, dwDesiredAccess: 0x8000_0000, dwShareMode: 7, lpSecurityAttributes: 0, dwCreationDisposition: 3, dwFlagsAndAttributes: 0x0200_0000, hTemplateFile: 0);
        if (handle == IntPtr.Zero || handle == new IntPtr(-1))
        {
            return true;
        }

        try
        {
            return !GetFileInformationByHandleEx(handle, FileInformationClass: 23, lpFileInformation: out CaseSensitiveDirectory info, dwBufferSize: (uint)Marshal.SizeOf<CaseSensitiveDirectory>())
                || (info.Flags & 1) != 0;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CaseSensitiveDirectory
    {
        public uint Flags;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
    private static extern IntPtr CreateFileW(string fileName, uint dwDesiredAccess, uint dwShareMode, nint lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, nint hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(IntPtr handle, int FileInformationClass, out CaseSensitiveDirectory lpFileInformation, uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    // The ordinal-first of the names that match part, ignoring case. "B.txt" wins over "b.txt".
    private static string? OrdinalFirstMatch(IEnumerable<string?> names, string part)
        => names.Order(StringComparer.Ordinal).FirstOrDefault(name => name is not null && Same(name, part));

    // One path per case-insensitive file name. The ordinal-first path wins. A later twin is skipped.
    private static IReadOnlyList<string> OrdinalFirstEntries(IEnumerable<string> entries)
    {
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        List<string> kept = [];
        foreach (string entry in entries.Order(StringComparer.Ordinal))
        {
            if (seen.Add(Path.GetFileName(entry)))
            {
                kept.Add(entry);
            }
        }

        return kept;
    }

    // One walk resolves every part. An ancestor that is a file blocks the name. A missing part
    // falls through to the game-root snapshot. Repeating the walk for each ancestor gives the
    // same answer and is not done here.
    private string? ReadLocation(string relative)
    {
        string[] parts = relative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        string location = UserDirectory;
        for (int i = 0; i < parts.Length; i++)
        {
            string? match = ExistingPart(location, part: parts[i]);
            if (match is null)
            {
                return Same(GameRoot, UserDirectory) ? null : _rootTree.GetValueOrDefault(relative);
            }

            RejectLink(match);
            if (!Directory.Exists(match))
            {
                return i == parts.Length - 1 ? match : null;
            }

            location = match;
        }

        return location;
    }

    private string WriteLocation(string relative)
    {
        string location = UserDirectory;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string? match = ExistingPart(location, part: part);
            location = match ?? Path.Combine(location, part);
            if (match is not null)
            {
                RejectLink(match);
            }
        }
        return location;
    }

    // A write of an unknown virtual drive keeps UnauthorizedAccessException. The host check
    // and the file verification require that exception. A read of the same drive, and a
    // malformed component, use the refusal below.
    private bool TryOpenName(string path, FileOpenMode mode, out string relative)
    {
        try
        {
            relative = Relative(path);
            return true;
        }
        catch (UnauthorizedAccessException) when (mode == FileOpenMode.Create || ((int)mode & 3) != 0)
        {
            throw;
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException)
        {
            relative = "";
            return false;
        }
    }

    public Stream Open(string path, FileOpenMode mode)
    {
        if (!TryOpenName(path, mode: mode, relative: out string relative))
        {
            throw OpenRefusal(path, mode);
        }

        bool create = mode == FileOpenMode.Create;
        FileAccess access = create ? FileAccess.ReadWrite : ((int)mode & 3) switch { 0 => FileAccess.Read, 1 => FileAccess.Write, 2 => FileAccess.ReadWrite, _ => throw new ArgumentException("Invalid open mode.") };
        string target;
        if (access == FileAccess.Read)
        {
            target = ReadLocation(relative) ?? throw new FileNotFoundException(path);
        }
        else
        {
            target = WriteLocation(relative);
            EnsureDirectory(Path.GetDirectoryName(target)!);
            if (!create && !File.Exists(target))
            {
                File.Copy(ReadLocation(relative) ?? throw new FileNotFoundException(path), destFileName: target);
                File.SetAttributes(target, fileAttributes: File.GetAttributes(target) & ~FileAttributes.ReadOnly);
            }
        }
        return new FileStream(target, mode: create ? FileMode.Create : FileMode.Open, access,
            share: ((int)mode & 0xF0) == (int)FileOpenMode.ShareDenyWrite ? FileShare.Read : FileShare.ReadWrite);
    }

    public bool FileExists(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return false;
        }

        try
        {
            return ReadLocation(relative) is { } found && File.Exists(found);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool DirectoryExists(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return false;
        }

        try
        {
            return ReadLocation(relative) is { } found && Directory.Exists(found);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private bool Mutate(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: e);
            return false;
        }
    }

    public bool DeleteFile(string path) => Mutate(() =>
    {
        string target = WriteLocation(Relative(path));
        if (!File.Exists(target))
        {
            throw new FileNotFoundException(path);
        }

        File.Delete(target);
    });

    public bool RenameFile(string source, string target) => Mutate(() =>
    {
        string destination = WriteLocation(Relative(target));
        EnsureDirectory(Path.GetDirectoryName(destination)!);
        File.Move(WriteLocation(Relative(source)), destFileName: destination);
    });

    // Both paths resolve in the user layer, so the move stays on one volume and replaces the
    // _user copy in one step. A shipped file is shadowed, never written.
    public bool ReplaceFile(string source, string target) => Mutate(() =>
    {
        string from = WriteLocation(Relative(source));
        if (!File.Exists(from))
        {
            throw new FileNotFoundException(source);
        }

        string destination = WriteLocation(Relative(target));
        EnsureDirectory(Path.GetDirectoryName(destination)!);
        File.Move(from, destFileName: destination, overwrite: true);
    });

    public string Layer(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return "none";
        }

        try
        {
            string? found = ReadLocation(relative);
            return found is null ? "none" : Same(GameRoot, UserDirectory) ? "single" : Within(UserDirectory, child: found) || Same(UserDirectory, found) ? "user" : "root";
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or ArgumentOutOfRangeException or UnauthorizedAccessException)
        {
            return "none";
        }
    }

    public bool CreateDirectory(string path) => !DirectoryExists(path) && Mutate(() => EnsureDirectory(WriteLocation(Relative(path))));

    public bool RemoveDirectory(string path) => Mutate(() =>
    {
        string relative = Relative(path);
        if (relative.Length == 0)
        {
            throw new UnauthorizedAccessException("The virtual drive cannot be removed.");
        }

        Directory.Delete(WriteLocation(relative));
    });

    public int GetAttributes(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return -1;
        }

        try
        {
            return ReadLocation(relative) is { } found ? (int)File.GetAttributes(found) : -1;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return -1;
        }
    }

    public int SetAttributes(string path, int attributes) => Mutate(() => File.SetAttributes(WriteLocation(Relative(path)), fileAttributes: (FileAttributes)attributes)) ? 0 : -1;

    public DateTime? LastWriteTime(string path)
    {
        if (!TryRelative(path, out string relative))
        {
            return null;
        }

        try
        {
            return ReadLocation(relative) is { } found ? RtlFileTime.LastWriteTime(found) : null;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or IOException or ArgumentOutOfRangeException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public IEnumerable<RtlFileEntry> Enumerate(string directory)
    {
        if (!TryRelative(directory, out string relative) || !DirectoryExists(directory))
        {
            return [];
        }

        Dictionary<string, string> merged = [with(StringComparer.OrdinalIgnoreCase)];
        foreach (KeyValuePair<string, string> pair in Same(GameRoot, UserDirectory) ? [] : _rootTree)
        {
            if (pair.Key.Length > 0 && Same(Path.GetDirectoryName(pair.Key) ?? "", relative))
            {
                merged[Path.GetFileName(pair.Key)] = pair.Value;
            }
        }

        string? overlay = null;
        try
        {
            overlay = UserLocation(relative);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            overlay = null;
        }

        if (overlay is not null && Directory.Exists(overlay))
        {
            // The directory can vanish after the exists check. That listing is empty.
            IEnumerable<string> overlayEntries;
            try
            {
                overlayEntries = OrdinalFirstEntries(Directory.EnumerateFileSystemEntries(overlay));
            }
            catch (Exception error) when (error is DirectoryNotFoundException or IOException or UnauthorizedAccessException)
            {
                overlayEntries = [];
            }

            foreach (string entry in overlayEntries)
            {
                try
                {
                    if (IsLink(entry))
                    {
                        continue;
                    }

                    merged[Path.GetFileName(entry)] = entry;
                }
                catch (Exception error) when (error is IOException or ArgumentOutOfRangeException or UnauthorizedAccessException)
                {
                    // The name vanished while it was being listed. A refused link is not an entry.
                }
            }
        }

        List<RtlFileEntry> listed = [];
        foreach (string path in merged.Values)
        {
            try
            {
                bool isDirectory = Directory.Exists(path);
                if (!isDirectory && !File.Exists(path))
                {
                    continue;
                }

                int size = isDirectory ? 0 : unchecked((int)new FileInfo(path).Length);
                listed.Add(new RtlFileEntry(Path.GetFileName(path), Size: size, Attribute: (int)File.GetAttributes(path), Modified: RtlFileTime.LastWriteTime(path)));
            }
            catch (Exception error) when (error is IOException or ArgumentOutOfRangeException or UnauthorizedAccessException)
            {
                // A deleted file's stamp is not a valid file time. A refused link is not an entry. Skip that entry.
            }
        }

        return listed.OrderBy(entry => entry.Name.ToUpperInvariant(), comparer: StringComparer.Ordinal).ThenBy(entry => entry.Name, comparer: StringComparer.Ordinal).ToArray();
    }
}
