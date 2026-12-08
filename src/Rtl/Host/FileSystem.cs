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
    // The layer a path resolves to, for file logs only.
    string Layer(string path) => "file";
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

    public bool SetCurrentDirectory(string path)
    {
        string resolved = ExpandPath(path);
        if (!Directory.Exists(resolved))
        {
            return false;
        }

        CurrentDirectory = resolved;
        return true;
    }

    public string ExpandPath(string path)
    {
        string full = Path.GetFullPath(path.Length == 0 ? "." : path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar), basePath: CurrentDirectory);
        if (OperatingSystem.IsWindows())
        {
            return full;
        }

        // A path that exists exactly as spelled needs no case walk.
        if (File.Exists(full) || Directory.Exists(full))
        {
            return full;
        }

        string resolved = Resolve(full);
        return full.EndsWith(Path.DirectorySeparatorChar) && !resolved.EndsWith(Path.DirectorySeparatorChar)
            ? resolved + Path.DirectorySeparatorChar
            : resolved;
    }

    // The game writes its paths in the case of its data, and a case-sensitive filesystem
    // holds them in another case (an upper-cased search path over a lower-case root).
    // Each part that exists takes the case of the entry on disk, an exact-case entry
    // first. A listing that fails keeps the given part, so a probe stays a probe.
    private string Resolve(string full)
    {
        string current = Path.GetPathRoot(full)!;
        foreach (string part in full[current.Length..].Split(Path.DirectorySeparatorChar, options: StringSplitOptions.RemoveEmptyEntries))
        {
            string? match = null;
            if (Directory.Exists(current))
            {
                try
                {
                    string? twin = null;
                    foreach (string entry in Directory.EnumerateFileSystemEntries(current))
                    {
                        string name = Path.GetFileName(entry);
                        if (string.Equals(name, part, comparisonType: StringComparison.Ordinal))
                        {
                            match = entry;
                            break;
                        }

                        // The fallback twin is the ordinal-first one, in the
                        // order the layered host lists its entries, so two
                        // twins resolve to the same file on every host.
                        if (string.Equals(name, part, comparisonType: StringComparison.OrdinalIgnoreCase)
                            && (twin is null || CompareOrdinal(name, Path.GetFileName(twin)) < 0))
                        {
                            twin = entry;
                        }
                    }

                    match ??= twin;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
                    match = null;
                }
            }

            current = match ?? Path.Combine(current, part);
        }
        return current;
    }

    // Ordinal order of two names, code unit by code unit.
    private static int CompareOrdinal(string a, string b)
    {
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            int difference = a[i] - b[i];
            if (difference != 0)
            {
                return difference;
            }
        }

        return a.Length - b.Length;
    }

    public Stream Open(string path, FileOpenMode mode) => new FileStream(ExpandPath(path), mode: mode == FileOpenMode.Create ? FileMode.Create : FileMode.Open,
        access: mode == FileOpenMode.Create ? FileAccess.ReadWrite : ((int)mode & 3) switch { 0 => FileAccess.Read, 1 => FileAccess.Write, _ => FileAccess.ReadWrite },
        share: ((int)mode & 0xF0) == (int)FileOpenMode.ShareDenyWrite ? FileShare.Read : FileShare.ReadWrite);

    public bool FileExists(string path) => File.Exists(ExpandPath(path));
    public bool DirectoryExists(string path) => Directory.Exists(ExpandPath(path));

    private static bool Attempt(Action action)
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

    public bool DeleteFile(string path) => FileExists(path) && Attempt(() => File.Delete(ExpandPath(path)));
    public bool RenameFile(string source, string target) => Attempt(() => File.Move(ExpandPath(source), destFileName: ExpandPath(target)));
    public bool ReplaceFile(string source, string target) => FileExists(source) && Attempt(() => File.Move(ExpandPath(source), destFileName: ExpandPath(target), overwrite: true));
    public bool CreateDirectory(string path) => !DirectoryExists(path) && Directory.Exists(Path.GetDirectoryName(ExpandPath(path))) && Attempt(() => Directory.CreateDirectory(ExpandPath(path)));
    public bool RemoveDirectory(string path) => DirectoryExists(path) && Attempt(() => Directory.Delete(ExpandPath(path)));

    public int GetAttributes(string path)
    {
        try
        {
            return (int)File.GetAttributes(ExpandPath(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: e);
            return -1;
        }
    }

    public int SetAttributes(string path, int attributes) => Attempt(() => File.SetAttributes(ExpandPath(path), fileAttributes: (FileAttributes)attributes)) ? 0 : -1;
    public DateTime? LastWriteTime(string path) => FileExists(path) ? RtlFileTime.LastWriteTime(ExpandPath(path)) : null;

    public IEnumerable<RtlFileEntry> Enumerate(string directory)
    {
        if (!DirectoryExists(directory))
        {
            yield break;
        }

        foreach (string path in Directory.EnumerateFileSystemEntries(ExpandPath(directory)))
        {
            FileAttributes attribute = File.GetAttributes(path);
            yield return new(Path.GetFileName(path), Size: (attribute & FileAttributes.Directory) != 0 ? 0 : unchecked((int)new FileInfo(path).Length), Attribute: (int)attribute, Modified: RtlFileTime.LastWriteTime(path));
        }
    }
}
