using Android.Content.PM;
using Android.Views;
using Org.Libsdl.App;

namespace Aow.Mobile;

/// <summary>The one activity. SDL calls <see cref="Main"/> on its own thread, which is the game's thread.</summary>
[Activity(
    Label = "OpenAoW",
    MainLauncher = true,
    Exported = true,
    // One activity, in an ordinary task that the system can show, share and record.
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
        // The application's own folder on shared storage. A computer reaches it over USB, and it
        // needs no permission.
        string root = GetExternalFilesDir(null)?.AbsolutePath
            ?? FilesDir?.AbsolutePath
            ?? throw new InvalidOperationException("Android gave the application no folder.");
        GameStart.Run(root);

        // The game keeps its state in statics, so a second start needs a new process.
        Java.Lang.JavaSystem.Exit(0);
    }
}
