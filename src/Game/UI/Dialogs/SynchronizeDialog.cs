// Translated from AoWSyncDlg.pas.
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class SynchronizeDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Image LeftShield { get; private set; } = null!;
    public Label PlayerNameLabel { get; private set; } = null!;
    public Label PlayerRaceLabel { get; private set; } = null!;
    public Label TurnLabel { get; private set; } = null!;
    public Image RightShield { get; private set; } = null!;

    // AoWSyncDlg.pas:45
    public PlayerSetupSettings? GetPlayerSetup()
    {
        int index = UI.SetupEvents.SetupControl.Settings.IndexOfRemoteId(UI.SetupEvents.SetupControl.RemotePlayer.RemoteId);
        return index != -1 ? UI.SetupEvents.SetupControl.Settings.GetSettings(index) : null;
    }

    // AoWSyncDlg.pas:54
    public void FaceFramePreDraw(LockedSurface surface)
    {
        PlayerSetupSettings? settings = GetPlayerSetup();
        if (settings is not null)
        {
            Rect r = new(Window.WinLeft + 188, Window.WinTop + 40, Window.WinLeft + 188 + 103, Window.WinTop + 40 + 128);
            settings.Leader.ShowFace(r, lockedSurface: surface);
        }
    }

    // AoWSyncDlg.pas:67
    public void DlgShow()
    {
        PlayerSetupSettings? settings = GetPlayerSetup();
        if (settings is not null)
        {
            if (!UI.SetupEvents.SetupControl.Settings.CustomizeLeaders)
            {
                int i = UI.SetupEvents.SetupControl.Settings.RemotePlayers.IndexOfRemoteId(UI.SetupEvents.SetupControl.RemotePlayer.RemoteId);
                if (i != -1)
                {
                    RemotePlayer player = UI.SetupEvents.SetupControl.Settings.RemotePlayers.GetPlayers(i);
                    PlayerNameLabel.Text = player.Name;
                }
                else
                {
                    PlayerNameLabel.Text = settings.Leader.HeroName;
                }
            }
            else
            {
                PlayerNameLabel.Text = settings.Leader.HeroName;
            }

            string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[settings.Race]);
            PlayerRaceLabel.Text = raceNamesPlural;
            int day2 = UI.Engine.StrategicMap.Day;
            if (day2 == 0)
            {
                day2 = 1;
            }

            string day = UI.Engine.TranslateResourceString(GameText.DayText);
            TurnLabel.Text = $"{day} {day2.ToString(CultureInfo.InvariantCulture)}";
            LeftShield.CurrentImage = settings.Race + 26;
            RightShield.CurrentImage = settings.Race + 26;
        }
    }
}
