using System.Collections.Immutable;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.World.Map;

public static class HexGeometry
{
    internal static void HVtoHex(int hAxis, int vAxis, out int x, out int y)
    {
        x = hAxis + vAxis;
        y = (vAxis - hAxis) >> 1;
    }

    internal static int RadiusToHexNumber(int radius) => radius <= 10 ? RadiusToHexNumberTable[radius] : ((radius - 1) * radius * 3) + 1;

    internal static void CenterHexNumberToHex(int hexX, int hexY, int hexNumber, ref int newHexX, ref int newHexY)
    {
        if (hexNumber != 0)
        {
            int radius = ((int)Math.Sqrt(((hexNumber - 1) * 12) + 9) + 3) / 6;
            hexNumber = hexNumber - ((radius - 1) * radius * 3) - 1;
            int side = hexNumber / radius;
            int position = hexNumber % radius;
            switch (side)
            {
                case 0:
                    HVtoHex(radius, vAxis: position - radius, out newHexX, out newHexY);
                    break;
                case 1:
                    newHexX = radius;
                    newHexY = position - ((radius + 1) / 2);
                    break;
                case 2:
                    HVtoHex(-position, vAxis: radius, out newHexX, out newHexY);
                    break;
                case 3:
                    HVtoHex(-radius, vAxis: radius - position, out newHexX, out newHexY);
                    break;
                case 4:
                    newHexX = -radius;
                    newHexY = -position + (radius / 2);
                    break;
                case 5:
                    HVtoHex(position, vAxis: -radius, out newHexX, out newHexY);
                    break;
                default:
                    break;
            }
        }
        else
        {
            newHexX = 0;
            newHexY = 0;
        }

        newHexY = (hexX & 1) != 0 && (newHexX & 1) != 0 ? newHexY + hexY + 1 : newHexY + hexY;

        newHexX += hexX;
    }

    internal static void TranslateHex(int fromHexX, int fromHexY, int toHexX, int toHexY, int hexX, int hexY, out int newHexX, out int newHexY)
    {
        int dX = toHexX - fromHexX;
        int dY = toHexY - fromHexY;
        if ((dX & 1) != 0)
        {
            if ((fromHexX & 1) != 0)
            {
                if (!((hexX & 1) != 0))
                {
                    dY -= 1;
                }
            }
            else
            {
                if ((hexX & 1) != 0)
                {
                    dY += 1;
                }
            }
        }

        newHexX = hexX + dX;
        newHexY = hexY + dY;
    }

    internal static MapCoordinate PackMapCoordinate(int x, int y, int mapLevel) => new((sbyte)x, (sbyte)y, (sbyte)mapLevel);

    internal static ReadOnlySpan<byte> InverseHexNumberTable => [0, 4, 5, 6, 1, 2, 3, 13, 14, 15, 16, 17, 18, 7, 8, 9, 10, 11, 12, 28, 29, 30, 31, 32, 33, 34, 35, 36, 19, 20, 21, 22, 23, 24, 25, 26, 27];

    internal static ReadOnlySpan<int> RadiusToHexNumberTable => [0, 1, 7, 19, 37, 61, 91, 127, 169, 217, 271];

    public static void OriginalAssert(string message, string fileName, int lineNumber) => Assert(false, message, file: fileName, line: lineNumber);

    internal static ImmutableArray<ImmutableArray<XYTableEntry>> HexNumberWalkTable { get; } = [[new XYTableEntry(1, 0), new XYTableEntry(0, 1), new XYTableEntry(-1, 0), new XYTableEntry(-1, -1), new XYTableEntry(0, -1), new XYTableEntry(1, -1), new XYTableEntry(0, 0), new XYTableEntry(0, 0)], [new XYTableEntry(1, 1), new XYTableEntry(0, 1), new XYTableEntry(-1, 1), new XYTableEntry(-1, 0), new XYTableEntry(0, -1), new XYTableEntry(1, 0), new XYTableEntry(0, 0), new XYTableEntry(0, 0)]];

    internal static int HexNumberToRadius(int hexNumber)
    {
        if (hexNumber < 37)
        {
            return HexNumberToRadiusTable[hexNumber];
        }
        else
        {
            // { the original lacks the "div 6" of InvHN and HNtoHX here }
            return (int)Math.Sqrt(((hexNumber - 1) * 12) + 9) + 3;
        }
    }

