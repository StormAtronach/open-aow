using Aow.Formats;
using Aow.Rtl;

namespace Aow.Game.World.Map;

/// <summary>
/// A map location stored packed in one <c>rwInteger</c> slot (Delphi <c>TXYL</c> read as an
/// integer): X in the low byte, then Y and the map level, and 0 in the fourth byte. Every Delphi
/// writer stores 0 in the fourth byte. Only load, save and the headless trace use it.
/// </summary>
[StoredLayout]
public readonly struct StoredCoordinateImage
{
    private readonly int _value;

    private StoredCoordinateImage(int value) => _value = value;

    public static StoredCoordinateImage FromInt32(int value) => new(value);

    public static StoredCoordinateImage From(MapCoordinate location)
        => new((byte)location.X | ((byte)location.Y << 8) | ((byte)location.MapLevel << 16));

    public int ToInt32() => _value;

    public MapCoordinate Location => new(X: (sbyte)_value, Y: (sbyte)(_value >> 8), MapLevel: (sbyte)(_value >> 16));

    public MapCoordinate ReadCheckedLocation(string memberName, bool ownDocument = false, bool refuseOriginal = true)
    {
        if ((_value & unchecked((int)0xFF00_0000)) == 0 || (!ownDocument && !refuseOriginal))
        {
            return Location;
        }

        if (!ownDocument)
        {
            throw new InvalidOperationException($"{memberName} is {_value}, outside its storage range.");
        }

        ConversionException error = new(new FormatDiagnostic(Codes.Range, Message: $"{memberName} is {_value}, outside its storage range.")
        {
            Path = memberName,
            Value = _value.ToString(System.Globalization.CultureInfo.InvariantCulture),
        });
        error.Data["NarrowModel"] = true;
        throw error;
    }
}
