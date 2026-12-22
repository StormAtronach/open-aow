#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from AoWHScroll.pas.
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.UI.Controls;

// { The AoWHScroll unit of aowInt.dpl: TAOWHScrollBar, the horizontal scroll bar (TAOWScrollBar of
//   AoWVScroll with the decrement button at the left and the increment button at the right). }
// no fields of its own
public sealed partial class HorizontalScrollBar(Component owner) : ScrollBar(owner)
{

    // AoWHScroll.pas:31
    // { SetSize: as TAOWVScrollBar.SetSize across; the track length is not kept above zero here }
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
                SetWinHeightWithoutInvalidate(ImageDraw.Required(ImageLibraryTileBack, index: ImageLibraryIndexBack).Height);
                LibraryImage decrement = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                LibraryImage increment = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                if (decrement.Width + increment.Width > WinWidth)
                {
                    SetWinWidthWithoutInvalidate(decrement.Width + increment.Width);
                }

                TrackLength = WinWidth - decrement.Width - increment.Width;
                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ImageDraw.Required(ThumbImage, index: ThumbImageIndex).Width;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbLeft = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex);
                        LibraryImage thumbRight = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex + 2);
                        if (ThumbLength < thumbLeft.Width + thumbRight.Width)
                        {
                            ThumbLength = thumbLeft.Width + thumbRight.Width;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.Slider:
                SetWinHeightWithoutInvalidate(ImageDraw.Required(ImageLibraryLineBack, index: ImageLibraryIndexBack).Height);
                TrackLength = WinWidth;
                ThumbLength = TrackLength * NumberVisible / PositionCount;
                switch (ThumbStyle)
                {
                    case ScrollBarThumbStyle.Icon:
                        ThumbLength = ImageDraw.Required(ThumbImage, index: ThumbImageIndex).Width;
                        break;
                    case ScrollBarThumbStyle.Bar:
                        LibraryImage thumbLeft = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex);
                        LibraryImage thumbRight = ImageDraw.Required(ThumbStrip, index: ThumbImageIndex + 2);
                        if (ThumbLength < thumbLeft.Width + thumbRight.Width)
                        {
                            ThumbLength = thumbLeft.Width + thumbRight.Width;
                        }

                        break;
                    default:
                        break;
                }

                break;
            case Style.IncrementDecrement:
                LibraryImage decrementButton = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                LibraryImage incrementButton = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                SetWinHeightWithoutInvalidate(decrementButton.Height);
                SetWinWidthWithoutInvalidate(decrementButton.Width + incrementButton.Width);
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

    // AoWHScroll.pas:79
    // { Draw: as TAOWVScrollBar.Draw across. The buttons of an increment/decrement pair keep parts of
    //   the vertical code: the increment button is drawn left of the control and below it, and the
    //   decrement button is FWinWidth wide and as high as its image (original) }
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
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft + WinWidth - incrementDown.Width, Window.AbsoluteTop + WinTop, incrementDown.Width, WinHeight);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft + WinWidth - incrementDown.Width, Window.AbsoluteTop + WinTop, incrementUp.Width, WinHeight);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementUp, area: rectangle, ref lockedSurface);
                        }

                        if (HeldPart == 1 && HeldUpdateCount > 0)
                        {
                            LibraryImage decrementDown = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, decrementDown.Width, WinHeight);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, decrementUp.Width, WinHeight);
                            ImageLibraryImageDecrement.DrawTiled(ImageLibraryIndexDecrementUp, area: rectangle, ref lockedSurface);
                        }

                        LibraryImage tileBack = ImageDraw.Required(ImageLibraryTileBack, index: ImageLibraryIndexBack);
                        LibraryImage decrementUpFace = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                        SizedRectangle rectangle2 = new(Window.AbsoluteLeft + WinLeft + decrementUpFace.Width, Window.AbsoluteTop + WinTop, TrackLength, tileBack.Height);
                        ImageLibraryTileBack.DrawTiled(ImageLibraryIndexBack, area: rectangle2, ref lockedSurface);
                        thumbPosition = TrackLength * Position / PositionCount;
                        if (ThumbLength + thumbPosition > TrackLength)
                        {
                            thumbPosition = TrackLength - ThumbLength;
                        }

                        switch (ThumbStyle)
                        {
                            case ScrollBarThumbStyle.Icon:
                                SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft + decrementUpFace.Width + thumbPosition, Window.AbsoluteTop + WinTop, ThumbLength, WinHeight);
                                ThumbImage.DrawTiled(ThumbImageIndex, area: rectangle, ref lockedSurface);
                                break;
                            case ScrollBarThumbStyle.Bar:
                                SizedRectangle rectangle3 = new(Window.AbsoluteLeft + WinLeft + decrementUpFace.Width + thumbPosition, Window.AbsoluteTop + WinTop, ThumbLength, WinHeight);
                                ThumbStrip.DrawHorizontalStrip(ThumbImageIndex, area: rectangle3, ref lockedSurface);
                                break;
                            default:
                                break;
                        }

                        break;
                    case Style.Slider:
                        SizedRectangle rectangle4 = new(Window.AbsoluteLeft + WinLeft, Window.AbsoluteTop + WinTop, WinWidth, WinHeight);
                        ImageLibraryLineBack.DrawHorizontalStrip(ImageLibraryIndexBack, area: rectangle4, ref lockedSurface);
                        thumbPosition = TrackLength * Position / PositionCount;
                        if (ThumbLength + thumbPosition > TrackLength)
                        {
                            thumbPosition = TrackLength - ThumbLength;
                        }

                        switch (ThumbStyle)
                        {
                            case ScrollBarThumbStyle.Icon:
                                SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft + thumbPosition, Window.AbsoluteTop + WinTop, ThumbLength, WinHeight);
                                ThumbImage.DrawTiled(ThumbImageIndex, area: rectangle, ref lockedSurface);
                                break;
                            case ScrollBarThumbStyle.Bar:
                                SizedRectangle rectangle3 = new(Window.AbsoluteLeft + WinLeft + thumbPosition, Window.AbsoluteTop + WinTop, ThumbLength, WinHeight);
                                ThumbStrip.DrawHorizontalStrip(ThumbImageIndex, area: rectangle3, ref lockedSurface);
                                break;
                            default:
                                break;
                        }

                        break;
                    case Style.IncrementDecrement:
                        if (HeldPart == 4 && HeldUpdateCount > 0)
                        {
                            LibraryImage incrementDown = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementDown);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft - incrementDown.Width, Window.AbsoluteTop + WinTop + WinHeight, incrementDown.Width, WinHeight);
                            ImageLibraryImageIncrement.DrawTiled(ImageLibraryIndexIncrementDown, area: rectangle, ref lockedSurface);
                        }
                        else
                        {
                            LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                            SizedRectangle rectangle = new(Window.AbsoluteLeft + WinLeft - incrementUp.Width, Window.AbsoluteTop + WinTop + WinHeight, incrementUp.Width, WinHeight);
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

    // AoWHScroll.pas:171
    // { CheckMouseDown: as TAOWVScrollBar.CheckMouseDown across, but OnChange is called once at the end
    //   when the position changed. The track after the tab ends at the width of the decrement button
    //   (original) }
    public override void CheckMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        base.CheckMouseDown(button, shift, X, Y);
        Handled = false;
        if (Visible && X > Window.AbsoluteLeft + WinLeft - 1 && X < Window.AbsoluteLeft + WinLeft + WinWidth && Y > Window.AbsoluteTop + WinTop - 1 && Y < Window.AbsoluteTop + WinTop + WinHeight)
        {
            int oldPosition = Position;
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
                    if (X < Window.AbsoluteLeft + WinLeft + decrementUp.Width - 1)
                    {
                        HeldPart = 1;
                        SetPositionUnclamped(Position - SmallChange);
                        if (Min > Position)
                        {
                            SetPositionUnclamped(Min);
                        }
                    }

                    LibraryImage incrementUp = ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp);
                    if (X > Window.AbsoluteLeft + WinLeft + WinWidth - incrementUp.Width)
                    {
                        HeldPart = 4;
                        SetPositionUnclamped(Position + SmallChange);
                        if (Max + 1 - NumberVisible < Position)
                        {
                            SetPositionUnclamped(Max + 1 - NumberVisible);
                        }
                    }
                }

                if (HeldPart == 5)
                {
                    switch (ScrollType)
                    {
                        case Style.Scroll:
                            LibraryImage decrementUp = ImageDraw.Required(ImageLibraryImageDecrement, index: ImageLibraryIndexDecrementUp);
                            bool condition = X > Window.AbsoluteLeft + WinLeft + decrementUp.Width;
                            if (condition)
                            {
                                condition = X < Window.AbsoluteLeft + WinLeft + thumbPosition + ImageDraw.Required(ImageLibraryImageIncrement, index: ImageLibraryIndexIncrementUp).Width;
                            }

                            if (condition)
                            {
                                TrackClickTarget = ((X - Window.AbsoluteLeft - WinLeft - decrementUp.Width) * PositionCount / TrackLength) + Min;
                                HeldPart = 2;
                                SetPositionUnclamped(Position - LargeChange);
                                if (Min > Position)
                                {
                                    SetPositionUnclamped(Min);
                                }
                            }

                            bool test = X > Window.AbsoluteLeft + WinLeft + decrementUp.Width + thumbPosition + ThumbLength;
                            if (test)
                            {
                                test = X < Window.AbsoluteLeft + WinLeft + WinWidth - decrementUp.Width;
                            }

                            if (test)
                            {
                                TrackClickTarget = ((X - Window.AbsoluteLeft - WinLeft - decrementUp.Width) * PositionCount / TrackLength) + Min;
                                HeldPart = 3;
                                SetPositionUnclamped(Position + LargeChange);
                                if (Max + 1 - NumberVisible < Position)
                                {
                                    SetPositionUnclamped(Max + 1 - NumberVisible);
                                }
                            }

                            if (HeldPart == 5)
                            {
                                TrackClickTarget = X - thumbPosition;
                            }

                            break;
                        case Style.Slider:
                            if (X > Window.AbsoluteLeft + WinLeft && X < Window.AbsoluteLeft + WinLeft + thumbPosition)
                            {
                                TrackClickTarget = ((X - Window.AbsoluteLeft - WinLeft) * PositionCount / TrackLength) + Min;
                                HeldPart = 2;
                                SetPositionUnclamped(Position - LargeChange);
                                if (Min > Position)
                                {
                                    SetPositionUnclamped(Min);
                                }
                            }

                            if (X > Window.AbsoluteLeft + WinLeft + thumbPosition + ThumbLength && X < Window.AbsoluteLeft + WinLeft + WinWidth)
                            {
                                TrackClickTarget = ((X - Window.AbsoluteLeft - WinLeft) * PositionCount / TrackLength) + Min;
                                HeldPart = 3;
                                SetPositionUnclamped(Position + LargeChange);
                                if (Max + 1 - NumberVisible < Position)
                                {
                                    SetPositionUnclamped(Max + 1 - NumberVisible);
                                }
                            }

                            if (HeldPart == 5)
                            {
                                TrackClickTarget = X - thumbPosition;
                            }

                            break;
                        case Style.IncrementDecrement:
                        default:
                            break;
                    }
                }
            }

            if (oldPosition != Position)
            {
                IsDrawn = false;
                RaiseChange();
            }

            RaiseMouseDown(button, shift, X, Y);
        }
    }

    // AoWHScroll.pas:273
    public override void CheckMouseUp(MouseButton button, ShiftStates shift, int X, int Y)
    {
        Handled = false;
        if (HeldPart is 1 or 4)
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

    // AoWHScroll.pas:291
    public override void CheckMouseMove(ShiftStates shift, int X, int Y)
    {
        base.CheckMouseMove(shift, X, Y);
        Handled = false;
        if (HeldPart == 5 && HeldUpdateCount > 0)
        {
            SetPositionUnclamped(((X - TrackClickTarget) * PositionCount / TrackLength) + Min);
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
