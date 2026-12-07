namespace Aow.AppIcon;

/// <summary>
/// The id Finder, the Dock, X11 and Wayland use to match OpenAoW to its icon.
/// The macOS bundle identifier, the Linux desktop file name and <c>SDL_APP_ID</c> are this value.
/// </summary>
internal static class ApplicationIdentity
{
    public const string Id = "io.github.int19h.OpenAoW";

    public const string Name = "OpenAoW";

    public const string ExecutableName = "Aow";

    public const string MacIconFile = "OpenAoW.icns";

    /// <summary>The name <c>CFBundleIconFile</c> stores. Finder appends <c>.icns</c>.</summary>
    public const string MacIconName = "OpenAoW";

    /// <summary>.NET 11 runs on macOS 15 and newer.</summary>
    public const string MinimumMacOsVersion = "15.0";

    public const int WindowIconEdge = 256;

    /// <summary>Hicolor sizes, which include every size the macOS icon container uses.</summary>
    public static IReadOnlyList<int> IconEdges { get; } = [16, 22, 24, 32, 48, 64, 128, 256, 512, 1_024];

    /// <summary>
    /// <see cref="VersionText"/> is <c>CFBundleVersion</c> and the SDL version.
    /// <see cref="ShortVersionText"/> is <c>CFBundleShortVersionString</c>, three integers.
    /// A pre-release suffix is rejected, because it is not a numeric version.
    /// </summary>
    public static string BundleVersion(string version) => ParsedVersion(version, shortForm: false);

    public static string ShortBundleVersion(string version) => ParsedVersion(version, shortForm: true);

    public static string VersionText(Version? version)
    {
        Version resolved = version ?? new Version(1, minor: 0, build: 0);
        int build = resolved.Build < 0 ? 0 : resolved.Build;
        return resolved.Revision > 0
            ? resolved.ToString()
            : $"{resolved.Major}.{resolved.Minor}.{build}";
    }

    /// <summary>Major, minor and build. A revision is omitted.</summary>
    public static string ShortVersionText(Version? version)
    {
        Version resolved = version ?? new Version(1, minor: 0, build: 0);
        int build = resolved.Build < 0 ? 0 : resolved.Build;
        return $"{resolved.Major}.{resolved.Minor}.{build}";
    }

    private static string ParsedVersion(string version, bool shortForm)
    {
        Version? parsed = string.IsNullOrWhiteSpace(version)
            ? null
            : Version.TryParse(version, result: out Version? read)
                ? read
                : throw new ArgumentException($"The version {version} is not a numeric version.", paramName: nameof(version));
        return shortForm ? ShortVersionText(parsed) : VersionText(parsed);
    }
}
