using System.IO.Compression;

namespace Aow.Platform.Import;

/// <summary>
/// Unpacks the game files from what a player has: GOG's Windows installer, or a zip file of an
/// installed game. A system without a desktop needs this, because nothing else puts the files into
/// the application's storage.
/// </summary>
public static class GameDataImporter
{
    private const string ReplacedSuffix = ".replaced";
    private const long MaximumTotalLength = 4L << 30;

    // The port does not run or read the original's program files.
    private static readonly string[] s_programExtensions = [".exe", ".dll", ".dpl", ".cmd", ".bat"];

    private static readonly EnumerationOptions s_anyCase = new() { MatchCasing = MatchCasing.CaseInsensitive, MatchType = MatchType.Simple };

    /// <summary>True when the folder holds the files that the game cannot start without, in any letter case.</summary>
    public static bool HoldsGame(string folder)
        => Directory.Exists(folder)
            && Directory.EnumerateDirectories(folder, searchPattern: "Release", enumerationOptions: s_anyCase).Any(release => Directory.EnumerateFiles(release, searchPattern: "Release.hss", enumerationOptions: s_anyCase).Any())
            && Directory.EnumerateDirectories(folder, searchPattern: "Scenario", enumerationOptions: s_anyCase).Any(scenario => Directory.EnumerateDirectories(scenario, searchPattern: "Custom", enumerationOptions: s_anyCase).Any());

    /// <summary>
    /// True when the folder holds the game, for the start of the application. An import that ended between
    /// its last two steps left the earlier game under another name, and this puts it back first.
    /// </summary>
    public static bool FindGame(string folder)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        try
        {
            Restore(root, replaced: root + ReplacedSuffix);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The next import tries again and reports the error.
        }

        return HoldsGame(root);
    }

    /// <summary>
    /// Unpacks the game from <paramref name="source"/> into <paramref name="folder"/>, which this creates or
    /// replaces. The folder appears only when every file is complete. Until then an earlier one stays as it is.
    /// </summary>
    /// <exception cref="GameImportException">The source holds no game, or a file of it is damaged or does not fit.</exception>
    public static void Import(Stream source, string folder, IProgress<GameImportProgress>? progress = null, CancellationToken cancellation = default)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string unfinished = root + ".unfinished", replaced = root + ReplacedSuffix;
        try
        {
            // A run that ended in the middle of an import leaves these.
            Remove(unfinished);
            Restore(root, replaced);
            using (Archive archive = Open(source))
            {
                Unpack(archive.Files, folder: unfinished, progress, cancellation);
            }

            if (!HoldsGame(unfinished))
            {
                throw new GameImportException("The file holds only a part of Age of Wonders.");
            }

            if (Directory.Exists(root))
            {
                Directory.Move(root, destDirName: replaced);
            }

            Directory.Move(unfinished, destDirName: root);
            Remove(replaced);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
        {
            RemoveQuietly(unfinished);
            throw new GameImportException("The file is damaged or not complete. Download or copy it again.", innerException: error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            RemoveQuietly(unfinished);
            throw new GameImportException($"The game files cannot be written. The device needs about 400 MB of free space.\n\n{error.Message}", innerException: error);
        }
        catch
        {
            RemoveQuietly(unfinished);
            throw;
        }
    }

    private static Archive Open(Stream source)
    {
        Span<byte> magic = stackalloc byte[2];
        source.Position = 0;
        int length = source.ReadAtLeast(magic, minimumBytes: magic.Length, throwOnEndOfStream: false);
        source.Position = 0;
        if (length == magic.Length && magic.SequenceEqual("MZ"u8))
        {
            return new Archive(GogInstaller.Read(source), owner: null);
        }

        if (length == magic.Length && magic.SequenceEqual("PK"u8))
        {
            ZipArchive zip = new(source, mode: ZipArchiveMode.Read, leaveOpen: true);
            try
            {
                return new Archive(ZippedGame.Read(zip), owner: zip);
            }
            catch
            {
                zip.Dispose();
                throw;
            }
        }

        throw new GameImportException("This file is neither GOG's Age of Wonders installer nor a zip file.");
    }

    private static void Unpack(IReadOnlyList<GameArchiveFile> archiveFiles, string folder, IProgress<GameImportProgress>? progress, CancellationToken cancellation)
    {
        Dictionary<string, string> folders = [with(StringComparer.OrdinalIgnoreCase)];
        (GameArchiveFile File, string Path)[] files = [.. archiveFiles
            .Where(file => !s_programExtensions.Contains(Path.GetExtension(file.Path), comparer: StringComparer.OrdinalIgnoreCase))
            .Select(file => (file, HostPath(file.Path, folders)))];
        HashSet<string> names = [with(StringComparer.OrdinalIgnoreCase)];
        long totalLength = 0;
        foreach ((GameArchiveFile file, string path) in files)
        {
            totalLength += file.Length;
            if (!names.Add(path) || file.Length < 0 || totalLength is < 0 or > MaximumTotalLength)
            {
                throw new InvalidDataException($"The archive holds {file.Path} twice, or more data than the game has.");
            }
        }

        _ = Directory.CreateDirectory(folder);
        long writtenLength = 0;
        progress?.Report(new GameImportProgress(writtenLength, TotalBytes: totalLength));
        foreach ((GameArchiveFile file, string path) in files)
        {
            cancellation.ThrowIfCancellationRequested();
            string target = Path.Combine(folder, path);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (FileStream output = new(target, mode: FileMode.CreateNew, access: FileAccess.Write))
            {
                file.CopyTo(output);
            }

            writtenLength += file.Length;
            progress?.Report(new GameImportProgress(writtenLength, TotalBytes: totalLength));
        }
    }

    // A name from an archive never leads out of the folder that it is unpacked into. The archive comes
    // from a system that ignores the letter case, so the first spelling of a folder serves for all.
    private static string HostPath(string path, Dictionary<string, string> folders)
    {
        string[] parts = path.Split('/');
        if (parts.Any(part => part.Length == 0 || part.Trim(' ', '.').Length == 0 || part.AsSpan().ContainsAny(":\\\0")))
        {
            throw new InvalidDataException($"The archive holds a file with a wrong name: {path}");
        }

        string folder = "";
        foreach (string part in parts[..^1])
        {
            string wanted = Path.Combine(folder, part);
            if (!folders.TryGetValue(wanted, out string? known))
            {
                folders.Add(wanted, value: wanted);
                known = wanted;
            }

            folder = known;
        }

        return Path.Combine(folder, parts[^1]);
    }

    private static void Restore(string root, string replaced)
    {
        if (!Directory.Exists(replaced))
        {
            return;
        }

        // The application can have made an empty folder for the game since then.
        if (!Directory.Exists(root) || (!HoldsGame(root) && HoldsGame(replaced)))
        {
            Remove(root);
            Directory.Move(replaced, destDirName: root);
        }

        Remove(replaced);
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The first error is the one to report.
    private static void RemoveQuietly(string folder)
    {
        try
        {
            Remove(folder);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class Archive(IReadOnlyList<GameArchiveFile> files, IDisposable? owner) : IDisposable
    {
        public IReadOnlyList<GameArchiveFile> Files { get; } = files;

        public void Dispose() => owner?.Dispose();
    }
}
