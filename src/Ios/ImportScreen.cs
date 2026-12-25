using Aow.Platform.Import;
using UniformTypeIdentifiers;

namespace Aow.Ios;

/// <summary>
/// Asks for the player's copy of the game and unpacks it. It runs before the game opens its window,
/// on the main thread, and returns when the game files are in place.
/// </summary>
internal sealed class ImportScreen : UIViewController
{
    private const string Explanation =
        """
        OpenAoW plays the original game and needs its files. Choose one of these:

        •  the Windows installer from GOG, setup_age_of_wonders_….exe
        •  a zip file of an installed game

        OpenAoW unpacks the file into its own storage. You can delete the file afterwards.
        """;

    private readonly string _folder;
    private readonly Action<Exception> _log;
    private readonly UILabel _message = new() { Lines = 0, TextColor = UIColor.SystemOrange, Font = UIFont.PreferredBody!, Hidden = true };
    private readonly UIProgressView _progress = new(UIProgressViewStyle.Default) { Hidden = true };
    private readonly UIButton _choose = new(UIButtonType.System) { AccessibilityIdentifier = "choose" };
    private float _done;
    private bool _finished;

    private ImportScreen(string folder, Action<Exception> log)
    {
        _folder = folder;
        _log = log;
    }

    /// <summary>Shows the screen until the game files are unpacked into the folder.</summary>
    public static void Run(string folder, Action<Exception> log)
    {
        using ImportScreen screen = new(folder, log);
        using UIWindow window = new(WaitForScene());
        window.OverrideUserInterfaceStyle = UIUserInterfaceStyle.Dark;
        window.RootViewController = screen;
        window.MakeKeyAndVisible();
        while (!screen._finished)
        {
            // SDL starts the game inside a callback of the run loop, so nothing else turns the loop here.
            _ = NSRunLoop.Current.RunUntil(NSRunLoopMode.Default, limitDate: NSDate.FromTimeIntervalSinceNow(0.05));
            screen._progress.SetProgress(Volatile.Read(ref screen._done), animated: true);
        }

        window.Hidden = true;
        window.RootViewController = null;
    }

    // The system may connect the scene after the start of the application.
    private static UIWindowScene WaitForScene()
    {
        while (true)
        {
            if (UIApplication.SharedApplication.ConnectedScenes.OfType<UIWindowScene>().FirstOrDefault() is { } scene)
            {
                return scene;
            }

            _ = NSRunLoop.Current.RunUntil(NSRunLoopMode.Default, limitDate: NSDate.FromTimeIntervalSinceNow(0.05));
        }
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.Black;

        UILabel title = new() { Text = "Add the game files", Font = UIFont.PreferredTitle1!, TextColor = UIColor.White };
        UILabel text = new() { Text = Explanation, Lines = 0, Font = UIFont.PreferredBody!, TextColor = UIColor.LightGray };
        UIButtonConfiguration configuration = UIButtonConfiguration.FilledButtonConfiguration;
        configuration.Title = "Choose File…";
        _choose.Configuration = configuration;
        _choose.TouchUpInside += (_, _) => Choose();

        UIStackView stack = new([title, text, _message, _progress, _choose])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            Alignment = UIStackViewAlignment.Fill,
            Spacing = 16,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        // Large text sizes need more height than a phone has on its side.
        UIScrollView scroll = new() { TranslatesAutoresizingMaskIntoConstraints = false };
        scroll.AddSubview(stack);
        View.AddSubview(scroll);
        UILayoutGuide area = View.SafeAreaLayoutGuide;
        NSLayoutConstraint width = stack.WidthAnchor.ConstraintEqualTo(560);
        width.Priority = (float)UILayoutPriority.DefaultHigh;
        NSLayoutConstraint.ActivateConstraints(
        [
            scroll.TopAnchor.ConstraintEqualTo(area.TopAnchor),
            scroll.BottomAnchor.ConstraintEqualTo(area.BottomAnchor),
            scroll.LeadingAnchor.ConstraintEqualTo(area.LeadingAnchor),
            scroll.TrailingAnchor.ConstraintEqualTo(area.TrailingAnchor),
            stack.TopAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.TopAnchor, constant: 24),
            stack.BottomAnchor.ConstraintEqualTo(scroll.ContentLayoutGuide.BottomAnchor, constant: -24),
            stack.CenterXAnchor.ConstraintEqualTo(scroll.FrameLayoutGuide.CenterXAnchor),
            stack.WidthAnchor.ConstraintLessThanOrEqualTo(scroll.FrameLayoutGuide.WidthAnchor, multiplier: 1, constant: -32),
            width,
        ]);
    }

    private void Choose()
    {
        UTType[] types = UTType.CreateFromIdentifier("com.microsoft.windows-executable") is { } program ? [program, UTTypes.Zip] : [UTTypes.Zip];
        // The system gives the application a copy of its own, also of a file that is still in iCloud.
        UIDocumentPickerViewController picker = new(types, asCopy: true) { AllowsMultipleSelection = false };
        picker.DidPickDocumentAtUrls += (_, chosen) =>
        {
            if (chosen.Urls is [{ Path: { } path }, ..])
            {
                Unpack(path);
            }
        };
        PresentViewController(picker, animated: true, completionHandler: null);
    }

    private void Unpack(string path)
    {
        _choose.Enabled = false;
        _message.Hidden = true;
        Volatile.Write(ref _done, value: 0);
        _progress.SetProgress(0, animated: false);
        _progress.Hidden = false;
        UIApplication.SharedApplication.IdleTimerDisabled = true;
        _ = Task.Run(() =>
        {
            Exception? failure = null;
            try
            {
                using (FileStream source = File.OpenRead(path))
                {
                    GameDataImporter.Import(source, _folder, progress: new Done(this));
                }

                // The player still has the file that these come from, so a backup does not need them.
                using NSUrl url = NSUrl.FromFilename(_folder);
                _ = url.SetResource(NSUrl.IsExcludedFromBackupKey, NSNumber.FromBoolean(true));
            }
            catch (Exception error)
            {
                failure = error;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                _log(error);
            }

            BeginInvokeOnMainThread(() => Finish(failure));
        });
    }

    private void Finish(Exception? failure)
    {
        UIApplication.SharedApplication.IdleTimerDisabled = false;
        if (failure is null)
        {
            _finished = true;
            return;
        }

        _log(failure);
        _message.Text = failure is GameImportException ? failure.Message : $"The import failed.\n\n{failure.Message}";
        _message.Hidden = false;
        _progress.Hidden = true;
        _choose.Enabled = true;
    }

    private sealed class Done(ImportScreen screen) : IProgress<GameImportProgress>
    {
        public void Report(GameImportProgress value)
            => Volatile.Write(ref screen._done, value: value.TotalBytes == 0 ? 0 : (float)value.WrittenBytes / value.TotalBytes);
    }
}
