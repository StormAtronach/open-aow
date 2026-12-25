using System.IO.Compression;

namespace Aow.Platform.Import;

/// <summary>Finds an installed game in a zip file. The game is in any folder of the zip.</summary>
internal static class ZippedGame
{
    private const string MarkerFile = "Release/Release.hss";
    // The Mac's packer puts the files' attributes here.
    private const string AttributesFolder = "__MACOSX/";

    public static List<GameArchiveFile> Read(ZipArchive archive)
    {
        // An old packer writes a backslash.
        (ZipArchiveEntry Entry, string Path)[] entries = [.. archive.Entries.Select(entry => (Entry: entry, Path: entry.FullName.Replace('\\', newChar: '/')))
            .Where(entry => !entry.Path.StartsWith(AttributesFolder, comparisonType: StringComparison.Ordinal))];
        string marker = entries.Select(entry => entry.Path)
            .Where(path => path.Equals(MarkerFile, comparisonType: StringComparison.OrdinalIgnoreCase) || path.EndsWith("/" + MarkerFile, comparisonType: StringComparison.OrdinalIgnoreCase))
            .MinBy(path => path.Length)
            ?? throw new GameImportException("This zip file holds no installed Age of Wonders. Pack the whole game folder, the one with the folders Release, Images and Scenario.");
        string root = marker[..^MarkerFile.Length];
        return [.. entries.Where(entry => entry.Path.StartsWith(root, comparisonType: StringComparison.OrdinalIgnoreCase) && !entry.Path.EndsWith('/'))
            .Select(entry => new GameArchiveFile(entry.Path[root.Length..], length: entry.Entry.Length, copyTo: target => Copy(entry.Entry, target)))];
    }

    private static void Copy(ZipArchiveEntry entry, Stream target)
    {
        using Stream data = entry.Open();
        byte[] buffer = new byte[1 << 16];
        long length = 0;
        for (int count; (count = data.Read(buffer)) > 0;)
        {
            length += count;
            if (length > entry.Length)
            {
                break;
            }

            target.Write(buffer, offset: 0, count: count);
        }

        if (length != entry.Length)
        {
            throw new InvalidDataException("A file of the zip file is damaged.");
        }
    }
}
