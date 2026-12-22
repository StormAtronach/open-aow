namespace Aow.Rtl.Host;

/// <summary>
/// Played saves and published custom maps of the original game, and one play-by-email
/// start written from an original-game save. No installer ships them. They live in testdata
/// of this repository. The repository root is the directory above this assembly that holds
/// OpenAow.slnx, so every test project and the converter find the same files from any
/// working directory.
/// </summary>
public static class TestData
{
    public const string RepositoryMarker = "OpenAow.slnx";

    public const string PlayedSaveName = "After the Fall.asg";

    // Two human email seats on day 1. The other players are CPU.
    public const string PbemStartName = "pbem.asg";

    public const string MissingRootMessage = "Test data is absent. The repository root is not above this program.";

    private static readonly string[] s_playedSaveNames =
    [
        PlayedSaveName,
        "After the Fall 1.asg",
        "After the Fall 2.asg",
        "autosave.asg",
    ];

    // The sixteen published custom maps of issue 580, in the spelling of the files.
    private static readonly string[] s_publishedMapNames =
    [
        "A Cry In the Hearwood Forest (MPV) Poison Gone!.hsm",
        "After the Great Falls.hsm",
        "All Things Unequal.hsm",
        "Altar of the Godsv2.1.hsm",
        "An Uneasy Silence.hsm",
        "Athendore.hsm",
        "Banned.hsm",
        "Coming of the Dread Lord.hsm",
        "Cults and Keepers.hsm",
        "Forge Of War (v.1.02).hsm",
        "Land of Merhal v1.2.hsm",
        "Legends Of Hectoraze v2.hsm",
        "serpentis.hsm",
        "The Green Azaranor.hsm",
        "TheRiverlandWars.hsm",
        "World of Paradise.hsm",
    ];

    public static IReadOnlyList<string> PlayedSaveNames => s_playedSaveNames;

    public static IReadOnlyList<string> PublishedMapNames => s_publishedMapNames;

    public static string? RepositoryRoot { get; } = FindRepositoryRoot(StartDirectories());

    public static string? Directory => RepositoryRoot is null ? null : Path.Combine(RepositoryRoot, "testdata");

    public static string? SavesDirectory => Directory is null ? null : Path.Combine(Directory, "saves");

    public static string? MapsDirectory => Directory is null ? null : Path.Combine(Directory, "maps");

    public static string? Save(string fileName)
        => SavesDirectory is null ? null : Path.Combine(SavesDirectory, fileName);

    public static string? Map(string fileName)
        => MapsDirectory is null ? null : Path.Combine(MapsDirectory, fileName);

    public static string MissingRepositorySaveMessage(string fileName)
        => $"Test data save {fileName} is absent. The repository root is not above this program.";

    public static string RequireSave(string fileName)
        => Save(fileName) is { } path && File.Exists(path)
            ? path
            : throw new MissingTestFileException(MissingSaveMessage(fileName)!);

    public static string? MissingSaveMessage(string fileName)
        => Save(fileName) is not { } path
            ? MissingRepositorySaveMessage(fileName)
            : File.Exists(path) ? null : $"Test data save {fileName} is absent: {path}.";

    public static string MissingRepositoryMapMessage(string fileName)
        => $"Test data map {fileName} is absent. The repository root is not above this program.";

    public static string RequireMap(string fileName)
        => Map(fileName) is { } path && File.Exists(path)
            ? path
            : throw new MissingTestFileException(MissingMapMessage(fileName)!);

    public static string? MissingMapMessage(string fileName)
        => Map(fileName) is not { } path
            ? MissingRepositoryMapMessage(fileName)
            : File.Exists(path) ? null : $"Test data map {fileName} is absent: {path}.";

    internal static string? FindRepositoryRoot(IEnumerable<string> starts)
    {
        foreach (string start in starts)
        {
            if (start.Length == 0)
            {
                continue;
            }

            DirectoryInfo? directory = new(start);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, RepositoryMarker)))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }
        }

        return null;
    }

    private static IEnumerable<string> StartDirectories()
    {
        yield return AppContext.BaseDirectory;
        string location = typeof(TestData).Assembly.Location;
        if (location.Length == 0)
        {
            yield break;
        }

        string? directory = Path.GetDirectoryName(location);
        if (directory is not null)
        {
            yield return directory;
        }
    }
}