    internal static void HexNumberToHex(int hexNumber, ref int hexX, ref int hexY)
    {
        if (hexNumber < 37)
        {
            hexX = s_hexNumberToHexTable[hexNumber][0];
            hexY = s_hexNumberToHexTable[hexNumber][1];
        }
        else
        {
            int radius = ((int)Math.Sqrt(((hexNumber - 1) * 12) + 9) + 3) / 6;
            hexNumber = hexNumber - ((radius - 1) * radius * 3) - 1;
            int side = hexNumber / radius;
            int position = hexNumber % radius;
            switch (side)
            {
                case 0:
                    HVtoHex(radius, vAxis: position - radius, out hexX, out hexY);
                    break;
                case 1:
                    hexX = radius;
                    hexY = position - ((radius + 1) / 2);
                    break;
                case 2:
                    HVtoHex(-position, vAxis: radius, out hexX, out hexY);
                    break;
                case 3:
                    HVtoHex(-radius, vAxis: radius - position, out hexX, out hexY);
                    break;
                case 4:
                    hexX = -radius;
                    hexY = -position + (radius / 2);
                    break;
                case 5:
                    HVtoHex(position, vAxis: -radius, out hexX, out hexY);
                    break;
                default:
                    break;
            }
        }
    }

    internal static void HexNumberToPixel(int hexNumber, ref int pixelX, ref int pixelY)
    {
        HexNumberToHex(hexNumber, ref pixelX, ref pixelY);
        HexToPixel(pixelX, pixelY, out pixelX, out pixelY);
        pixelX -= 8;
    }

    internal static ImmutableArray<ImmutableArray<XYTableEntry>> HexNumberToXYTable { get; } = [[new XYTableEntry(0, 0), new XYTableEntry(0, -1), new XYTableEntry(1, -1), new XYTableEntry(1, 0), new XYTableEntry(0, 1), new XYTableEntry(-1, 0), new XYTableEntry(-1, -1), new XYTableEntry(0, 0)], [new XYTableEntry(0, 0), new XYTableEntry(0, -1), new XYTableEntry(1, 0), new XYTableEntry(1, 1), new XYTableEntry(0, 1), new XYTableEntry(-1, 1), new XYTableEntry(-1, 0), new XYTableEntry(0, 0)]];

    internal static ReadOnlySpan<byte> HexNumberToRadiusTable => [0, 1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3];

    private static readonly ImmutableArray<ImmutableArray<int>> s_hexNumberToHexTable = [[0, 0], [0, -1], [1, -1], [1, 0], [0, 1], [-1, 0], [-1, -1], [0, -2], [1, -2], [2, -1], [2, 0], [2, 1], [1, 1], [0, 2], [-1, 1], [-2, 1], [-2, 0], [-2, -1], [-1, -2], [0, -3], [1, -3], [2, -2], [3, -2], [3, -1], [3, 0], [3, 1], [2, 2], [1, 2], [0, 3], [-1, 2], [-2, 2], [-3, 1], [-3, 0], [-3, -1], [-3, -2], [-2, -2], [-1, -3]];

    internal static void PixelToHex(int horizontal, int vertical, out int x, out int y)
    {
        int column = (horizontal - 8) >> 5;
        x = column;
        y = (vertical - ((column & 1) * 16)) >> 5;
    }

    internal static int HexToV(int x, int y) => ((x + 1) >> 1) + y;

    internal static int HexToH(int x, int y)
    {
        int difference = x - (2 * y);
        return difference == int.MinValue ? 1 << 30 : difference >> 1;
    }

    internal static int DeltaHexToRadius(int sourceX, int sourceY, int targetX, int targetY)
    {
        int deltaX = Math.Abs(sourceX - targetX);
        int deltaY = Math.Abs(sourceY - targetY);
        int result;
        if (deltaY >= deltaX)
        {
            bool isRoundedUp = (deltaX & 1) != 0 && ((!((sourceX & 1) != 0) && sourceY < targetY) || (!((targetX & 1) != 0) && targetY < sourceY));
            return isRoundedUp ? ((deltaX + 1) >>> 1) + deltaY : (deltaX >>> 1) + deltaY;
        }
        else
        {
            result = deltaX;
            int half = (deltaX + 1) >>> 1;
            if ((deltaX & 1) != 0 && ((!((sourceX & 1) != 0) && sourceY < targetY) || (!((targetX & 1) != 0) && targetY < sourceY)))
            {
                deltaY += 1;
            }

            if (deltaY > half)
            {
                result += deltaY - half;
            }
        }

        return result;
    }

