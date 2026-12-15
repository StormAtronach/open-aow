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
            if (!OperatingSystem.IsWindows())
            {
                // Two names that differ only in case stay two files.
                string twin = Path.Combine(save, "foo.asg");
                File.WriteAllText(twin, contents: "y");
                Assert.Equal(SafeOutput.Resolve(twin), SafeOutput.Resolve(Path.Combine(root, "save", "foo.asg")));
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
}
