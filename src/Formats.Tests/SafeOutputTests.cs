using Aow.Convert;

namespace Aow.Formats.Tests;

// Converter output rules: a path takes the case of the entries on disk, so a
// differently cased spelling of one file reads as that file on every platform.
public sealed class SafeOutputTests : FormatsTest
{
    [Fact]
    public void ResolveTakesTheOnDiskCaseOfEveryPart()
    {
        string root = Directory.CreateTempSubdirectory("openaow-safe-output-").FullName;
        try
        {
            string save = Path.Combine(root, "Save");
            _ = Directory.CreateDirectory(save);
            string file = Path.Combine(save, "Foo.asg");
            File.WriteAllText(file, contents: "x");
            string alias = Path.Combine(root, "save", "FOO.ASG");
            // On macOS and iOS, /var is a link to /private/var, so a temp
            // directory under /var/folders resolves under /private/var. Both
            // sides are the canonical path, on every host.
            Assert.Equal(SafeOutput.Resolve(file), SafeOutput.Resolve(alias));
            Assert.True(SafeOutput.SamePath(file, alias));
            Assert.True(SafeOutput.Overlaps(root, alias));
            Assert.Equal($"The output {alias} is the input file.", SafeOutput.CheckFile(file, output: alias, overwrite: true));

            // A name that does not exist keeps its spelling past the last listed part.
            string missing = Path.Combine(root, "save", "New.ASG");
            Assert.Equal(Path.Combine(SafeOutput.Resolve(save), "New.ASG"), SafeOutput.Resolve(missing));
            // The listing is the case source. One stored name means the two
            // creates are one file, and SamePath is true. Two stored names stay
            // two files. The operating system is not the test.
            string twin = Path.Combine(save, "foo.asg");
            File.WriteAllText(twin, contents: "y");
            int twinCount = 0;
            string? storedTwin = null;
            foreach (string entry in Directory.EnumerateFileSystemEntries(save))
            {
                string? name = Path.GetFileName(entry);
                if (name is not null && name.Equals("foo.asg", comparisonType: StringComparison.OrdinalIgnoreCase))
                {
                    twinCount++;
                    storedTwin = storedTwin is null || string.CompareOrdinal(name, storedTwin) < 0 ? name : storedTwin;
                }
            }

            if (twinCount == 1 && storedTwin is string stored)
            {
                Assert.Equal(Path.Combine(SafeOutput.Resolve(save), stored), SafeOutput.Resolve(twin));
                Assert.True(SafeOutput.SamePath(file, twin));
            }
            else
            {
                Assert.Equal(2, twinCount);
                Assert.Equal(Path.Combine(SafeOutput.Resolve(save), "foo.asg"), SafeOutput.Resolve(Path.Combine(root, "save", "foo.asg")));
                Assert.False(SafeOutput.SamePath(file, twin));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // macOS keeps temporary directories under /var/folders. /var is a symbolic
    // link to /private/var. Resolve follows that link, so the path through the
    // link and the path through private/var are one file on Windows, Linux and
    // macOS. The test builds the layout in its own directory.
    [Fact]
    public void ResolveFollowsTheVarFoldersLinkToTheCanonicalDirectory()
        => ResolveFollowsLinkedVar(tail: Path.Combine("folders", "T"));

    // iOS keeps an application container under /var/mobile/Containers. /var is
    // a symbolic link to /private/var there as well. Resolve follows it.
    [Fact]
    public void ResolveFollowsTheVarMobileContainersLinkToTheCanonicalDirectory()
        => ResolveFollowsLinkedVar(tail: Path.Combine("mobile", "Containers", "Data", "Application", "app"));

    private static void ResolveFollowsLinkedVar(string tail)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "safe-link-" + Guid.NewGuid().ToString("N"));
        string? link = null;
        try
        {
            string realVar = Path.Combine(root, "private", "var");
            string save = Path.Combine(realVar, tail, "Save");
            _ = Directory.CreateDirectory(save);
            string throughReal = Path.Combine(save, "Foo.asg");
            File.WriteAllText(throughReal, contents: "x");
            link = Path.Combine(root, "var");
            _ = Directory.CreateSymbolicLink(link, pathToTarget: realVar);
            string throughLink = Path.Combine(link, tail, "Save", "Foo.asg");
            string resolvedReal = SafeOutput.Resolve(throughReal);
            string resolvedLink = SafeOutput.Resolve(throughLink);
            Assert.Equal(resolvedReal, resolvedLink);
            Assert.StartsWith(SafeOutput.Resolve(realVar), resolvedLink);
            Assert.True(SafeOutput.SamePath(throughLink, throughReal));
            Assert.Equal($"The output {throughLink} is the input file.", SafeOutput.CheckFile(throughReal, output: throughLink, overwrite: true));
        }
        finally
        {
            if (link is not null && new DirectoryInfo(link).LinkTarget is not null)
            {
                Directory.Delete(link);
            }

            if (Directory.Exists(root) && new DirectoryInfo(root).LinkTarget is null)
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void SamePathFoldsPrecomposedAndDecomposedAccentedLetters()
    {
        string root = NewRoot();
        try
        {
            string save = Path.Combine(root, "Save");
            _ = Directory.CreateDirectory(save);
            string decomposed = "cafe\u0301.asg";
            string composed = "caf\u00e9.asg";
            // The two spellings are one name. Some volumes rewrite the stored
            // bytes, so the compare is on the path text. A stored name that
            // still matches the composed letter also comes back from Resolve.
            Assert.True(SafeOutput.SamePath(Path.Combine(save, composed), Path.Combine(save, decomposed)));
            File.WriteAllText(Path.Combine(save, decomposed), contents: "x");
            string? stored = null;
            foreach (string entry in Directory.EnumerateFileSystemEntries(save))
            {
                string? name = Path.GetFileName(entry);
                if (name is not null && string.Equals(PhysicalFileSystem.FormC(name), PhysicalFileSystem.FormC(composed), comparisonType: StringComparison.Ordinal))
                {
                    stored = name;
                }
            }

            if (stored is not null)
            {
                Assert.Equal(Path.Combine(SafeOutput.Resolve(save), stored), SafeOutput.Resolve(Path.Combine(save, composed)));
            }
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    [Fact]
    public void ResolveListsTheTargetOfALinkWhoseTextDiffersInCase()
    {
        string root = NewRoot();
        string alias = Path.Combine(root, "alias");
        try
        {
            string save = Path.Combine(root, "Save");
            _ = Directory.CreateDirectory(save);
            File.WriteAllText(Path.Combine(save, "Foo.asg"), contents: "x");
            _ = Directory.CreateSymbolicLink(alias, pathToTarget: "SAVE");
            Assert.Equal(SafeOutput.Resolve(Path.Combine(save, "Foo.asg")), SafeOutput.Resolve(Path.Combine(alias, "Foo.asg")));
        }
        finally
        {
            RemoveLink(alias);
            DeleteRoot(root);
        }
    }

    [Fact]
    public void ResolveUsesTheTargetTextOfADanglingFinalLink()
    {
        string root = NewRoot();
        string link = Path.Combine(root, "link.asg");
        try
        {
            _ = File.CreateSymbolicLink(link, pathToTarget: "Missing.asg");
            Assert.Equal(SafeOutput.Resolve(Path.Combine(root, "Missing.asg")), SafeOutput.Resolve(link));
        }
        finally
        {
            RemoveLink(link);
            DeleteRoot(root);
        }
    }

    [Fact]
    public void ResolveRefusesALinkCycleAndNamesThePath()
    {
        string root = NewRoot();
        string left = Path.Combine(root, "a");
        string right = Path.Combine(root, "b");
        try
        {
            _ = Directory.CreateSymbolicLink(left, pathToTarget: "b");
            _ = Directory.CreateSymbolicLink(right, pathToTarget: "a");
            IOException error = Assert.Throws<IOException>(() => SafeOutput.Resolve(left));
            Assert.Contains(left, actualString: error.Message);
            Assert.Contains("more than 40 link steps", actualString: error.Message);
        }
        finally
        {
            RemoveLink(left);
            RemoveLink(right);
            DeleteRoot(root);
        }
    }

    [Fact]
    public void ResolveRefusesMoreThanFortyLinkStepsAndNamesThePath()
    {
        string root = NewRoot();
        string end = Path.Combine(root, "end");
        string start = Path.Combine(root, "link0");
        try
        {
            _ = Directory.CreateDirectory(end);
            string previous = end;
            for (int i = 40; i >= 0; i--)
            {
                string link = Path.Combine(root, $"link{i}");
                _ = Directory.CreateSymbolicLink(link, pathToTarget: previous);
                previous = link;
            }

            IOException error = Assert.Throws<IOException>(() => SafeOutput.Resolve(Path.Combine(start, "file.txt")));
            Assert.Contains(start, actualString: error.Message);
            Assert.Contains("more than 40 link steps", actualString: error.Message);
        }
        finally
        {
            for (int i = 0; i <= 40; i++)
            {
                RemoveLink(Path.Combine(root, $"link{i}"));
            }

            DeleteRoot(root);
        }
    }

    [Fact]
    public void SamePathFoldsCanonicalEquivalents()
    {
        string root = NewRoot();
        try
        {
            string save = Path.Combine(root, "Save");
            _ = Directory.CreateDirectory(save);
            (string Composed, string Decomposed)[] pairs =
            [
                ("\u0105.asg", "a\u0328.asg"),
                ("\u03AC.asg", "\u03B1\u0301.asg"),
                ("\u0451.asg", "\u0435\u0308.asg"),
                ("\u1EBF.asg", "e\u0302\u0301.asg"),
                ("\uD55C.asg", "\u1112\u1161\u11AB.asg"),
                ("\u1E0C\u0307.asg", "\u0044\u0307\u0323.asg"),
            ];
            foreach ((string composed, string decomposed) in pairs)
            {
                Assert.True(SafeOutput.SamePath(Path.Combine(save, composed), Path.Combine(save, decomposed)), userMessage: composed);
            }

            Assert.False(SafeOutput.SamePath(Path.Combine(save, "\u00F8.asg"), Path.Combine(save, "o\u0338.asg")));
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    // A tail that no listing holds compares ignoring case on every host. Two
    // new outputs that differ only in case are one output, including on a
    // case-sensitive volume.
    [Fact]
    public void SamePathIgnoresCaseWhenNoListingHoldsTheTail()
    {
        string root = NewRoot();
        try
        {
            string save = Path.Combine(root, "Save");
            _ = Directory.CreateDirectory(save);
            Assert.True(SafeOutput.SamePath(Path.Combine(save, "New.ASG"), Path.Combine(save, "new.asg")));
            Assert.True(SafeOutput.Overlaps(Path.Combine(save, "NewDir"), Path.Combine(save, "newdir", "child")));
        }
        finally
        {
            DeleteRoot(root);
        }
    }

    // The inner link's target is an absolute path that begins with the same
    // ancestor link the walk already followed. Revisiting that link with the
    // remaining parts is progress, and the file resolves.
    [Fact]
    public void ResolveFollowsAnInnerLinkThatPassesThroughTheSameAncestorLink()
    {
        string root = NewRoot();
        string varLink = Path.Combine(root, "var");
        string jump = Path.Combine(varLink, "folders", "T", "jump");
        try
        {
            string save = Path.Combine(root, "private", "var", "folders", "T", "Save");
            _ = Directory.CreateDirectory(save);
            string file = Path.Combine(save, "Foo.asg");
            File.WriteAllText(file, contents: "x");
            _ = Directory.CreateSymbolicLink(varLink, pathToTarget: Path.Combine(root, "private", "var"));
            string throughAncestor = Path.Combine(varLink, "folders", "T", "Save");
            _ = Directory.CreateDirectory(Path.GetDirectoryName(jump)!);
            _ = Directory.CreateSymbolicLink(jump, pathToTarget: throughAncestor);
            Assert.Equal(SafeOutput.Resolve(file), SafeOutput.Resolve(Path.Combine(jump, "Foo.asg")));
        }
        finally
        {
            RemoveLink(jump);
            RemoveLink(varLink);
            DeleteRoot(root);
        }
    }

    // A link whose target is the current directory occurs twice in one path.
    // The second visit still has a remainder, so the walk follows it.
    [Fact]
    public void ResolveFollowsALinkTargetThatVisitsTheSameLinkAgain()
    {
        string root = NewRoot();
        string link = Path.Combine(root, "loop");
        try
        {
            string file = Path.Combine(root, "Foo.asg");
            File.WriteAllText(file, contents: "x");
            _ = Directory.CreateSymbolicLink(link, pathToTarget: ".");
            Assert.Equal(SafeOutput.Resolve(file), SafeOutput.Resolve(Path.Combine(link, "loop", "Foo.asg")));
        }
        finally
        {
            RemoveLink(link);
            DeleteRoot(root);
        }
    }

    [Fact]
    public void ResolveFollowsExactlyFortyLinkSteps()
    {
        string root = NewRoot();
        string end = Path.Combine(root, "end");
        string start = Path.Combine(root, "link0");
        try
        {
            _ = Directory.CreateDirectory(end);
            string file = Path.Combine(end, "file.txt");
            File.WriteAllText(file, contents: "x");
            string previous = end;
            for (int i = 39; i >= 0; i--)
            {
                string link = Path.Combine(root, $"link{i}");
                _ = Directory.CreateSymbolicLink(link, pathToTarget: previous);
                previous = link;
            }

            Assert.Equal(SafeOutput.Resolve(file), SafeOutput.Resolve(Path.Combine(start, "file.txt")));
        }
        finally
        {
            for (int i = 0; i <= 39; i++)
            {
                RemoveLink(Path.Combine(root, $"link{i}"));
            }

            DeleteRoot(root);
        }
    }

    private static string NewRoot()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "safe-fold-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        return root;
    }

    private static void RemoveLink(string path)
    {
        if (new DirectoryInfo(path).LinkTarget is null && new FileInfo(path).LinkTarget is null)
        {
            return;
        }

        try
        {
            Directory.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            File.Delete(path);
        }
    }

    private static void DeleteRoot(string root)
    {
        if (Directory.Exists(root) && new DirectoryInfo(root).LinkTarget is null)
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