    internal static int HexToRadius(int hexX, int hexY)
    {
        int deltaX = Math.Abs(hexX);
        int deltaY = Math.Abs(hexY);
        int result;
        if (deltaY >= deltaX)
        {
            bool isRoundedUp = (deltaX & 1) != 0 && (hexY > 0 || (!((hexX & 1) != 0) && hexY < 0));
            return isRoundedUp ? ((deltaX + 1) >>> 1) + deltaY : (deltaX >>> 1) + deltaY;
        }
        else
        {
            result = deltaX;
            int half = (deltaX + 1) >>> 1;
            if ((deltaX & 1) != 0 && (hexY > 0 || (!((hexX & 1) != 0) && hexY < 0)))
            {
                deltaY += 1;
            }

            if (deltaY > half)
            {
                result += deltaY - half;
            }
        }

        return result;
    }

    internal static void HexToHV(int hexX, int hexY, out int hAxis, out int vAxis)
    {
        hAxis = HexToH(hexX, hexY);
        vAxis = HexToV(hexX, hexY);
    }

    internal static int HexToHexNumber(int hexX, int hexY)
    {
        int radius = HexToRadius(hexX, hexY);
        if (radius != 0)
        {
            HexToHV(hexX, hexY, out int hAxis, out int vAxis);
            int side;
            int position;
            if (radius == hAxis)
            {
                side = 0;
                position = vAxis + radius;
            }
            else
            {
                if (radius == vAxis)
                {
                    side = 2;
                    position = -hAxis;
                }
                else
                {
                    if (-radius == hAxis)
                    {
                        side = 3;
                        position = -vAxis + radius;
                    }
                    else
                    {
                        if (-radius == vAxis)
                        {
                            side = 5;
                            position = hAxis;
                        }
                        else
                        {
                            if (radius == hexX)
                            {
                                side = 1;
                                position = ((hexX + 1) / 2) + hexY;
                            }
                            else
                            {
                                if (radius == -hexX)
                                {
                                    side = 4;
                                    position = -hexY - (hexX / 2);
                                }
                                else
                                {
                                    throw new ArithmeticException("arithemetic error!");
                                }
                            }
                        }
                    }
                }
            }

            return position + ((radius - 1) * radius * 3) + 1 + (side * radius);
        }
        else
        {
            return 0;
        }
    }

    internal static int DeltaHexToHexNumber(int sourceX, int sourceY, int targetX, int targetY)
    {
        TranslateHex(sourceX, sourceY, 0, 0, targetX, targetY, out targetX, out targetY);
        return HexToHexNumber(targetX, targetY);
    }

    internal static int DeltaHexToHexNumberFast(int sourceX, int sourceY, int targetX, int targetY)
    {
        return sourceX == targetX
            ? targetY < sourceY ? 1 : targetY > sourceY ? 4 : 0
            : !((sourceX & 1) != 0) ? targetX < sourceX ? targetY < sourceY ? 6 : 5 : targetY < sourceY ? 2 : 3 : targetX < sourceX ? targetY > sourceY ? 5 : 6 : targetY > sourceY ? 3 : 2;
    }

    internal static void HexToPixel(int hexX, int hexY, out int pixelX, out int pixelY)
    {
        pixelX = (hexX * 32) + 8;
        pixelY = (hexY * 32) + ((hexX & 1) * 16);
    }

    internal static int HexToHexDirection(int hexX, int hexY)
    {
        int hAxis = HexToH(hexX, hexY);
        return hAxis > 0
            ? hexX < 0 ? 6 : HexToV(hexX, hexY) < 0 ? 1 : 2
            : hAxis < 0 ? hexX > 0 ? 3 : HexToV(hexX, hexY) > 0 ? 4 : 5 : hexX < 0 ? 6 : hexX > 0 ? 3 : 0;
    }

    internal static int DeltaHexToHexDirection(int sourceX, int sourceY, int targetX, int targetY)
    {
        targetX -= sourceX;
        targetY -= sourceY;
        if ((targetX & 1) != 0 && (sourceX & 1) != 0)
        {
            targetY -= 1;
        }

        return HexToHexDirection(targetX, targetY);
    }
}
