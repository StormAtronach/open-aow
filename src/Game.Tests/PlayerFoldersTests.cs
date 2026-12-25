using Aow.Platform;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aow.Game.Tests;

/// <summary>The move of the player's files to the folder that the system shows, at the start on iOS.</summary>
public sealed class PlayerFoldersTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aow-folders-").FullName;

    private string Player => Path.Combine(_root, "Documents");

    private string Settings => Path.Combine(_root, "Library");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void TheFirstStartMovesThePlayersFilesAndLeavesTheSettings()
    {
        Put(Settings, "settings.json");
        Put(Settings, "settings.json.rejected");
        Put(Settings, "openaow.log");
        Put(Settings, "openaow.lock");
        Put(Settings, "At the root.asg");
        Put(Settings, "Save", "After the Fall.oasg");
        Put(Settings, "EmailIn", "Old", "turn.asg");
        Put(Player, "setup.exe");

        Prepare();
        Assert.Equal(["openaow.lock", "openaow.log", "settings.json", "settings.json.rejected"], Files(Settings));
        Assert.Empty(Directory.GetDirectories(Settings));
        string[] moved = ["At the root.asg", "EmailIn/Old/turn.asg", "Save/After the Fall.oasg", "setup.exe"];
        Assert.Equal(moved, Files(Player));
        Assert.Equal("After the Fall.oasg", File.ReadAllText(Path.Combine(Player, "Save", "After the Fall.oasg")));

        Prepare();
        Assert.Equal(moved, Files(Player));
    }

    [Fact]
    public void AMovedFileReplacesNoOther()
    {
        Put(Player, "SAVE", "autosave.oasg");
        Put(Player, "SAVE", "Autosave (2).oasg");
        Put(Settings, "Save", "AutoSave.oasg");
        Prepare();
        Assert.Equal(["SAVE/AutoSave (3).oasg", "SAVE/Autosave (2).oasg", "SAVE/autosave.oasg"], Files(Player));
        Assert.Equal("autosave.oasg", File.ReadAllText(Path.Combine(Player, "SAVE", "autosave.oasg")));
        Assert.Equal("AutoSave.oasg", File.ReadAllText(Path.Combine(Player, "SAVE", "AutoSave (3).oasg")));
    }

    [Fact]
    public void ANewInstallHasAnEmptySaveFolder()
    {
        Prepare();
        Assert.Equal([Path.Combine(Player, "Save")], Directory.GetFileSystemEntries(Player));
    }

    private void Prepare() => PlayerFolders.Prepare(playerDirectory: Player, settingsDirectory: Settings, logger: NullLogger.Instance);

    // Each file holds its own name.
    private static void Put(params string[] parts)
    {
        string path = Path.Combine(parts);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, contents: parts[^1]);
    }

    private static IEnumerable<string> Files(string folder)
        => Directory.GetFiles(folder, searchPattern: "*", searchOption: SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, path: file).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal);
}
