// Translated from DisplayC.pas.
using Aow.Rtl;
using static Aow.Rtl.DelphiRounding;

namespace Aow.Game.Draw;

// The display controller. TAbstractDC declared 35 virtual methods, all abstract but GetSurface and
// BlitInvalidatedSurface, and TDisplayCtrl implemented the other 33 as the common part of the
// display controllers. FLastFrameTime, FFrameCount (Word), FStatus, FDisplay, FPrimarySurfaceRgn
// (the output rectangle), FInvMatrix, FRealizePalet, FLastVBTime
public partial class DisplayController(Component? owner) : Component(owner)
{

    // DisplayC.pas:554
    // An activated controller has a surface for each index that its display uses, and the blits below run only then.
    public virtual Surface? GetSurface(int index) => null;

    // DisplayC.pas:562
    // { Blits the invalidated blocks of back surface Index to the primary surface: every block the
    //   matrix marks is merged with its marked neighbours (GetInvalidBlockSize) into one rectangle, and
    //   the marks count down, so a block is blitted once per back surface. }
    public virtual DisplayControllerError BlitInvalidatedSurface(int index)
    {
        DisplayControllerError result;
        Rect clipRectangle = default;
        Rect sourceRectangle = default;
        Rect destinationRectangle = default;
        if (InvalidMatrix is not null)
        {
            result = DisplayControllerError.Ok;
            Matrix invalidMatrix = InvalidMatrix;
            Matrix unmergedMatrix = new(InvalidMatrix.Width, invalidMatrix.Height);
            for (int blockX = 0, lastBlockX = InvalidMatrix.Width - 1; blockX <= lastBlockX; blockX++)
            {
                for (int blockY = 0, lastBlockY = InvalidMatrix.Height - 1; blockY <= lastBlockY; blockY++)
                {
                    if (InvalidMatrix.GetValue(blockX.TruncateToByte(), blockY.TruncateToByte()) != 0)
                    {
                        unmergedMatrix.SetValue(blockX.TruncateToByte(), blockY.TruncateToByte(), value: 1);
                    }
                }
            }

            clipRectangle.Left = 0;
            clipRectangle.Right = GetSurface(1)!.Width;
            clipRectangle.Top = 0;
            clipRectangle.Bottom = GetSurface(1)!.Height;
            int columnCount = default;
            int rowCount = default;
            for (int blockY = 0, lastBlockY = unmergedMatrix.Height - 1; blockY <= lastBlockY; blockY++)
            {
                for (int blockX = 0, lastBlockX = unmergedMatrix.Width - 1; blockX <= lastBlockX; blockX++)
                {
                    if (result >= 0)
                    {
                        int mark = InvalidMatrix.GetValue(blockX.TruncateToByte(), blockY.TruncateToByte());
                        if (mark != 0)
                        {
                            InvalidMatrix.SetValue(blockX.TruncateToByte(), blockY.TruncateToByte(), value: (mark - 1).TruncateToByte());
                        }

                        if (unmergedMatrix.GetValue(blockX.TruncateToByte(), blockY.TruncateToByte()) != 0)
                        {
                            _ = GetInvalidBlockSize(blockX, blockY, matrix: unmergedMatrix, ref columnCount, ref rowCount);
                            _ = sourceRectangle.Left;
                            _ = sourceRectangle.Top;
                            GetPixelPositionOfBlock(blockX, blockY, rectangle: clipRectangle, out int sourceLeft, out int sourceTop, blockWidth: out int blockWidth, blockHeight: out int blockHeight);
                            sourceRectangle.Left = sourceLeft;
                            sourceRectangle.Top = sourceTop;
                            int lastBlockPixelX;
                            int lastBlockPixelY;
                            if (columnCount > 1 || rowCount > 1)
                            {
                                GetPixelPositionOfBlock(blockX + columnCount - 1, blockY + rowCount - 1, rectangle: clipRectangle, out lastBlockPixelX, out lastBlockPixelY, blockWidth: out blockWidth, blockHeight: out blockHeight);
                                sourceRectangle.Right = lastBlockPixelX + blockWidth;
                                sourceRectangle.Bottom = lastBlockPixelY + blockHeight;
                            }
                            else
                            {
                                sourceRectangle.Right = sourceRectangle.Left + blockWidth;
                                sourceRectangle.Bottom = sourceRectangle.Top + blockHeight;
                            }

                            Rect primarySurfaceRegion = GetPrimarySurfaceRegion();
                            _ = destinationRectangle.Left;
                            _ = destinationRectangle.Top;
                            GetPixelPositionOfBlock(blockX, blockY, rectangle: primarySurfaceRegion, out int destinationLeft, out int destinationTop, blockWidth: out blockWidth, blockHeight: out blockHeight);
                            destinationRectangle.Left = destinationLeft;
                            destinationRectangle.Top = destinationTop;
                            Rect primarySurfaceRegion2 = GetPrimarySurfaceRegion();
                            destinationRectangle.Left += primarySurfaceRegion2.Left;
                            Rect primarySurfaceRegion3 = GetPrimarySurfaceRegion();
                            destinationRectangle.Top += primarySurfaceRegion3.Top;
                            if (columnCount > 1 || rowCount > 1)
                            {
                                Rect primarySurfaceRegion4 = GetPrimarySurfaceRegion();
                                GetPixelPositionOfBlock(blockX + columnCount - 1, blockY + rowCount - 1, rectangle: primarySurfaceRegion4, out lastBlockPixelX, out lastBlockPixelY, blockWidth: out blockWidth, blockHeight: out blockHeight);
                                Rect primarySurfaceRegion5 = GetPrimarySurfaceRegion();
                                destinationRectangle.Right = lastBlockPixelX + blockWidth + primarySurfaceRegion5.Left;
                                Rect primarySurfaceRegion6 = GetPrimarySurfaceRegion();
                                destinationRectangle.Bottom = lastBlockPixelY + blockHeight + primarySurfaceRegion6.Top;
                            }
                            else
                            {
                                destinationRectangle.Right = destinationRectangle.Left + blockWidth;
                                destinationRectangle.Bottom = destinationRectangle.Top + blockHeight;
                            }

                            Surface surface = GetSurface(0)!;
                            result = (DisplayControllerError)GetSurface(index)!.BlitStretch(surface, sourceRectangle: sourceRectangle, destinationRectangle: destinationRectangle);
                            for (int columnOffset = 0, lastColumnOffset = columnCount - 1; columnOffset <= lastColumnOffset; columnOffset++)
                            {
                                for (int rowOffset = 0, lastRowOffset = rowCount - 1; rowOffset <= lastRowOffset; rowOffset++)
                                {
                                    unmergedMatrix.SetValue((blockX + columnOffset).TruncateToByte(), (blockY + rowOffset).TruncateToByte(), value: 0);
                                }
                            }
                        }
                    }
                }
            }
        }
        else
        {
            return DisplayControllerError.Failed;
        }

        return result;
    }

