namespace Aow.Platform;

/// <summary>A device whose screen a desktop run stands in for, with the display defaults it sets.
/// The size is the part of the device's screen the game uses, in game pixels at the scale.</summary>
public sealed record TargetDevice(string Name, int MinimumWidth, int MinimumHeight, int Scale, bool Fullscreen)
{
    /// <summary>The devices that --target-device names.</summary>
    public static IReadOnlyList<TargetDevice> All { get; } =
    [
        // Landscape. The safe area is 734 by 372 points, and a point is 3 by 3 pixels.
        new(Name: "iphone-15-pro", MinimumWidth: 734, MinimumHeight: 372, Scale: 3, Fullscreen: false),
        // Landscape. The screen is 2160 by 1080 pixels without a notch, and the game hides the system bars.
        new(Name: "pixel-3", MinimumWidth: 720, MinimumHeight: 360, Scale: 3, Fullscreen: false),
    ];

    public override int GetHashCode()
        => throw new NotSupportedException("TargetDevice does not support identity hashing on the game thread (issue 417).");
}
