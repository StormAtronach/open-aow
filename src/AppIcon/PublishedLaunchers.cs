using System.Diagnostics;
using System.Text;

namespace Aow.AppIcon;

/// <summary>
/// The macOS application bundle and the Linux desktop entry written after publish.
/// </summary>
internal static class PublishedLaunchers
{
    public static void Integrate(string publishDirectory, string runtimeIdentifier, string iconDirectory, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publishDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(iconDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (runtimeIdentifier.StartsWith("osx", comparisonType: StringComparison.Ordinal))
        {
            WriteMacBundle(
                publishDirectory,
                iconDirectory,
                shortVersion: ApplicationIdentity.ShortBundleVersion(version),
                bundleVersion: ApplicationIdentity.BundleVersion(version));
        }
        else if (runtimeIdentifier.StartsWith("linux", comparisonType: StringComparison.Ordinal))
        {
            WriteLinux(publishDirectory, iconDirectory);
        }
        else
        {
            throw new ArgumentException($"Runtime {runtimeIdentifier} has no launcher integration.", paramName: nameof(runtimeIdentifier));
        }
    }

    public static string InfoPlist(string shortVersion, string bundleVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleVersion);
        string icon = Xml(ApplicationIdentity.MacIconName);
        string executable = Xml(ApplicationIdentity.ExecutableName);
        string name = Xml(ApplicationIdentity.Name);
        string identifier = Xml(ApplicationIdentity.Id);
        string shortText = Xml(shortVersion);
        string bundleText = Xml(bundleVersion);
        return string.Join('\n', values:
        [
            """<?xml version="1.0" encoding="UTF-8"?>""",
            """<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">""",
            """<plist version="1.0">""",
            "<dict>",
            Key("CFBundleName"),
            Text(name),
            Key("CFBundleDisplayName"),
            Text(name),
            Key("CFBundleIdentifier"),
            Text(identifier),
            Key("CFBundleShortVersionString"),
            Text(shortText),
            Key("CFBundleVersion"),
            Text(bundleText),
            Key("CFBundleExecutable"),
            Text(executable),
            Key("CFBundleIconFile"),
            Text(icon),
            Key("CFBundlePackageType"),
            Text("APPL"),
            Key("CFBundleInfoDictionaryVersion"),
            Text("6.0"),
            Key("LSMinimumSystemVersion"),
            Text(Xml(ApplicationIdentity.MinimumMacOsVersion)),
            Key("NSHighResolutionCapable"),
            "<true/>",
            "</dict>",
            "</plist>",
            "",
        ]);
    }

    public static string DesktopEntry()
        => string.Join('\n', values:
        [
            "[Desktop Entry]",
            "Type=Application",
            $"Name={ApplicationIdentity.Name}",
            "Comment=A source port of Age of Wonders",
            $"Exec={ApplicationIdentity.ExecutableName}",
            $"Icon={ApplicationIdentity.Id}",
            $"StartupWMClass={ApplicationIdentity.Id}",
            "Categories=Game;",
            "Terminal=false",
            "",
        ]);

    public static string LinuxInstallCommands()
        => string.Join('\n', values:
        [
            $$"""
            data="${XDG_DATA_HOME:-$HOME/.local/share}"
            install -d "$data/applications" "$data/icons"
            exec_path="$(pwd)/{{ApplicationIdentity.ExecutableName}}"
            escaped=$(printf '%s' "$exec_path" | sed 's/[\\"$`]/\\&/g')
            dest="$data/applications/{{ApplicationIdentity.Id}}.desktop"
            : > "$dest"
            while IFS= read -r line
            do
              if [ "$line" = "Exec={{ApplicationIdentity.ExecutableName}}" ]
              then
                printf 'Exec="%s"\n' "$escaped" >> "$dest"
              else
                printf '%s\n' "$line" >> "$dest"
              fi
            done < {{ApplicationIdentity.Id}}.desktop
            cp -a icons/hicolor/. "$data/icons/hicolor/"
            if command -v update-desktop-database >/dev/null 2>&1
            then
              update-desktop-database "$data/applications"
            fi
            """,
        ]);

    public static string LinuxInstallNote()
        => string.Join('\n', values:
        [
            "Linux launcher files for OpenAoW",
            "",
            $"{ApplicationIdentity.Id}.desktop is the desktop entry. StartupWMClass and the icon",
            $"name are {ApplicationIdentity.Id}, the same id the game passes to SDL as SDL_APP_ID.",
            "",
            "icons/hicolor holds the icon at the usual sizes.",
            "",
            "Install for the current user from this directory. The commands use XDG_DATA_HOME",
            "when it is set, and .local/share under the home directory when it is not.",
            "A path with a space or an ampersand stays one argument.",
            "",
            LinuxInstallCommands(),
            "",
            $"Exec then points at the {ApplicationIdentity.ExecutableName} binary in this directory. After a move of",
            "the directory, run the commands again from the new place. The last command refreshes",
            "the application menu when desktop-file-utils is installed.",
            "",
        ]);