    private int _lastFrameTime;
    private int _frameCount;

    internal DisplayControllerStatuses Status { get; private protected set; }

    // Activate sets it and Deactivate clears it. The frame loop asks only an activated controller.
    private CustomDisplay? _display;

    internal Rect PrimarySurfaceRegion { get; private set; }

    // Dispose clears it, and no surface is invalidated after that.
    private Matrix? _invalidMatrix = new(4, 4);

    // DisplayC.pas:1031
    public override void Dispose()
    {
        if (Status.Contains(DisplayControllerStatuses.Activated))
        {
            _ = Deactivate();
        }

        _invalidMatrix?.Dispose();
        _invalidMatrix = null;

        base.Dispose();
    }

    // DisplayC.pas:634
    public virtual Matrix? InvalidMatrix => _invalidMatrix;

    // DisplayC.pas:639
    public virtual int SurfaceCount => Display is null ? 0 : (int)Display.BufferingScheme;

    // DisplayC.pas:647
    public virtual DisplayControllerError BlitSurface(int index)
    {
        Rect primarySurfaceRegion = GetPrimarySurfaceRegion();
        Surface surface = GetSurface(0)!;
        return (DisplayControllerError)GetSurface(index)!.BlitStretch(surface, sourceRectangle: default, destinationRectangle: primarySurfaceRegion);
    }

    // DisplayC.pas:652
    public virtual DisplayControllerError FlipSurface(int index)
    {
        Rect primarySurfaceRegion = GetPrimarySurfaceRegion();
        Surface surface = GetSurface(0)!;
        DisplayControllerError result = (DisplayControllerError)GetSurface(index)!.BlitStretch(surface, sourceRectangle: default, destinationRectangle: primarySurfaceRegion);
        return result.IsSuccess() ? DisplayControllerError.NoFlip : result;
    }

    // DisplayC.pas:660
    // { Bug kept from the original: the result of Resize is ignored, so Result stays 0. }
    public virtual DisplayControllerError ResizeBackSurfaces(int width, int height)
        /* TODO: Implement Controls.Color in the platform or editor service. */
        => throw new NotImplementedException();

    // DisplayC.pas:675
    public virtual void SetPrimarySurfaceRegion(in Rect region) => PrimarySurfaceRegion = region;

    // DisplayC.pas:680
    // The original returns @FPrimarySurfaceRgn, which is never nil.
    public virtual Rect GetPrimarySurfaceRegion() => PrimarySurfaceRegion;

    // DisplayC.pas:685
    public virtual DisplayControllerStatuses GetStatus() => Status;

