// Layout translated from recovered Delphi forms.
using Aow.Game.Layout;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Graphics;
using Aow.Rtl.Localize;

namespace Aow.Game.UI.Dialogs;

public sealed partial class PopupWindows : ILayoutModule
{
    public void InitializeComponent() => InitializeComponent(LayoutSession.Default);

    public void InitializeComponent(LayoutSession session)
    {
        session.Begin(this);
        Name = "PopupWindows";
        StartMenu startMenu = new(this);
        session.BeginRead(startMenu);
        startMenu.Name = "StartMenu";
        startMenu.Visible = false;
        startMenu.Priority = 305;
        startMenu.WinLeft = 0;
        startMenu.WinTop = 12900;
        startMenu.WinWidth = 250;
        startMenu.Masked = true;
        startMenu.Alignment.AlignWidth = AlignWidth.None;
        startMenu.Alignment.AlignHeight = AlignHeight.None;
        startMenu.Alignment.HeightPercent = 0;
        startMenu.Alignment.WidthPercent = 0;
        startMenu.Alignment.LeftOffsetPercent = 0;
        startMenu.Alignment.RightOffsetPercent = 0;
        startMenu.Alignment.TopOffsetPercent = 0;
        startMenu.Alignment.BottomOffsetPercent = 0;
        startMenu.Alignment.LeftOffset = 0;
        startMenu.Alignment.RightOffset = 0;
        startMenu.Alignment.TopOffset = 0;
        startMenu.Alignment.BottomOffset = 0;
        startMenu.UseVideoMemory = false;
        startMenu.BorderWidth = 50;
        startMenu.BorderHeight = 15;
        startMenu.OverlapTopCorners = false;
        startMenu.Cursor = 0;
        startMenu.DoubleBuffered = true;
        startMenu.MaskColor = Color.Black;
        startMenu.FreeSurfaceOnHide = true;
        startMenu.ImageLibraryIndexFrame = 7;
        startMenu.ImageLibraryIndexTNormal = 2;
        startMenu.ImageLibraryIndexTSelected = 0;
        startMenu.LayoutItems =
        [
            "Overviews",
            "Settings",
            "End Game",
            "Disk",
            "Help"
        ];
        startMenu.TextColor = new Color(0, 0, 96);
        startMenu.TextSelectedColor = new Color(64, 64, 255);
        startMenu.ItemHeight = 39;
        startMenu.OwnerItem = 0;
        startMenu.SubMenuShowDelay = 5;
        startMenu.WinHeight = 0;
        session.EndRead(startMenu);
        Menu overviewsMenu = new(this);
        OverviewsMenu = overviewsMenu;
        session.BeginRead(OverviewsMenu);
        OverviewsMenu.Name = "OverViewsMenu";
        OverviewsMenu.Visible = false;
        OverviewsMenu.Priority = 310;
        OverviewsMenu.WinLeft = 0;
        OverviewsMenu.WinTop = 0;
        OverviewsMenu.WinWidth = 200;
        OverviewsMenu.Masked = true;
        OverviewsMenu.Alignment.AlignWidth = AlignWidth.None;
        OverviewsMenu.Alignment.AlignHeight = AlignHeight.None;
        OverviewsMenu.Alignment.HeightPercent = 0;
        OverviewsMenu.Alignment.WidthPercent = 0;
        OverviewsMenu.Alignment.LeftOffsetPercent = 0;
        OverviewsMenu.Alignment.RightOffsetPercent = 0;
        OverviewsMenu.Alignment.TopOffsetPercent = 0;
        OverviewsMenu.Alignment.BottomOffsetPercent = 0;
        OverviewsMenu.Alignment.LeftOffset = 0;
        OverviewsMenu.Alignment.RightOffset = 0;
        OverviewsMenu.Alignment.TopOffset = 0;
        OverviewsMenu.Alignment.BottomOffset = 0;
        OverviewsMenu.UseVideoMemory = false;
        OverviewsMenu.BorderWidth = 10;
        OverviewsMenu.BorderHeight = 5;
        OverviewsMenu.OverlapTopCorners = false;
        OverviewsMenu.Cursor = 0;
        OverviewsMenu.DoubleBuffered = true;
        OverviewsMenu.MaskColor = Color.Maroon;
        OverviewsMenu.FreeSurfaceOnHide = true;
        OverviewsMenu.ImageLibraryIndexFrame = 0;
        OverviewsMenu.ImageLibraryIndexTNormal = 2;
        OverviewsMenu.ImageLibraryIndexTSelected = 9;
        OverviewsMenu.LayoutItems =
        [
            "Background"
        ];
        OverviewsMenu.TextColor = Color.Black;
        OverviewsMenu.TextSelectedColor = Color.Black;
        OverviewsMenu.ItemHeight = 20;
        OverviewsMenu.OwnerItem = 0;
        OverviewsMenu.SubMenuShowDelay = 0;
        overviewsMenu.ItemSelected += (_, _) => OverViewsMenuSelect(overviewsMenu);
        OverviewsMenu.WinHeight = 0;
        session.EndRead(OverviewsMenu);
        Menu settingsMenu = new(this);
        session.BeginRead(settingsMenu);
        settingsMenu.Name = "SettingsMenu";
        settingsMenu.Visible = false;
        settingsMenu.Priority = 310;
        settingsMenu.WinLeft = 0;
        settingsMenu.WinTop = 0;
        settingsMenu.WinWidth = 200;
        settingsMenu.Masked = true;
        settingsMenu.Alignment.AlignWidth = AlignWidth.None;
        settingsMenu.Alignment.AlignHeight = AlignHeight.None;
        settingsMenu.Alignment.HeightPercent = 0;
        settingsMenu.Alignment.WidthPercent = 0;
        settingsMenu.Alignment.LeftOffsetPercent = 0;
        settingsMenu.Alignment.RightOffsetPercent = 0;
        settingsMenu.Alignment.TopOffsetPercent = 0;
        settingsMenu.Alignment.BottomOffsetPercent = 0;
        settingsMenu.Alignment.LeftOffset = 0;
        settingsMenu.Alignment.RightOffset = 0;
        settingsMenu.Alignment.TopOffset = 0;
        settingsMenu.Alignment.BottomOffset = 0;
        settingsMenu.UseVideoMemory = false;
        settingsMenu.BorderWidth = 10;
        settingsMenu.BorderHeight = 5;
        settingsMenu.OverlapTopCorners = false;
        settingsMenu.Cursor = 0;
        settingsMenu.DoubleBuffered = true;
        settingsMenu.MaskColor = Color.Maroon;
        settingsMenu.FreeSurfaceOnHide = true;
        settingsMenu.ImageLibraryIndexFrame = 0;
        settingsMenu.ImageLibraryIndexTNormal = 2;
        settingsMenu.ImageLibraryIndexTSelected = 9;
        settingsMenu.LayoutItems =
        [
            "Display",
            "Sound",
            "Gameplay",
            "Reset Layout",
            "Email"
        ];
        settingsMenu.TextColor = Color.Black;
        settingsMenu.TextSelectedColor = Color.Black;
        settingsMenu.ItemHeight = 20;
        settingsMenu.OwnerItem = 1;
        settingsMenu.SubMenuShowDelay = 0;
        settingsMenu.ItemSelected += (_, _) => SettingsMenuSelect(settingsMenu);
        settingsMenu.WinHeight = 112;
        session.EndRead(settingsMenu);
        Menu endMenu = new(this);
        session.BeginRead(endMenu);
        endMenu.Name = "EndMenu";
        endMenu.Visible = false;
        endMenu.Priority = 310;
        endMenu.WinLeft = 0;
        endMenu.WinTop = 0;
        endMenu.WinWidth = 200;
        endMenu.Masked = true;
        endMenu.Alignment.AlignWidth = AlignWidth.None;
        endMenu.Alignment.AlignHeight = AlignHeight.None;
        endMenu.Alignment.HeightPercent = 0;
        endMenu.Alignment.WidthPercent = 0;
        endMenu.Alignment.LeftOffsetPercent = 0;
        endMenu.Alignment.RightOffsetPercent = 0;
        endMenu.Alignment.TopOffsetPercent = 0;
        endMenu.Alignment.BottomOffsetPercent = 0;
        endMenu.Alignment.LeftOffset = 0;
        endMenu.Alignment.RightOffset = 0;
        endMenu.Alignment.TopOffset = 0;
        endMenu.Alignment.BottomOffset = 0;
        endMenu.UseVideoMemory = false;
        endMenu.BorderWidth = 10;
        endMenu.BorderHeight = 5;
        endMenu.OverlapTopCorners = false;
        endMenu.Cursor = 0;
        endMenu.DoubleBuffered = true;
        endMenu.MaskColor = Color.Maroon;
        endMenu.FreeSurfaceOnHide = true;
        endMenu.ImageLibraryIndexFrame = 0;
        endMenu.ImageLibraryIndexTNormal = 2;
        endMenu.ImageLibraryIndexTSelected = 9;
        endMenu.LayoutItems =
        [
            "Surrender",
            "Exit to Title",
            "Exit to Windows"
        ];
        endMenu.TextColor = Color.Black;
        endMenu.TextSelectedColor = Color.Black;
        endMenu.ItemHeight = 20;
        endMenu.OwnerItem = 2;
        endMenu.SubMenuShowDelay = 0;
        endMenu.ItemSelected += (_, _) => EndMenuSelect(endMenu);
        endMenu.WinHeight = 92;
        session.EndRead(endMenu);
        Menu diskMenu = new(this);
        session.BeginRead(diskMenu);
        diskMenu.Name = "DiskMenu";
        diskMenu.Visible = false;
        diskMenu.Priority = 310;
        diskMenu.WinLeft = 0;
        diskMenu.WinTop = 0;
        diskMenu.WinWidth = 200;
        diskMenu.Masked = true;
        diskMenu.Alignment.AlignWidth = AlignWidth.None;
        diskMenu.Alignment.AlignHeight = AlignHeight.None;
        diskMenu.Alignment.HeightPercent = 0;
        diskMenu.Alignment.WidthPercent = 0;
        diskMenu.Alignment.LeftOffsetPercent = 0;
        diskMenu.Alignment.RightOffsetPercent = 0;
        diskMenu.Alignment.TopOffsetPercent = 0;
        diskMenu.Alignment.BottomOffsetPercent = 0;
        diskMenu.Alignment.LeftOffset = 0;
        diskMenu.Alignment.RightOffset = 0;
        diskMenu.Alignment.TopOffset = 0;
        diskMenu.Alignment.BottomOffset = 0;
        diskMenu.UseVideoMemory = false;
        diskMenu.BorderWidth = 10;
        diskMenu.BorderHeight = 5;
        diskMenu.OverlapTopCorners = false;
        diskMenu.Cursor = 0;
        diskMenu.DoubleBuffered = true;
        diskMenu.MaskColor = Color.Maroon;
        diskMenu.FreeSurfaceOnHide = true;
        diskMenu.ImageLibraryIndexFrame = 0;
        diskMenu.ImageLibraryIndexTNormal = 2;
        diskMenu.ImageLibraryIndexTSelected = 9;
        diskMenu.LayoutItems =
        [
            "Load Game",
            "Save Game"
        ];
        diskMenu.TextColor = Color.Black;
        diskMenu.TextSelectedColor = Color.Black;
        diskMenu.ItemHeight = 20;
        diskMenu.OwnerItem = 3;
        diskMenu.SubMenuShowDelay = 0;
        diskMenu.ItemSelected += (_, _) => DiskMenuSelect(diskMenu);
        diskMenu.WinHeight = 0;
        session.EndRead(diskMenu);
        StartMenu tcStartMenu = new(this);
        session.BeginRead(tcStartMenu);
        tcStartMenu.Name = "TCStartMenu";
        tcStartMenu.Visible = false;
        tcStartMenu.Priority = 305;
        tcStartMenu.WinLeft = 0;
        tcStartMenu.WinTop = 1000;
        tcStartMenu.WinWidth = 250;
        tcStartMenu.Masked = true;
        tcStartMenu.Alignment.AlignWidth = AlignWidth.None;
        tcStartMenu.Alignment.AlignHeight = AlignHeight.None;
        tcStartMenu.Alignment.HeightPercent = 0;
        tcStartMenu.Alignment.WidthPercent = 0;
        tcStartMenu.Alignment.LeftOffsetPercent = 0;
        tcStartMenu.Alignment.RightOffsetPercent = 0;
        tcStartMenu.Alignment.TopOffsetPercent = 0;
        tcStartMenu.Alignment.BottomOffsetPercent = 0;
        tcStartMenu.Alignment.LeftOffset = 0;
        tcStartMenu.Alignment.RightOffset = 0;
        tcStartMenu.Alignment.TopOffset = 0;
        tcStartMenu.Alignment.BottomOffset = 0;
        tcStartMenu.UseVideoMemory = false;
        tcStartMenu.BorderWidth = 50;
        tcStartMenu.BorderHeight = 15;
        tcStartMenu.OverlapTopCorners = false;
        tcStartMenu.Cursor = 0;
        tcStartMenu.DoubleBuffered = true;
        tcStartMenu.MaskColor = Color.Black;
        tcStartMenu.FreeSurfaceOnHide = true;
        tcStartMenu.ImageLibraryIndexFrame = 7;
        tcStartMenu.ImageLibraryIndexTNormal = 2;
        tcStartMenu.ImageLibraryIndexTSelected = 0;
        tcStartMenu.LayoutItems =
        [
            "Overviews",
            "Settings",
            "End Combat",
            "Disk",
            "Help"
        ];
        tcStartMenu.TextColor = new Color(0, 0, 96);
        tcStartMenu.TextSelectedColor = new Color(64, 64, 255);
        tcStartMenu.ItemHeight = 39;
        tcStartMenu.OwnerItem = 0;
        tcStartMenu.SubMenuShowDelay = 5;
        tcStartMenu.WinHeight = 0;
        session.EndRead(tcStartMenu);
        LayoutIvTranslator translator = new(this);
        session.BeginRead(translator);
        translator.Name = "Translator";
        translator.DictionaryName = "AoW";
        translator.TargetsData.Add(new TranslationTarget("", PropertyName: "Items", Options: 0));
        translator.TargetsData.Add(new TranslationTarget("", PropertyName: "Text", Options: 0));
        translator.TargetsData.Add(new TranslationTarget("", PropertyName: "ToolTipText", Options: 0));
        session.EndRead(translator);
        Menu helpMenu = new(this);
        session.BeginRead(helpMenu);
        helpMenu.Name = "HelpMenu";
        helpMenu.Visible = false;
        helpMenu.Priority = 310;
        helpMenu.WinLeft = 0;
        helpMenu.WinTop = 0;
        helpMenu.WinWidth = 200;
        helpMenu.Masked = true;
        helpMenu.Alignment.AlignWidth = AlignWidth.None;
        helpMenu.Alignment.AlignHeight = AlignHeight.None;
        helpMenu.Alignment.HeightPercent = 0;
        helpMenu.Alignment.WidthPercent = 0;
        helpMenu.Alignment.LeftOffsetPercent = 0;
        helpMenu.Alignment.RightOffsetPercent = 0;
        helpMenu.Alignment.TopOffsetPercent = 0;
        helpMenu.Alignment.BottomOffsetPercent = 0;
        helpMenu.Alignment.LeftOffset = 0;
        helpMenu.Alignment.RightOffset = 0;
        helpMenu.Alignment.TopOffset = 0;
        helpMenu.Alignment.BottomOffset = 0;
        helpMenu.UseVideoMemory = false;
        helpMenu.BorderWidth = 10;
        helpMenu.BorderHeight = 5;
        helpMenu.OverlapTopCorners = false;
        helpMenu.Cursor = 0;
        helpMenu.DoubleBuffered = true;
        helpMenu.MaskColor = Color.Maroon;
        helpMenu.FreeSurfaceOnHide = true;
        helpMenu.ImageLibraryIndexFrame = 0;
        helpMenu.ImageLibraryIndexTNormal = 2;
        helpMenu.ImageLibraryIndexTSelected = 9;
        helpMenu.LayoutItems =
        [
            "General Interface",
            "Map Interface",
            "www.ageofwonders.com"
        ];
        helpMenu.TextColor = Color.Black;
        helpMenu.TextSelectedColor = Color.Black;
        helpMenu.ItemHeight = 20;
        helpMenu.OwnerItem = 4;
        helpMenu.SubMenuShowDelay = 0;
        helpMenu.ItemSelected += (_, _) => HelpMenuSelect(helpMenu);
        helpMenu.WinHeight = 0;
        session.EndRead(helpMenu);
        Menu tcovMenu = new(this);
        session.BeginRead(tcovMenu);
        tcovMenu.Name = "TCOVMenu";
        tcovMenu.Visible = false;
        tcovMenu.Priority = 310;
        tcovMenu.WinLeft = 0;
        tcovMenu.WinTop = 0;
        tcovMenu.WinWidth = 200;
        tcovMenu.Masked = true;
        tcovMenu.Alignment.AlignWidth = AlignWidth.None;
        tcovMenu.Alignment.AlignHeight = AlignHeight.None;
        tcovMenu.Alignment.HeightPercent = 0;
        tcovMenu.Alignment.WidthPercent = 0;
        tcovMenu.Alignment.LeftOffsetPercent = 0;
        tcovMenu.Alignment.RightOffsetPercent = 0;
        tcovMenu.Alignment.TopOffsetPercent = 0;
        tcovMenu.Alignment.BottomOffsetPercent = 0;
        tcovMenu.Alignment.LeftOffset = 0;
        tcovMenu.Alignment.RightOffset = 0;
        tcovMenu.Alignment.TopOffset = 0;
        tcovMenu.Alignment.BottomOffset = 0;
        tcovMenu.UseVideoMemory = false;
        tcovMenu.BorderWidth = 10;
        tcovMenu.BorderHeight = 5;
        tcovMenu.OverlapTopCorners = false;
        tcovMenu.Cursor = 0;
        tcovMenu.DoubleBuffered = true;
        tcovMenu.MaskColor = Color.Maroon;
        tcovMenu.FreeSurfaceOnHide = true;
        tcovMenu.ImageLibraryIndexFrame = 0;
        tcovMenu.ImageLibraryIndexTNormal = 2;
        tcovMenu.ImageLibraryIndexTSelected = 9;
        tcovMenu.LayoutItems =
        [
            "Background"
        ];
        tcovMenu.TextColor = Color.Black;
        tcovMenu.TextSelectedColor = Color.Black;
        tcovMenu.ItemHeight = 20;
        tcovMenu.OwnerItem = 0;
        tcovMenu.SubMenuShowDelay = 0;
        tcovMenu.ItemSelected += (_, _) => OverViewsMenuSelect(tcovMenu);
        tcovMenu.WinHeight = 0;
        session.EndRead(tcovMenu);
        Menu tcDiskMenu = new(this);
        session.BeginRead(tcDiskMenu);
        tcDiskMenu.Name = "TCDiskMenu";
        tcDiskMenu.Visible = false;
        tcDiskMenu.Priority = 310;
        tcDiskMenu.WinLeft = 0;
        tcDiskMenu.WinTop = 0;
        tcDiskMenu.WinWidth = 200;
        tcDiskMenu.Masked = true;
        tcDiskMenu.Alignment.AlignWidth = AlignWidth.None;
        tcDiskMenu.Alignment.AlignHeight = AlignHeight.None;
        tcDiskMenu.Alignment.HeightPercent = 0;
        tcDiskMenu.Alignment.WidthPercent = 0;
        tcDiskMenu.Alignment.LeftOffsetPercent = 0;
        tcDiskMenu.Alignment.RightOffsetPercent = 0;
        tcDiskMenu.Alignment.TopOffsetPercent = 0;
        tcDiskMenu.Alignment.BottomOffsetPercent = 0;
        tcDiskMenu.Alignment.LeftOffset = 0;
        tcDiskMenu.Alignment.RightOffset = 0;
        tcDiskMenu.Alignment.TopOffset = 0;
        tcDiskMenu.Alignment.BottomOffset = 0;
        tcDiskMenu.UseVideoMemory = false;
        tcDiskMenu.BorderWidth = 10;
        tcDiskMenu.BorderHeight = 5;
        tcDiskMenu.OverlapTopCorners = false;
        tcDiskMenu.Cursor = 0;
        tcDiskMenu.DoubleBuffered = true;
        tcDiskMenu.MaskColor = Color.Maroon;
        tcDiskMenu.FreeSurfaceOnHide = true;
        tcDiskMenu.ImageLibraryIndexFrame = 0;
        tcDiskMenu.ImageLibraryIndexTNormal = 2;
        tcDiskMenu.ImageLibraryIndexTSelected = 9;
        tcDiskMenu.LayoutItems =
        [
            "Load Game"
        ];
        tcDiskMenu.TextColor = Color.Black;
        tcDiskMenu.TextSelectedColor = Color.Black;
        tcDiskMenu.ItemHeight = 20;
        tcDiskMenu.OwnerItem = 3;
        tcDiskMenu.SubMenuShowDelay = 0;
        tcDiskMenu.ItemSelected += (_, _) => DiskMenuSelect(tcDiskMenu);
        tcDiskMenu.WinHeight = 0;
        session.EndRead(tcDiskMenu);
        Menu tcHelpMenu = new(this);
        session.BeginRead(tcHelpMenu);
        tcHelpMenu.Name = "TCHelpMenu";
        tcHelpMenu.Visible = false;
        tcHelpMenu.Priority = 310;
        tcHelpMenu.WinLeft = 0;
        tcHelpMenu.WinTop = 0;
        tcHelpMenu.WinWidth = 200;
        tcHelpMenu.Masked = true;
        tcHelpMenu.Alignment.AlignWidth = AlignWidth.None;
        tcHelpMenu.Alignment.AlignHeight = AlignHeight.None;
        tcHelpMenu.Alignment.HeightPercent = 0;
        tcHelpMenu.Alignment.WidthPercent = 0;
        tcHelpMenu.Alignment.LeftOffsetPercent = 0;
        tcHelpMenu.Alignment.RightOffsetPercent = 0;
        tcHelpMenu.Alignment.TopOffsetPercent = 0;
        tcHelpMenu.Alignment.BottomOffsetPercent = 0;
        tcHelpMenu.Alignment.LeftOffset = 0;
        tcHelpMenu.Alignment.RightOffset = 0;
        tcHelpMenu.Alignment.TopOffset = 0;
        tcHelpMenu.Alignment.BottomOffset = 0;
        tcHelpMenu.UseVideoMemory = false;
        tcHelpMenu.BorderWidth = 10;
        tcHelpMenu.BorderHeight = 5;
        tcHelpMenu.OverlapTopCorners = false;
        tcHelpMenu.Cursor = 0;
        tcHelpMenu.DoubleBuffered = true;
        tcHelpMenu.MaskColor = Color.Maroon;
        tcHelpMenu.FreeSurfaceOnHide = true;
        tcHelpMenu.ImageLibraryIndexFrame = 0;
        tcHelpMenu.ImageLibraryIndexTNormal = 2;
        tcHelpMenu.ImageLibraryIndexTSelected = 9;
        tcHelpMenu.LayoutItems =
        [
            "General Interface",
            "Map Interface",
            "www.ageofwonders.com"
        ];
        tcHelpMenu.TextColor = Color.Black;
        tcHelpMenu.TextSelectedColor = Color.Black;
        tcHelpMenu.ItemHeight = 20;
        tcHelpMenu.OwnerItem = 4;
        tcHelpMenu.SubMenuShowDelay = 0;
        tcHelpMenu.ItemSelected += (_, _) => HelpMenuSelect(tcHelpMenu);
        tcHelpMenu.WinHeight = 0;
        session.EndRead(tcHelpMenu);
        Menu tcSettingsMenu = new(this);
        session.BeginRead(tcSettingsMenu);
        tcSettingsMenu.Name = "TCSettingsMenu";
        tcSettingsMenu.Visible = false;
        tcSettingsMenu.Priority = 310;
        tcSettingsMenu.WinLeft = 0;
        tcSettingsMenu.WinTop = 0;
        tcSettingsMenu.WinWidth = 200;
        tcSettingsMenu.Masked = true;
        tcSettingsMenu.Alignment.AlignWidth = AlignWidth.None;
        tcSettingsMenu.Alignment.AlignHeight = AlignHeight.None;
        tcSettingsMenu.Alignment.HeightPercent = 0;
        tcSettingsMenu.Alignment.WidthPercent = 0;
        tcSettingsMenu.Alignment.LeftOffsetPercent = 0;
        tcSettingsMenu.Alignment.RightOffsetPercent = 0;
        tcSettingsMenu.Alignment.TopOffsetPercent = 0;
        tcSettingsMenu.Alignment.BottomOffsetPercent = 0;
        tcSettingsMenu.Alignment.LeftOffset = 0;
        tcSettingsMenu.Alignment.RightOffset = 0;
        tcSettingsMenu.Alignment.TopOffset = 0;
        tcSettingsMenu.Alignment.BottomOffset = 0;
        tcSettingsMenu.UseVideoMemory = false;
        tcSettingsMenu.BorderWidth = 10;
        tcSettingsMenu.BorderHeight = 5;
        tcSettingsMenu.OverlapTopCorners = false;
        tcSettingsMenu.Cursor = 0;
        tcSettingsMenu.DoubleBuffered = true;
        tcSettingsMenu.MaskColor = Color.Maroon;
        tcSettingsMenu.FreeSurfaceOnHide = true;
        tcSettingsMenu.ImageLibraryIndexFrame = 0;
        tcSettingsMenu.ImageLibraryIndexTNormal = 2;
        tcSettingsMenu.ImageLibraryIndexTSelected = 9;
        tcSettingsMenu.LayoutItems =
        [
            "Display",
            "Sound",
            "Gameplay",
            "Reset Layout",
            "Email"
        ];
        tcSettingsMenu.TextColor = Color.Black;
        tcSettingsMenu.TextSelectedColor = Color.Black;
        tcSettingsMenu.ItemHeight = 20;
        tcSettingsMenu.OwnerItem = 1;
        tcSettingsMenu.SubMenuShowDelay = 0;
        tcSettingsMenu.ItemSelected += (_, _) => SettingsMenuSelect(tcSettingsMenu);
        tcSettingsMenu.WinHeight = 0;
        session.EndRead(tcSettingsMenu);
        Menu tcEndMenu = new(this);
        session.BeginRead(tcEndMenu);
        tcEndMenu.Name = "TCEndMenu";
        tcEndMenu.Visible = false;
        tcEndMenu.Priority = 310;
        tcEndMenu.WinLeft = 0;
        tcEndMenu.WinTop = 0;
        tcEndMenu.WinWidth = 200;
        tcEndMenu.Masked = true;
        tcEndMenu.Alignment.AlignWidth = AlignWidth.None;
        tcEndMenu.Alignment.AlignHeight = AlignHeight.None;
        tcEndMenu.Alignment.HeightPercent = 0;
        tcEndMenu.Alignment.WidthPercent = 0;
        tcEndMenu.Alignment.LeftOffsetPercent = 0;
        tcEndMenu.Alignment.RightOffsetPercent = 0;
        tcEndMenu.Alignment.TopOffsetPercent = 0;
        tcEndMenu.Alignment.BottomOffsetPercent = 0;
        tcEndMenu.Alignment.LeftOffset = 0;
        tcEndMenu.Alignment.RightOffset = 0;
        tcEndMenu.Alignment.TopOffset = 0;
        tcEndMenu.Alignment.BottomOffset = 0;
        tcEndMenu.UseVideoMemory = false;
        tcEndMenu.BorderWidth = 10;
        tcEndMenu.BorderHeight = 5;
        tcEndMenu.OverlapTopCorners = false;
        tcEndMenu.Cursor = 0;
        tcEndMenu.DoubleBuffered = true;
        tcEndMenu.MaskColor = Color.Maroon;
        tcEndMenu.FreeSurfaceOnHide = true;
        tcEndMenu.ImageLibraryIndexFrame = 0;
        tcEndMenu.ImageLibraryIndexTNormal = 2;
        tcEndMenu.ImageLibraryIndexTSelected = 9;
        tcEndMenu.LayoutItems =
        [
            "Surrender"
        ];
        tcEndMenu.TextColor = Color.Black;
        tcEndMenu.TextSelectedColor = Color.Black;
        tcEndMenu.ItemHeight = 20;
        tcEndMenu.OwnerItem = 2;
        tcEndMenu.SubMenuShowDelay = 0;
        tcEndMenu.ItemSelected += (_, _) => TCEndMenuSelect(tcEndMenu);
        tcEndMenu.WinHeight = 0;
        session.EndRead(tcEndMenu);
        session.EndRead(this);
        OverviewsMenu.OwnerMenu = startMenu;
        settingsMenu.OwnerMenu = startMenu;
        endMenu.OwnerMenu = startMenu;
        diskMenu.OwnerMenu = startMenu;
        helpMenu.OwnerMenu = startMenu;
        tcovMenu.OwnerMenu = tcStartMenu;
        tcDiskMenu.OwnerMenu = tcStartMenu;
        tcHelpMenu.OwnerMenu = tcStartMenu;
        tcSettingsMenu.OwnerMenu = tcStartMenu;
        tcEndMenu.OwnerMenu = tcStartMenu;
        Loaded();
        startMenu.Loaded();
        OverviewsMenu.Loaded();
        settingsMenu.Loaded();
        endMenu.Loaded();
        diskMenu.Loaded();
        tcStartMenu.Loaded();
        translator.Loaded();
        helpMenu.Loaded();
        tcovMenu.Loaded();
        tcDiskMenu.Loaded();
        tcHelpMenu.Loaded();
        tcSettingsMenu.Loaded();
        tcEndMenu.Loaded();
        session.Resolve(this);
        startMenu.WindowManager = UI.General.Manager;
        startMenu.ImageLibraryFrame = UI.Graphics.DragonMenu;
        startMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        startMenu.ImageLibraryTextureSelected = UI.Graphics.GenericTextures;
        startMenu.Font = UI.Fonts.Age10Bold;
        session.Defer("TBWindow", (TaskBar module) => startMenu.OwnerMenuBar = module.WorldStartMenuBar);
        startMenu.ImageLibraryWholeMenu = UI.Graphics.DragonMenu;
        OverviewsMenu.WindowManager = UI.General.Manager;
        OverviewsMenu.ImageLibraryFrame = UI.Graphics.Menus;
        OverviewsMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        OverviewsMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        OverviewsMenu.Font = UI.Fonts.Age10;
        settingsMenu.WindowManager = UI.General.Manager;
        settingsMenu.ImageLibraryFrame = UI.Graphics.Menus;
        settingsMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        settingsMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        settingsMenu.Font = UI.Fonts.Age10;
        endMenu.WindowManager = UI.General.Manager;
        endMenu.ImageLibraryFrame = UI.Graphics.Menus;
        endMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        endMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        endMenu.Font = UI.Fonts.Age10;
        diskMenu.WindowManager = UI.General.Manager;
        diskMenu.ImageLibraryFrame = UI.Graphics.Menus;
        diskMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        diskMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        diskMenu.Font = UI.Fonts.Age10;
        tcStartMenu.WindowManager = UI.General.Manager;
        tcStartMenu.ImageLibraryFrame = UI.Graphics.DragonMenu;
        tcStartMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcStartMenu.ImageLibraryTextureSelected = UI.Graphics.GenericTextures;
        tcStartMenu.Font = UI.Fonts.Age10Bold;
        session.Defer("TBWindow", (TaskBar module) => tcStartMenu.OwnerMenuBar = module.CombatStartMenuBar);
        tcStartMenu.ImageLibraryWholeMenu = UI.Graphics.DragonMenu;
        helpMenu.WindowManager = UI.General.Manager;
        helpMenu.ImageLibraryFrame = UI.Graphics.Menus;
        helpMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        helpMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        helpMenu.Font = UI.Fonts.Age10;
        tcovMenu.WindowManager = UI.General.Manager;
        tcovMenu.ImageLibraryFrame = UI.Graphics.Menus;
        tcovMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcovMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        tcovMenu.Font = UI.Fonts.Age10;
        tcDiskMenu.WindowManager = UI.General.Manager;
        tcDiskMenu.ImageLibraryFrame = UI.Graphics.Menus;
        tcDiskMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcDiskMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        tcDiskMenu.Font = UI.Fonts.Age10;
        tcHelpMenu.WindowManager = UI.General.Manager;
        tcHelpMenu.ImageLibraryFrame = UI.Graphics.Menus;
        tcHelpMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcHelpMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        tcHelpMenu.Font = UI.Fonts.Age10;
        tcSettingsMenu.WindowManager = UI.General.Manager;
        tcSettingsMenu.ImageLibraryFrame = UI.Graphics.Menus;
        tcSettingsMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcSettingsMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        tcSettingsMenu.Font = UI.Fonts.Age10;
        tcEndMenu.WindowManager = UI.General.Manager;
        tcEndMenu.ImageLibraryFrame = UI.Graphics.Menus;
        tcEndMenu.ImageLibraryTextureNormal = UI.Graphics.GenericTextures;
        tcEndMenu.ImageLibraryTextureSelected = UI.Graphics.Menus;
        tcEndMenu.Font = UI.Fonts.Age10;
    }
}
