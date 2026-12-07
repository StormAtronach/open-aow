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
    public void Platform_embeds_the_window_icon_png()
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
    public unsafe void Surface_uses_the_icon_pixels_without_a_window()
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

    [Fact]
    public unsafe void Hidden_window_reports_the_app_id_when_the_icon_is_declined()
    {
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

    [Fact]
    public void Hidden_window_starts_when_the_icon_fails_to_decode()
    {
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
    public void Png_filters_reconstruct_known_rows()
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
    public void Png_rejects_damaged_icon_files()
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
    public void Version_text_uses_three_parts_unless_the_revision_is_set()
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
    public void Windows_runtime_is_not_packaged()
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() => PublishedLaunchers.Integrate(
            publishDirectory: "unused",
            runtimeIdentifier: "win-x64",
            iconDirectory: "unused",
            version: "1.0.0"));
        Assert.Equal("runtimeIdentifier", error.ParamName);
    }

    [Fact]
    public void Mac_bundle_has_the_plist_keys_and_a_parsed_icns()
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
    public void Mac_plist_keeps_a_revision_on_the_build_version_only()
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
    public void Linux_publish_accepts_a_prerelease_version()
    {
        InPublish((publish, icons) =>
        {
            File.WriteAllText(Path.Combine(publish, ApplicationIdentity.ExecutableName), contents: "game");
            PublishedLaunchers.Integrate(publishDirectory: publish, runtimeIdentifier: "linux-x64", iconDirectory: icons, version: "1.2.3-beta");
            Assert.Contains($"StartupWMClass={ApplicationIdentity.Id}", File.ReadAllText(Path.Combine(publish, $"{ApplicationIdentity.Id}.desktop")));
        });
    }

    [Fact]
    public void Linux_desktop_entry_matches_the_sdl_app_id()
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
    public void Missing_executable_writes_no_bundle()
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
    public void A_prerelease_version_is_rejected_before_the_bundle_is_replaced()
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
    public void A_missing_icon_keeps_the_old_bundle()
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
    public void A_publish_link_is_copied_into_the_bundle()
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
    public void A_leftover_bundle_backup_stays_out_of_the_new_bundle()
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
    public void Linux_install_commands_match_the_readme()
    {
        string commands = PublishedLaunchers.LinuxInstallCommands();
        Assert.Contains(commands, PublishedLaunchers.LinuxInstallNote());
        string readme = File.ReadAllText(Path.Combine(RepositoryRoot(), "README.md"));
        Assert.Contains(commands, readme);
        Assert.Contains("Exec=\"%s\"", commands);
        Assert.StartsWith("data=\"${XDG_DATA_HOME:-", commands);
    }

    [Fact]
    public void Icon_projects_do_not_spell_output_folders()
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
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OpenAow.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("The repository root is not above the test host.");
    }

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
                entry = (entry & 1) != 0 ? 0xEDB8_8320 ^ (entry >> 1) : entry >> 1;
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
