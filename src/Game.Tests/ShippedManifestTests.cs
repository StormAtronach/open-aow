namespace Aow.Game.Tests;

/// <summary>The generated manifest names the reference install and leaves out the files play writes.</summary>
public sealed class ShippedManifestTests
{
    [Fact]
    public void TheManifestNamesShippedFilesAndLeavesOutPlayFiles()
    {
        Assert.Equal(expected: 966, actual: ShippedManifest.Files.Count);
        Assert.Equal(expected: ShippedManifest.Files.Count, actual: ShippedManifest.Files.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(expected: "Images/Races/RHUMAN.ILB", collection: ShippedManifest.Files);
        Assert.Contains(expected: "Readme.txt", collection: ShippedManifest.Files);
        Assert.Contains(expected: "TCMaps/Blank000.HSM", collection: ShippedManifest.Files);
        Assert.Contains(expected: "TCMaps/0xxxc000.hsm", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "Save/autosave.asg", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "Save/After the Fall.asg", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "goglog.ini", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "goggame-galaxyFileList.ini", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "Launcher.exe", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "AoWCompat.exe", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "QuickStart.pdf", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "regs.cmd", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "Microsoft.VC80.CRT/msvcr80.dll", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "goggame-1207658883.ico", collection: ShippedManifest.Files);
        Assert.DoesNotContain(expected: "goggame-1207658883.info", collection: ShippedManifest.Files);
        Assert.All(collection: ShippedManifest.Files, action: name =>
        {
            Assert.DoesNotContain(expectedSubstring: "\\", actualString: name);
            Assert.True(condition: Path.GetExtension(name).Length > 0, userMessage: name);
        });
    }
}
