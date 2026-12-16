using Aow.Convert;
using Aow.Formats.Original;

namespace Aow.Formats.Tests;

/// <summary>
/// G1, G2 and G-own over the installed game's shipped in-scope files (AOW_GAME_ROOT).
/// Played saves live in testdata and are not part of this count. The oracle archive is
/// checked by aowconv check --expect over the pinned census.
/// </summary>
public sealed class CorpusTests : FormatsTest
{
    // A clean GOG v1.36 install holds at least this many files of each pattern. Extra user maps still pass.
    private static readonly (string Pattern, int Minimum)[] s_patterns =
    [
        ("Scenario/Custom/*.hsm", 23),
        ("Scenario/Campaign/*.csm", 41),
        ("Scenario/Campaign/*.cam", 2),
        ("Release/*.ahl", 2),
        ("Release/*.hss", 1),
        ("TCMaps/*.hsm", 59),
    ];

    public static TheoryData<string> Files()
    {
        TheoryData<string> data = [];
        if (InstalledContent.Missing(
                Checker.ConfiguredGameRoot,
                shipped: [],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true) is not null
            || Checker.ConfiguredGameRoot is not { } gameRoot)
        {
            data.Add("");
            return data;
        }

        foreach ((string pattern, _) in s_patterns)
        {
            string directory = Path.Combine(gameRoot, Path.GetDirectoryName(pattern)!);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (string? file in Directory.EnumerateFiles(directory, searchPattern: Path.GetFileName(pattern), enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
                .Order(StringComparer.Ordinal))
            {
                data.Add(Path.GetRelativePath(gameRoot, path: file).Replace('\\', '/'));
            }
        }
        return data;
    }

    [GameFact]
    public void TheGameRootHoldsTheShippedFiles()
        => Assert.Null(FirstShortPattern(Checker.GameRoot));

    [GameTheory]
    [MemberData(nameof(Files))]
    public void OriginalRoundTrips(string relative)
    {
        if (relative.Length == 0)
        {
            string? missing = InstalledContent.Missing(
                InstalledGame.ConfiguredRoot,
                shipped: [],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true);
            Skip.If(true, reason: missing ?? "");
        }

        InstalledGame.SkipUnlessShipped(relative);
        string path = Path.Combine(Checker.GameRoot, relative);
        byte[] bytes = File.ReadAllBytes(path);
        Classification c = GameFiles.Classify(bytes, extension: Path.GetExtension(path));
        Assert.Equal(DetectedFormat.Original, c.Format);
        ImportResult imported = GameFiles.Import(bytes, c.Profile!, c.Kind!, fileName: relative);
        byte[] text = GameFiles.Write(imported.Document);
        ExportResult exported = GameFiles.Export(GameFiles.Read(text, fileName: relative).Document, fileName: relative);
        OriginalComparisonResult comparison = GameFiles.CompareG1(bytes, exported: exported.Bytes, profile: c.Profile!, document: imported.Document, kind: c.Kind!);
        Assert.NotEqual(OriginalMatchKind.Mismatch, comparison.Kind);
        byte[] again = GameFiles.Write(GameFiles.Import(exported.Bytes, c.Profile!, c.Kind!, fileName: relative).Document);
        Assert.True(again.AsSpan().SequenceEqual(text), userMessage: "G2");
    }

    [Fact]
    public void ARootMissingReleaseHssNamesThatPattern()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-patterns-").FullName;
        try
        {
            WriteCount(root, directory: "Scenario/Custom", prefix: "map", extension: ".hsm", count: 23);
            WriteCount(root, directory: "Scenario/Campaign", prefix: "map", extension: ".csm", count: 41);
            WriteCount(root, directory: "Scenario/Campaign", prefix: "camp", extension: ".cam", count: 2);
            WriteCount(root, directory: "Release", prefix: "list", extension: ".ahl", count: 2);
            WriteCount(root, directory: "TCMaps", prefix: "tac", extension: ".hsm", count: 59);
            string? message = FirstShortPattern(root);
            Assert.NotNull(message);
            Assert.Contains(expectedSubstring: "Release/*.hss", actualString: message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    internal static string? FirstShortPattern(string gameRoot)
    {
        foreach ((string pattern, int minimum) in s_patterns)
        {
            int count = Count(gameRoot, pattern);
            if (count < minimum)
            {
                return $"{pattern} holds {count} files under {gameRoot}, expected at least {minimum}.";
            }
        }

        return null;
    }

    private static int Count(string gameRoot, string pattern)
    {
        string? directoryName = Path.GetDirectoryName(pattern);
        if (directoryName is null)
        {
            return 0;
        }

        string directory = Path.Combine(gameRoot, directoryName);
        return Directory.Exists(directory)
            ? Directory.EnumerateFiles(
                directory,
                searchPattern: Path.GetFileName(pattern),
                enumerationOptions: new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }).Count()
            : 0;
    }

    private static void WriteCount(string root, string directory, string prefix, string extension, int count)
    {
        string folder = Path.Combine(root, directory.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(folder);
        for (int i = 0; i < count; i++)
        {
            File.WriteAllBytes(Path.Combine(folder, $"{prefix}{i}{extension}"), bytes: [0]);
        }
    }
}
