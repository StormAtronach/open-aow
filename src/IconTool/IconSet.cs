using Aow.AppIcon;
using SkiaSharp;

namespace Aow.IconTool;

/// <summary>PNG sizes written from <c>assets/icon/openaow.webp</c>. The repository does not store them.</summary>
internal static class IconSet
{
    public static void Write(string webpPath, string outputDirectory)
    {
        if (!File.Exists(webpPath))
        {
            throw new FileNotFoundException("The OpenAoW icon source is missing.", fileName: webpPath);
        }

        _ = Directory.CreateDirectory(outputDirectory);
        using SKBitmap sourceBitmap = SKBitmap.Decode(webpPath) ?? throw new InvalidDataException("The icon source is not an image.");
        if (sourceBitmap.Width != 1_024 || sourceBitmap.Height != 1_024)
        {
            throw new InvalidDataException($"The icon source is {sourceBitmap.Width} by {sourceBitmap.Height}, not 1024.");
        }

        foreach (int edge in ApplicationIdentity.IconEdges)
        {
            SKImageInfo info = new(edge, edge, colorType: SKColorType.Rgba8888, alphaType: SKAlphaType.Unpremul);
            using SKBitmap resized = sourceBitmap.Resize(info, sampling: new SKSamplingOptions(SKCubicResampler.Mitchell))
                ?? throw new InvalidDataException($"The icon resize to {edge} failed.");
            using SKData encodedData = resized.Encode(SKEncodedImageFormat.Png, quality: 100)
                ?? throw new InvalidDataException($"The icon encode at {edge} failed.");
            File.WriteAllBytes(Path.Combine(outputDirectory, $"{edge}.png"), bytes: encodedData.ToArray());
        }

        PhoneIcons.Write(sourceBitmap, outputDirectory);
        File.WriteAllText(Path.Combine(outputDirectory, "done.stamp"), contents: "openaow-icon\n");
    }
}
