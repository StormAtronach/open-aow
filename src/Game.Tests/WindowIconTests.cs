using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Aow.AppIcon;
using Aow.Platform;
using SDL;
using static SDL.SDL3;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 479. The platform assembly carries the OpenAoW window icon. One case builds
/// an SDL surface from that icon without a window.
/// </summary>
[Collection("SDL window")]
public sealed class WindowIconTests
{
    [Fact]
    public void PlatformEmbedsTheWindowIconPng()
    {
        using Stream stream = typeof(SdlDisplayHost).Assembly.GetManifestResourceStream(WindowIcon.ResourceName)
            ?? throw new InvalidOperationException($"The build did not embed {WindowIcon.ResourceName}.");
        Assert.True(stream.Length > 24);
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        IconBitmap bitmap = PngImage.Decode(copy.GetBuffer().AsSpan(0, length: (int)copy.Length));
        Assert.Equal(ApplicationIdentity.WindowIconEdge, bitmap.Width);
        Assert.Equal(ApplicationIdentity.WindowIconEdge, bitmap.Height);
        Assert.Equal(bitmap.Width * bitmap.Height * 4, bitmap.Rgba.Length);
        Assert.True(HasVisiblePixel(bitmap));
    }

    [Fact]
    public unsafe void SurfaceUsesTheIconPixelsWithoutAWindow()
    {
        IconBitmap bitmap = WindowIcon.Load();
        ReadOnlySpan<byte> rgba = bitmap.Rgba.Span;
        int pixel = -1;
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            if (rgba[i] != rgba[i + 2] && rgba[i + 3] != 0)
            {
                pixel = i / 4;
                break;
            }
        }

        Assert.True(pixel >= 0);
        int x = pixel % bitmap.Width;
        int y = pixel / bitmap.Width;
        using IconSurface icon = IconSurface.Create();
        SDL_Surface* surface = icon.Surface;
        Assert.True(surface is not null);
        Assert.Equal(bitmap.Width, surface->w);
        Assert.Equal(bitmap.Height, surface->h);
        Assert.Equal(SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, surface->format);
        byte red, green, blue, alpha;
        Assert.True(SDL_ReadSurfacePixel(surface, x: x, y: y, r: &red, g: &green, b: &blue, a: &alpha));
        int sample = pixel * 4;
        Assert.Equal(rgba[sample], red);
        Assert.Equal(rgba[sample + 1], green);
        Assert.Equal(rgba[sample + 2], blue);
        Assert.Equal(rgba[sample + 3], alpha);
    }

    [SdlWindowFact]
    public unsafe void HiddenWindowReportsTheAppIdWhenTheIconIsDeclined()
    {
        if (SdlWindowTestHost.Dispatch(typeof(WindowIconTests), methodName: nameof(HiddenWindowReportsTheAppIdWhenTheIconIsDeclined), output: null))
        {
            return;
        }

        SdlDisplayHost.IconAcceptedForTests = false;
        try
        {
            using SdlDisplayHost host = new("OpenAoW icon", hidden: true);
            Assert.False(host.IsClosed);
            Assert.Equal(ApplicationIdentity.Id, SDL_GetAppMetadataProperty("SDL.app.metadata.identifier"));
            int count;
            SDL_Window** windows = SDL_GetWindows(&count);
            try
            {
                Assert.Equal(1, count);
                Assert.True(windows[0] is not null);
            }
            finally
            {
                SDL_free(windows);
            }
        }
        finally
        {
            SdlDisplayHost.IconAcceptedForTests = null;
        }
    }

    [SdlWindowFact]
    public void HiddenWindowStartsWhenTheIconFailsToDecode()
    {
        if (SdlWindowTestHost.Dispatch(typeof(WindowIconTests), methodName: nameof(HiddenWindowStartsWhenTheIconFailsToDecode), output: null))
        {
            return;
        }

        SdlDisplayHost.FailIconLoadForTests = true;
        try
        {
            using SdlDisplayHost host = new("OpenAoW icon", hidden: true);
            Assert.False(host.IsClosed);
        }
        finally
        {
            SdlDisplayHost.FailIconLoadForTests = false;
        }
    }

    private static bool HasVisiblePixel(IconBitmap bitmap)
    {
        ReadOnlySpan<byte> rgba = bitmap.Rgba.Span;
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] != 0)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// Issue 479. PNG filter reconstruction, the macOS icon container and the Linux desktop entry.
/// </summary>
public sealed class AppIconPackagingTests
{
    private static readonly byte[] s_pixels =
    [
        1, 2, 3, 4, 5, 6, 7, 8,
        9, 10, 11, 12, 13, 14, 15, 16,
    ];

