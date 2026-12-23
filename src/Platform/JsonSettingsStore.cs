using System.Globalization;
using System.Text;
using System.Text.Json;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Platform;

/// <summary>
/// Typed values used directly by the shim's TRegistry and TAoWRegistry. A read returns the
/// session copy. Construction uses the same rule as a write. A bad or unreadable file logs one
/// warning with the path and the reason and starts from an empty session copy. Bytes that were
/// read and then refused are copied to settings.json.rejected by the first write that replaces
/// the file. A clean outside replacement is adopted into the snapshot, and those refused bytes
/// stay aside for that copy. A write reads the file first. A clean parse
/// of bytes that differ from the snapshot is swapped in, and then the write is applied. Any
/// failure while parsing or decoding those bytes, a missing file, or an unreadable file keeps
/// the session copy, and the write goes on from it. A rectangle that is not four integers is
/// refused with those bad values. One warning names the file and the reason.
/// Creating the directory, replacing the file, and deleting the temporary file share that
/// warning. A target that cannot be replaced logs one warning, keeps the session copy, and does
/// not throw into the game. OutOfMemoryException and AccessViolationException are not treated as
/// a bad edit. After a successful move the snapshot is the bytes just written. An outside write
/// that lands between that read and the move is lost. There is no cross-process lock.
/// </summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private const string Prefix = "Software/Triumph Studios/Age of Wonders/";
    // The settings whose value the game opens as a path keep the host's chars. Every other string
    // setting is game text and enters through the code page 1252 table (strings.md 2.5).
    private static readonly string[] s_pathKeys = ["General/Root Directory", "General/Startup Directory", "Email/Attachment Directory"];
    private readonly string _path;
    private readonly Dictionary<string, object> _values = [with(StringComparer.OrdinalIgnoreCase)];
    private byte[] _snapshot = [];
    private bool _rejected;
    private byte[]? _rejectedBytes;

    public JsonSettingsStore(string userDirectory)
    {
        _path = Path.Combine(Path.GetFullPath(userDirectory), "settings.json");
        if (!File.Exists(_path))
        {
            return;
        }

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(_path);
        }
        catch (Exception error) when (error is not (OutOfMemoryException or AccessViolationException))
        {
            HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file could not be read and was not adopted. {error.Message}");
            return;
        }

        _snapshot = bytes;
        try
        {
            foreach (KeyValuePair<string, object> pair in ParseValues(bytes))
            {
                _values[pair.Key] = pair.Value;
            }
        }
        catch (Exception error) when (error is not (OutOfMemoryException or AccessViolationException))
        {
            _values.Clear();
            _rejected = true;
            HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file could not be read and was not adopted. {error.Message}");
        }
    }

    private static Dictionary<string, object> ParseValues(byte[] bytes)
    {
        Dictionary<string, object> values = [with(StringComparer.OrdinalIgnoreCase)];
        using JsonDocument json = JsonDocument.Parse(bytes);
        foreach (JsonProperty property in json.RootElement.EnumerateObject())
        {
            string key = Normalize(property.Name);
            if (Allowed(key))
            {
                // Encode rejects a rectangle that is not four integers, so that value is not adopted.
                object decoded = Decode(key, item: property.Value);
                _ = Encode(key, value: decoded);
                values[key] = decoded;
            }
        }

        return values;
    }

    // A read keeps the session copy. The next write adopts a clean outside edit and leaves a
    // bad file untouched. The window from this read to the later move has no cross-process lock.
    // Returns whether this call already logged a warning.
    private bool AdoptOutsideEdit()
    {
        byte[] current;
        try
        {
            if (!File.Exists(_path))
            {
                if (_snapshot.Length == 0)
                {
                    return false;
                }

                HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file is missing and was not adopted.");
                return true;
            }

            current = File.ReadAllBytes(_path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file could not be read and was not adopted. {error.Message}");
            return true;
        }

        if (current.AsSpan().SequenceEqual(_snapshot))
        {
            return false;
        }

        Dictionary<string, object> parsed;
        try
        {
            parsed = ParseValues(current);
        }
        catch (Exception error) when (error is not (OutOfMemoryException or AccessViolationException))
        {
            HostLog.Warning(RtlHost.Logger, text: $"{_path}: the outside edit was not adopted. {error.Message}");
            return true;
        }

        _values.Clear();
        foreach (KeyValuePair<string, object> pair in parsed)
        {
            _values[pair.Key] = pair.Value;
        }

        if (_rejected)
        {
            _rejectedBytes = _snapshot;
            _rejected = false;
        }

        _snapshot = current;
        return false;
    }

    private static string Normalize(string key)
    {
        key = key.Replace('\\', '/').Trim('/');
        return key.StartsWith(Prefix, comparisonType: StringComparison.OrdinalIgnoreCase) ? key[Prefix.Length..] : key;
    }

    /// <summary>A string setting read from a file: a path keeps its chars, text is normalized.</summary>
    public static string ReadText(string key, string value) => s_pathKeys.Contains(Normalize(key), comparer: StringComparer.OrdinalIgnoreCase) ? value : Cp1252.Normalize(value);
    private static bool Allowed(string key) => !key.StartsWith("Software/", comparisonType: StringComparison.OrdinalIgnoreCase) && !key.StartsWith('{');

    public object? Read(string key) => _values.GetValueOrDefault(Normalize(key)) is { } value ? value is Rect rectangle
        ? $"{rectangle.Left},{rectangle.Top},{rectangle.Right},{rectangle.Bottom}" : Clone(value) : null;

    public void Write(string key, object value)
    {
        key = Normalize(key);
        if (!Allowed(key))
        {
            return;
        }

        bool warned = AdoptOutsideEdit();
        object stored = Clone(value);
        _ = Encode(key, stored);
        Dictionary<string, object> next = new(_values, comparer: StringComparer.OrdinalIgnoreCase) { [key] = stored };
        string temporary = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            string body = $"{JsonSerializer.Serialize(next.OrderBy(pair => pair.Key, comparer: StringComparer.Ordinal).ToDictionary(pair => pair.Key, pair => Encode(pair.Key, pair.Value)), options: new JsonSerializerOptions { WriteIndented = true })}\n";
            byte[] written = Encoding.UTF8.GetBytes(body);
            File.WriteAllBytes(temporary, bytes: written);
            byte[]? rejectedCopy = _rejected ? _snapshot : _rejectedBytes;
            if (rejectedCopy is not null)
            {
                File.WriteAllBytes(_path + ".rejected", bytes: rejectedCopy);
            }

            File.Move(temporary, destFileName: _path, overwrite: true);
            _values[key] = stored;
            _snapshot = written;
            _rejected = false;
            _rejectedBytes = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!warned)
            {
                HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file could not be replaced and the session copy was kept. {error.Message}");
                warned = true;
            }
        }
        finally
        {
            try
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!warned)
                {
                    HostLog.Warning(RtlHost.Logger, text: $"{_path}: the file could not be replaced and the session copy was kept. {error.Message}");
                }
            }
        }
    }

    private static object Clone(object value) => value switch { byte[] bytes => bytes.ToArray(), string text => text, _ => value };

    private static object Encode(string key, object value)
    {
        if (value is string rectangleText && (key.StartsWith("General/rectangles/", comparisonType: StringComparison.OrdinalIgnoreCase) || key.Equals("Workspace/Main Window Position", comparisonType: StringComparison.OrdinalIgnoreCase) || key.Equals("Workspace/Map Window Position", comparisonType: StringComparison.OrdinalIgnoreCase)))
        {
            int[] coordinates = [.. rectangleText.Split(',').Select(text => int.Parse(text, style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture))];
            return coordinates.Length != 4
                ? throw new ArgumentException("A rectangle has four coordinates.")
                : (object)(new { kind = "rectangle", value = coordinates });
        }
        return value switch
        {
            int number => new { kind = "integer", value = (object)number },
            bool boolean => new { kind = "boolean", value = (object)boolean },
            string text => new { kind = "string", value = (object)text },
            byte[] bytes => new { kind = "bytes", value = (object)Convert.ToBase64String(bytes) },
            Rect rectangle => new { kind = "rectangle", value = (object)new[] { rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom } },
            _ => throw new ArgumentException("Unsupported registry value type.")
        };
    }

    private static object Decode(string key, JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return item.ValueKind switch
            {
                JsonValueKind.Number => item.GetInt32(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => ReadText(key, item.GetString()!),
                JsonValueKind.Array => item.EnumerateArray().Select(element => element.GetByte()).ToArray(),
                JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Null or _ => throw new InvalidDataException("Unsupported setting.")
            };
        }

        JsonElement value = item.GetProperty("value");
        return item.GetProperty("kind").GetString() switch
        {
            "integer" => value.GetInt32(),
            "boolean" => value.GetBoolean(),
            "string" => ReadText(key, value.GetString()!),
            "bytes" => Convert.FromBase64String(value.GetString()!),
            // TAoWRegistry.rwRect uses a comma separated string through TRegistry.ReadString.
            "rectangle" => string.Join(",", values: value.EnumerateArray().Select(element => element.GetInt32())),
            _ => throw new InvalidDataException("Unsupported setting kind.")
        };
    }
}
