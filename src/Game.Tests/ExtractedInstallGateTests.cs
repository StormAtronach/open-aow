using System.Security.Cryptography;
using System.Text;

namespace Aow.Game.Tests;

/// <summary>
/// An install made by extracting the GOG installer holds the installer file list
/// and none of the files Inno Setup and the store write at install time.
/// An install without the GOG store package holds the installer game files
/// minus that package. The manifest gate passes on both directories.
/// </summary>
public sealed class ExtractedInstallGateTests
{
    private const string FixtureSha256 = "19f53d7417446710478cafabba8482bcf10dcc47d9ad639f9794fb2249e6ba48";

    [Fact]
    public void AnExtractedGogInstallPassesTheManifestGate()
    {
        IReadOnlyList<string> files = GameFiles(ReadFixture());
        Assert.Equal(expected: 978, actual: files.Count);
        Assert.DoesNotContain(collection: files, filter: IsInstallTime);
        string root = Directory.CreateTempSubdirectory("openaow-i585-extracted-").FullName;
        try
        {
            foreach (string name in files)
            {
                WriteEmpty(root, relative: name);
            }

            string? reason = InstalledContent.MissingManifest(
                root,
                manifest: ShippedManifest.Files,
                savesDirectory: null,
                playedSaveName: null);
            Assert.True(condition: reason is null, userMessage: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AnInstallWithoutTheStorePackagePassesTheManifestGate()
    {
        IReadOnlyList<string> files = GameFiles(ReadFixture());
        List<string> contentFiles = [.. files.Where(predicate: name => !IsStorePackage(name))];
        Assert.Equal(expected: 966, actual: contentFiles.Count);
        string root = Directory.CreateTempSubdirectory("openaow-i585-content-").FullName;
        try
        {
            foreach (string name in contentFiles)
            {
                WriteEmpty(root, relative: name);
            }

            string? reason = InstalledContent.MissingManifest(
                root,
                manifest: ShippedManifest.Files,
                savesDirectory: null,
                playedSaveName: null);
            Assert.True(condition: reason is null, userMessage: reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TheManifestNamesNoInstallTimeFile()
        => Assert.DoesNotContain(collection: ShippedManifest.Files, filter: IsInstallTime);

    [Fact]
    public void TheManifestNamesNoStorePackageFile()
        => Assert.DoesNotContain(collection: ShippedManifest.Files, filter: IsStorePackage);

    [Theory]
    [InlineData("1.ico", true)]
    [InlineData("0.ico", true)]
    [InlineData("1207658883.ico", true)]
    [InlineData("gog.ico", true)]
    [InlineData("support.ico", true)]
    [InlineData("Launch Age of Wonders.lnk", true)]
    [InlineData("Support.url", true)]
    [InlineData("GOG.com.url", true)]
    [InlineData("Scenario/GOG.com.url", true)]
    [InlineData("unins000.dat", true)]
    [InlineData("unins000.exe", true)]
    [InlineData("unins000.ini", true)]
    [InlineData("unins000.msg", true)]
    [InlineData("unins12.exe", true)]
    [InlineData("Uninstall/unins000.exe", true)]
    [InlineData("Save/unins000.exe", true)]
    [InlineData("Age of Wonders.ico", false)]
    [InlineData("goggame-1207658883.ico", false)]
    [InlineData("AoW.exe", false)]
    [InlineData("unins.exe", false)]
    [InlineData("unins000", false)]
    [InlineData("unins12a.exe", false)]
    [InlineData("uninstaller.exe", false)]
    [InlineData("Images/1.ico", false)]
    [InlineData("Images/support.ico", false)]
    [InlineData("Notes.url.txt", false)]
    [InlineData("١.ico", false)]
    [InlineData("¹.ico", false)]
    [InlineData("unins٠٠٠.exe", false)]
    [InlineData("unins¹².exe", false)]
    public void InstallTimeKindsStayOutOfAnExtractedInstall(string name, bool installTime)
        => Assert.Equal(expected: installTime, actual: IsInstallTime(name));

    [Theory]
    [InlineData("Launcher.exe", true)]
    [InlineData("AoWCompat.exe", true)]
    [InlineData("QuickStart.pdf", true)]
    [InlineData("regs.cmd", true)]
    [InlineData("Microsoft.VC80.CRT/Microsoft.VC80.CRT.manifest", true)]
    [InlineData("Microsoft.VC80.CRT/msvcr80.dll", true)]
    [InlineData("goggame-1207658883.hashdb", true)]
    [InlineData("goggame-1207658883.ico", true)]
    [InlineData("goggame-1207658883.info", true)]
    [InlineData("goggame-1207658883.script", true)]
    [InlineData("launcher.exe", true)]
    [InlineData("aowcompat.exe", true)]
    [InlineData("quickstart.pdf", true)]
    [InlineData("REGS.CMD", true)]
    [InlineData("microsoft.vc80.crt/msvcr80.dll", true)]
    [InlineData("GOGGAME-1207658883.INFO", true)]
    [InlineData("AoW.exe", false)]
    [InlineData("Age of Wonders.ico", false)]
    [InlineData("Readme.txt", false)]
    [InlineData("Start.wav", false)]
    [InlineData("startbtn.WAV", false)]
    [InlineData("goggame-galaxyFileList.ini", false)]
    [InlineData("goggame-1207658883", false)]
    [InlineData("goggame.ico", false)]
    [InlineData("Images/Launcher.exe", false)]
    [InlineData("Images/QuickStart.pdf", false)]
    [InlineData("Images/regs.cmd", false)]
    [InlineData("Images/goggame-1.ico", false)]
    public void StorePackageKindsStayOutOfTheManifest(string name, bool storePackage)
        => Assert.Equal(expected: storePackage, actual: IsStorePackage(name));

    private static string ReadFixture()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gog-v136-file-list.ini");
        byte[] bytes = File.ReadAllBytes(path);
        Assert.Equal(expected: FixtureSha256, actual: Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// Game files from the GOG installer file list.
    /// The hash, the directory entries, the redistributable and install-time files stay out.
    /// </summary>
    private static List<string> GameFiles(string ini)
    {
        List<string> names = [];
        foreach (string rawLine in ini.Split('\n'))
        {
            string line = rawLine.Trim();
            int separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0 || line.StartsWith('['))
            {
                continue;
            }

            string key = line[..separatorIndex];
            if (key is "files_counter" or "dirs_counter" || key.Length < 2 || key[0] != 'F' || !key[1..].All(char.IsAsciiDigit))
            {
                continue;
            }

            string name = line[(separatorIndex + 1)..].Replace('\\', '/');
            if (IsHash(name) || IsDirectoryEntry(name) || name == "__redist/ISI/scriptinterpreter.exe" || IsInstallTime(name))
            {
                continue;
            }

            names.Add(name);
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    /// <summary>
    /// An uninstaller file or a shortcut, or a store or support icon at the install root.
    /// Inno Setup names the uninstaller <c>unins</c>, ASCII digits and a dot, in the install
    /// root or in a subfolder it picks.
    /// A shortcut ends in <c>.lnk</c> or <c>.url</c>.
    /// A store or support icon is <c>gog.ico</c>, <c>support.ico</c>, or an icon at the install
    /// root whose stem is only ASCII digits. These icon stems are observed names of the GOG
    /// reference install.
    /// A game icon stays.
    /// </summary>
    private static bool IsInstallTime(string name)
    {
        string fileName = name.Contains('/') ? name[(name.LastIndexOf('/') + 1)..] : name;
        int dotIndex = fileName.LastIndexOf('.');
        if (dotIndex <= 0 || dotIndex == fileName.Length - 1)
        {
            return false;
        }

        string stem = fileName[..dotIndex];
        string suffix = fileName[(dotIndex + 1)..];
        bool isUninstaller = stem.StartsWith("unins", comparisonType: StringComparison.OrdinalIgnoreCase)
            && stem.Length > "unins".Length
            && stem["unins".Length..].All(char.IsAsciiDigit);
        bool isShortcut = suffix.Equals("lnk", comparisonType: StringComparison.OrdinalIgnoreCase)
            || suffix.Equals("url", comparisonType: StringComparison.OrdinalIgnoreCase);
        bool isStoreIcon = suffix.Equals("ico", comparisonType: StringComparison.OrdinalIgnoreCase)
            && !name.Contains('/')
            && (stem.Equals("gog", comparisonType: StringComparison.OrdinalIgnoreCase)
                || stem.Equals("support", comparisonType: StringComparison.OrdinalIgnoreCase)
                || stem.All(char.IsAsciiDigit));
        return isShortcut || isUninstaller || isStoreIcon;
    }

    /// <summary>
    /// A file of the GOG store package. The recovery project's binary inventory names
    /// Launcher.exe, AoWCompat.exe and the Microsoft.VC80.CRT folder as the binaries GOG added.
    /// The goggame-&lt;id&gt;.* files are GOG's store metadata, regs.cmd is GOG's registry script
    /// (REG ADD /reg:32), and QuickStart.pdf is GOG's 2010 PDFCreator guide. No port load opens
    /// any of them.
    /// </summary>
    private static bool IsStorePackage(string name)
    {
        if (name.Equals("Launcher.exe", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.Equals("AoWCompat.exe", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.Equals("QuickStart.pdf", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.Equals("regs.cmd", comparisonType: StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("Microsoft.VC80.CRT/", comparisonType: StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        const string metadataPrefix = "goggame-";
        if (!name.StartsWith(metadataPrefix, comparisonType: StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string rest = name[metadataPrefix.Length..];
        int dotIndex = rest.IndexOf('.');
        return dotIndex > 0
            && !rest.Contains('/')
            && rest[..dotIndex].All(char.IsAsciiDigit)
            && !rest[(dotIndex + 1)..].Contains('.');
    }

    private static bool IsHash(string name)
        => name.Length == 32 && name.All(Uri.IsHexDigit);

    private static bool IsDirectoryEntry(string name)
        => !name.Contains('/') && !name.Contains('.');

    private static void WriteEmpty(string root, string relative)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes: []);
    }
}