    [Fact]
    public void PngFiltersReconstructKnownRows()
    {
        Expect(
        [
            0, 1, 2, 3, 4, 5, 6, 7, 8,
            0, 9, 10, 11, 12, 13, 14, 15, 16,
        ]);
        Expect(
        [
            1, 1, 2, 3, 4, 4, 4, 4, 4,
            1, 9, 10, 11, 12, 4, 4, 4, 4,
        ]);
        Expect(
        [
            2, 1, 2, 3, 4, 5, 6, 7, 8,
            2, 8, 8, 8, 8, 8, 8, 8, 8,
        ]);
        Expect(
        [
            3, 1, 2, 3, 4, 5, 5, 6, 6,
            3, 9, 9, 10, 10, 6, 6, 6, 6,
        ]);
        Expect(
        [
            4, 1, 2, 3, 4, 4, 4, 4, 4,
            4, 8, 8, 8, 8, 4, 4, 4, 4,
        ]);
        byte[] split = Pack(width: 2, height: 2, scanlines: [0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 9, 10, 11, 12, 13, 14, 15, 16], interlace: 0, split: true, badCrc: false, trailing: false, endPayload: false, extraCritical: false);
        Assert.Equal(2, CountChunk(split, type: "IDAT"));
        Assert.Equal(s_pixels, PngImage.Decode(split).Rgba.ToArray());
    }

