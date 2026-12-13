#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWVScroll.pas.
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.UI.Controls;

// the vertical scroll bar, the decrement button at the top and the increment button at the
// bottom
public sealed partial class VerticalScrollBar(Component owner) : ScrollBar(owner)
{

    // AoWVScroll.pas:408
    // { SetSize takes the width from the images and sizes the track and the tab: the tab of a line is
    //   proportional to the visible part of the range, but no shorter than its two end images }
    public override void SetSize()
    {
        PositionCount = Max - Min + 1;
        if (PositionCount < NumberVisible)
        {
            SetNumberVisibleUnclamped(PositionCount);
        }

        switch (ScrollType)
        {
            case Style.Scroll:
                SetWinWidthWithoutInvalidate(ImageLibraryTileBack[ImageLibraryIndexBack].Width);
                LibraryImage imageLibraryImageDecrementHeight = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                LibraryImage imageLibraryImageIncrementHeight = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                if (imageLibraryImageDecrementHeight.Height + imageLibraryImageIncrementHeight.Height > WinHeight)
                {
                    LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                    LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                    SetWinHeightWithoutInvalidate(imageLibraryImageDecrement.Height + imageLibraryImageIncrement.Height);
                }

                LibraryImage imageLibraryImageDecrement2 = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                LibraryImage imageLibraryImageIncrement2 = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                TrackLength = WinHeight - imageLibraryImageDecrement2.Height - imageLibraryImageIncrement2.Height;
                if (TrackLength < 1)
                {
                    TrackLength = 1;
                }

                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ThumbImage[ThumbImageIndex].Height;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbStripHeight = ThumbStrip[ThumbImageIndex];
                        LibraryImage thumbStrip = ThumbStrip[ThumbImageIndex + 2];
                        if (ThumbLength < thumbStripHeight.Height + thumbStrip.Height)
                        {
                            LibraryImage imageLibraryLineTab2 = ThumbStrip[ThumbImageIndex];
                            LibraryImage imageLibraryLineTab3 = ThumbStrip[ThumbImageIndex + 2];
                            ThumbLength = imageLibraryLineTab2.Height + imageLibraryLineTab3.Height;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.Slider:
                SetWinWidthWithoutInvalidate(ImageLibraryLineBack[ImageLibraryIndexBack].Width);
                TrackLength = WinHeight;
                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ThumbImage[ThumbImageIndex].Height;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbStripHeight = ThumbStrip[ThumbImageIndex];
                        LibraryImage thumbStrip = ThumbStrip[ThumbImageIndex + 2];
                        if (ThumbLength < thumbStripHeight.Height + thumbStrip.Height)
                        {
                            LibraryImage imageLibraryLineTab2 = ThumbStrip[ThumbImageIndex];
                            LibraryImage imageLibraryLineTab3 = ThumbStrip[ThumbImageIndex + 2];
                            ThumbLength = imageLibraryLineTab2.Height + imageLibraryLineTab3.Height;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.IncrementDecrement:
                SetWinWidthWithoutInvalidate(ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp].Width);
                LibraryImage imageLibraryImageDecrement3 = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                LibraryImage imageLibraryImageIncrement3 = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                SetWinHeightWithoutInvalidate(imageLibraryImageDecrement3.Height + imageLibraryImageIncrement3.Height);
                break;
            default:
                break;
        }

        if (Position + NumberVisible > PositionCount)
        {
            SetPositionUnclamped(PositionCount - NumberVisible);
        }

        base.SetSize();
    }

    // AoWVScroll.pas:457
    // { Draw draws the buttons (pressed while held), the background and the tab. The top of the
    //   increment button is computed from the height of its pressed image in both states (original) }
    public override void Draw(LockedSurface lockedSurface)
    {
        try
        {
            if (Valid && Visible)
            {
                RaisePreDraw(surfDesc: lockedSurface);

                int thumbPosition;
                switch (ScrollType)
                {
                    case Style.Scroll:
                        if (HeldPart == 4 && HeldUpdateCount > 0)
                        {
                            LibraryImage imageLibraryImageIncrementHeight = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrement.Height, WinWidth, imageLibraryImageIncrementHeight.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                            LibraryImage imageLibraryImageIncrementHeight = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrementHeight.Height, WinWidth, imageLibraryImageIncrement.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementUp, area: rectangle, ref lockedSurface);
                        }

                        if (HeldPart == 1 && HeldUpdateCount > 0)
                        {
                            LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, imageLibraryImageDecrement.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, imageLibraryImageDecrement.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementUp, area: rectangle, ref lockedSurface);
                        }

                        LibraryImage imageLibraryTileBack = ImageLibraryTileBack[ImageLibraryIndexBack];
                        LibraryImage imageLibraryImageDecrementHeight = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                        SizedRectangle rectangle2 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + imageLibraryImageDecrementHeight.Height, imageLibraryTileBack.Width, TrackLength);
                        ImageLibraryTileBack.DrawTiled(ImageLibraryIndexBack, area: rectangle2, ref lockedSurface);
                        thumbPosition = TrackLength * Position / PositionCount;
                        if (ThumbLength + thumbPosition > TrackLength)
                        {
                            thumbPosition = TrackLength - ThumbLength;
                        }

                        switch (ThumbStyle)
                        {
                            case ScrollBarThumbStyle.Icon:
                                LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                                SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + imageLibraryImageDecrement.Height + thumbPosition, WinWidth, ThumbLength);
                                ThumbImage.DrawTiled(ThumbImageIndex, area: rectangle, ref lockedSurface);
                                break;
                            case ScrollBarThumbStyle.Bar:
                                LibraryImage imageLibraryImageDecrement2 = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                                SizedRectangle rectangle3 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + imageLibraryImageDecrement2.Height + thumbPosition, WinWidth, ThumbLength);
                                ThumbStrip.DrawVerticalStrip(ThumbImageIndex, area: rectangle3, ref lockedSurface);
                                break;
                            default:
                                break;
                        }

