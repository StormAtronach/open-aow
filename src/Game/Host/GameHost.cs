using System.Diagnostics.CodeAnalysis;

namespace Aow.Game.Host;

public static class GameHost
{
    // The host sets it before the game starts. A test and a tool run without one.
    [AllowNull]
    public static IGameHost MainForm { get => field!; set; }

    public static IGameHost? MainFormOrNull => MainForm;

    public static int DeferredSetupAction { get; set; }
}
