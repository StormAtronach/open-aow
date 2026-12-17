namespace Aow.Rtl.Host;

/// <summary>
/// Played saves of the original game. No installer ships them. They live in testdata/saves
/// of this repository. The repository root is the directory above this assembly that holds
/// OpenAow.slnx, so every test project and the converter find the same files from any
/// working directory.
/// </summary>
public static class TestData
{
    public const string RepositoryMarker = "OpenAow.slnx";

    public const string PlayedSaveName = "After the Fall.asg";

    public const string MissingRootMessage = "Test data is absent. The repository root is not above this program.";

    private static readonly string[] s_playedSaveNames =
    [
        PlayedSaveName,
        "After the Fall 1.asg",
        "After the Fall 2.asg",
        "autosave.asg",
    ];

    public static IReadOnlyList<string> PlayedSaveNames => s_playedSaveNames;

    public static string? RepositoryRoot { get; } = FindRepositoryRoot(StartDirectories());

    public static string? Directory => RepositoryRoot is null ? null : Path.Combine(RepositoryRoot, "testdata");

    public static string? SavesDirectory => Directory is null ? null : Path.Combine(Directory, "saves");

    public static string? Save(string fileName)
        => SavesDirectory is null ? null : Path.Combine(SavesDirectory, fileName);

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