                        break;
                    case Style.Slider:
                        SizedRectangle rectangle4 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, WinHeight);
                        ImageLibraryLineBack.DrawVerticalStrip(ImageLibraryIndexBack, area: rectangle4, ref lockedSurface);
                        thumbPosition = TrackLength * Position / PositionCount;
                        if (ThumbLength + thumbPosition > TrackLength)
                        {
                            thumbPosition = TrackLength - ThumbLength;
                        }

                        switch (ThumbStyle)
                        {
                            case ScrollBarThumbStyle.Icon:
                                SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + thumbPosition, WinWidth, ThumbLength);
                                ThumbImage.DrawTiled(ThumbImageIndex, area: rectangle, ref lockedSurface);
                                break;
                            case ScrollBarThumbStyle.Bar:
                                SizedRectangle rectangle3 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + thumbPosition, WinWidth, ThumbLength);
                                ThumbStrip.DrawVerticalStrip(ThumbImageIndex, area: rectangle3, ref lockedSurface);
                                break;
                            default:
                                break;
                        }

                        break;
                    case Style.IncrementDecrement:
                        if (HeldPart == 4 && HeldUpdateCount > 0)
                        {
                            LibraryImage imageLibraryImageIncrementHeight = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrement.Height, WinWidth, imageLibraryImageIncrementHeight.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                            LibraryImage imageLibraryImageIncrementHeight = ImageLibraryImageIncrement[ImageLibraryIndexIncrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrementHeight.Height, WinWidth, imageLibraryImageIncrement.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementUp, area: rectangle, ref lockedSurface);
                        }

                        if (HeldPart == 1 && HeldUpdateCount > 0)
                        {
                            LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementDown];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, imageLibraryImageDecrement.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, imageLibraryImageDecrement.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementUp, area: rectangle, ref lockedSurface);
                        }

                        break;
                    default:
                        break;
                }

                RaiseDraw(surfDesc: lockedSurface);
            }
        }
        catch (Exception error)
        {
            HostLog.CaughtFailureAtSite(Logger, error: error, text: "Exception during Draw");
            _ = MessageBox(0, text: "Exception during Draw", caption: $"Error - {Name}", flags: 0);
        }
    }

    // AoWVScroll.pas:549
    // { CheckMouseDown: a click on a button steps the position, a click in the track pages towards
    //   the click, a click on the tab starts dragging it (F151 stays 5). The track before the tab ends
    //   at the height of the increment button (original) }
    public override void CheckMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        base.CheckMouseDown(button, shift, X, Y);
        Handled = false;
        if (Visible && X > Window.AbsoluteLeft + WinLeft - 1 && X < Window.AbsoluteLeft + WinLeft + WinWidth && Y > Window.AbsoluteTop + WinTop - 1 && Y < Window.AbsoluteTop + WinTop + WinHeight)
        {
            Handled = true;
            if (button == MouseButton.Left)
            {
                HeldUpdateCount = 1;
                HeldPart = 5;
                int thumbPosition = TrackLength * Position / PositionCount;
                if (thumbPosition + ThumbLength > TrackLength)
                {
                    thumbPosition = TrackLength - ThumbLength;
                }

                if (ScrollType != Style.Slider)
                {
                    LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                    if (Y < Window.AbsoluteTop + WinTop + imageLibraryImageDecrement.Height - 1)
                    {
                        HeldPart = 1;
                        ApplySmallStep(true);
                    }

                    LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                    if (Y > Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrement.Height)
                    {
                        HeldPart = 4;
                        ApplySmallStep(false);
                    }
                }

                if (HeldPart == 5)
                {
                    switch (ScrollType)
                    {
                        case Style.Scroll:
                            LibraryImage imageLibraryImageDecrementHeight = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                            bool condition = Y > Window.AbsoluteTop + WinTop + imageLibraryImageDecrementHeight.Height;
                            if (condition)
                            {
                                LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                                condition = Y < Window.AbsoluteTop + WinTop + thumbPosition + imageLibraryImageIncrement.Height;
                            }

                            if (condition)
                            {
                                LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop - imageLibraryImageDecrement.Height) * PositionCount / TrackLength) + Min;
                                HeldPart = 2;
                                SetPositionUnclamped(Position - LargeChange);
                                if (Min > Position)
                                {
                                    SetPositionUnclamped(Min);
                                }

                                IsDrawn = false;
                                RaiseChange();
                            }

                            LibraryImage imageLibraryImageDecrement2 = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                            bool test = Y > Window.AbsoluteTop + WinTop + imageLibraryImageDecrement2.Height + thumbPosition + ThumbLength;
                            if (test)
                            {
                                LibraryImage imageLibraryImageIncrement = ImageLibraryImageIncrement[ImageLibraryIndexIncrementUp];
                                test = Y < Window.AbsoluteTop + WinTop + WinHeight - imageLibraryImageIncrement.Height;
                            }

                            if (test)
                            {
                                LibraryImage imageLibraryImageDecrement = ImageLibraryImageDecrement[ImageLibraryIndexDecrementUp];
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop - imageLibraryImageDecrement.Height) * PositionCount / TrackLength) + Min;
                                HeldPart = 3;
                                SetPositionUnclamped(Position + LargeChange);
                                if (Max + 1 - NumberVisible < Position)
                                {
                                    SetPositionUnclamped(Max + 1 - NumberVisible);
                                }

                                IsDrawn = false;
                                RaiseChange();
                            }

                            if (HeldPart == 5)
                            {
                                TrackClickTarget = Y - thumbPosition;
                            }

                            break;
                        case Style.Slider:
                            if (Y > Window.AbsoluteTop + WinTop && Y < Window.AbsoluteTop + WinTop + thumbPosition)
                            {
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop) * PositionCount / TrackLength) + Min;
                                HeldPart = 2;
                                SetPositionUnclamped(Position - LargeChange);
                                if (Min > Position)
                                {
                                    SetPositionUnclamped(Min);
                                }

                                IsDrawn = false;
                                RaiseChange();
                            }

                            if (Y > Window.AbsoluteTop + WinTop + thumbPosition + ThumbLength && Y < Window.AbsoluteTop + WinTop + WinHeight)
                            {
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop) * PositionCount / TrackLength) + Min;
                                HeldPart = 3;
                                SetPositionUnclamped(Position + LargeChange);
                                if (Max + 1 - NumberVisible < Position)
                                {
                                    SetPositionUnclamped(Max + 1 - NumberVisible);
                                }

                                IsDrawn = false;
                                RaiseChange();
                            }

                            if (HeldPart == 5)
                            {
                                TrackClickTarget = Y - thumbPosition;
                            }

                            break;
                        case Style.IncrementDecrement:
                        default:
                            break;
                    }
                }
            }

            RaiseMouseDown(button, shift, X, Y);
        }
    }

    // AoWVScroll.pas:661
    public override void CheckMouseUp(MouseButton button, ShiftStates shift, int X, int Y)
    {
        Handled = false;
        if (HeldPart != 0)
        {
            IsDrawn = false;
        }

        HeldUpdateCount = 0;
        HeldPart = 0;
        if (X > Window.AbsoluteLeft + WinLeft - 1 && X < Window.AbsoluteLeft + WinLeft + WinWidth && Y > Window.AbsoluteTop + WinTop - 1 && Y < Window.AbsoluteTop + WinTop + WinHeight)
        {
            Handled = true;
            RaiseMouseUp(button, shift, X, Y);
        }
    }

    // AoWVScroll.pas:680
    // { CheckMouseMove drags the tab }
    public override void CheckMouseMove(ShiftStates shift, int X, int Y)
    {
        base.CheckMouseMove(shift, X, Y);
        Handled = false;
        if (HeldPart == 5 && HeldUpdateCount > 0)
        {
            SetPositionUnclamped(((Y - TrackClickTarget) * PositionCount / TrackLength) + Min);
            if (Position < Min)
            {
                SetPositionUnclamped(Min);
            }

            if (Max + 1 - NumberVisible < Position)
            {
                SetPositionUnclamped(Max + 1 - NumberVisible);
            }

            IsDrawn = false;
            RaiseChange();
        }

        if (X > Window.AbsoluteLeft + WinLeft - 1 && X < Window.AbsoluteLeft + WinLeft + WinWidth && Y > Window.AbsoluteTop + WinTop - 1 && Y < Window.AbsoluteTop + WinTop + WinHeight)
        {
            Handled = true;
            RaiseMouseMove(shift, X, Y);
        }
    }
}
