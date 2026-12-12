namespace Aow.Platform;

/// <summary>The display mode named on the command line. Both flags together are a conflict.</summary>
public readonly record struct DisplayModeRequest(bool? Fullscreen, bool Conflict)
{
    public static DisplayModeRequest Read(string[] arguments)
    {
        bool fullscreen = arguments.Contains("--fullscreen");
        bool windowed = arguments.Contains("--windowed");
        return new(fullscreen ? true : windowed ? false : null, Conflict: fullscreen && windowed);
    }
}