    private static void WriteMacBundle(string publishDirectory, string iconDirectory, string shortVersion, string bundleVersion)
    {
        RequireIconSet(iconDirectory);
        RequireExecutable(publishDirectory);
        string bundle = Path.Combine(publishDirectory, $"{ApplicationIdentity.Name}.app");
        RefuseLink(bundle);
        string publishFull = Path.GetFullPath(publishDirectory);
        string outside = Path.GetDirectoryName(publishFull)
            ?? throw new IOException($"The publish directory {publishDirectory} has no parent.");

        // Beside the publish directory, so the copy does not walk into its own staging folder.
        string staging = Path.Combine(outside, ".openaow-bundle-" + Guid.NewGuid().ToString("N"));
        try
        {
            string macOs = Path.Combine(staging, "Contents", "MacOS");
            string resources = Path.Combine(staging, "Contents", "Resources");
            _ = Directory.CreateDirectory(macOs);
            _ = Directory.CreateDirectory(resources);
            CopyTree(publishDirectory, destination: macOs);
            File.WriteAllBytes(Path.Combine(resources, ApplicationIdentity.MacIconFile), bytes: AppleIcon.FromDirectory(iconDirectory));
            File.WriteAllText(
                Path.Combine(staging, "Contents", "Info.plist"),
                contents: InfoPlist(shortVersion, bundleVersion: bundleVersion),
                encoding: s_utf8);
            VerifyMac(staging, shortVersion, bundleVersion: bundleVersion);
            SwapBundle(staging, bundle);
        }
        finally
        {
            DeleteTree(staging);
        }
    }

    private static void WriteLinux(string publishDirectory, string iconDirectory)
    {
        RequireIconSet(iconDirectory);
        RequireExecutable(publishDirectory);
        File.WriteAllText(Path.Combine(publishDirectory, $"{ApplicationIdentity.Id}.desktop"), contents: DesktopEntry(), encoding: s_utf8);
        File.WriteAllText(Path.Combine(publishDirectory, "README-linux.txt"), contents: LinuxInstallNote(), encoding: s_utf8);
        foreach (int edge in ApplicationIdentity.IconEdges)
        {
            string source = Path.Combine(iconDirectory, $"{edge}.png");
            string destination = Path.Combine(publishDirectory, "icons", "hicolor", $"{edge}x{edge}", "apps");
            _ = Directory.CreateDirectory(destination);
            File.Copy(source, destFileName: Path.Combine(destination, $"{ApplicationIdentity.Id}.png"), overwrite: true);
        }

        VerifyLinux(publishDirectory);
    }

    private static void VerifyMac(string bundle, string shortVersion, string bundleVersion)
    {
        string plistPath = Path.Combine(bundle, "Contents", "Info.plist");
        string plist = File.ReadAllText(plistPath);
        if (plist != InfoPlist(shortVersion, bundleVersion: bundleVersion))
        {
            throw new InvalidDataException("The macOS Info.plist does not match the bundle text.");
        }

        string executable = Path.Combine(bundle, "Contents", "MacOS", ApplicationIdentity.ExecutableName);
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException("The macOS bundle is missing the game executable.", fileName: executable);
        }

