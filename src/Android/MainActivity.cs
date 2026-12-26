using Android.Content.PM;
using Android.Views;
using Org.Libsdl.App;

namespace Aow.Mobile;

/// <summary>The game. <see cref="ImportActivity"/> starts it when the game files are there. SDL calls
/// <see cref="Main"/> on its own thread, which is the game's thread.</summary>
[Activity(
    Label = "OpenAoW",
    // One game, in an ordinary task that the system can show, share and record.
    LaunchMode = LaunchMode.SingleTask,
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    Theme = "@android:style/Theme.Black.NoTitleBar.Fullscreen",
    // The game raises its own view above the keyboard.
    WindowSoftInputMode = SoftInput.AdjustNothing,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation
        | ConfigChanges.UiMode | ConfigChanges.Density | ConfigChanges.Locale | ConfigChanges.LayoutDirection | ConfigChanges.FontScale)]
public sealed class MainActivity : SDLActivity
{
    protected override string[] GetLibraries() => ["SDL3"];

    protected override void Main()
    {
        // One game pixel for about one point, as on an iPhone: 3 on a phone with 440 pixels per inch, 2 on most tablets.
        int scale = Math.Max(1, (int)MathF.Round(Resources?.DisplayMetrics?.Density ?? 1));
        GameStart.Run(GameFolders.Root(this), scale);

        // The process services of the game start once, so a second start needs a new process.
        Java.Lang.JavaSystem.Exit(0);
    }
}
