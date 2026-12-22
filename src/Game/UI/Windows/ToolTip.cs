#nullable disable warnings
// Translated from AOWToolTip.pas.
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Controls;
using Aow.Rtl;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.UI.Windows;

// { The ToolTip unit of aowInt.dpl: TAOWToolTip, the small window that TAOWControl shows with a
//   control's tool tip text after the mouse rested on it for ToolTipDelay updates. }
// Fields: _items, OnDrawItem, _toolTipStatic, _toolTipDelay, _showDuration, _itemHeight,
// FShowing, FControlRect (the control on the screen. the tip shows at its bottom right),
// FItemIndex, FItemRect (the line being drawn, for OnDrawItem), FLines (Items broken into lines
// that fit)
public sealed class ToolTip : GenericWindow
{
    [Published]
    public event EventHandler? ItemDrawn;

    public Rect ControlRectangle { get; set; }

    private readonly DelphiStringList _lines;

    // AOWToolTip.pas:62
    public ToolTip(Component owner) : base(owner)
    {
        _lines = [];
        Items = new DelphiStringList
        {
            OnChange = OnChangeText
        };
        ShowDuration = 100;
        ItemHeight = 10;
    }

    // AOWToolTip.pas:72
    public override void Dispose() => base.Dispose();

    // AOWToolTip.pas:79
    public override void Validate()
    {
        if (ImageLibraryFrame is not null)
        {
            ImageLibraryFrame = ImageLibraryFrame.CheckImageLibrary(ImageLibraryIndexFrame, count: 8, sender: this);
        }

        if (ImageLibraryTexture is not null)
        {
            ImageLibraryTexture = ImageLibraryTexture.CheckImageLibrary(ImageLibraryIndexTexture, count: 1, sender: this);
        }

        if (OwnerComponent is not null && ImageLibraryFrame is not null && ImageLibraryTexture is not null && Font is not null)
        {
            Valid = true;
        }

        base.Validate();
    }

