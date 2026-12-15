#nullable enable

using System.Globalization;
using Aow.Formats;

namespace Aow.Game;

/// <summary>
/// Unit level, spell level and city size are 1 to 4. The original stores each as a byte and
/// indexes a four-entry table with it. A value outside that range is refused at load.
/// </summary>
internal static class LevelCap
{
    internal const int Minimum = 1;

    internal const int Maximum = 4;

    internal const string Constraint = "1 to 4";

    internal static string Message(string field, long value, string objectName)
        => $"{field} {value.ToString(CultureInfo.InvariantCulture)} of {objectName} is outside {Constraint}.";

    internal static void Require(string field, long value, string objectName)
    {
        if (value is >= Minimum and <= Maximum)
        {
            return;
        }

        throw new ConversionException(new FormatDiagnostic(Codes.Range, Message: Message(field, value, objectName))
        {
            Value = value.ToString(CultureInfo.InvariantCulture),
            Constraint = Constraint,
        });
    }
}