    // DisplayC.pas:690
    public virtual int HPalette => 0;

    // DisplayC.pas:710
    public virtual CustomDisplay? Display => _display;

    // DisplayC.pas:720
    public virtual void WindowRecreated()
    {
    }

    // DisplayC.pas:734
    public virtual DisplayControllerError Activate(CustomDisplay display)
    {
        if (!Status.Contains(DisplayControllerStatuses.Activated))
        {
            _display = display;
            Status |= DisplayControllerStatuses.Activated;
            _display.CurrentFrameRate = _display.FrameRate;
            InvalidateAll();
            return DisplayControllerError.Ok;
        }
        else
        {
            return DisplayControllerError.Activated;
        }
    }

    // DisplayC.pas:748
    public virtual DisplayControllerError Deactivate()
    {
        if (Status.Contains(DisplayControllerStatuses.Activated))
        {
            Status &= ~DisplayControllerStatuses.Activated;
            _ = (_display?.DeactivateDisplayController());
            _display = null;
        }
        else
        {
            return DisplayControllerError.NotActivated;
        }

        return DisplayControllerError.Ok;
    }

    // DisplayC.pas:762
    public virtual DisplayControllerError SupportDisplayMode(CustomDisplay display) => DisplayControllerError.NotSupported;

    // DisplayC.pas:767
    public virtual DisplayControllerError SetPalette(Palette palette) => DisplayControllerError.NotSupported;

    // DisplayC.pas:772
    public void RealizePalette()
    {
        if (_display!.Status.Contains(DisplayStatuses.FrameLoopActive))
        {
        }
        else
        {
            _ = RealizePaletteNow();
        }
    }

    // DisplayC.pas:780
    public virtual DisplayControllerError RealizePaletteNow() => DisplayControllerError.NotSupported;

    // DisplayC.pas:787
    // { The mouse position in the display, or -1, -1 when the mouse is outside or another window has
    //   captured it. }
    public virtual void GetMousePosition(ref int x, ref int y)
        /* TODO: Implement Windows.GetCapture in the platform or editor service. */
        => throw new NotImplementedException();

    // DisplayC.pas:830
    public virtual DisplayControllerError Hide()
    {
        Status &= ~DisplayControllerStatuses.Visible;
        return DisplayControllerError.Ok;
    }

    // DisplayC.pas:836
    public virtual DisplayControllerError Show()
    {
        Status |= DisplayControllerStatuses.Visible;
        return DisplayControllerError.Ok;
    }

    // DisplayC.pas:842
    public virtual Palette? GetPalette() => null;

    // DisplayC.pas:873
    public virtual void InitializeInvalidMatrix(int width, int height)
    {
        _invalidMatrix?.Dispose();

        _invalidMatrix = new Matrix(width, height);
    }

    // DisplayC.pas:880
    public virtual void InvalidateAll()
    {
        if (_invalidMatrix is not null)
        {
            for (int blockX = 0, lastBlockX = _invalidMatrix.Width - 1; blockX <= lastBlockX; blockX++)
            {
                for (int blockY = 0, lastBlockY = _invalidMatrix.Height - 1; blockY <= lastBlockY; blockY++)
                {
                    _invalidMatrix.SetValue(blockX.TruncateToByte(), blockY.TruncateToByte(), value: 1);
                }
            }
        }
    }

    // DisplayC.pas:894
    // { The size of the largest rectangle of marked blocks with its top left corner at blockX, blockY, grown
    //   first downwards (rows of shrinking width) and then to the right (columns of shrinking
    //   height); columnCount and rowCount get its size in blocks, the result is its area. }
    public virtual int GetInvalidBlockSize(int blockX, int blockY, Matrix matrix, ref int columnCount, ref int rowCount)
    {
        // startIndex and index are indexes into Matrix.FData.
        int startIndex = blockX + (matrix.Width * blockY);
        if (matrix.Data[startIndex] != 0)
        {
            int downHeight = 0;
            int index = startIndex;
            int downWidth = matrix.Width - blockX;
            int downArea = 0;
            int remainingCount;
            int runLength;
            bool hasGrown;
            do
            {
                remainingCount = downWidth;
                runLength = 0;
                while (remainingCount != 0 && matrix.Data[index + runLength] != 0)
                {
                    runLength += 1;
                    remainingCount -= 1;
                }

                hasGrown = runLength * downHeight >= downArea;
                if (hasGrown)
                {
                    downHeight += 1;
                    index += matrix.Width;
                    downWidth = runLength;
                    downArea = downHeight * runLength;
                }
            }
            while (!(!hasGrown || downHeight + blockY == matrix.Height));
            rowCount = downHeight;
            columnCount = downWidth;
            int rightWidth = 0;
            index = startIndex;
            int rightHeight = matrix.Height - blockY;
            int rightArea = 0;
            do
            {
                remainingCount = rightHeight;
                runLength = 0;
                int offset = 0;
                while (remainingCount != 0 && matrix.Data[index + offset] != 0)
                {
                    runLength += 1;
                    remainingCount -= 1;
                    offset += matrix.Width;
                }

                hasGrown = runLength * rightWidth >= rightArea;
                if (hasGrown)
                {
                    index += 1;
                    rightWidth += 1;
                    rightHeight = runLength;
                    rightArea = rightWidth * rightHeight;
                }
            }
            while (!(!hasGrown || rightWidth + blockX == matrix.Width));
            if (rightArea > downArea)
            {
                columnCount = rightWidth;
                rowCount = rightHeight;
                return rightArea;
            }
            else
            {
                return downArea;
            }
        }
        else
        {
            return 0;
        }
    }