    // AOWToolTip.pas:95
    // { SetSize breaks the lines of Items into FLines so that each fits the width (moving the last
    //   characters of a line to the next one up to a space), sizes the tool tip to the text and keeps
    //   it on the screen. The width limit of the line breaking uses the images 3 and 4 of the frame
    //   library instead of FILIndexFrame + 3 and + 4, and the minimum width adds the width of the
    //   top left corner twice (original bugs). }
    public override void SetSize()
    {
        if (OwnerItem != 0)
        {
            SetWinWidthWithoutInvalidate(OwnerItem);
        }
        else
        {
            OwnerItem = WinWidth;
        }

        LibraryImage frameCorner = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame);
        LibraryImage frameBottom = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 5);
        if (frameCorner.Height + frameBottom.Height > WinHeight)
        {
            SetWinHeightWithoutInvalidate(frameCorner.Height + frameBottom.Height);
        }

        LibraryImage frameRight = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 2);
        if (frameCorner.Width + frameRight.Width > WinWidth)
        {
            SetWinWidthWithoutInvalidate(frameCorner.Width + frameCorner.Width);
        }

        _lines.Clear();
        int i = 0;
        int last = Items.Count - 1;
        for (; i <= last; i += 1)
        {
            string item = Items[i];
            _ = _lines.Add(item);
        }

        if (_lines.Count > 0)
        {
            i = 0;
            while (i < _lines.Count)
            {
                bool moved = false;
                bool done = true;
                while (true)
                {
                    bool notDone = !done;
                    if (!notDone)
                    {
                        string line = _lines[i];
                        int textWidth = Font.GetTextWidth(line);
                        LibraryImage frameLeft = ImageDraw.Required(ImageLibraryFrame, index: 3);
                        LibraryImage frameRightEdge = ImageDraw.Required(ImageLibraryFrame, index: 4);
                        notDone = textWidth > WinWidth - frameLeft.Width - frameRightEdge.Width - (BorderWidth * 2);
                    }

                    if (!(notDone && _lines[i].Length > 1))
                    {
                        break;
                    }

                    done = false;
                    if (i < _lines.Count - 1)
                    {
                        if (moved)
                        {
                            string lineLength = _lines[i];
                            string line = _lines[i];
                            string line2 = _lines[i + 1];
                            _lines[i + 1] = Copy(line, index: lineLength.Length, count: 1) + line2;
                        }
                        else
                        {
                            string lineLength = _lines[i];
                            string line = _lines[i];
                            _lines.Insert(i + 1, value: Copy(line, index: lineLength.Length, count: 1));
                        }
                    }
                    else
                    {
                        string lineLength = _lines[i];
                        string line = _lines[i];
                        _ = _lines.Add(Copy(line, index: lineLength.Length, count: 1));
                    }

                    string line3 = _lines[i];
                    string line4 = _lines[i];
                    _lines[i] = Copy(line4, index: 1, count: line3.Length - 1);
                    moved = true;
                    string line5 = _lines[i];
                    if (Copy(_lines[i], index: line5.Length, count: 1) == " ")
                    {
                        done = true;
                    }
                }

                i += 1;
            }

            LibraryImage topEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 1);
            LibraryImage bottomEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 6);
            int count = _lines.Count;
            SetWinHeightWithoutInvalidate(topEdge.Height + bottomEdge.Height + (BorderHeight * 2) + (count * ItemHeight));
            string line6 = _lines[0];
            int w = Font.GetTextWidth(line6);
            LibraryImage leftCorner = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame);
            LibraryImage rightCorner = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 2);
            if (w < WinWidth - leftCorner.Width - rightCorner.Width - (BorderWidth * 2))
            {
                SetWinWidthWithoutInvalidate(w + leftCorner.Width + rightCorner.Width + (BorderWidth * 2));
            }
        }

        if (Masked)
        {
            LibraryImage leftEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 3);
            LibraryImage rightEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 4);
            LibraryImage maskTop = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 1);
            LibraryImage maskBottom = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 6);
            FrameLeft = leftEdge.Width;
            FrameRight = WinWidth - rightEdge.Width;
            FrameTop = maskTop.Height;
            FrameBottom = WinHeight - maskBottom.Height;
        }

        SetWinLeftWithoutInvalidate(ControlRectangle.Right);
        SetWinTopWithoutInvalidate(ControlRectangle.Bottom);
        if (WindowManager.WinWidth < WinLeft + WinWidth)
        {
            SetWinLeftWithoutInvalidate(WindowManager.WinWidth - WinWidth);
        }

        if (WinTop + WinHeight > WindowManager.WinHeight)
        {
            SetWinTopWithoutInvalidate(ControlRectangle.Top - WinHeight);
        }

        if (WinTop < 0)
        {
            SetWinTopWithoutInvalidate(0);
        }

        base.SetSize();
    }

    // AOWToolTip.pas:162
    public override void Update()
    {
        bool b = DoubleBuffered;
        DoubleBuffered = false;
        base.Update();
        DoubleBuffered = b;
    }

    // AOWToolTip.pas:186
    public override void SetVisible(bool value)
    {
        if (value != Visible)
        {
            SetVisibleWithoutUpdate(value);
            if (!Visible)
            {
                IsHidden = true;
                RaiseHide();
            }
            else
            {
                if (DoubleBuffered)
                {
                    SurfaceValid = false;
                }
                else
                {
                    IsDrawn = false;
                }

                if (!IsHidden)
                {
                    BackRectangle = new SizedRectangle(WinLeft, WinTop, WinWidth, WinHeight);
                }

                RaiseShow();
            }

            if (Visible)
            {
                IsHidden = false;
                SetPriority(Priority);
            }
        }

        BackRectangle = BackRectangle with { Width = 0, Height = 0 };
    }

    // AOWToolTip.pas:223
    public override void Draw(LockedSurface lockedSurface)
    {
        try
        {
            if (Valid && Visible)
            {
                SizedRectangle rectangle = new(WinLeft, WinTop, WinWidth, WinHeight);
                ImageLibraryFrame.DrawFrame(ImageLibraryIndexFrame, area: rectangle, ref lockedSurface);
                LibraryImage topEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 1);
                LibraryImage bottomEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 6);
                LibraryImage leftEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 3);
                LibraryImage rightEdge = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 4);
                SizedRectangle rectangle2 = new(WinLeft + leftEdge.Width, WinTop + topEdge.Height, WinWidth - leftEdge.Width - rightEdge.Width, WinHeight - topEdge.Height - bottomEdge.Height);
                ImageLibraryTexture.DrawTiled(ImageLibraryIndexTexture, area: rectangle2, ref lockedSurface);
                Font.Color = Color;
                Rect oldClip = lockedSurface.ClipRectangle;
                if (_lines.Count > 0)
                {
                    LibraryImage frameCorner = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame);
                    for (int i = 0, last = _lines.Count - 1; i <= last; i++)
                    {
                        if (WinLeft + WinWidth - rightEdge.Width < oldClip.Right)
                        {
                            Rect clipRectangle = lockedSurface.ClipRectangle;
                            clipRectangle.Right = WinLeft + WinWidth - rightEdge.Width;
                            lockedSurface.ClipRectangle = clipRectangle;
                        }

                        if (i < _lines.Count && _lines.Count > 0)
                        {
                            string line = _lines[i];
                            Font.SetText(WinLeft + BorderWidth + leftEdge.Width, WinTop + BorderHeight + frameCorner.Height + (ItemHeight * i), text: line, lockedSurface);
                            ItemDrawn?.Invoke(this, e: EventArgs.Empty);
                        }

                        lockedSurface.ClipRectangle = oldClip;
                    }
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

    // AOWToolTip.pas:266
    public override void CheckMouseDown(MouseButton button, ShiftStates shift, int X, int Y) => SetVisible(false);

    // AOWToolTip.pas:172
    public void SetFStrings(DelphiStringList value)
    {
        _lines.Clear();
        Items.Clear();
        for (int i = 0, last = value.Count - 1; i <= last; i++)
        {
            string valueValue = value[i];
            _ = _lines.Add(valueValue);
            string valueValue2 = value[i];
            _ = Items.Add(valueValue2);
        }

        Sized = false;
    }

    [Published]
    public DelphiStringList Items { get; }

    [Published]
    public bool ToolTipStatic { get; set; }

    [Published]
    public int ToolTipDelay { get; set; }

    [Published]
    public int ShowDuration { get; set; }

    [Published]
    public int ItemHeight { get; set; }
}
