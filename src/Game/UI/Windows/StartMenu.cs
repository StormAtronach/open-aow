#nullable disable warnings
// Translated from StartMenu.pas.
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Controls;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;

namespace Aow.Game.UI.Windows;

// whole-menu image library
public sealed class StartMenu(Component? owner) : Menu(owner)
{

    // StartMenu.pas:30
    public override void SetSize()
    {
        base.SetSize();
        SetWinHeightWithoutInvalidate(377);
        WindowManager? m = WindowManager;
        if (m is not null && OwnerMenuBar is not null)
        {
            SetWinTopWithoutInvalidate(m.WinHeight - 393);
        }

        SetWinLeftWithoutInvalidate(0);
    }

    // StartMenu.pas:41
    public override void SetVisible(bool value)
    {
        if (value != Visible)
        {
            SetVisibleWithoutUpdate(value);
            if (Visible)
            {
                Highlighted = -1;
                SetWinHeightWithoutInvalidate(377);
                WindowManager? m = WindowManager;
                if (m is not null && OwnerMenuBar is not null)
                {
                    SetWinTopWithoutInvalidate(m.WinHeight - 393);
                }

                SetWinLeftWithoutInvalidate(0);
                IsDrawn = false;
                if (!IsHidden)
                {
                    BackRectangle = new SizedRectangle(WinLeft, WinTop, WinWidth, WinHeight);
                }

                RaiseShow();
            }
            else
            {
                MenuBar? b = OwnerMenuBar;
                if (b is not null)
                {
                    b.Selected = -1;
                    b.IsDrawn = false;
                }

                IsHidden = true;
                RaiseHide();
            }
        }

        if (Visible)
        {
            if (!Valid || !Aligned || !Sized)
            {
                Setup();
            }

            ClearBlitList();
            ClearDrawList();
            IsDrawn = false;
            SetPriority(Priority);
        }
    }

    // StartMenu.pas:87
    public override void Draw(LockedSurface lockedSurface)
    {
        try
        {
            if (Valid && Visible)
            {
                if (!IsDrawn)
                {
                    Rect oldClip = lockedSurface.ClipRectangle;
                    Font.Color = Color;
                    ImageDraw.Required(ImageLibraryWholeMenu, index: Highlighted + 1).ShowClipped(0, 0, lockedSurface);
                    for (int i = 0, last = Items.Count - 1; i <= last; i++)
                    {
                        if (Items.Count > 0)
                        {
                            LibraryImage frameRight = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 2);
                            if (WinLeft + WinWidth - frameRight.Width < oldClip.Right)
                            {
                                Rect clipRectangle = lockedSurface.ClipRectangle;
                                clipRectangle.Right = WinLeft + WinWidth - frameRight.Width;
                                lockedSurface.ClipRectangle = clipRectangle;
                            }

                            if (i == Highlighted)
                            {
                                Font.Color = SelectedColor;
                            }

                            string item = Items[i];
                            LibraryImage frameCorner = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame);
                            LibraryImage frameLeft = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 3);
                            Font.SetText(WinLeft + BorderWidth + frameLeft.Width, WinTop + BorderHeight + frameCorner.Height + (ItemHeight * i), text: item, lockedSurface);
                            if (i == Highlighted)
                            {
                                Font.Color = Color;
                            }

                            int drawItem = i;
                            LibraryImage frameTop = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 1);
                            Rect drawItemRectangle = new(WinLeft + frameLeft.Width, WinTop + frameTop.Height + (ItemHeight * i), WinLeft + WinWidth, WinTop + frameTop.Height + ((i + 1) * ItemHeight));
                            RaiseDrawItem(drawRectangle: drawItemRectangle, drawItem: drawItem, lockedSurface: ref lockedSurface);

                            lockedSurface.ClipRectangle = oldClip;
                        }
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

    // StartMenu.pas:123
    public override void CheckMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (Valid)
        {
            LibraryImage frameBottom = ImageDraw.Required(ImageLibraryFrame, index: ImageLibraryIndexFrame + 6);
            SetWinHeightWithoutInvalidate(WinHeight - frameBottom.Height);
            base.CheckMouseDown(button, shift, X, Y);
            SetWinHeightWithoutInvalidate(WinHeight + frameBottom.Height);
        }
    }

    [Published]
    public ImageLibrary ImageLibraryWholeMenu { get; set; }
}
