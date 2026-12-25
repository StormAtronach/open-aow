using Aow.Headless;

namespace Aow.Game.Tests;

// The headless input file is canonicalized once, where it enters. A later query
// in the other spelling of that path is the same file.
public sealed class RunFilesCanonicalTests
{
    [Fact]
    public void AnInputFileThroughVarAndPrivateVarIsOneFile()
    {
        using Probe probe = new();
        string root = probe.Directory("game");
        string user = probe.Directory("user");
        string real = probe.Directory(Path.Combine("private", "var", "in"));
        string linkPath = Path.Combine(probe.Root, "var");
        string file = Path.Combine(real, "Save.asg");
        File.WriteAllText(file, contents: "x");
        _ = Directory.CreateSymbolicLink(linkPath, pathToTarget: Path.GetDirectoryName(real)!);
        probe.Track(linkPath);
        string throughLink = Path.Combine(linkPath, "in", "Save.asg");
        RunFiles files = new(root, runDirectory: user, inputFile: throughLink);
        Assert.True(files.FileExists(throughLink));
        Assert.True(files.FileExists(file));
        Assert.Equal("input", files.Layer(file));
    }

    [Fact]
    public void AnInputFileInTwoCaseSpellingsFollowsTheVolume()
    {
        using Probe probe = new();
        string root = probe.Directory("game");
        string user = probe.Directory("user");
        string directory = probe.Directory("notes");
        string file = Path.Combine(directory, "Save.asg");
        File.WriteAllText(file, contents: "x");
        string alias = Path.Combine(directory, "save.asg");
        File.WriteAllText(alias, contents: "y");
        int spellings = 0;
        foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
        {
            string? name = Path.GetFileName(entry);
            if (name is not null && name.Equals("save.asg", comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                spellings++;
            }
        }

        RunFiles files = new(root, runDirectory: user, inputFile: file);
        Assert.True(files.FileExists(file));
        if (spellings == 1)
        {
            Assert.True(files.FileExists(alias));
            Assert.Equal("input", files.Layer(alias));
        }
        else
        {
            // Two files. Each name reads its own one, and the one that is not the input file is a file of the host.
            Assert.True(files.FileExists(alias));
            Assert.Equal("x", Read(files, path: file));
            Assert.Equal("y", Read(files, path: alias));
        }
    }

    private static string Read(RunFiles files, string path)
    {
        using StreamReader reader = new(files.Open(path, mode: FileOpenMode.Read));
        return reader.ReadToEnd();
    }

    private sealed class Probe : IDisposable
    {
        private readonly List<string> _links = [];

        internal string Root { get; } = Path.Combine(AppContext.BaseDirectory, "run-canon-" + Guid.NewGuid().ToString("N"));

        internal Probe() => _ = System.IO.Directory.CreateDirectory(Root);

        internal string Directory(string relative)
        {
            string path = Path.Combine(Root, relative);
            _ = System.IO.Directory.CreateDirectory(path);
            return path;
        }

        internal void Track(string link) => _links.Add(link);

        public void Dispose()
        {
            foreach (string link in _links.AsEnumerable().Reverse())
            {
                if (new DirectoryInfo(link).LinkTarget is null && new FileInfo(link).LinkTarget is null)
                {
                    continue;
                }

                try
                {
                    System.IO.Directory.Delete(link);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    File.Delete(link);
                }
            }

            if (System.IO.Directory.Exists(Root) && new DirectoryInfo(Root).LinkTarget is null)
            {
                System.IO.Directory.Delete(Root, recursive: true);
            }
        }
    }
}