    [Fact]
    public void PngRejectsDamagedIconFiles()
    {
        byte[] scanlines = [0, 1, 2, 3, 4, 5, 6, 7, 8, 0, 9, 10, 11, 12, 13, 14, 15, 16];
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 2, scanlines: scanlines, interlace: 0, split: false, badCrc: true, trailing: false, endPayload: false, extraCritical: false)));
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 2, scanlines: scanlines, interlace: 1, split: false, badCrc: false, trailing: false, endPayload: false, extraCritical: false)));
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 2, scanlines: scanlines, interlace: 0, split: false, badCrc: false, trailing: true, endPayload: false, extraCritical: false)));
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 2, scanlines: scanlines, interlace: 0, split: false, badCrc: false, trailing: false, endPayload: true, extraCritical: false)));
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 2, scanlines: scanlines, interlace: 0, split: false, badCrc: false, trailing: false, endPayload: false, extraCritical: true)));
        _ = Assert.Throws<InvalidDataException>(() => PngImage.Decode(Pack(width: 2, height: 1, scanlines: [5, 1, 2, 3, 4, 5, 6, 7, 8], interlace: 0, split: false, badCrc: false, trailing: false, endPayload: false, extraCritical: false)));
        _ = Assert.Throws<InvalidDataException>(() => AppleIcon.Read("icns"u8));
    }

    [Fact]
    public void VersionTextUsesThreePartsUnlessTheRevisionIsSet()
    {
        Assert.Equal("1.0.0", ApplicationIdentity.VersionText(null));
        Assert.Equal("1.2.0", ApplicationIdentity.VersionText(new Version(1, minor: 2)));
        Assert.Equal("1.2.3", ApplicationIdentity.VersionText(new Version(1, minor: 2, build: 3)));
        Assert.Equal("1.2.3.4", ApplicationIdentity.VersionText(new Version(1, minor: 2, build: 3, revision: 4)));
        Assert.Equal("1.2.3", ApplicationIdentity.BundleVersion("1.2.3"));
        Assert.Equal("1.2.3.4", ApplicationIdentity.BundleVersion("1.2.3.4"));
        Assert.Equal("1.2.3", ApplicationIdentity.ShortBundleVersion("1.2.3"));
        Assert.Equal("1.2.3", ApplicationIdentity.ShortBundleVersion("1.2.3.4"));
        Assert.Equal("1.0.0", ApplicationIdentity.ShortVersionText(null));
        ArgumentException error = Assert.Throws<ArgumentException>(() => ApplicationIdentity.BundleVersion("1.2.3-beta"));
        Assert.Equal("version", error.ParamName);
        ArgumentException shortError = Assert.Throws<ArgumentException>(() => ApplicationIdentity.ShortBundleVersion("1.2.3-beta"));
        Assert.Equal("version", shortError.ParamName);
    }

    [Fact]
    public void WindowsRuntimeIsNotPackaged()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => PublishedLaunchers.Integrate(
            publishDirectory: "unused",
            runtimeIdentifier: "win-x64",
            iconDirectory: "unused",
            version: "1.0.0"));
        Assert.Equal("runtimeIdentifier", error.ParamName);
    }

    [Fact]
    public void MacBundleHasThePlistKeysAndAParsedIcns()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            File.WriteAllText(Path.Combine(publish, "note.txt"), contents: "note");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "osx-arm64", iconDirectory: icons, version: "1.2.3");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            string plist = File.ReadAllText(Path.Combine(bundle, "Contents", "Info.plist"));
            Assert.StartsWith("<?xml", plist);
            Assert.Contains("<key>CFBundleName</key>\n<string>OpenAoW</string>", plist);
            Assert.Contains("<key>CFBundleIdentifier</key>\n<string>io.github.int19h.OpenAoW</string>", plist);
            Assert.Contains("<key>CFBundleShortVersionString</key>\n<string>1.2.3</string>", plist);
            Assert.Contains("<key>CFBundleVersion</key>\n<string>1.2.3</string>", plist);
            Assert.Contains("<key>CFBundleExecutable</key>\n<string>Aow</string>", plist);
            Assert.Contains("<key>CFBundleIconFile</key>\n<string>OpenAoW</string>", plist);
            Assert.Contains("<key>LSMinimumSystemVersion</key>\n<string>15.0</string>", plist);
            Assert.Contains("<key>NSHighResolutionCapable</key>\n<true/>", plist);
            Assert.Equal("game", File.ReadAllText(Path.Combine(bundle, "Contents", "MacOS", "Aow")));
            Assert.Equal("note", File.ReadAllText(Path.Combine(bundle, "Contents", "MacOS", "note.txt")));
            byte[] icns = File.ReadAllBytes(Path.Combine(bundle, "Contents", "Resources", "OpenAoW.icns"));
            Assert.True(icns.AsSpan(0, length: 4).SequenceEqual("icns"u8));
            IReadOnlyList<AppleIconElement> elements = AppleIcon.Read(icns);
            (string Code, int Edge)[] expected =
            [
                ("icp4", 16),
                ("icp5", 32),
                ("ic11", 32),
                ("icp6", 64),
                ("ic12", 64),
                ("ic07", 128),
                ("ic08", 256),
                ("ic13", 256),
                ("ic09", 512),
                ("ic14", 512),
                ("ic10", 1_024),
            ];
            Assert.Equal(expected.Length, elements.Count);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i].Code, elements[i].Code);
                Assert.Equal(expected[i].Edge, elements[i].Edge);
                Assert.Equal(expected[i].Edge, PngImage.ReadHeader(elements[i].Png.Span).Width);
                Assert.Equal(expected[i].Edge, PngImage.ReadHeader(elements[i].Png.Span).Height);
            }
        });
    }

    [Fact]
    public void MacPlistKeepsARevisionOnTheBuildVersionOnly()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "osx-arm64", iconDirectory: icons, version: "1.2.3.4");
            string plist = File.ReadAllText(Path.Combine(publish, "OpenAoW.app", "Contents", "Info.plist"));
            Assert.Contains("<key>CFBundleShortVersionString</key>\n<string>1.2.3</string>", plist);
            Assert.Contains("<key>CFBundleVersion</key>\n<string>1.2.3.4</string>", plist);
        });
    }

    [Fact]
    public void LinuxPublishAcceptsAPrereleaseVersion()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "linux-x64", iconDirectory: icons, version: "1.2.3-beta");
            Assert.Contains($"StartupWMClass={ApplicationIdentity.Id}", File.ReadAllText(Path.Combine(publish, $"{ApplicationIdentity.Id}.desktop")));
        });
    }

    [Fact]
    public void LinuxDesktopEntryMatchesTheSdlAppId()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "linux-x64", iconDirectory: icons, version: "1.2.3");
            string desktop = File.ReadAllText(Path.Combine(publish, $"{ApplicationIdentity.Id}.desktop"));
            Assert.Contains($"StartupWMClass={ApplicationIdentity.Id}", desktop);
            Assert.Contains($"Icon={ApplicationIdentity.Id}", desktop);
            Assert.Contains("Exec=Aow", desktop);
            string note = File.ReadAllText(Path.Combine(publish, "README-linux.txt"));
            Assert.Contains(ApplicationIdentity.Id, note);
            Assert.Contains("SDL_APP_ID", note);
            foreach (int edge in ApplicationIdentity.IconEdges)
            {
                string source = Path.Combine(icons, $"{edge}.png");
                string copied = Path.Combine(publish, "icons", "hicolor", $"{edge}x{edge}", "apps", $"{ApplicationIdentity.Id}.png");
                Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(copied));
            }
        });
    }

    [Fact]
    public void MissingExecutableWritesNoBundle()
    {
        InPublish((publish, icons) =>
        {
            _ = Assert.Throws<FileNotFoundException>(() => PublishedLaunchers.Integrate(
                publishDirectory: publish,
                runtimeIdentifier: "osx-arm64",
                iconDirectory: icons,
                version: "1.0.0"));
            Assert.False(Directory.Exists(Path.Combine(publish, "OpenAoW.app")));
        });
    }

    [Fact]
    public void APrereleaseVersionIsRejectedBeforeTheBundleIsReplaced()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            _ = Directory.CreateDirectory(bundle);
            File.WriteAllText(Path.Combine(bundle, "marker.txt"), contents: "old");
            ArgumentException error = Assert.Throws<ArgumentException>(() => PublishedLaunchers.Integrate(
                publishDirectory: publish,
                runtimeIdentifier: "osx-arm64",
                iconDirectory: icons,
                version: "1.2.3-beta"));
            Assert.Equal("version", error.ParamName);
            Assert.Equal("old", File.ReadAllText(Path.Combine(bundle, "marker.txt")));
            Assert.False(File.Exists(Path.Combine(bundle, "Contents", "Info.plist")));
        });
    }

    [Fact]
    public void AMissingIconKeepsTheOldBundle()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            _ = Directory.CreateDirectory(bundle);
            File.WriteAllText(Path.Combine(bundle, "marker.txt"), contents: "old");
            File.Delete(Path.Combine(icons, "22.png"));
            _ = Assert.Throws<FileNotFoundException>(() => PublishedLaunchers.Integrate(
                publishDirectory: publish,
                runtimeIdentifier: "osx-arm64",
                iconDirectory: icons,
                version: "1.0.0"));
            Assert.Equal("old", File.ReadAllText(Path.Combine(bundle, "marker.txt")));
            Assert.False(File.Exists(Path.Combine(bundle, "Contents", "Info.plist")));
        });
    }

    [Fact]
    public void APublishLinkIsCopiedIntoTheBundle()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            File.WriteAllText(Path.Combine(publish, "payload.txt"), contents: "payload");
            _ = File.CreateSymbolicLink(Path.Combine(publish, "linked.txt"), pathToTarget: "payload.txt");
            PublishedLaunchers.Integrate(
                publishDirectory: publish,
                runtimeIdentifier: "osx-arm64",
                iconDirectory: icons,
                version: "1.0.0");
            string copied = Path.Combine(publish, "OpenAoW.app", "Contents", "MacOS", "linked.txt");
            FileInfo info = new(copied);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                Assert.Equal("payload.txt", info.LinkTarget);
            }
            else
            {
                Assert.Equal("payload", File.ReadAllText(copied));
            }
        });
    }

    [Fact]
    public void ADanglingBundleLinkIsRefused()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            _ = File.CreateSymbolicLink(bundle, pathToTarget: Path.Combine(publish, "absent-target"));
            try
            {
                IOException error = Assert.Throws<IOException>(() => PublishedLaunchers.Integrate(
                    publishDirectory: publish,
                    runtimeIdentifier: "osx-arm64",
                    iconDirectory: icons,
                    version: "1.0.0"));
                Assert.Contains("Refusing to replace the link", error.Message, comparisonType: StringComparison.Ordinal);
                Assert.Equal(Path.Combine(publish, "absent-target"), new DirectoryInfo(bundle).LinkTarget);
            }
            finally
            {
                File.Delete(bundle);
            }
        });
    }

    [SkippableFact]
    public void ADanglingDirectoryLinkAtTheBundlePathIsRefused()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            string missing = Path.Combine(publish, "missing-bundle-target");
            bool created = DirectoryLinks.TryCreate(bundle, target: missing);
            try
            {
                Skip.If(!created, reason: DirectoryLinks.SkipReason);
                IOException error = Assert.Throws<IOException>(() => PublishedLaunchers.Integrate(
                    publishDirectory: publish,
                    runtimeIdentifier: "osx-arm64",
                    iconDirectory: icons,
                    version: "1.0.0"));
                Assert.Equal($"Refusing to replace the link {bundle}.", error.Message);
                Assert.True(DirectoryLinks.IsLink(bundle));
                Assert.False(Directory.Exists(missing));
                Assert.False(File.Exists(missing));
                Assert.False(File.Exists(Path.Combine(bundle, "Contents", "Info.plist")));
            }
            finally
            {
                Assert.True(DirectoryLinks.Remove(bundle));
            }
        });
    }

    [SkippableFact]
    public void ALinkInsideTheOldBundleIsRemovedAndItsTargetStays()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string root = Path.GetDirectoryName(publish) ?? throw new DirectoryNotFoundException(publish);
            string kept = Path.Combine(root, "kept-target");
            _ = Directory.CreateDirectory(kept);
            File.WriteAllText(Path.Combine(kept, "marker.txt"), contents: "kept");
            string bundle = Path.Combine(publish, "OpenAoW.app");
            _ = Directory.CreateDirectory(bundle);
            File.WriteAllText(Path.Combine(bundle, "old.txt"), contents: "old");
            string interior = Path.Combine(bundle, "nested");
            bool created = DirectoryLinks.TryCreate(interior, target: kept);
            try
            {
                Skip.If(!created, reason: DirectoryLinks.SkipReason);
                PublishedLaunchers.Integrate(
                    publishDirectory: publish,
                    runtimeIdentifier: "osx-arm64",
                    iconDirectory: icons,
                    version: "1.0.0");
                Assert.Equal("kept", File.ReadAllText(Path.Combine(kept, "marker.txt")));
                Assert.True(Directory.Exists(kept));
                Assert.False(DirectoryLinks.IsLink(kept));
                Assert.False(File.Exists(Path.Combine(kept, "Contents", "Info.plist")));
                Assert.False(DirectoryLinks.IsLink(interior));
                Assert.False(DirectoryLinks.IsLink(bundle));
                Assert.True(File.Exists(Path.Combine(bundle, "Contents", "Info.plist")));
                Assert.False(File.Exists(Path.Combine(bundle, "old.txt")));
            }
            finally
            {
                Assert.True(DirectoryLinks.Remove(interior));
            }
        });
    }

    [Fact]
    public void ALeftoverBundleBackupStaysOutOfTheNewBundle()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            string leftover = Path.Combine(publish, ".openaow-bundle-previous-stale");
            _ = Directory.CreateDirectory(leftover);
            File.WriteAllText(Path.Combine(leftover, "stale.txt"), contents: "stale");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "osx-arm64", iconDirectory: icons, version: "1.0.0");
            string macOs = Path.Combine(publish, "OpenAoW.app", "Contents", "MacOS");
            Assert.False(Directory.Exists(Path.Combine(macOs, ".openaow-bundle-previous-stale")));
            Assert.False(File.Exists(Path.Combine(macOs, "stale.txt")));
            Assert.Equal("stale", File.ReadAllText(Path.Combine(leftover, "stale.txt")));
            string parent = Path.GetDirectoryName(publish) ?? throw new DirectoryNotFoundException(publish);
            Assert.DoesNotContain(
                Directory.EnumerateDirectories(parent),
                path => Path.GetFileName(path).StartsWith(".openaow-bundle-", comparisonType: StringComparison.Ordinal));
        });
    }

    [Fact]
    public void LinuxInstallCommandsMatchTheReadme()
    {
        string commands = PublishedLaunchers.LinuxInstallCommands();
        Assert.Contains(commands, PublishedLaunchers.LinuxInstallNote());
        string readme = File.ReadAllText(Path.Combine(RepositoryRoot(), "README.md"));
        Assert.Contains(commands, readme);
        Assert.Contains("Exec=\"%s\"", commands);
        Assert.StartsWith("data=\"${XDG_DATA_HOME:-", commands);
    }

    [Fact]
    public void IconProjectsDoNotSpellOutputFolders()
    {
        string root = RepositoryRoot();
        string platform = File.ReadAllText(Path.Combine(root, "src", "Platform", "Aow.Platform.csproj"));
        string game = File.ReadAllText(Path.Combine(root, "src", "Aow", "Aow.csproj"));
        string targets = File.ReadAllText(Path.Combine(root, "src", "IconTool", "AowIcons.targets"));
        string[] sources = [platform, game, targets];
        foreach (string source in sources)
        {
            Assert.DoesNotContain("IconTool/bin", source);
            Assert.DoesNotContain("IconTool\\bin", source);
            Assert.DoesNotContain("obj/aow-icon", source);
            Assert.DoesNotContain("obj\\aow-icon", source);
        }

        Assert.Contains("AowIcons.targets", platform);
        Assert.Contains("AowIcons.targets", game);
    }

    private static string RepositoryRoot()
        => TestData.RepositoryRoot ?? throw new DirectoryNotFoundException(TestData.MissingRootMessage);

    private static void Expect(byte[] scanlines)
    {
        byte[] png = Pack(width: 2, height: 2, scanlines: scanlines, interlace: 0, split: false, badCrc: false, trailing: false, endPayload: false, extraCritical: false);
        Assert.Equal(s_pixels, PngImage.Decode(png).Rgba.ToArray());
    }

    private static void InPublish(Action<string, string> body)
    {
        string root = Path.Combine(Path.GetTempPath(), "openaow-icon-" + Guid.NewGuid().ToString("N"));
        string icons = Path.Combine(root, "icons");
        string publish = Path.Combine(root, "publish");
        _ = Directory.CreateDirectory(icons);
        _ = Directory.CreateDirectory(publish);
        try
        {
            foreach (int edge in ApplicationIdentity.IconEdges)
            {
                File.WriteAllBytes(Path.Combine(icons, $"{edge}.png"), bytes: Solid(edge));
            }

            body(publish, icons);
        }
        finally
        {
            if (Directory.Exists(root) && (File.GetAttributes(root) & FileAttributes.ReparsePoint) == 0)
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static byte[] Solid(int edge)
    {
        int stride = (edge * 4) + 1;
        return Pack(width: edge, height: edge, scanlines: new byte[edge * stride], interlace: 0, split: false, badCrc: false, trailing: false, endPayload: false, extraCritical: false);
    }

    private static byte[] Pack(int width, int height, byte[] scanlines, byte interlace, bool split, bool badCrc, bool trailing, bool endPayload, bool extraCritical)
    {
        byte[] compressed;
        using (MemoryStream buffer = new())
        {
            using (ZLibStream zlib = new(buffer, compressionLevel: CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(scanlines);
            }

            compressed = buffer.ToArray();
        }

        using MemoryStream png = new();
        png.Write(s_signature);
        Span<byte> header = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, value: width);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], value: height);
        header[8] = 8;
        header[9] = 6;
        header[12] = interlace;
        WriteChunk(png, type: "IHDR", data: header, badCrc: badCrc);
        if (extraCritical)
        {
            WriteChunk(png, type: "PLTE", data: [0, 0, 0], badCrc: false);
        }

        if (split && compressed.Length > 1)
        {
            int half = compressed.Length / 2;
            WriteChunk(png, type: "IDAT", data: compressed.AsSpan(0, length: half), badCrc: false);
            WriteChunk(png, type: "IDAT", data: compressed.AsSpan(half), badCrc: false);
        }
        else
        {
            WriteChunk(png, type: "IDAT", data: compressed, badCrc: false);
        }

        byte[] end = endPayload ? [1] : [];
        WriteChunk(png, type: "IEND", data: end, badCrc: false);
        if (trailing)
        {
            png.WriteByte(0);
        }

        return png.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data, bool badCrc)
    {
        Span<byte> lengthBytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(lengthBytes, value: data.Length);
        stream.Write(lengthBytes);
        byte[] typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);
        uint crc = Checksum(typeBytes, data);
        if (badCrc)
        {
            crc ^= 0xFFFF_FFFF;
        }

        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, value: crc);
        stream.Write(crcBytes);
    }

    private static uint Checksum(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFF_FFFF;
        crc = Advance(crc, data: type);
        crc = Advance(crc, data);
        return crc ^ 0xFFFF_FFFF;
    }

    private static uint Advance(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data)
        {
            uint index = (crc ^ value) & 0xFF;
            uint entry = index;
            for (int bit = 0; bit < 8; bit++)
            {
                entry = (entry & 0b0001) != 0 ? 0xEDB8_8320 ^ (entry >> 1) : entry >> 1;
            }

            crc = entry ^ (crc >> 8);
        }

        return crc;
    }

    private static int CountChunk(ReadOnlySpan<byte> png, string type)
    {
        ReadOnlySpan<byte> marker = Encoding.ASCII.GetBytes(type);
        int count = 0;
        for (int i = 0; i <= png.Length - marker.Length; i++)
        {
            if (png.Slice(i, length: marker.Length).SequenceEqual(marker))
            {
                count++;
            }
        }

        return count;
    }

    private static readonly byte[] s_signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
}
