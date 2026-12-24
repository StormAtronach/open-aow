using System.Globalization;

namespace Aow.Platform;

/// <summary>The smallest game image and the device defaults named on the command line. An explicit
/// switch wins over the default of the device. <see cref="Error"/> says what is wrong with the
/// switches, and is null when nothing is.</summary>
public sealed record DisplaySizeRequest(int MinimumWidth = 640, int MinimumHeight = 480, TargetDevice? Device = null, string? Error = null)
{
    // Below the smallest size the game's drawing leaves its surfaces, and past the largest one SDL
    // makes no texture on common graphics hardware.
    private const int SmallestWidth = 320, SmallestHeight = 200, LargestLength = 16_384;
    private const string MinimumSizeSwitch = "--min-size";
    private const string TargetDeviceSwitch = "--target-device";

    public static DisplaySizeRequest Read(string[] arguments)
    {
        DisplaySizeRequest request = new();
        if (arguments.Contains(TargetDeviceSwitch))
        {
            string? name = ValueAfter(arguments, name: TargetDeviceSwitch);
            if (TargetDevice.All.FirstOrDefault(device => device.Name == name) is not { } device)
            {
                string known = string.Join(", ", values: TargetDevice.All.Select(static device => device.Name));
                return new(Error: $"{TargetDeviceSwitch} {name ?? "without a name"} is not known. Known devices: {known}.");
            }

            request = new(MinimumWidth: device.MinimumWidth, MinimumHeight: device.MinimumHeight, Device: device);
        }

        if (arguments.Contains(MinimumSizeSwitch))
        {
            string? size = ValueAfter(arguments, name: MinimumSizeSwitch);
            if (size?.Split('x') is not [string widthText, string heightText] || !TryReadLength(widthText, length: out int width) || !TryReadLength(heightText, length: out int height))
            {
                return new(Error: $"{MinimumSizeSwitch} {size ?? "without a size"} is not a size. It takes WIDTHxHEIGHT in game pixels, such as 640x480.");
            }

            if (width < SmallestWidth || height < SmallestHeight || width > LargestLength || height > LargestLength)
            {
                return new(Error: $"{MinimumSizeSwitch} {size} is out of range. It takes {SmallestWidth}x{SmallestHeight} to {LargestLength}x{LargestLength}.");
            }

            request = request with { MinimumWidth = width, MinimumHeight = height };
        }

        return request;
    }

    /// <summary>The value of --scale, or else the scale of the device, or else 1.</summary>
    public int Scale(string? requested) => requested is null ? Device?.Scale ?? 1 : int.Parse(requested);

    /// <summary>The mode of --fullscreen or --windowed, or else the mode of the device. Null leaves
    /// it to the saved mode.</summary>
    public bool? Fullscreen(bool? requested) => requested ?? Device?.Fullscreen;

    public override int GetHashCode()
        => throw new NotSupportedException("DisplaySizeRequest does not support identity hashing on the game thread (issue 417).");

    private static bool TryReadLength(string text, out int length)
        => int.TryParse(text, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out length) && length > 0;

    private static string? ValueAfter(string[] arguments, string name)
        => Array.IndexOf(arguments, value: name) is int index && index + 1 < arguments.Length ? arguments[index + 1] : null;
}
