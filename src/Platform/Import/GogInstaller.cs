using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Aow.Formats.Original;

namespace Aow.Platform.Import;

/// <summary>
/// Reads the game files out of GOG's Windows installer. The installer is made with Inno Setup 5.5.7
/// (Unicode). GOG compresses each game file by itself, stores it under a temporary name, and puts
/// its real name, its MD5 and its length into the calls that run before and after the install step.
/// A large file is split into parts, and only the first part has the name.
/// </summary>
internal static partial class GogInstaller
{
    private const string SupportedVersion = "Inno Setup Setup Data (5.5.7) (u)";
    private const int VersionLength = 64;
    private const int OffsetTableLength = 44;
    // The offset table is a resource of the setup program, which is about 180 KB.
    private const int OffsetTableSearchLength = 4 << 20;
    private const int ChunkMagicLength = 4;
    private const int MaximumPartLength = 256 << 20;
    // Fields of the header that the import does not use: colors, the password, the required disk space and the like.
    private const int UnusedHeaderLength = 93;
    // The lowest and the highest Windows version that an entry is for.
    private const int WindowsVersionsLength = 20;
    private const int Sha1Length = 20;
    private const ushort EncryptedOrCompressedChunk = 0b1100_0000;

    private static ReadOnlySpan<byte> OffsetTableMagic => [(byte)'r', (byte)'D', (byte)'l', (byte)'P', (byte)'t', (byte)'S', 0xCD, 0xE6, 0xD7, 0x7B, 0x0B, 0x2A];

    private static ReadOnlySpan<byte> ChunkMagic => [(byte)'z', (byte)'l', (byte)'b', 0x1A];

    public static List<GameArchiveFile> Read(Stream installer)
    {
        (uint headerOffset, uint dataOffset) = ReadOffsets(installer);
        installer.Position = headerOffset;
        byte[] version = new byte[VersionLength];
        installer.ReadExactly(version);
        string versionText = System.Text.Encoding.ASCII.GetString(version).TrimEnd('\0');
        if (versionText != SupportedVersion)
        {
            throw new GameImportException($"This installer has a format that OpenAoW does not read ({versionText}). Install the game on a computer, pack its folder into a zip file and choose that file.");
        }

        InnoSetupBlock header = new(installer);
        InnoSetupBlock locations = new(installer);
        (List<FileEntry> entries, int locationCount) = ReadEntries(header);
        List<Location> stored = ReadLocations(locations, count: locationCount);

        List<GameArchiveFile> files = [];
        HashSet<string> names = [with(StringComparer.OrdinalIgnoreCase)];
        for (int i = 0; i < entries.Count; i++)
        {
            if (NamedFile().Match(entries[i].BeforeInstall) is not { Success: true } named)
            {
                continue;
            }

            int partCount = int.Parse(named.Groups["parts"].ValueSpan, provider: CultureInfo.InvariantCulture);
            if (partCount < 1 || partCount > entries.Count - i)
            {
                throw new InvalidDataException("A file of the installer has a wrong number of parts.");
            }

            Part[] parts = [.. entries.GetRange(i, count: partCount).Select(entry => ReadPart(entry, locations: stored, dataOffset))];
            // A Pascal string writes an apostrophe twice.
            string name = named.Groups["name"].Value.Replace("''", newValue: "'").Replace('\\', newChar: '/');
            // An installer with several languages has a file once for each. The first one is English.
            if (names.Add(name))
            {
                files.Add(new GameArchiveFile(name, length: parts.Sum(part => part.Length), copyTo: target => Copy(installer, parts, target)));
            }

            i += partCount - 1;
        }

        return files;
    }

    private static (uint HeaderOffset, uint DataOffset) ReadOffsets(Stream installer)
    {
        installer.Position = 0;
        byte[] start = new byte[(int)Math.Min(installer.Length, OffsetTableSearchLength)];
        installer.ReadExactly(start);
        for (int at = 0; start.AsSpan(at).IndexOf(OffsetTableMagic) is >= 0 and var next; at++)
        {
            at += next;
            if (start.Length - at < OffsetTableLength)
            {
                break;
            }

            ReadOnlySpan<byte> table = start.AsSpan(at, length: OffsetTableLength);
            if (Crc32.Compute(table[..^4]) == BinaryPrimitives.ReadUInt32LittleEndian(table[^4..]))
            {
                // Two more fields place the setup program itself.
                return (BinaryPrimitives.ReadUInt32LittleEndian(table[32..]), BinaryPrimitives.ReadUInt32LittleEndian(table[36..]));
            }
        }

        throw new GameImportException("This program is not the Age of Wonders installer from GOG.");
    }

