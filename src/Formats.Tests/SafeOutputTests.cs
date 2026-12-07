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
            Assert.Equal(file, SafeOutput.Resolve(alias));
            Assert.True(SafeOutput.SamePath(file, alias));
            Assert.True(SafeOutput.Overlaps(root, alias));
            Assert.Equal($"The output {alias} is the input file.", SafeOutput.CheckFile(file, output: alias, overwrite: true));

            // A name that does not exist keeps its spelling past the last listed part.
            string missing = Path.Combine(root, "save", "New.ASG");
            Assert.Equal(Path.Combine(save, "New.ASG"), SafeOutput.Resolve(missing));
            if (!OperatingSystem.IsWindows())
            {
                // Two names that differ only in case stay two files.
                string twin = Path.Combine(save, "foo.asg");
                File.WriteAllText(twin, contents: "y");
                Assert.Equal(twin, SafeOutput.Resolve(twin));
                Assert.False(SafeOutput.SamePath(file, twin));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
