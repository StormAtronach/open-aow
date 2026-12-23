using Aow.Graphics;

namespace Aow.Game.Draw;

public sealed partial class Palette
{
    public int GetNearestColor(Color color)
    {
        int red = color.R, green = color.G, blue = color.B, bestIndex = 0, distance = int.MaxValue;
        for (int i = 0; i < 256; i++)
        {
            (byte entryRed, byte entryGreen, byte entryBlue) = (this[i].Red, this[i].Green, this[i].Blue);
            int entryDistance = Math.Abs(entryRed - red) + Math.Abs(entryGreen - green) + Math.Abs(entryBlue - blue);
            if (entryDistance < distance)
            {
                distance = entryDistance;
                bestIndex = i;
            }
        }
        return bestIndex;
    }
}

public sealed partial class Palette
{
    public void Assign(Palette source)
    {
        source._pixels.CopyTo(_pixels);
        PixelFormatId = source.PixelFormatId;
    }
}