    // DisplayC.pas:964
    public virtual void GetPixelPositionOfBlock(int blockX, int blockY, Rect rectangle, out int pixelX, out int pixelY, out int blockWidth, out int blockHeight)
    {
        Matrix matrix = _invalidMatrix!;
        int width = (rectangle.Right - rectangle.Left + matrix.Width - 1) / matrix.Width;
        int height = (rectangle.Bottom - rectangle.Top + matrix.Height - 1) / matrix.Height;
        pixelX = width * blockX;
        pixelY = height * blockY;
        blockWidth = width;
        blockHeight = height;
    }

    // DisplayC.pas:976
    public virtual void GetBlockPositionOfPixel(int pixelX, int pixelY, Rect rectangle, out int blockX, out int blockY)
    {
        Matrix matrix = _invalidMatrix!;
        int blockWidth = (rectangle.Right - rectangle.Left + 1 + matrix.Width - 1) / matrix.Width;
        int blockHeight = (rectangle.Bottom - rectangle.Top + 1 + matrix.Height - 1) / matrix.Height;
        blockX = (pixelX - rectangle.Left) / blockWidth;
        blockY = (pixelY - rectangle.Top) / blockHeight;
    }

    // DisplayC.pas:988
    // { Marks the blocks of the pixel rectangle x, y, width, height with mark. Bug kept from the original:
    //   the range test checks bottomBlock >= 0 where rightBlock >= 0 was meant (and topBlock twice). }
    public void InvalidateWindowWithValue(int x, int y, int width, int height, int mark)
    {
        Rect surfaceRectangle = default;
        if (_invalidMatrix is not null)
        {
            Matrix matrix = _invalidMatrix;
            surfaceRectangle.Left = 0;
            surfaceRectangle.Right = GetSurface(1)!.Width;
            surfaceRectangle.Top = 0;
            surfaceRectangle.Bottom = GetSurface(1)!.Height;
            GetBlockPositionOfPixel(x, y, rectangle: surfaceRectangle, out int leftBlock, out int topBlock);
            GetBlockPositionOfPixel(x + width, y + height, rectangle: surfaceRectangle, out int rightBlock, out int bottomBlock);
            if (matrix.Width > leftBlock && matrix.Height > topBlock && bottomBlock >= 0 && topBlock >= 0)
            {
                if (leftBlock < 0)
                {
                    leftBlock = 0;
                }

                if (topBlock < 0)
                {
                    topBlock = 0;
                }

                if (matrix.Width <= rightBlock)
                {
                    rightBlock = matrix.Width - 1;
                }

                if (matrix.Height <= bottomBlock)
                {
                    bottomBlock = matrix.Height - 1;
                }

                x = leftBlock;
                int last = rightBlock;
                for (; x <= last; x += 1)
                {
                    y = topBlock;
                    int limit = bottomBlock;
                    for (; y <= limit; y += 1)
                    {
                        matrix.SetValue(x.TruncateToByte(), y.TruncateToByte(), value: mark);
                    }
                }
            }
        }
    }

    // DisplayC.pas:1020
    public virtual void Invalidate(int x, int y, int width, int height) => InvalidateWindowWithValue(x, y, width, height, mark: 1);

    // DisplayC.pas:1043
    public int CurrentFrameRate => _display!.CurrentFrameRate;

    // DisplayC.pas:1049
    // { Counts frames; every 5 frames the frame rate is measured. }
    public virtual void NewFrame()
    {
        if (_frameCount >= 5)
        {
            int now = PixelFormats.ElapsedMilliseconds;
            _display!.CurrentFrameRate = Round((double)5_000 / (now - _lastFrameTime + 1));
            _frameCount = 0;
            _lastFrameTime = now;
        }

        _frameCount = (_frameCount + 1).TruncateToUInt16();
    }

    // DisplayC.pas:1063
    public virtual void ShowFrameRate()
    {
    }
}
