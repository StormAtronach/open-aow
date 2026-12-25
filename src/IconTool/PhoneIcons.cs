using SkiaSharp;

namespace Aow.IconTool;

/// <summary>
/// The icons of the phone applications. A phone cuts its own shape out of the icon and allows no
/// transparent part, so the dragon stands on parchment. Android moves two layers against each
/// other and gets them as two pictures.
/// </summary>
internal static class PhoneIcons
{
    private const int IosEdge = 1_024;
    // 108 points at the highest density, 4 pixels for a point.
    private const int AndroidEdge = 432;
    private const float IosPart = 0.8f;
    // Android shows only a circle of 66 of the 108 points for certain.
    private const float AndroidPart = 0.56f;

    private static readonly SKColor s_light = new(246, green: 232, blue: 196);
    private static readonly SKColor s_dark = new(186, green: 146, blue: 86);

    public static void Write(SKBitmap source, string outputDirectory)
    {
        Draw(Path.Combine(outputDirectory, "ios.png"), edge: IosEdge, background: true, source, part: IosPart);
        Draw(Path.Combine(outputDirectory, "icon_background.png"), edge: AndroidEdge, background: true, source: null, part: 0);
        Draw(Path.Combine(outputDirectory, "icon_foreground.png"), edge: AndroidEdge, background: false, source, part: AndroidPart);
    }

    private static void Draw(string path, int edge, bool background, SKBitmap? source, float part)
    {
        // The App Store refuses an icon with an alpha channel, also one that is opaque.
        SKImageInfo info = new(edge, edge, colorType: background ? SKColorType.Rgb888x : SKColorType.Rgba8888, alphaType: background ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info) ?? throw new InvalidDataException($"The surface for {path} failed.");
        surface.Canvas.Clear(SKColors.Transparent);
        if (background)
        {
            using SKShader shader = SKShader.CreateRadialGradient(new SKPoint(edge * 0.5f, edge * 0.38f), radius: edge * 0.72f,
                colors: [s_light, Between(0.16f), Between(0.5f), Between(0.84f), s_dark], colorPos: [0, 0.25f, 0.5f, 0.75f, 1], mode: SKShaderTileMode.Clamp);
            using SKPaint paint = new() { Shader = shader };
            surface.Canvas.DrawPaint(paint);
        }

        if (source is not null)
        {
            SKRectI visible = VisiblePart(source);
            float scale = edge * part / Math.Max(visible.Width, visible.Height);
            float width = visible.Width * scale, height = visible.Height * scale;
            SKRect target = SKRect.Create((edge - width) / 2, (edge - height) / 2, width, height);
            using SKImage image = SKImage.FromBitmap(source);
            surface.Canvas.DrawImage(image, source: visible, dest: target, sampling: new SKSamplingOptions(SKFilterMode.Linear, mipmap: SKMipmapMode.Linear));
        }

        using SKImage picture = surface.Snapshot();
        using SKData encodedData = picture.Encode(SKEncodedImageFormat.Png, quality: 100) ?? throw new InvalidDataException($"The icon encode of {path} failed.");
        File.WriteAllBytes(path, bytes: encodedData.ToArray());
    }

    private static SKColor Between(float part)
        => new(Mix(s_light.Red, to: s_dark.Red, part), green: Mix(s_light.Green, to: s_dark.Green, part), blue: Mix(s_light.Blue, to: s_dark.Blue, part));

    private static byte Mix(byte from, byte to, float part) => (byte)MathF.Round(from + ((to - from) * part));

    private static SKRectI VisiblePart(SKBitmap bitmap)
    {
        int left = bitmap.Width, top = bitmap.Height, right = 0, bottom = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.GetPixel(x, y).Alpha != 0)
                {
                    (left, top) = (Math.Min(left, x), Math.Min(top, y));
                    (right, bottom) = (Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            }
        }

        return right > left ? new SKRectI(left, top, right, bottom) : throw new InvalidDataException("The icon source is empty.");
    }
}
