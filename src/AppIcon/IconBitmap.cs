namespace Aow.AppIcon;

/// <summary>An 8-bit RGBA image, rows packed with no padding, R first.</summary>
internal sealed class IconBitmap(int width, int height, byte[] rgba)
{
    public int Width { get; } = width;

    public int Height { get; } = height;

    public ReadOnlyMemory<byte> Rgba { get; } = rgba;

    public static IconBitmap Create(int width, int height, byte[] rgba)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, other: 4_096);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, other: 4_096);
        return rgba.Length == checked(width * height * 4)
            ? new IconBitmap(width, height, rgba)
            : throw new ArgumentException("The buffer length is not width times height times 4.", paramName: nameof(rgba));
    }
}
