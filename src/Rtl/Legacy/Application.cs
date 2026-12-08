namespace Aow.Rtl;

public sealed class DelphiApplication
{
    // The game reads ExeName through the Delphi path routines, which split on a backslash.
    // The host process path takes the Delphi form on every platform.
    public string ExeName
    {
        get => field.Replace('/', '\\');
        set;
    } = Environment.ProcessPath ?? "";
}

public static class LegacyApplication
{
    public static DelphiApplication Application { get; } = new();
    public static Action<string> MessageHandler { get; set; } = message => throw new InvalidOperationException(message);

    public static void ShowMessage(string message) => MessageHandler(message);
}
