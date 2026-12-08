namespace Aow.Game.Tests;

/// <summary>
/// A snapshot of the installed game tree at session start. Verify fails the
/// test when a file under the game root got created, removed, or changed
/// during the session. A session over the installed game reads the root and
/// writes only into its user layer.
/// </summary>
internal sealed class InstalledGameGuard
{
    private readonly string _root;
    private readonly Dictionary<string, (long Length, long WriteTicks)> _before;

    internal InstalledGameGuard(string root)
    {
        _root = root;
        _before = Snapshot(root);
    }

    private static Dictionary<string, (long Length, long WriteTicks)> Snapshot(string root)
    {
        Dictionary<string, (long Length, long WriteTicks)> files = [with(StringComparer.Ordinal)];
        foreach (string file in Directory.EnumerateFiles(root, searchPattern: "*", searchOption: SearchOption.AllDirectories))
        {
            FileInfo info = new(file);
            files[Path.GetRelativePath(root, path: file)] = (info.Length, info.LastWriteTimeUtc.Ticks);
        }

        return files;
    }

    internal void Verify()
    {
        Dictionary<string, (long Length, long WriteTicks)> after = Snapshot(_root);
        List<string> changed = [];
        foreach ((string name, (long Length, long WriteTicks) state) in after)
        {
            if (!_before.TryGetValue(name, out (long Length, long WriteTicks) before))
            {
                changed.Add($"created {name}");
            }
            else if (before != state)
            {
                changed.Add($"changed {name}");
            }
        }

        foreach (string name in _before.Keys)
        {
            if (!after.ContainsKey(name))
            {
                changed.Add($"removed {name}");
            }
        }

        Assert.True(changed.Count == 0, userMessage: $"The session wrote into the installed game at {_root}: {string.Join(", ", values: changed)}");
    }
}