    // Inno Setup writes every kind of entry one after the other, so the import walks over the kinds before the files.
    private static (List<FileEntry> Entries, int LocationCount) ReadEntries(InnoSetupBlock header)
    {
        const int HeaderTextCount = 32;
        header.SkipTexts(HeaderTextCount);
        int languageCount = header.Count(), messageCount = header.Count(), permissionCount = header.Count();
        int typeCount = header.Count(), componentCount = header.Count(), taskCount = header.Count(), directoryCount = header.Count();
        int fileCount = header.Count(), locationCount = header.Count();
        const int LaterKindCount = 7;
        header.Skip(LaterKindCount * sizeof(int));
        header.Skip(UnusedHeaderLength);

        Skip(languageCount, texts: 10, fixedLength: 21);
        Skip(messageCount, texts: 2, fixedLength: 4);
        Skip(permissionCount, texts: 1, fixedLength: 0);
        Skip(typeCount, texts: 4, fixedLength: WindowsVersionsLength + 10);
        Skip(componentCount, texts: 5, fixedLength: WindowsVersionsLength + 22);
        Skip(taskCount, texts: 6, fixedLength: WindowsVersionsLength + 6);
        Skip(directoryCount, texts: 7, fixedLength: WindowsVersionsLength + 7);

        List<FileEntry> entries = [];
        for (int i = 0; i < fileCount; i++)
        {
            header.SkipTexts(8);
            string afterInstall = header.Text(), beforeInstall = header.Text();
            header.Skip(WindowsVersionsLength);
            entries.Add(new FileEntry(header.Int32(), beforeInstall, afterInstall));
            header.Skip(19);
        }

        return (entries, locationCount);

        void Skip(int count, int texts, int fixedLength)
        {
            for (int i = 0; i < count; i++)
            {
                header.SkipTexts(texts);
                header.Skip(fixedLength);
            }
        }
    }

    private static List<Location> ReadLocations(InnoSetupBlock block, int count)
    {
        List<Location> locations = [];
        for (int i = 0; i < count; i++)
        {
            int firstSlice = block.Int32(), lastSlice = block.Int32();
            uint offset = (uint)block.Int32();
            long offsetInChunk = block.Int64(), originalLength = block.Int64(), storedLength = block.Int64();
            // The checksum, the time and the file version.
            block.Skip(Sha1Length + 16);
            ushort flags = block.UInt16();
            bool isPlain = firstSlice == 0 && lastSlice == 0 && offsetInChunk == 0 && originalLength == storedLength && (flags & EncryptedOrCompressedChunk) == 0;
            locations.Add(new Location(offset, storedLength, isPlain));
        }

        return locations;
    }

    private static Part ReadPart(FileEntry entry, List<Location> locations, uint dataOffset)
    {
        if (StoredFile().Match(entry.AfterInstall) is not { Success: true } stored || entry.Location < 0 || entry.Location >= locations.Count)
        {
            throw new InvalidDataException("A file of the installer has no data.");
        }

        Location location = locations[entry.Location];
        long length = long.Parse(stored.Groups["length"].ValueSpan, provider: CultureInfo.InvariantCulture);
        return !location.IsPlain || location.StoredLength is < 0 or > MaximumPartLength
            ? throw new InvalidDataException("A file of the installer is stored in an unknown way.")
            : new Part(dataOffset + (long)location.Offset, StoredLength: (int)location.StoredLength, length, Md5: stored.Groups["md5"].Value);
    }

    private static void Copy(Stream installer, Part[] parts, Stream target)
    {
        byte[] buffer = new byte[1 << 16];
        foreach (Part part in parts)
        {
            byte[] stored = new byte[ChunkMagicLength + part.StoredLength];
            installer.Position = part.Offset;
            installer.ReadExactly(stored);
            if (!stored.AsSpan().StartsWith(ChunkMagic))
            {
                throw new InvalidDataException("A file of the installer does not start where the installer says.");
            }

            using MemoryStream compressed = new(stored, index: ChunkMagicLength, count: part.StoredLength, writable: false);
            using ZLibStream data = new(compressed, mode: CompressionMode.Decompress);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            long length = 0;
            for (int count; (count = data.Read(buffer)) > 0;)
            {
                length += count;
                if (length > part.Length)
                {
                    break;
                }

                hash.AppendData(buffer, offset: 0, count: count);
                target.Write(buffer, offset: 0, count: count);
            }

            if (length != part.Length || !Convert.ToHexStringLower(hash.GetHashAndReset()).Equals(part.Md5, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("A file of the installer is damaged.");
            }
        }
    }

    [GeneratedRegex(@"^before_install\('[0-9a-fA-F]*', *'(?<name>(?:[^']|'')+)', *(?<parts>[0-9]{1,6})\)$", RegexOptions.CultureInvariant)]
    private static partial Regex NamedFile();

    [GeneratedRegex(@"^after_install\('(?<md5>[0-9a-fA-F]{32})', *[0-9]{1,18}, *(?<length>[0-9]{1,18})\)$", RegexOptions.CultureInvariant)]
    private static partial Regex StoredFile();

    private readonly record struct FileEntry(int Location, string BeforeInstall, string AfterInstall);

    private readonly record struct Location(uint Offset, long StoredLength, bool IsPlain);

    private readonly record struct Part(long Offset, int StoredLength, long Length, string Md5);
}
