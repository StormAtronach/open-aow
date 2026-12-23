using System.Globalization;
using System.Runtime.InteropServices;

namespace Aow.Rtl.Localize;

public static class LocalizationLanguage
{
    // A saved language is 0 automatic, 1 English, 2 German, 3 French, 4 Spanish, 5 Italian.
    // A dictionary column is 1 English, 2 German, 3 French, 4 Italian, 5 Spanish. Automatic is -1.
    public static int Column(int setting) => setting switch
    {
        0 => -1,
        1 => 1,
        2 => 2,
        3 => 3,
        4 => 5,
        5 => 4,
        _ => 1
    };

    // The tag names a saved language. Callers that need a dictionary column pass the result through Column.
    public static int FromTag(string tag) => tag.Split('-', '_')[0].ToLowerInvariant() switch
    {
        "de" => 2,
        "fr" => 3,
        "es" => 4,
        "it" => 5,
        _ => 1
    };

    public static int Automatic()
    {
        int setting;
        if (OperatingSystem.IsWindows())
        {
            setting = (GetUserDefaultUILanguage() & 0x3ff) switch
            {
                7 => 2,
                12 => 3,
                10 => 4,
                16 => 5,
                _ => 1
            };
        }
        else
        {
            string? tag = Environment.GetEnvironmentVariable("LC_ALL");
            if (string.IsNullOrEmpty(tag))
            {
                tag = Environment.GetEnvironmentVariable("LC_MESSAGES");
            }

            if (string.IsNullOrEmpty(tag))
            {
                tag = Environment.GetEnvironmentVariable("LANG");
            }

            setting = FromTag(tag ?? CultureInfo.CurrentUICulture.Name);
        }

        return Column(setting);
    }

    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultUILanguage();
}
