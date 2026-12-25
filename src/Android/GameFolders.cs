using Android.Content;

namespace Aow.Mobile;

internal static class GameFolders
{
    /// <summary>The application's own folder on shared storage. A computer reaches it over USB, and it needs no permission.</summary>
    public static string Root(Context context)
        => context.GetExternalFilesDir(null)?.AbsolutePath
            ?? context.FilesDir?.AbsolutePath
            ?? throw new InvalidOperationException("Android gave the application no folder.");

    public static string Game(string root) => Path.Combine(root, "game");
}
