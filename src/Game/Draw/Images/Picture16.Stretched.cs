
using Aow.Graphics;
using Aow.Rtl;

namespace Aow.Game.Draw.Images;

public partial class Picture16
{
    public override void ShowOpaqueStretched(in Rect rectangle, in LockedSurface lockedSurface)
    {
        Span<int> rowTable;
        Span<int> columnTable;
        int width = rectangle.Right - rectangle.Left;
        int height = rectangle.Bottom - rectangle.Top;
        if (width > 0 && height > 0)
        {
            float xScale = (float)((double)width / DataWidth);
            float yScale = (float)((double)height / Height);
            int left = rectangle.Left;
            int skippedColumnCount;
            if (left < lockedSurface.ClipRectangle.Left)
            {
                skippedColumnCount = lockedSurface.ClipRectangle.Left - left;
                left += skippedColumnCount;
            }
            else
            {
                skippedColumnCount = 0;
            }

            int top = rectangle.Top;
            int skippedRowCount;
            if (top < lockedSurface.ClipRectangle.Top)
            {
                skippedRowCount = lockedSurface.ClipRectangle.Top - top;
                top += skippedRowCount;
            }
            else
            {
                skippedRowCount = 0;
            }

            int right = rectangle.Right;
            int overhang;
            if (right > lockedSurface.ClipRectangle.Right)
            {
                overhang = right - lockedSurface.ClipRectangle.Right;
                right -= overhang;
            }

            int bottom = rectangle.Bottom;
            if (bottom > lockedSurface.ClipRectangle.Bottom)
            {
                overhang = bottom - lockedSurface.ClipRectangle.Bottom;
                bottom -= overhang;
            }

            width = right - left;
            height = bottom - top;
            if (width > 0 && height > 0)
            {
                SurfaceView destination = lockedSurface.View((left * 2) + (lockedSurface.Pitch * top));
                // One table of height row offsets followed by width columns, as the original's GetMem.
                int[] tables = new int[width + height];
                rowTable = tables.AsSpan(0, length: height);
                columnTable = tables.AsSpan(height, length: width);
                int xStep = DelphiRounding.Round((double)65_535 / xScale);
                int xPosition = skippedColumnCount != 0 ? DelphiRounding.Round((double)((double)skippedColumnCount / xScale) * 65_535) : 0;

                int sourceIndex;
                for (int i = 0; i <= width - 1; i++)
                {
                    sourceIndex = xPosition >>> 16;
                    if (sourceIndex >= DataWidth)
                    {
                        sourceIndex = DataWidth - 1;
                    }

                    columnTable[i] = sourceIndex;
                    xPosition += xStep;
                }

                int yStep = DelphiRounding.Round((double)65_535 / yScale);
                int yPosition = skippedRowCount != 0 ? DelphiRounding.Round((double)((double)skippedRowCount / yScale) * 65_535) : 0;

                if (!DataLoaded)
                {
                    LoadDiscardableImageData();
                    for (int i = 0; i <= height - 1; i++)
                    {
                        sourceIndex = yPosition >>> 16;
                        if (sourceIndex >= DataHeight)
                        {
                            sourceIndex = DataHeight - 1;
                        }

                        rowTable[i] = sourceIndex * _pitch;
                        yPosition += yStep;
                    }

                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        BlitStretched16(View, rowTable, columnTable, destination, width, height);
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        BlitStretched16(View, rowTable, columnTable, destination, width, height);
                    }

                    ReleaseAfterDraw();
                }
                else
                {
                    for (int i = 0; i <= height - 1; i++)
                    {
                        sourceIndex = yPosition >>> 16;
                        if (sourceIndex >= DataHeight)
                        {
                            sourceIndex = DataHeight - 1;
                        }

                        rowTable[i] = sourceIndex * _pitch;
                        yPosition += yStep;
                    }

                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        BlitStretched16(View, rowTable, columnTable, destination, width, height);
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        BlitStretched16(View, rowTable, columnTable, destination, width, height);
                    }
                }
            }
        }
    }

    public override void ShowBlendedStretched(in Rect rectangle, in LockedSurface lockedSurface, BlendTable table)
    {
        Span<int> rowTable;
        Span<int> columnTable;
        int width = rectangle.Right - rectangle.Left;
        int height = rectangle.Bottom - rectangle.Top;
        if (width > 0 && height > 0)
        {
            float xScale = (float)((double)width / DataWidth);
            float yScale = (float)((double)height / Height);
            int left = rectangle.Left;
            int skippedColumnCount;
            if (left < lockedSurface.ClipRectangle.Left)
            {
                skippedColumnCount = lockedSurface.ClipRectangle.Left - left;
                left += skippedColumnCount;
            }
            else
            {
                skippedColumnCount = 0;
            }

            int top = rectangle.Top;
            int skippedRowCount;
            if (top < lockedSurface.ClipRectangle.Top)
            {
                skippedRowCount = lockedSurface.ClipRectangle.Top - top;
                top += skippedRowCount;
            }
            else
            {
                skippedRowCount = 0;
            }

            int right = rectangle.Right;
            int overhang;
            if (right > lockedSurface.ClipRectangle.Right)
            {
                overhang = right - lockedSurface.ClipRectangle.Right;
                right -= overhang;
            }

            int bottom = rectangle.Bottom;
            if (bottom > lockedSurface.ClipRectangle.Bottom)
            {
                overhang = bottom - lockedSurface.ClipRectangle.Bottom;
                bottom -= overhang;
            }

            width = right - left;
            height = bottom - top;
            if (width > 0 && height > 0)
            {
                SurfaceView destination = lockedSurface.View((left * 2) + (lockedSurface.Pitch * top));
                // One table of height row offsets followed by width columns, as the original's GetMem.
                int[] tables = new int[width + height];
                rowTable = tables.AsSpan(0, length: height);
                columnTable = tables.AsSpan(height, length: width);
                int xStep = DelphiRounding.Round((double)65_535 / xScale);
                int xPosition = skippedColumnCount != 0 ? DelphiRounding.Round((double)((double)skippedColumnCount / xScale) * 65_535) : 0;

                int sourceIndex;
                for (int i = 0; i <= width - 1; i++)
                {
                    sourceIndex = xPosition >>> 16;
                    if (sourceIndex >= DataWidth)
                    {
                        sourceIndex = DataWidth - 1;
                    }

                    columnTable[i] = sourceIndex;
                    xPosition += xStep;
                }

                int yStep = DelphiRounding.Round((double)65_535 / yScale);
                int yPosition = skippedRowCount != 0 ? DelphiRounding.Round((double)((double)skippedRowCount / yScale) * 65_535) : 0;

                if (!DataLoaded)
                {
                    LoadDiscardableImageData();
                    for (int i = 0; i <= height - 1; i++)
                    {
                        sourceIndex = yPosition >>> 16;
                        if (sourceIndex >= DataHeight)
                        {
                            sourceIndex = DataHeight - 1;
                        }

                        rowTable[i] = sourceIndex * _pitch;
                        yPosition += yStep;
                    }

                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        switch (lockedSurface.PixelFormatId)
                        {
                            case PixelFormat.Rgb555:
                                BlendStretched555(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.Rgb565:
                                BlendStretched565(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.None:
                            case PixelFormat.Pal8:
                            case PixelFormat.Argb1555:
                            case PixelFormat.Rgb24:
                            case PixelFormat.Bgr24:
                            case PixelFormat.Rgb32:
                            case PixelFormat.Xrgb32:
                            default:
                                break;
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        switch (lockedSurface.PixelFormatId)
                        {
                            case PixelFormat.Rgb555:
                                BlendStretched555(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.Rgb565:
                                BlendStretched565(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.None:
                            case PixelFormat.Pal8:
                            case PixelFormat.Argb1555:
                            case PixelFormat.Rgb24:
                            case PixelFormat.Bgr24:
                            case PixelFormat.Rgb32:
                            case PixelFormat.Xrgb32:
                            default:
                                break;
                        }
                    }

                    ReleaseAfterDraw();
                }
                else
                {
                    for (int i = 0; i <= height - 1; i++)
                    {
                        sourceIndex = yPosition >>> 16;
                        if (sourceIndex >= DataHeight)
                        {
                            sourceIndex = DataHeight - 1;
                        }

                        rowTable[i] = sourceIndex * _pitch;
                        yPosition += yStep;
                    }

                    if (lockedSurface.PixelFormatId == PixelFormatId)
                    {
                        switch (lockedSurface.PixelFormatId)
                        {
                            case PixelFormat.Rgb555:
                                BlendStretched555(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.Rgb565:
                                BlendStretched565(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.None:
                            case PixelFormat.Pal8:
                            case PixelFormat.Argb1555:
                            case PixelFormat.Rgb24:
                            case PixelFormat.Bgr24:
                            case PixelFormat.Rgb32:
                            case PixelFormat.Xrgb32:
                            default:
                                break;
                        }
                    }
                    else
                    {
                        if (RemapToPixelFormat(lockedSurface.PixelFormatId) != GraphicsResult.Ok)
                        {
                            throw new NotSupportedException("Surface pixel format not supported!");
                        }

                        switch (lockedSurface.PixelFormatId)
                        {
                            case PixelFormat.Rgb555:
                                BlendStretched555(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.Rgb565:
                                BlendStretched565(View, rowTable, columnTable, destination, width, height, table: table.Bytes);
                                break;
                            case PixelFormat.None:
                            case PixelFormat.Pal8:
                            case PixelFormat.Argb1555:
                            case PixelFormat.Rgb24:
                            case PixelFormat.Bgr24:
                            case PixelFormat.Rgb32:
                            case PixelFormat.Xrgb32:
                            default:
                                break;
                        }
                    }
                }
            }
        }
    }
}
