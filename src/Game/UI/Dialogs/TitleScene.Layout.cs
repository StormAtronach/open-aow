// Layout translated from recovered Delphi forms.
using Aow.Game.Draw.Images;
using Aow.Game.Layout;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Graphics;

namespace Aow.Game.UI.Dialogs;

public sealed partial class TitleScene : ILayoutModule
{
    public void InitializeComponent() => InitializeComponent(LayoutSession.Default);

    public void InitializeComponent(LayoutSession session)
    {
        session.Begin(this);
        Name = "TitleScene";
        _hasLayout = true;
        TitleSceneImages = new ImageLibrary(this);
        session.BeginRead(TitleSceneImages);
        TitleSceneImages.Name = "TitleSceneIL";
        TitleSceneImages.LoadOnDemand = true;
        TitleSceneImages.FileName = "Int\\Scenes\\Title.ILB";
        session.EndRead(TitleSceneImages);
        Window = new UserWindow(this);
        session.BeginRead(Window);
        Window.Name = "Window";
        Window.MousePressed += (_, e) => WindowMouseDown(e.Button, e.Shift, e.X, e.Y);
        Window.MouseReleased += (_, e) => WindowMouseUp(e.Button, e.Shift, e.X, e.Y);
        Window.MouseMoved += (_, e) => WindowMouseMove(e.Shift, e.X, e.Y);
        Window.Updated += (_, _) => WindowUpdate();
        Window.Visible = false;
        Window.Priority = 0;
        Window.WinLeft = 0;
        Window.WinTop = 0;
        Window.WinWidth = 640;
        Window.Masked = false;
        Window.Hidden += (_, _) => WindowHide();
        Window.Alignment.AlignWidth = AlignWidth.Both;
        Window.Alignment.AlignHeight = AlignHeight.Both;
        Window.Alignment.HeightPercent = 0;
        Window.Alignment.WidthPercent = 0;
        Window.Alignment.LeftOffsetPercent = 0;
        Window.Alignment.RightOffsetPercent = 0;
        Window.Alignment.TopOffsetPercent = 0;
        Window.Alignment.BottomOffsetPercent = 0;
        Window.Alignment.LeftOffset = 0;
        Window.Alignment.RightOffset = 0;
        Window.Alignment.TopOffset = 0;
        Window.Alignment.BottomOffset = 0;
        Window.UseVideoMemory = false;
        Window.BorderWidth = 0;
        Window.BorderHeight = 0;
        Window.OverlapTopCorners = false;
        Window.Cursor = 0;
        Window.DoubleBuffered = false;
        Window.MaskColor = Color.Black;
        Window.FreeSurfaceOnHide = false;
        Window.ImageLibraryIndexFrame = 0;
        Window.ImageLibraryIndexTexture = 0;
        Window.DragHeight = 0;
        Window.Draggable = false;
        Window.Resizable = false;
        Window.MinWidth = 0;
        Window.MinHeight = 0;
        Window.MaxWidth = 0;
        Window.MaxHeight = 0;
        Window.UseManagerBorders = false;
        Window.Modal = false;
        Window.WinHeight = 480;
        Window.Dockable = false;
        Window.SurfaceDrawing += (_, e) =>
        {
            bool handled = e.Handled;
            try
            {
                WindowDrawSurfaceEx(e.Surface, drawn: out handled);
            }
            finally
            {
                e.Handled = handled || e.Handled;
            }
        };
        session.EndRead(Window);
        LegalNoticeMemo = new Memo(this);
        session.BeginRead(LegalNoticeMemo);
        LegalNoticeMemo.Name = "LegalNotice";
        LegalNoticeMemo.Priority = 0;
        LegalNoticeMemo.WinLeft = 0;
        LegalNoticeMemo.WinTop = 268;
        LegalNoticeMemo.CaptureInput = true;
        LegalNoticeMemo.Alignment.AlignWidth = AlignWidth.Both;
        LegalNoticeMemo.Alignment.AlignHeight = AlignHeight.Top;
        LegalNoticeMemo.Alignment.HeightPercent = 0;
        LegalNoticeMemo.Alignment.WidthPercent = 0;
        LegalNoticeMemo.Alignment.LeftOffsetPercent = 0;
        LegalNoticeMemo.Alignment.RightOffsetPercent = 0;
        LegalNoticeMemo.Alignment.TopOffsetPercent = 56;
        LegalNoticeMemo.Alignment.BottomOffsetPercent = 0;
        LegalNoticeMemo.Alignment.LeftOffset = 0;
        LegalNoticeMemo.Alignment.RightOffset = 0;
        LegalNoticeMemo.Alignment.TopOffset = 0;
        LegalNoticeMemo.Alignment.BottomOffset = 0;
        LegalNoticeMemo.Masked = true;
        LegalNoticeMemo.WinWidth = 640;
        LegalNoticeMemo.WinHeight = 120;
        LegalNoticeMemo.LayoutItems =
        [
            "Age of Wonders(TM)  Triumph Studios and Epic Games, Inc.",
            "All Rights Reserved",
            "Copyright (c) 1996, 1997, 1998, 1999, Triumph Studios and Epic Games, Inc.",
            "CONFIDENTIAL AND PROPRIETARY INFORMATION",
            "DO NOT DISTRIBUTE"
        ];
        LegalNoticeMemo.BorderWidth = 0;
        LegalNoticeMemo.BorderHeight = 0;
        LegalNoticeMemo.TextColor = Color.Red;
        LegalNoticeMemo.CursorChar = 124;
        LegalNoticeMemo.BlinkDelay = 0;
        LegalNoticeMemo.Editable = false;
        LegalNoticeMemo.ImageLibraryIndexFrame = 0;
        LegalNoticeMemo.ImageLibraryIndexTexture = 0;
        LegalNoticeMemo.ItemHeight = 13;
        LegalNoticeMemo.ColorChangeChar = 0;
        LegalNoticeMemo.TextAlign = TextAlignment.Center;
        session.EndRead(LegalNoticeMemo);
        DemoNoticeLabel = new Label(this);
        session.BeginRead(DemoNoticeLabel);
        DemoNoticeLabel.Name = "StrLbl";
        DemoNoticeLabel.Priority = 100;
        DemoNoticeLabel.WinLeft = 145;
        DemoNoticeLabel.WinTop = 220;
        DemoNoticeLabel.CaptureInput = true;
        DemoNoticeLabel.Alignment.AlignWidth = AlignWidth.Center;
        DemoNoticeLabel.Alignment.AlignHeight = AlignHeight.Top;
        DemoNoticeLabel.Alignment.HeightPercent = 0;
        DemoNoticeLabel.Alignment.WidthPercent = 0;
        DemoNoticeLabel.Alignment.LeftOffsetPercent = 0;
        DemoNoticeLabel.Alignment.RightOffsetPercent = 0;
        DemoNoticeLabel.Alignment.TopOffsetPercent = 46;
        DemoNoticeLabel.Alignment.BottomOffsetPercent = 0;
        DemoNoticeLabel.Alignment.LeftOffset = 0;
        DemoNoticeLabel.Alignment.RightOffset = 0;
        DemoNoticeLabel.Alignment.TopOffset = 0;
        DemoNoticeLabel.Alignment.BottomOffset = 0;
        DemoNoticeLabel.Masked = true;
        DemoNoticeLabel.Text = "This special demo version of Age of Wonders has been internally marked for:";
        DemoNoticeLabel.TextColor = Color.Red;
        session.EndRead(DemoNoticeLabel);
        NameLabel = new Label(this);
        session.BeginRead(NameLabel);
        NameLabel.Name = "NameLbl";
        NameLabel.Priority = 100;
        NameLabel.WinLeft = 293;
        NameLabel.WinTop = 235;
        NameLabel.CaptureInput = true;
        NameLabel.Alignment.AlignWidth = AlignWidth.Center;
        NameLabel.Alignment.AlignHeight = AlignHeight.Top;
        NameLabel.Alignment.HeightPercent = 0;
        NameLabel.Alignment.WidthPercent = 0;
        NameLabel.Alignment.LeftOffsetPercent = 0;
        NameLabel.Alignment.RightOffsetPercent = 0;
        NameLabel.Alignment.TopOffsetPercent = 49;
        NameLabel.Alignment.BottomOffsetPercent = 0;
        NameLabel.Alignment.LeftOffset = 130;
        NameLabel.Alignment.RightOffset = 0;
        NameLabel.Alignment.TopOffset = 0;
        NameLabel.Alignment.BottomOffset = 0;
        NameLabel.Masked = true;
        NameLabel.Text = "######";
        NameLabel.TextColor = Color.Red;
        session.EndRead(NameLabel);
        Label copyright = new(this);
        session.BeginRead(copyright);
        copyright.Name = "Copyright";
        copyright.Priority = 0;
        copyright.WinLeft = 10;
        copyright.WinTop = 458;
        copyright.CaptureInput = true;
        copyright.Alignment.AlignWidth = AlignWidth.Left;
        copyright.Alignment.AlignHeight = AlignHeight.Bottom;
        copyright.Alignment.HeightPercent = 0;
        copyright.Alignment.WidthPercent = 0;
        copyright.Alignment.LeftOffsetPercent = 0;
        copyright.Alignment.RightOffsetPercent = 0;
        copyright.Alignment.TopOffsetPercent = 2;
        copyright.Alignment.BottomOffsetPercent = 0;
        copyright.Alignment.LeftOffset = 10;
        copyright.Alignment.RightOffset = 0;
        copyright.Alignment.TopOffset = 190;
        copyright.Alignment.BottomOffset = 10;
        copyright.Masked = true;
        copyright.Text = "Copyright (C) 1999 Epic MegaGames and Kolbitar Development";
        copyright.TextColor = Color.White;
        session.EndRead(copyright);
        VersionLabel = new Label(this);
        session.BeginRead(VersionLabel);
        VersionLabel.Name = "Version";
        VersionLabel.Priority = 0;
        VersionLabel.WinLeft = 582;
        VersionLabel.WinTop = 464;
        VersionLabel.CaptureInput = true;
        VersionLabel.Alignment.AlignWidth = AlignWidth.Right;
        VersionLabel.Alignment.AlignHeight = AlignHeight.Bottom;
        VersionLabel.Alignment.HeightPercent = 0;
        VersionLabel.Alignment.WidthPercent = 0;
        VersionLabel.Alignment.LeftOffsetPercent = 0;
        VersionLabel.Alignment.RightOffsetPercent = 0;
        VersionLabel.Alignment.TopOffsetPercent = 0;
        VersionLabel.Alignment.BottomOffsetPercent = 0;
        VersionLabel.Alignment.LeftOffset = 0;
        VersionLabel.Alignment.RightOffset = 10;
        VersionLabel.Alignment.TopOffset = 0;
        VersionLabel.Alignment.BottomOffset = 3;
        VersionLabel.Masked = true;
        VersionLabel.Text = "########";
        VersionLabel.TextColor = Color.Gray;
        session.EndRead(VersionLabel);
        session.EndRead(this);
        LegalNoticeMemo.Window = Window;
        DemoNoticeLabel.Window = Window;
        NameLabel.Window = Window;
        copyright.Window = Window;
        VersionLabel.Window = Window;
        Loaded();
        TitleSceneImages.Loaded();
        Window.Loaded();
        LegalNoticeMemo.Loaded();
        DemoNoticeLabel.Loaded();
        NameLabel.Loaded();
        copyright.Loaded();
        VersionLabel.Loaded();
        session.Resolve(this);
        Window.WindowManager = UI.General.Manager;
        LegalNoticeMemo.Font = UI.Fonts.Age8;
        DemoNoticeLabel.Font = UI.Fonts.Age8;
        NameLabel.Font = UI.Fonts.Age16Shadow;
        copyright.Font = UI.Fonts.Age10Shadow;
        VersionLabel.Font = UI.Fonts.Age8Shadow;
        if (session.FireCreateEvents)
        {
            TitleSceneCreate();
        }
    }
}
