namespace Aow.Platform.Import;

/// <summary>The words of the screen that asks for the game files, the same on every phone.</summary>
public static class ImportScreenText
{
    public const string Title = "Add the game files";

    public const string Explanation =
        """
        OpenAoW plays the original game and needs its files. Choose one of these:

        •  the Windows installer from GOG, setup_age_of_wonders_….exe
        •  a zip file of an installed game

        OpenAoW unpacks the file into its own storage. You can delete the file afterwards.
        """;

    public const string Choose = "Choose File…";

    public static string Failure(Exception error) => error is GameImportException ? error.Message : $"The import failed.\n\n{error.Message}";
}
