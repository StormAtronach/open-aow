namespace Aow.Rtl.Tests;

/// <summary>
/// The installed-game gate names only the files the caller reads.
/// Input A is a full install with no played save. Input B has no Scenario/Custom.
/// </summary>
public sealed class InstalledContentTests
{
    [Fact]
    public void AFullInstallWithoutThePlayedSaveRunsARootOnlyGate()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-a-").FullName;
        try
        {
            WriteFile(root, relative: "Release/Release.hss");
            _ = Directory.CreateDirectory(Path.Combine(root, "Scenario", "Custom"));
            WriteFile(root, relative: "Dict/Release.mld");
            string saves = Path.Combine(root, "saves");
            _ = Directory.CreateDirectory(saves);
            string[] none = [];
            Assert.Null(InstalledContent.Missing(root, shipped: none, savesDirectory: saves, playedSaveName: null, requireGameRoot: true));
            Assert.Null(InstalledContent.Missing(root, shipped: ["Dict/Release.mld"], savesDirectory: null, playedSaveName: null, requireGameRoot: true));
            string? saveGate = InstalledContent.Missing(root, shipped: none, savesDirectory: saves, playedSaveName: TestData.PlayedSaveName, requireGameRoot: false);
            Assert.NotNull(saveGate);
            Assert.Contains(expectedSubstring: TestData.PlayedSaveName, actualString: saveGate);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AnInstallWithoutScenarioCustomSkipsOnlyTheTestsThatReadIt()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-b-").FullName;
        try
        {
            WriteFile(root, relative: "Release/Release.hss");
            WriteFile(root, relative: "Dict/Release.mld");
            Assert.Null(InstalledContent.Missing(root, shipped: ["Dict"], savesDirectory: null, playedSaveName: null, requireGameRoot: true));
            string? scenario = InstalledContent.Missing(root, shipped: ["Scenario/Custom"], savesDirectory: null, playedSaveName: null, requireGameRoot: true);
            Assert.NotNull(scenario);
            Assert.Contains(expectedSubstring: "Scenario/Custom", actualString: scenario);
            Assert.Contains(expectedSubstring: "absent", actualString: scenario);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ARootWithoutReleaseHssDoesNotSkipTheShippedCountGate()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-hss-").FullName;
        try
        {
            string[] none = [];
            Assert.Null(InstalledContent.Missing(root, shipped: none, savesDirectory: null, playedSaveName: null, requireGameRoot: true));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AnEmptyBaseDirectoryDoesNotThrow()
    {
        string? empty = TestData.FindRepositoryRoot([""]);
        Assert.Null(empty);
        string marker = Directory.CreateTempSubdirectory("openaow-g557-root-").FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(marker, TestData.RepositoryMarker), bytes: []);
            Assert.Equal(expected: marker, actual: TestData.FindRepositoryRoot(["", marker]));
        }
        finally
        {
            Directory.Delete(marker, recursive: true);
        }
    }

    [Fact]
    public void TheMissingRootMessageReadsForTheConverter()
    {
        Assert.Equal(expected: "Test data is absent. The repository root is not above this program.", actual: TestData.MissingRootMessage);
        Assert.DoesNotContain(expectedSubstring: "test host", actualString: TestData.MissingRootMessage);
    }

    [Fact]
    public void TheMissingSaveMessageReadsForTheConverter()
    {
        string message = TestData.MissingRepositorySaveMessage(TestData.PlayedSaveName);
        Assert.Equal(expected: "Test data save After the Fall.asg is absent. The repository root is not above this program.", actual: message);
        Assert.DoesNotContain(expectedSubstring: "test host", actualString: message);
        string? fromGate = InstalledContent.Missing(
            gameRoot: null,
            shipped: [],
            savesDirectory: null,
            playedSaveName: TestData.PlayedSaveName,
            requireGameRoot: false);
        Assert.Equal(message, fromGate);
    }

    [Fact]
    public void AnExactListNamesTheFirstMissingFile()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-exact-").FullName;
        try
        {
            WriteFile(root, relative: "Dict/Release.mld");
            string? reason = InstalledContent.Missing(
                root,
                shipped: ["Dict/Release.mld", "Release/Release.hss", "TCMaps/Blank000.HSM"],
                savesDirectory: null,
                playedSaveName: null,
                requireGameRoot: true);
            Assert.NotNull(reason);
            Assert.Contains(expectedSubstring: "Release/Release.hss", actualString: reason);
            Assert.DoesNotContain(expectedSubstring: "Blank000", actualString: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AManifestNamesOneMissingFileAndTheRoot()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-one-").FullName;
        try
        {
            WriteFile(root, relative: "Release/Release.hss");
            string? reason = InstalledContent.MissingManifest(
                root,
                manifest: ["Release/Release.hss", "Images/Races/RHUMAN.ILB"],
                savesDirectory: null,
                playedSaveName: null);
            Assert.NotNull(reason);
            Assert.Contains(expectedSubstring: root, actualString: reason);
            Assert.Contains(expectedSubstring: "Images/Races/RHUMAN.ILB", actualString: reason);
            Assert.DoesNotContain(expectedSubstring: "Release/Release.hss", actualString: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AManifestNamesTheFirstTenAndTheCount()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-ten-").FullName;
        try
        {
            string[] manifest = [.. Enumerable.Range(0, count: 11).Select(index => $"A/F{index:00}.dat")];
            string? reason = InstalledContent.MissingManifest(root, manifest: manifest, savesDirectory: null, playedSaveName: null);
            Assert.NotNull(reason);
            Assert.Contains(expectedSubstring: root, actualString: reason);
            Assert.Contains(expectedSubstring: "11 files are missing", actualString: reason);
            for (int index = 0; index < 10; index++)
            {
                Assert.Contains(expectedSubstring: $"A/F{index:00}.dat", actualString: reason);
            }

            Assert.DoesNotContain(expectedSubstring: "A/F10.dat", actualString: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ACompleteManifestStillNamesAMissingPlayedSave()
    {
        string root = Directory.CreateTempSubdirectory("openaow-g557-save-").FullName;
        try
        {
            WriteFile(root, relative: "Release/Release.hss");
            string saves = Path.Combine(root, "saves");
            _ = Directory.CreateDirectory(saves);
            string? reason = InstalledContent.MissingManifest(
                root,
                manifest: ["Release/Release.hss"],
                savesDirectory: saves,
                playedSaveName: TestData.PlayedSaveName);
            Assert.NotNull(reason);
            Assert.Contains(expectedSubstring: TestData.PlayedSaveName, actualString: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AMissingManifestRootNamesTheDirectory()
    {
        Assert.Equal(
            expected: ConfiguredPaths.MissingGameRootEnvironmentMessage,
            actual: InstalledContent.MissingManifest(gameRoot: null, manifest: ["Release/Release.hss"], savesDirectory: null, playedSaveName: null));
        string root = Directory.CreateTempSubdirectory("openaow-g557-absent-").FullName;
        Directory.Delete(root);
        string? reason = InstalledContent.MissingManifest(root, manifest: ["Release/Release.hss"], savesDirectory: null, playedSaveName: null);
        Assert.NotNull(reason);
        Assert.Contains(expectedSubstring: root, actualString: reason);
        Assert.Contains(expectedSubstring: "directory", actualString: reason);
    }

    private static void WriteFile(string root, string relative)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes: [0]);
    }
}
