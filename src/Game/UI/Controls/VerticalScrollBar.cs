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
                SetWinWidthWithoutInvalidate(ImageDraw.Required(ImageLibraryTileBack, index: ImageLibraryIndexBack).Width);
                LibraryImage decrement = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                LibraryImage increment = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                if (decrement.Height + increment.Height > WinHeight)
                {
                    SetWinHeightWithoutInvalidate(decrement.Height + increment.Height);
                }

                TrackLength = WinHeight - decrement.Height - increment.Height;
                if (TrackLength < 1)
                {
                    TrackLength = 1;
                }

                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ImageDraw.Required(ThumbImage, index: ThumbImageIndex).Height;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbTop = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex);
                        LibraryImage thumbBottom = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex + 2);
                        if (ThumbLength < thumbTop.Height + thumbBottom.Height)
                        {
                            ThumbLength = thumbTop.Height + thumbBottom.Height;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.Slider:
                SetWinWidthWithoutInvalidate(ImageDraw.Required(ImageLibraryLineBack, index: ImageLibraryIndexBack).Width);
                TrackLength = WinHeight;
                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ImageDraw.Required(ThumbImage, index: ThumbImageIndex).Height;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbTop = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex);
                        LibraryImage thumbBottom = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex + 2);
                        if (ThumbLength < thumbTop.Height + thumbBottom.Height)
                        {
                            ThumbLength = thumbTop.Height + thumbBottom.Height;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.IncrementDecrement:
                LibraryImage decrementButton = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                LibraryImage incrementButton = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                SetWinWidthWithoutInvalidate(decrementButton.Width);
                SetWinHeightWithoutInvalidate(decrementButton.Height + incrementButton.Height);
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
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - incrementDown.Height, WinWidth, incrementDown.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - incrementDown.Height, WinWidth, incrementUp.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementUp, area: rectangle, ref lockedSurface);
                        }

                        if (HeldPart == 1 && HeldUpdateCount > 0)
                        {
                            LibraryImage decrementDown = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, decrementDown.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, decrementUp.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementUp, area: rectangle, ref lockedSurface);
                        }

                        LibraryImage tileBack = ImageDraw.Required(ImageLibraryTileBack, index: ImageLibraryIndexBack);
                        LibraryImage decrementUpFace = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                        SizedRectangle rectangle2 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + decrementUpFace.Height, tileBack.Width, TrackLength);
                        ImageLibraryTileBack.DrawTiled(ImageLibraryIndexBack, area: rectangle2, ref lockedSurface);
                        thumbPosition = TrackLength * Position / PositionCount;
                        if (ThumbLength + thumbPosition > TrackLength)
                        {
                            thumbPosition = TrackLength - ThumbLength;
                        }

                        switch (ThumbStyle)
                        {
                            case ScrollBarThumbStyle.Icon:
                                SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + decrementUpFace.Height + thumbPosition, WinWidth, ThumbLength);
                                ThumbImage.DrawTiled(ThumbImageIndex, area: rectangle, ref lockedSurface);
                                break;
                            case ScrollBarThumbStyle.Bar:
                                SizedRectangle rectangle3 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + decrementUpFace.Height + thumbPosition, WinWidth, ThumbLength);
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
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - incrementDown.Height, WinWidth, incrementDown.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop + WinHeight - incrementDown.Height, WinWidth, incrementUp.Height);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementUp, area: rectangle, ref lockedSurface);
                        }

                        if (HeldPart == 1 && HeldUpdateCount > 0)
                        {
                            LibraryImage decrementDown = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, decrementDown.Height);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, decrementUp.Height);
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
                    LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                    if (Y < Window.AbsoluteTop + WinTop + decrementUp.Height - 1)
                    {
                        HeldPart = 1;
                        ApplySmallStep(true);
                    }

                    LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                    if (Y > Window.AbsoluteTop + WinTop + WinHeight - incrementUp.Height)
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
                            LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                            bool condition = Y > Window.AbsoluteTop + WinTop + decrementUp.Height;
                            if (condition)
                            {
                                condition = Y < Window.AbsoluteTop + WinTop + thumbPosition + ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp).Height;
                            }

                            if (condition)
                            {
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop - decrementUp.Height) * PositionCount / TrackLength) + Min;
                                HeldPart = 2;
                                SetPositionUnclamped(Position - LargeChange);
                                if (Min > Position)
                                {
                                    SetPositionUnclamped(Min);
                                }

                                IsDrawn = false;
                                RaiseChange();
                            }

                            bool test = Y > Window.AbsoluteTop + WinTop + decrementUp.Height + thumbPosition + ThumbLength;
                            if (test)
                            {
                                test = Y < Window.AbsoluteTop + WinTop + WinHeight - ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp).Height;
                            }

                            if (test)
                            {
                                TrackClickTarget = ((Y - Window.AbsoluteTop - WinTop - decrementUp.Height) * PositionCount / TrackLength) + Min;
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
