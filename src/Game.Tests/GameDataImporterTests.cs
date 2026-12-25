using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Aow.Formats.Original;
using Aow.Platform.Import;

namespace Aow.Game.Tests;

/// <summary>The import of the game files from GOG's installer and from a zip file, for a system without a desktop.</summary>
public sealed class GameDataImporterTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aow-import-").FullName;

    private string Game => Path.Combine(_root, "GameData");

    private static (string Name, string[] Parts)[] SmallGame { get; } =
    [
        ("Release\\Release.hss", ["release"]),
        ("Scenario\\Custom\\Oracle''s Eye.hsm", ["map"]),
        ("Images\\Scenes\\Intro.avi", ["first ", "second ", "third"]),
        ("AoW.exe", ["program"]),
        ("Release\\Empty.pfs", [""]),
    ];

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // The reference encoder of the LZMA SDK made both streams, from 20000 bytes of literals, runs and matches.
    [Theory]
    [InlineData("XQAAAQAAAm+KH939RicYJJpaHEoTEEt9ua6zsRbwXUc2X4SrFuBOvgZx7J00YO5H2qnsu6puivZ5YzqoqiUxuHeazU0PLyqw5AH78YH3iJMTSbAKahrcMkE98ZATTWo1GflbcueUX/jxZ4GzyvHJ1LExlNHX/vS/vkbflep2xDq8zY1M6BmAkE/O9u0IXMOP7dC5SGF3GFTtTt1wJrK48DigRLLNgf1o6jL8dXzELiwVS7JJwv/luaO3EaC/c5hJEOQ/IBfGif4MBcuIC/CYZv1A4ErbIZ3d7Pwh1CtdUvq5GI0x2HfdrNjTYCNZ74+3neZH5gKoCfAfOae0y+ke3YRJj+QTmwk+vVmS8+QAO2X5s3nhzqWTmbvoMy3TyM0wL4NacCyxUqy5wdbB/kbQVtWsjpxEa5qetZ1j+ap07gDZ08HHZtdPh4w/wF7GDkFFGlB2O8wjOg++RkCWCeXQ3k6eRYfg5svxxmOJ2cexDz3LGpS1ibKSNp+AOVsXbDAm96l0aO65Iv5wG3vKZO4mnDkBg+7wUQ0FJF6AtrU2L2RXeEnK37UqW6NqoviA0OUlqVPbZ7bEiXOXR8yzGAvV9m7YS65YkpRgglJDSvdwLgnJ49mYaePDCB5K6EdUXSsMtYcO5ZBFFSNwqZh4y0kfU7SlsfZt3RHUJhu5pr/Kr91m4CsXRfkxlG//Z6iIdCYw+62zAFrre3Ndx8J67Yj33L11ihtq15JQNLIa1c1GPiZtTLSFCLOMy8Yobx7gzOunAM+tHMBhrUDD//Vyph8=")]
    [InlineData("EgAAAQAAAnANrt8NWzyt1//4erEtRoqfXV5sK0aaVZ33T0r+jFjdSa+efa/9dVhx73B0NmutPY+f4rA0M/Njj0/U5fEc/JZsvvamiZV9XOO2UOZBLM4IwBmDoRHiMkHBXRSGh0Kva0C75d+4J+xsnMya1zS05OY8fwQgd7nXlzN3Vu81hCBe4Es/0SWxRhDymH1P7e+R2VNDW/UBoQEuiBvgmJcLbDzXiGlNElAQ3W39Qu5oaCdMu08MEjtIMNwJmnwGrI7uvxfI6KfHdOKFWUm5mdX9ZL/PiDXHP8xlOoPuQouirHI0dhwuIy0NP+o1F4VFzQagln2EVhoYDZKLzSLQEvM/lAYVH3Qux8HEBkVHDFrjUve2ChpAFr3lGCO00e3v4+NbTW+S0oB7fPpa0XyF+c/jeTLhhYptzNO91qN3SP5/8P7HV7en5LKIlV6JDxinxzi7Ia2vuWhN0z94MWvjjj0ol8SQZXSgmS4fPur/PcoMRc2IdRpSpopPv0pLWLLEmIZJQpjJaMolv2odpKdIoj+09p8jyTCLa3p5U3B+0qhuRRP7jl1RszrVAfe9duF37zOZ2kPlh7jUnKwWlk90ZEwTSHj/SjjKvIZCz+9A4k4OTEBpkko1ddhA0JdUslxa8jN8fcW24t8mFmvmdj1/wJkVGqzM4dBmvzOzxcAEJ0EdPN90q2qwP6g9u/qFUcx0+Trajr2HNyJL8SRgDg5t0K+bxAiK+YLzrJBie/yorTHsrE6VnqrtKHpOh3DZoMG6Xldd///pEhtk")]
    public void AnLzmaStreamDecodesToTheEncodersInput(string stream)
    {
        LzmaDecoder decoder = new(Convert.FromBase64String(stream), maximumLength: 1 << 20);
        _ = decoder.Decode(1);
        byte[] output = decoder.Decode(20_000)[..20_000].ToArray();
        Assert.Equal("bf5bcc0d15ca651e83c45d3f0dfed282ba9b199119ee88653efe15b8df0b6c5f", Convert.ToHexStringLower(SHA256.HashData(output)));
        _ = Assert.Throws<InvalidDataException>(() => decoder.Decode(1 << 19).Length);
        _ = Assert.Throws<InvalidDataException>(() => decoder.Decode((1 << 20) + 1).Length);
    }

    [Fact]
    public void TheInstallersFilesTakeTheirRealNamesAndTheirPartsJoin()
    {
        List<GameImportProgress> reports = [];
        using MemoryStream installer = Installer(SmallGame);
        GameDataImporter.Import(installer, folder: Game, progress: new Reports(reports));

        Assert.True(GameDataImporter.HoldsGame(Game));
        Assert.Equal("release", File.ReadAllText(Path.Combine(Game, "Release", "Release.hss")));
        Assert.Equal("map", File.ReadAllText(Path.Combine(Game, "Scenario", "Custom", "Oracle's Eye.hsm")));
        Assert.Equal("first second third", File.ReadAllText(Path.Combine(Game, "Images", "Scenes", "Intro.avi")));
        Assert.Empty(File.ReadAllBytes(Path.Combine(Game, "Release", "Empty.pfs")));
        Assert.False(File.Exists(Path.Combine(Game, "AoW.exe")));
        Assert.Equal(new GameImportProgress(0, TotalBytes: 28), reports[0]);
        Assert.Equal(new GameImportProgress(28, TotalBytes: 28), reports[^1]);
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void ADamagedInstallerLeavesTheEarlierGameAsItWas()
    {
        PutEarlierGame();
        byte[] installer = Installer(SmallGame).ToArray();
        // The last byte is the end of the last file's data.
        installer[^1] ^= 0xFF;
        GameImportException error = Assert.Throws<GameImportException>(() => GameDataImporter.Import(new MemoryStream(installer), folder: Game));
        _ = Assert.IsType<InvalidDataException>(error.InnerException);
        AssertEarlierGame();
    }

    [Fact]
    public void AShortenedInstallerIsRefusedAtEveryLength()
    {
        byte[] installer = Installer(SmallGame).ToArray();
        for (int length = 0; length < installer.Length; length += 7)
        {
            _ = Assert.Throws<GameImportException>(() => GameDataImporter.Import(new MemoryStream(installer[..length]), folder: Game));
        }

        Assert.Empty(Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void AnInstallerOfAnotherVersionIsRefusedByName()
    {
        using MemoryStream installer = Installer(SmallGame, version: "Inno Setup Setup Data (6.1.0) (u)");
        GameImportException error = Assert.Throws<GameImportException>(() => GameDataImporter.Import(installer, folder: Game));
        Assert.Contains("(6.1.0)", error.Message, comparisonType: StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Age of Wonders/")]
    [InlineData("Games\\Age of Wonders\\")]
    public void AZippedGameIsFoundInItsFolder(string folder)
    {
        PutEarlierGame();
        char separator = folder.Contains('\\') ? '\\' : '/';
        using MemoryStream zip = Zip(
            ("__MACOSX/Age of Wonders/Release/._Release.hss", "attributes"),
            (folder + $"RELEASE{separator}release.HSS", "release"),
            (folder + $"Scenario{separator}Custom{separator}A.hsm", "map"),
            (folder + "Galaxy.DLL", "program"));
        GameDataImporter.Import(zip, folder: Game);

        Assert.True(GameDataImporter.HoldsGame(Game));
        Assert.Equal(["A.hsm", "release.HSS"], Directory.GetFiles(Game, searchPattern: "*", searchOption: SearchOption.AllDirectories).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("Images/../../outside.txt")]
    [InlineData("Images//outside.txt")]
    [InlineData("C:/outside.txt")]
    [InlineData("release/release.hss")]
    public void AZipFileWithAWrongNameIsRefused(string name)
    {
        PutEarlierGame();
        using MemoryStream zip = Zip(("Release/Release.hss", "release"), ("Scenario/Custom/A.hsm", "map"), (name, "x"));
        _ = Assert.Throws<GameImportException>(() => GameDataImporter.Import(zip, folder: Game));
        AssertEarlierGame();
    }

    [Fact]
    public void AFileThatHoldsNoGameIsRefused()
    {
        PutEarlierGame();
        Refuse(new MemoryStream("no game"u8.ToArray()));
        Refuse(new MemoryStream("MZ, but no installer"u8.ToArray()));
        Refuse(Zip(("Readme.txt", "x")));
        // No scenarios.
        Refuse(Zip(("Release/Release.hss", "release")));
        AssertEarlierGame();

        void Refuse(MemoryStream source) => _ = Assert.Throws<GameImportException>(() => GameDataImporter.Import(source, folder: Game));
    }

    [Fact]
    public void ACancelledImportLeavesTheEarlierGameAsItWas()
    {
        PutEarlierGame();
        using MemoryStream installer = Installer(SmallGame);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        _ = Assert.Throws<OperationCanceledException>(() => GameDataImporter.Import(installer, folder: Game, cancellation: cancellation.Token));
        AssertEarlierGame();
    }

    [Fact]
    public void AnImportThatEndedHalfwayDoesNotHinderTheNextOne()
    {
        PutEarlierGame();
        // The process ended between the two moves.
        Directory.Move(Game, destDirName: Game + ".replaced");
        _ = Directory.CreateDirectory(Path.Combine(Game + ".unfinished", "Release"));
        _ = Assert.Throws<GameImportException>(() => GameDataImporter.Import(new MemoryStream(), folder: Game));
        AssertEarlierGame();

        using MemoryStream installer = Installer(SmallGame);
        GameDataImporter.Import(installer, folder: Game);
        Assert.False(File.Exists(Path.Combine(Game, "earlier.txt")));
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
    }

    // The process ended between the two moves, and the application made an empty folder since then or did not.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartFindsTheGameThatAnImportLeftUnderAnotherName(bool madeFolder)
    {
        using MemoryStream installer = Installer(SmallGame);
        GameDataImporter.Import(installer, folder: Game);
        Directory.Move(Game, destDirName: Game + ".replaced");
        if (madeFolder)
        {
            _ = Directory.CreateDirectory(Game);
        }

        Assert.False(GameDataImporter.HoldsGame(Game));
        Assert.True(GameDataImporter.FindGame(Game));
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
        Assert.True(GameDataImporter.FindGame(Game));
    }

    [Fact]
    public void AStartKeepsTheNewGameAndRemovesTheReplacedOne()
    {
        using MemoryStream installer = Installer(SmallGame);
        GameDataImporter.Import(installer, folder: Game);
        _ = Directory.CreateDirectory(Path.Combine(Game + ".replaced", "Release"));
        Assert.True(GameDataImporter.FindGame(Game));
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
        Assert.False(GameDataImporter.FindGame(Path.Combine(_root, "Nothing")));
    }

    // Windows and the Mac write such names, because the letter case does not matter there.
    [Fact]
    public void FoldersThatDifferOnlyInTheLetterCaseAreOne()
    {
        using MemoryStream zip = Zip(
            ("Game/Release/Release.hss", "release"),
            ("game/Scenario/Custom/A.hsm", "map"),
            ("GAME/scenario/CUSTOM/B.hsm", "map"),
            ("game/scenario/Other/C.hsm", "map"));
        GameDataImporter.Import(zip, folder: Game);
        Assert.Equal(["Release", "Scenario"], Names(Game));
        Assert.Equal(["Custom", "Other"], Names(Path.Combine(Game, "Scenario")));
        Assert.Equal(["A.hsm", "B.hsm"], Names(Path.Combine(Game, "Scenario", "Custom")));

        static IEnumerable<string?> Names(string folder) => Directory.GetFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal);
    }

    private void PutEarlierGame()
    {
        _ = Directory.CreateDirectory(Game);
        File.WriteAllText(Path.Combine(Game, "earlier.txt"), contents: "earlier");
    }

    private void AssertEarlierGame()
    {
        Assert.Equal([Path.Combine(Game, "earlier.txt")], Directory.GetFileSystemEntries(Game));
        Assert.Equal([Game], Directory.GetFileSystemEntries(_root));
    }

    private static MemoryStream Zip(params (string Name, string Text)[] files)
    {
        MemoryStream stream = new();
        using (ZipArchive zip = new(stream, mode: ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in files)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(Encoding.ASCII.GetBytes(text));
            }
        }

        return stream;
    }

    // An installer with the layout that GOG's has. Its header blocks are not compressed, which the format allows.
    private static MemoryStream Installer((string Name, string[] Parts)[] files, string version = "Inno Setup Setup Data (5.5.7) (u)")
    {
        const int SetupProgramLength = 100, OffsetTableLength = 44;
        using MemoryStream chunks = new(), entries = new(), locations = new();
        using BinaryWriter entry = new(entries), location = new(locations);
        int partCount = 0;
        foreach ((string name, string[] parts) in files)
        {
            foreach ((int part, string text) in parts.Index())
            {
                byte[] content = Encoding.ASCII.GetBytes(text);
                long offset = chunks.Length;
                chunks.Write([(byte)'z', (byte)'l', (byte)'b', 0x1A]);
                using (ZLibStream compressed = new(chunks, mode: CompressionMode.Compress, leaveOpen: true))
                {
                    compressed.Write(content);
                }

                long storedLength = chunks.Length - offset - 4;
                Texts(entry, count: 8);
                Text(entry, text: $"after_install('{Convert.ToHexStringLower(MD5.HashData(content))}', {storedLength}, {content.Length})");
                Text(entry, text: part == 0 ? $"before_install('00', '{name}', {parts.Length})" : "");
                entry.Write(new byte[20]);
                entry.Write(partCount++);
                entry.Write(new byte[19]);

                location.Write(0);
                location.Write(0);
                location.Write((uint)offset);
                location.Write(0L);
                location.Write(storedLength);
                location.Write(storedLength);
                location.Write(new byte[36]);
                location.Write((ushort)2);
            }
        }

        using MemoryStream headers = new();
        using BinaryWriter header = new(headers);
        Texts(header, count: 32);
        // One of each kind of entry that comes before the files.
        foreach (int count in (int[])[1, 1, 1, 1, 1, 1, 1, partCount, partCount, 0, 0, 0, 0, 0, 0, 0])
        {
            header.Write(count);
        }

        header.Write(new byte[93]);
        foreach ((int texts, int fixedLength) in ((int, int)[])[(10, 21), (2, 4), (1, 0), (4, 30), (5, 42), (6, 26), (7, 27)])
        {
            Texts(header, count: texts);
            header.Write(new byte[fixedLength]);
        }

        header.Write(entries.ToArray());

        MemoryStream installer = new();
        using BinaryWriter output = new(installer, encoding: Encoding.ASCII, leaveOpen: true);
        byte[] versionBytes = new byte[64];
        _ = Encoding.ASCII.GetBytes(version, bytes: versionBytes);
        byte[] blocks = [.. versionBytes, .. Block(headers.ToArray()), .. Block(locations.ToArray())];
        output.Write("MZ"u8);
        output.Write(new byte[SetupProgramLength - 2]);
        using MemoryStream table = new();
        using BinaryWriter offsets = new(table);
        offsets.Write([(byte)'r', (byte)'D', (byte)'l', (byte)'P', (byte)'t', (byte)'S', 0xCD, 0xE6, 0xD7, 0x7B, 0x0B, 0x2A]);
        foreach (int value in (int[])[1, 0, 0, 0, 0, SetupProgramLength + OffsetTableLength, SetupProgramLength + OffsetTableLength + blocks.Length])
        {
            offsets.Write(value);
        }

        offsets.Write(Crc32.Compute(table.ToArray()));
        output.Write(table.ToArray());
        output.Write(blocks);
        output.Write(chunks.ToArray());
        output.Flush();
        return installer;
    }

    private static byte[] Block(byte[] data)
    {
        using MemoryStream pieces = new();
        using BinaryWriter writer = new(pieces);
        foreach (byte[] piece in data.Chunk(4096))
        {
            writer.Write(Crc32.Compute(piece));
            writer.Write(piece);
        }

        byte[] start = [.. BitConverter.GetBytes((int)pieces.Length), 0];
        return [.. BitConverter.GetBytes(Crc32.Compute(start)), .. start, .. pieces.ToArray()];
    }

    private static void Texts(BinaryWriter writer, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Text(writer, text: "text");
        }
    }

    private static void Text(BinaryWriter writer, string text)
    {
        writer.Write(text.Length * 2);
        writer.Write(Encoding.Unicode.GetBytes(text));
    }

    private sealed class Reports(List<GameImportProgress> reports) : IProgress<GameImportProgress>
    {
        public void Report(GameImportProgress value) => reports.Add(value);
    }
}
