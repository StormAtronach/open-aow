using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Platform;

/// <summary>The install is a snapshot. All mutations target the user layer.</summary>
public sealed class LayeredFileSystem : IFileSystem
{
    private readonly Dictionary<string, string> _rootTree = [with(StringComparer.OrdinalIgnoreCase)];
    // The cache keys are locations built from listed entries, in on-disk case,
    // so an ordinal key loses no hit and two folders that differ only in case
    // never share one listing.
    private readonly Dictionary<string, string[]> _userListings = [with(StringComparer.Ordinal)];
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

    private static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new UnauthorizedAccessException($"Links are outside the virtual drive: {path}");
        }
    }

    private static void EnsureDirectory(string path)
    {
        string? parent = Path.GetDirectoryName(path);
        if (parent is not null)
        {
            EnsureDirectory(parent);
        }

        if (Directory.Exists(path))
        {
            RejectLink(path);
            return;
        }
        _ = Directory.CreateDirectory(path);
    }

    private void Snapshot(string directory, string relative)
    {
        _rootTree[relative] = directory;
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
        {
            if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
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

    public string ExpandPath(string path) => PublicPath(Relative(path));

    public string ExtractRelativePath(string baseFile, string destination)
    {
        // SysUtils: an empty base has no drive and no path, so the destination comes back unchanged.
        if (baseFile.Length == 0)
        {
            return destination;
        }

        static bool DirectoryPath(string path) => path.EndsWith('\\') || path.EndsWith('/');
        string[] first = Relative(baseFile).Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
        string[] second = Relative(destination).Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries);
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
        string relative = Relative(path);
        string? found = ReadLocation(relative);
        if (found is null || !Directory.Exists(found))
        {
            return false;
        }

        _current = relative;
        return true;
    }

    private string? UserLocation(string relative)
    {
        string location = UserDirectory;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Directory.Exists(location))
            {
                return null;
            }

            if (!_userListings.TryGetValue(location, out string[]? entries))
            {
                _userListings[location] = entries = [.. Directory.GetFileSystemEntries(location).Order(StringComparer.Ordinal)];
            }

            string? match = entries.FirstOrDefault(e => string.Equals(Path.GetFileName(e), part, comparisonType: StringComparison.Ordinal))
                ?? entries.FirstOrDefault(e => Same(Path.GetFileName(e), part));
            if (match is null)
            {
                return null;
            }

            RejectLink(match);
            location = match;
        }
        return location;
    }

    private string? ReadLocation(string relative)
    {
        string ancestor = relative;
        while (ancestor.Length > 0)
        {
            ancestor = Path.GetDirectoryName(ancestor) ?? "";
            string? overlay = UserLocation(ancestor);
            if (overlay is not null && !Directory.Exists(overlay))
            {
                return null;
            }
        }
        if (UserLocation(relative) is { } user)
        {
            return user;
        }

        if (Same(GameRoot, UserDirectory))
        {
            return null;
        }

        // The snapshot registers every directory of the install as a key of
        // the root tree, so a directory test and a current directory read the
        // entry itself and no prefix fallback takes part.
        return _rootTree.GetValueOrDefault(relative);
    }

    private string WriteLocation(string relative)
    {
        string location = UserDirectory;
        foreach (string part in relative.Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string[] entries = Directory.Exists(location) ? [.. Directory.EnumerateFileSystemEntries(location).Order(StringComparer.Ordinal)] : [];
            string? match = entries.FirstOrDefault(e => string.Equals(Path.GetFileName(e), part, comparisonType: StringComparison.Ordinal))
                ?? entries.FirstOrDefault(e => Same(Path.GetFileName(e), part));
            location = match ?? Path.Combine(location, part);
            if (match is not null)
            {
                RejectLink(match);
            }
        }
        return location;
    }

    public Stream Open(string path, FileOpenMode mode)
    {
        string relative = Relative(path);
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
            _userListings.Clear();
        }
        return new FileStream(target, mode: create ? FileMode.Create : FileMode.Open, access,
            share: ((int)mode & 0xF0) == (int)FileOpenMode.ShareDenyWrite ? FileShare.Read : FileShare.ReadWrite);
    }

    public bool FileExists(string path) => ReadLocation(Relative(path)) is { } p && File.Exists(p);
    public bool DirectoryExists(string path) => ReadLocation(Relative(path)) is { } p && Directory.Exists(p);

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
        finally
        {
            _userListings.Clear();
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
        string? found = ReadLocation(Relative(path));
        return found is null ? "none" : Same(GameRoot, UserDirectory) ? "single" : Within(UserDirectory, child: found) || Same(UserDirectory, found) ? "user" : "root";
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

    public int GetAttributes(string path) => ReadLocation(Relative(path)) is { } p ? (int)File.GetAttributes(p) : -1;
    public int SetAttributes(string path, int attributes) => Mutate(() => File.SetAttributes(WriteLocation(Relative(path)), fileAttributes: (FileAttributes)attributes)) ? 0 : -1;
    public DateTime? LastWriteTime(string path) => ReadLocation(Relative(path)) is { } p ? RtlFileTime.LastWriteTime(p) : null;

    public IEnumerable<RtlFileEntry> Enumerate(string directory)
    {
        string relative = Relative(directory);
        if (!DirectoryExists(directory))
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

        if (UserLocation(relative) is { } overlay && Directory.Exists(overlay))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(overlay).Order(StringComparer.Ordinal))
            {
                if ((File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                merged[Path.GetFileName(entry)] = entry;
            }
        }

        return merged.Values.Select(p => new RtlFileEntry(Path.GetFileName(p), Size: Directory.Exists(p) ? 0 : unchecked((int)new FileInfo(p).Length), Attribute: (int)File.GetAttributes(p), Modified: RtlFileTime.LastWriteTime(p)))
            .OrderBy(e => e.Name.ToUpperInvariant(), comparer: StringComparer.Ordinal).ThenBy(e => e.Name, comparer: StringComparer.Ordinal).ToArray();
    }
}
