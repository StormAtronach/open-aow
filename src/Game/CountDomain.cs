#nullable enable

using System.Globalization;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Rtl.Host;

namespace Aow.Game;

/// <summary>
/// A count the original stored in a byte. A load refuses a value outside the stated domain.
/// A computed value outside that domain is clamped to the nearer end.
/// With the emulation switch on, the original truncation stays and a step uses it.
/// </summary>
internal static class CountDomain
{
    internal const int TurnMinimum = -1;

    internal const int TurnMaximum = 127;

    internal const int FireMinimum = 0;

    internal const int FireMaximum = 127;

    internal const int SignedDurationMinimum = -1;

    internal const int SignedDurationMaximum = 127;

    internal const int SteppingSignedMinimum = -128;

    internal const int SteppingSignedMaximum = 127;

    internal const int ByteMinimum = 0;

    internal const int ByteMaximum = 255;

    internal const int HeroLevelMinimum = 1;

    internal const int HeroLevelMaximum = 30;

    internal const int AltarRechargeMinimum = 0;

    internal const int AltarRechargeMaximum = 10;

    internal static void Require(string field, long value, int minimum, int maximum, string objectName)
    {
        if (value >= minimum && value <= maximum)
        {
            return;
        }

        string constraint = Range(minimum, maximum);
        throw new ConversionException(new FormatDiagnostic(
            Codes.Range,
            Message: $"{field} {value.ToString(CultureInfo.InvariantCulture)} of {objectName} is outside {constraint}.")
        {
            Value = value.ToString(CultureInfo.InvariantCulture),
            Constraint = constraint,
        });
    }

    internal static int RequireLoaded(IPersister persister, string field, int value, int minimum, int maximum, string objectName)
    {
        if (persister.Loading)
        {
            Require(field, value: value, minimum: minimum, maximum: maximum, objectName: objectName);
        }

        return value;
    }

    /// <summary>
    /// The count a load keeps. An absent member keeps <paramref name="current"/>. The reader
    /// fallback for that member is outside the domain, and a live object the file does not store
    /// is re-read through that fallback. A present member is <paramref name="stored"/>.
    /// </summary>
    internal static int PresentOrCurrent(IPersister persister, string field, int stored, int current)
        => persister.Loading && !persister.Has(field) ? current : stored;

    internal static int FitTurn(int value) => FitSigned(value, minimum: TurnMinimum, maximum: TurnMaximum);

    internal static int FitSignedDuration(int value)
        => FitSigned(value, minimum: SignedDurationMinimum, maximum: SignedDurationMaximum);

    internal static int FitSteppingSigned(int value)
        => FitSigned(value, minimum: SteppingSignedMinimum, maximum: SteppingSignedMaximum);

    internal static int FitByte(int value) => FitUnsigned(value, minimum: ByteMinimum, maximum: ByteMaximum);

    internal static int FitByte(long value)
        => GateSwitches.EmulateOriginalBugs
            ? unchecked((byte)value)
            : value < ByteMinimum ? ByteMinimum : value > ByteMaximum ? ByteMaximum : (int)value;

    internal static int WholeOrByte(int value)
        => GateSwitches.EmulateOriginalBugs ? unchecked((byte)value) : value;

    internal static int StepDownSigned(int value)
        => GateSwitches.EmulateOriginalBugs ? unchecked((sbyte)(value - 1)) : checked(value - 1);

    internal static int StepDownByte(int value)
        => GateSwitches.EmulateOriginalBugs ? unchecked((byte)(value - 1)) : checked(value - 1);

    internal static int StepUpByte(int value)
        => GateSwitches.EmulateOriginalBugs ? unchecked((byte)(value + 1)) : checked(value + 1);

    /// <summary>
    /// Steps a countdown up by one. With the emulation switch off, a step past
    /// <paramref name="ceiling"/> lands on that ceiling so the countdown ends.
    /// </summary>
    internal static int StepUpToCeiling(int value, int ceiling)
    {
        int stepped = StepUpByte(value);
        return GateSwitches.EmulateOriginalBugs || stepped <= ceiling ? stepped : ceiling;
    }

    internal static int AddByte(int value, int other) => FitByte((long)value + other);

    internal static int SignExtendedByte(long stored)
        => unchecked((sbyte)(byte)stored);

    internal static string Range(int minimum, int maximum)
        => minimum.ToString(CultureInfo.InvariantCulture) + " to " + maximum.ToString(CultureInfo.InvariantCulture);

    private static int FitSigned(int value, int minimum, int maximum)
        => GateSwitches.EmulateOriginalBugs ? unchecked((sbyte)value) : Clamp(value, minimum, maximum);

    private static int FitUnsigned(int value, int minimum, int maximum)
        => GateSwitches.EmulateOriginalBugs ? unchecked((byte)value) : Clamp(value, minimum, maximum);

    private static int Clamp(int value, int minimum, int maximum)
        => value < minimum ? minimum : value > maximum ? maximum : value;
}
