// Translated from AoWPWindows.pas.
using System.Collections.Immutable;
using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

// published menu components
public sealed partial class PopupWindows(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Menu OverviewsMenu { get; private set; } = null!;

    // AoWPWindows.pas:61
    public void SettingsMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                UI.VideoDialog.ShowModes();
                break;
            case 1:
                ShowSoundSettings(UI.SoundDialog);
                break;
            case 2:
                UI.GamePlayDialog.Window.Visible = true;
                break;
            case 3:
                UI.General.ResetLayout();
                break;
            case 4:
                EmailSettingsDialog.ShowEmailSettings(UI.EmailSettingsDialog);
                break;
            case 5:
                UI.DebugWindow.Show();
                break;
            default:
                break;
        }
    }

    // AoWPWindows.pas:83
    public void DiskMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                UI.FileDialogWindow.Mode = 0;
                UI.FileDialogWindow.Window.Visible = true;
                break;
            case 1:
                UI.FileDialogWindow.Mode = 1;
                UI.FileDialogWindow.Window.Visible = true;
                break;
            default:
                break;
        }
    }

    // AoWPWindows.pas:91
    public void OverViewsMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                // { Original opens the information book. }
                ShowInformationBook(UI.WorldMap, eventValue: null, done: null);
                break;
            case 1:
                if (UI.Engine.Campaign is not null)
                {
                    UI.WorldMap.ShowCampaignHistory();
                }

                break;
            default:
                break;
        }
    }

    // AoWPWindows.pas:99
    public void TCEndMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                string quitCombat = UI.Engine.TranslateResourceString(QuitCombatText);
                string confirm = UI.Engine.TranslateResourceString(LobbyText.ConfirmText);
                UI.ConfirmationDialog.Confirm(confirm, text: quitCombat, onConfirmed: SurrenderCombat);
                break;
            default:
                break;
        }
    }

    // AOWDialogWin.pas:73, action 6: the seated player gives up the battle.
    internal void SurrenderCombat()
    {
        CombatMap? combatMap = UI.Engine.CombatMapOrNull;
        combatMap?.Surrender(combatMap.SeatedCombatPlayer);
    }

    // AOWDialogWin.pas:73, action 4: the seated player gives up the game.
    private void SurrenderEmpire()
    {
        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        _ = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).Surrender();
    }

    // AoWPWindows.pas:115
    public const string AgeOfWondersUrl = "http://www.ageofwonders.com";

    // AoWPWindows.pas:107
    public void HelpMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                UI.HelpWindow.ShowHelp(507);
                break;
            case 1:
                UI.HelpWindow.ShowHelp(500);
                break;
            case 2:
                // The original switches to windowed mode first. The port runs borderless
                // fullscreen, and the browser opens over it.
                (RtlHost.Shell ?? throw new InvalidOperationException($"No shell service opens {AgeOfWondersUrl}")).OpenUrl(AgeOfWondersUrl);
                break;
            default:
                break;
        }
    }

    // AoWPWindows.pas:73. Keep all three branches across the host boundary.
    public void EndMenuSelect(Menu sender)
    {
        switch (sender.SelectedItem)
        {
            case 0:
                if (SeatedCommand.Available(UI))
                {
                    UI.ConfirmationDialog.Confirm(
                        UI.Engine.TranslateResourceString(LobbyText.ConfirmText),
                        text: UI.Engine.TranslateResourceString(s_surrenderYourEmpireText),
                        onConfirmed: SurrenderEmpire);
                }

                break;
            case 1:
                UI.Engine.StrategicMap.ExitGame(ExitGameMode.Terminate, done: null);
                break;
            case 2:
                if (UI.Engine.Demo)
                {
                    UI.TitleWindow.ShowExitSplash();
                }
                else
                {
                    _ = GameHost.MainForm.CloseRequested();
                }

                break;
            default:
                break;
        }
    }

    // The original fills this table from resource strings in its package initialization (AoWEPACK.dpl InitResStrings table, slots 558E8240 to 558E824C).
    private static readonly ImmutableArray<string> s_victoryConditionTexts = [GameText.NoneText, "Conquer locations", "Accumulate gold", "Accumulate mana"];
    // The original fills this table from resource strings in its package initialization (AoWEPACK.dpl InitResStrings table, slots 558E821C to 558E8224).
    private static readonly ImmutableArray<string> s_playerConnectionTypeTexts = ["Single Computer", "Internet/Lan", "Play by email"];
    private static readonly string s_alliedVictoryFormat = "Allied victory: %s";
    private static readonly string s_conquerMapText = "Conquer the map";
    private static readonly string s_disabledText = "Disabled";
    private static readonly string s_enabledText = "Enabled";
    private static readonly string s_gameTypeFormat = "Game type: %s";
    private static readonly string s_hotSeatText = "Hot Seat";
    private static readonly string s_maximumPlayerHeroesFormat = "Maximum player heroes: %s";
    private static readonly string s_maximumSphereLevelFormat = "Maximum sphere level: %s";
    private static readonly string s_objectiveFormat = "Objective: %s";
    private static readonly string s_playersOnMapFormat = "Players on map: %s";
    private static readonly string s_surrenderYourEmpireText = "Surrender your empire?";
    private static readonly string s_turnModeFormat = "Turn mode: %s";

    internal static string QuitCombatText { get; } = "Surrender your forces?";

    private static readonly string s_mapSettingsText = "Scenario Info:";
    private static readonly string s_dayLimitFormat = "Turn Limit: %s";

    private static void ShowSoundSettings(SoundDialog dialog)
    {
        dialog.AddButton.Visible = false;
        dialog.FindFiles();
        dialog.SoundSetup();
        dialog.Window.Visible = true;
    }

    internal static void ShowInformationBook(WorldMap dialog, ShowBookEventLog? eventValue, ExecuteDoneEvent? done)
    {
        dialog.CloseBookForNextLog();
        dialog.SetBookClosedHandler(DelegateRoutines.RebindDelegate<NotifyEvent<object>>(done));
        _ = (eventValue?.AddRef());
        dialog.BookContext = eventValue;
        dialog.LeftPageLabel.Text = dialog.UI.Engine.StrategicMap.MapName;
        dialog.LeftPageMemo.Items.Clear();
        dialog.LeftPageMemo.Items.AddStrings((DelphiStringCollection)(object)dialog.UI.Engine.StrategicMap.Description);
        string text = dialog.UI.Engine.TranslateResourceString(s_mapSettingsText);
        dialog.RightPageLabel.Text = text;
        dialog.RightPageMemo.Items.Clear();
        if (dialog.UI.Engine.StrategicMap.VictoryCondition == StrategicMapVictoryCondition.None)
        {
            string text2 = dialog.UI.Engine.TranslateResourceString(s_conquerMapText);
            string s = dialog.UI.Engine.TranslateResourceString(s_objectiveFormat);
            FormatArg value = (FormatArg)text2;
            string text3 = AbilityRules.Format(s, arguments: new ReadOnlySpan<FormatArg>(ref value));
            _ = dialog.RightPageMemo.Items.Add(text3);
        }
        else
        {
            string text4 = dialog.UI.Engine.TranslateResourceString(s_victoryConditionTexts[(int)dialog.UI.Engine.StrategicMap.VictoryCondition]);
            string s2 = dialog.UI.Engine.TranslateResourceString(s_objectiveFormat);
            FormatArg value2 = (FormatArg)text4;
            string text5 = AbilityRules.Format(s2, arguments: new ReadOnlySpan<FormatArg>(ref value2));
            _ = dialog.RightPageMemo.Items.Add(text5);
        }
        if (dialog.UI.Engine.StrategicMap.DayLimit > 0)
        {
            string s3 = dialog.UI.Engine.TranslateResourceString(s_dayLimitFormat);
            FormatArg value3 = (FormatArg)dialog.UI.Engine.StrategicMap.DayLimit.ToString(CultureInfo.InvariantCulture);
            string text6 = AbilityRules.Format(s3, arguments: new ReadOnlySpan<FormatArg>(ref value3));
            _ = dialog.RightPageMemo.Items.Add(text6);
        }
        if (dialog.UI.Engine.StrategicMap.AlliedVictory)
        {
            string text7 = dialog.UI.Engine.TranslateResourceString(s_enabledText);
            string s4 = dialog.UI.Engine.TranslateResourceString(s_alliedVictoryFormat);
            FormatArg value4 = (FormatArg)text7;
            string text8 = AbilityRules.Format(s4, arguments: new ReadOnlySpan<FormatArg>(ref value4));
            _ = dialog.RightPageMemo.Items.Add(text8);
        }
        else
        {
            string text9 = dialog.UI.Engine.TranslateResourceString(s_disabledText);
            string s5 = dialog.UI.Engine.TranslateResourceString(s_alliedVictoryFormat);
            FormatArg value5 = (FormatArg)text9;
            string text10 = AbilityRules.Format(s5, arguments: new ReadOnlySpan<FormatArg>(ref value5));
            _ = dialog.RightPageMemo.Items.Add(text10);
        }
        int count = dialog.UI.Engine.StrategicMap.Players.GetCount();
        string s6 = dialog.UI.Engine.TranslateResourceString(s_playersOnMapFormat);
        FormatArg value6 = (FormatArg)(count - 1).ToString(CultureInfo.InvariantCulture);
        string text11 = AbilityRules.Format(s6, arguments: new ReadOnlySpan<FormatArg>(ref value6));
        _ = dialog.RightPageMemo.Items.Add(text11);
        string s7 = dialog.UI.Engine.TranslateResourceString(s_maximumSphereLevelFormat);
        FormatArg value7 = (FormatArg)dialog.UI.Engine.StrategicMap.SphereCount.ToString(CultureInfo.InvariantCulture);
        string text12 = AbilityRules.Format(s7, arguments: new ReadOnlySpan<FormatArg>(ref value7));
        _ = dialog.RightPageMemo.Items.Add(text12);
        string s8 = dialog.UI.Engine.TranslateResourceString(s_maximumPlayerHeroesFormat);
        FormatArg value8 = (FormatArg)dialog.UI.Engine.StrategicMap.HeroCountMax.ToString(CultureInfo.InvariantCulture);
        string text13 = AbilityRules.Format(s8, arguments: new ReadOnlySpan<FormatArg>(ref value8));
        _ = dialog.RightPageMemo.Items.Add(text13);
        StrategicMap strategicMap = dialog.UI.Engine.StrategicMap;
        if (strategicMap.ConnectionType == PlayerConnectionType.Local && strategicMap.RequestCombatType)
        {
            string text14 = dialog.UI.Engine.TranslateResourceString(s_playerConnectionTypeTexts[(int)strategicMap.ConnectionType]);
            string text15 = dialog.UI.Engine.TranslateResourceString(s_hotSeatText);
            string s9 = dialog.UI.Engine.TranslateResourceString(s_gameTypeFormat);
            FormatArg value9 = (FormatArg)(text14 + "/" + text15);
            string text16 = AbilityRules.Format(s9, arguments: new ReadOnlySpan<FormatArg>(ref value9));
            _ = dialog.RightPageMemo.Items.Add(text16);
        }
        else
        {
            string text17 = dialog.UI.Engine.TranslateResourceString(s_playerConnectionTypeTexts[(int)dialog.UI.Engine.StrategicMap.ConnectionType]);
            string s10 = dialog.UI.Engine.TranslateResourceString(s_gameTypeFormat);
            FormatArg value10 = (FormatArg)text17;
            string text18 = AbilityRules.Format(s10, arguments: new ReadOnlySpan<FormatArg>(ref value10));
            _ = dialog.RightPageMemo.Items.Add(text18);
        }
        string text19 = dialog.UI.Engine.TranslateResourceString(GameText.PlayModeTexts[(int)dialog.UI.Engine.StrategicMap.PlayMode]);
        string s11 = dialog.UI.Engine.TranslateResourceString(s_turnModeFormat);
        FormatArg value11 = (FormatArg)text19;
        string text20 = AbilityRules.Format(s11, arguments: new ReadOnlySpan<FormatArg>(ref value11));
        _ = dialog.RightPageMemo.Items.Add(text20);
        dialog.LeftPagePicture.Visible = false;
        dialog.RightPagePicture.Visible = false;
        dialog.LeftPageMemo.Visible = true;
        dialog.RightPageMemo.Visible = true;
        dialog.BackButton.Visible = false;
        dialog.CancelButton.Visible = false;
        dialog.NextButton.Visible = false;
        dialog.Book.Visible = true;
        _ = (dialog.Book.BackSurface?.Clear(dialog.Book.MaskColor));
        dialog.UI.General.Manager.OverlayPriority = 49;
    }
}
