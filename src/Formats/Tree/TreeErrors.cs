
namespace Aow.Formats.Tree;

/// <summary>Failures of the tree and of the direct document backend. The path is the document path.</summary>
internal static class TreeErrors
{
    internal const string NarrowModelDataKey = "NarrowModel";

    public static ConversionException Fail(string code, string message, DocumentNodePath path, Json.JsonValue? at = null, string? value = null, string? constraint = null)
        => new(new FormatDiagnostic(code, message)
        {
            Span = at?.Span ?? default,
            Path = path.ToString(),
            Value = value,
            Constraint = constraint,
        });

    public static T Narrow<T>(string name, DocumentNodePath path, long value) where T : struct
    {
        Type type = typeof(T);
        Type storedType = type.IsEnum ? Enum.GetUnderlyingType(type) : type;
        try
        {
            object converted = Convert.ChangeType(value, conversionType: storedType, provider: System.Globalization.CultureInfo.InvariantCulture);
            return (T)(type.IsEnum ? Enum.ToObject(type, value: converted) : converted);
        }
        catch (OverflowException)
        {
            throw Range(name, path, value, targetType: type.Name);
        }
    }

    public static ConversionException Range(string name, DocumentNodePath path, long value, string targetType)
    {
        ConversionException error = Fail(Codes.Range, message: $"{name} holds {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, outside the range of {targetType}.", path,
            value: value.ToString(System.Globalization.CultureInfo.InvariantCulture), constraint: targetType);
        error.Data[NarrowModelDataKey] = true;
        return error;
    }
}
