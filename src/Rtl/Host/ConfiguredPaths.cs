namespace Aow.Rtl.Host;

/// <summary>
/// Resolves optional and required external directory paths from explicit options or environment variables.
/// </summary>
public static class ConfiguredPaths
{
    public const string GameRootVariable = "AOW_GAME_ROOT";
    public const string OracleRootVariable = "AOW_ORACLE_ROOT";
    public const string FrameFixturesVariable = "AOW_FRAME_FIXTURES";

    public const string MissingGameRootOptionMessage = $"Missing game root. Pass --game-root <dir> or set {GameRootVariable}.";
    public const string MissingFrameFixturesOptionMessage = $"Missing fixtures manifest. Pass --fixtures <path> or set {FrameFixturesVariable}.";
    public const string MissingGameRootEnvironmentMessage = $"{GameRootVariable} is not set. Set {GameRootVariable} to the game installation.";
    public const string MissingOracleRootEnvironmentMessage = $"{OracleRootVariable} is not set. Set {OracleRootVariable} to the oracle reference directory.";

    public static string? ConfiguredGameRoot => ConfiguredEnvironmentPath(GameRootVariable);

    public static string? ConfiguredFullGameRoot => ConfiguredGameRoot is { } root ? Path.GetFullPath(root) : null;

    public static string? ConfiguredOracleRoot => ConfiguredEnvironmentPath(OracleRootVariable);

    public static string? ConfiguredFrameFixtures => ConfiguredEnvironmentPath(FrameFixturesVariable);

    public static string AbsentGameContentMessage(string label, string location)
        => $"{label} are absent: {location}. Set {GameRootVariable} to the game installation.";

    /// <summary>
    /// Names the first shipped file or directory a clean install holds and this root lacks.
    /// Null when Release/Release.hss and Scenario/Custom are both present.
    /// </summary>
    public static string? MissingShippedContent(string root)
    {
        string release = Path.Combine(root, "Release", "Release.hss");
        string scenarios = Path.Combine(root, "Scenario", "Custom");
        return !File.Exists(release)
            ? $"Shipped file Release/Release.hss is absent: {release}. Set {GameRootVariable} to the game installation."
            : !Directory.Exists(scenarios)
                ? $"Shipped directory Scenario/Custom is absent: {scenarios}. Set {GameRootVariable} to the game installation."
                : null;
    }

    public static string RequireGameRoot(string? explicitRoot = null)
        => explicitRoot is { Length: > 0 }
            ? explicitRoot
            : ConfiguredGameRoot ?? throw new ArgumentException(MissingGameRootOptionMessage);

    public static string RequireFrameFixtures(string? explicitPath = null)
        => explicitPath is { Length: > 0 }
            ? explicitPath
            : ConfiguredFrameFixtures ?? throw new ArgumentException(MissingFrameFixturesOptionMessage);

    public static string RequireConfiguredGameRoot()
        => ConfiguredGameRoot ?? throw new InvalidOperationException(MissingGameRootEnvironmentMessage);

    public static string RequireConfiguredFullGameRoot()
        => ConfiguredFullGameRoot ?? throw new InvalidOperationException(MissingGameRootEnvironmentMessage);

    public static string RequireConfiguredOracleRoot()
        => ConfiguredOracleRoot ?? throw new InvalidOperationException(MissingOracleRootEnvironmentMessage);

    private static string? ConfiguredEnvironmentPath(string variableName)
        => Environment.GetEnvironmentVariable(variableName) is { Length: > 0 } value ? value : null;
}