        byte[] icns = File.ReadAllBytes(Path.Combine(bundle, "Contents", "Resources", ApplicationIdentity.MacIconFile));
        IReadOnlyList<AppleIconElement> elements = AppleIcon.Read(icns);
        (string Code, int Edge)[] expected = [("icp4", 16), ("ic08", 256), ("ic10", 1_024)];
        foreach ((string code, int edge) in expected)
        {
            if (!elements.Any(element => element.Code == code && element.Edge == edge))
            {
                throw new InvalidDataException($"The macOS icon is missing {code} at {edge} pixels.");
            }
        }
    }

    private static void VerifyLinux(string publishDirectory)
    {
        string desktopPath = Path.Combine(publishDirectory, $"{ApplicationIdentity.Id}.desktop");
        if (File.ReadAllText(desktopPath) != DesktopEntry())
        {
            throw new InvalidDataException("The Linux desktop entry does not match the launcher text.");
        }

        if (File.ReadAllText(Path.Combine(publishDirectory, "README-linux.txt")) != LinuxInstallNote())
        {
            throw new InvalidDataException("The Linux install note does not match the launcher text.");
        }

        foreach (int edge in ApplicationIdentity.IconEdges)
        {
            string icon = Path.Combine(publishDirectory, "icons", "hicolor", $"{edge}x{edge}", "apps", $"{ApplicationIdentity.Id}.png");
            if (!File.Exists(icon))
            {
                throw new FileNotFoundException($"The Linux icon set is missing the {edge} pixel icon.", fileName: icon);
            }
        }
    }

    private static void RequireIconSet(string iconDirectory)
    {
        foreach (int edge in ApplicationIdentity.IconEdges)
        {
            string path = Path.Combine(iconDirectory, $"{edge}.png");
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"The icon set has no {edge}.png.", fileName: path);
            }

            PngImage.Header header = PngImage.ReadHeader(File.ReadAllBytes(path));
            if (header.Width != edge || header.Height != edge)
            {
                throw new InvalidDataException($"The {edge} pixel icon PNG is {header.Width} by {header.Height}.");
            }
        }
    }

    private static void RequireExecutable(string publishDirectory)
    {
        string executable = Path.Combine(publishDirectory, ApplicationIdentity.ExecutableName);
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException($"The publish directory has no {ApplicationIdentity.ExecutableName} executable.", fileName: executable);
        }
    }

    private static void SwapBundle(string staging, string bundle)
    {
        RefuseLink(bundle);
        // Beside the staging folder, outside the publish directory. CopyTree also skips a leftover
        // whose name starts with .openaow-bundle-.
        string outside = Path.GetDirectoryName(Path.GetFullPath(staging))
            ?? throw new IOException($"The staging path {staging} has no parent.");
        string backup = Path.Combine(outside, ".openaow-bundle-previous-" + Guid.NewGuid().ToString("N"));
        bool moved = false;
        if (Directory.Exists(bundle))
        {
            Directory.Move(bundle, destDirName: backup);
            moved = true;
        }

        try
        {
            Directory.Move(staging, destDirName: bundle);
            SignMacBundle(bundle);
            if (moved)
            {
                DeleteTree(backup);
            }
        }
        catch
        {
            if (Directory.Exists(bundle))
            {
                DeleteTree(bundle);
            }

            if (moved && Directory.Exists(backup) && !Directory.Exists(bundle))
            {
                Directory.Move(backup, destDirName: bundle);
            }

            throw;
        }
    }

    private static void SignMacBundle(string bundle)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        using Process process = new();
        process.StartInfo.FileName = "codesign";
        process.StartInfo.ArgumentList.Add("--force");
        process.StartInfo.ArgumentList.Add("--deep");
        process.StartInfo.ArgumentList.Add("--sign");
        process.StartInfo.ArgumentList.Add("-");
        process.StartInfo.ArgumentList.Add(bundle);
        process.StartInfo.RedirectStandardError = true;
        process.StartInfo.UseShellExecute = false;
        if (!process.Start())
        {
            throw new InvalidOperationException("codesign did not start.");
        }

        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"codesign failed: {error}");
        }
    }

    private static void RefuseLink(string path)
    {
        if (IsLink(path))
        {
            throw new IOException($"Refusing to replace the link {path}.");
        }
    }

    private static bool IsLink(string path)
        => new DirectoryInfo(path).LinkTarget is not null
            || new FileInfo(path).LinkTarget is not null
            || ((Directory.Exists(path) || File.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);

    private static void DeleteTree(string path)
    {
        if (IsLink(path))
        {
            throw new IOException($"Refusing to delete the link {path}.");
        }

        if (!Directory.Exists(path))
        {
            return;
        }

        Directory.Delete(path, recursive: true);
    }

    private static void CopyTree(string source, string destination)
    {
        _ = Directory.CreateDirectory(destination);
        foreach (string path in Directory.EnumerateFileSystemEntries(source))
        {
            string name = Path.GetFileName(path);
            if (name.Equals($"{ApplicationIdentity.Name}.app", comparisonType: StringComparison.Ordinal)
                || name.StartsWith(".openaow-bundle-", comparisonType: StringComparison.Ordinal))
            {
                continue;
            }

            string target = Path.Combine(destination, name);
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                CopyLink(path, destination: target);
            }
            else if ((attributes & FileAttributes.Directory) != 0)
            {
                CopyTree(path, destination: target);
            }
            else
            {
                File.Copy(path, destFileName: target, overwrite: true);
            }
        }
    }

    private static void CopyLink(string source, string destination)
    {
        string linked = new FileInfo(source).LinkTarget ?? new DirectoryInfo(source).LinkTarget
            ?? throw new IOException($"The link {source} has no target.");
        bool directory = (File.GetAttributes(source) & FileAttributes.Directory) != 0;
        try
        {
            _ = directory
                ? Directory.CreateSymbolicLink(destination, pathToTarget: linked)
                : File.CreateSymbolicLink(destination, pathToTarget: linked);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            CopyLinkTarget(source, destination: destination);
        }
    }

    private static void CopyLinkTarget(string source, string destination)
    {
        FileSystemInfo resolved = File.ResolveLinkTarget(source, returnFinalTarget: true)
            ?? throw new IOException($"The link {source} has no target.");
        if ((resolved.Attributes & FileAttributes.Directory) != 0)
        {
            CopyTree(resolved.FullName, destination: destination);
        }
        else
        {
            File.Copy(resolved.FullName, destFileName: destination, overwrite: true);
        }
    }

    private static string Key(string name) => $"<key>{name}</key>";

    private static string Text(string value) => $"<string>{value}</string>";

    private static string Xml(string text)
        => text.Replace("&", newValue: "&amp;", comparisonType: StringComparison.Ordinal)
            .Replace("<", newValue: "&lt;", comparisonType: StringComparison.Ordinal)
            .Replace(">", newValue: "&gt;", comparisonType: StringComparison.Ordinal);

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false);
}
