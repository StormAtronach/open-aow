// Translated from AoWTBWindow.pas.
using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;
using static Aow.Rtl.RtlHost;
namespace Aow.Game.UI.Dialogs;

// indicator frame/step, world/combat clock delays, chat flash countdown
public sealed partial class TaskBar(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window TaskWindow { get; private set; } = null!;
    public MenuBar WorldStartMenuBar { get; private set; } = null!;
    public Edit WorldMessageEdit { get; set; } = null!;
    public Label WorldGoldIncomeLabel { get; private set; } = null!;
    public Label WorldGoldTotalLabel { get; private set; } = null!;
    public TurnButton WorldTurnButton { get; set; } = null!;
    public Button PartyButton { get; private set; } = null!;
    public Button StructureButton { get; private set; } = null!;
    public Button ChatButton { get; private set; } = null!;
    public Label WorldTimeLabel { get; private set; } = null!;
    public Frame PlayerIndicatorFrame { get; set; } = null!;
    public Image CurrentPlayerImage { get; private set; } = null!;
    public Panel WorldPanel { get; private set; } = null!;
    public MenuBar CombatStartMenuBar { get; private set; } = null!;
    public Edit CombatMessageEdit { get; private set; } = null!;
    public TurnButton CombatTurnButton { get; private set; } = null!;
    public Button CombatScannerButton { get; private set; } = null!;
    public Button CombatUnitButton { get; private set; } = null!;
    public Label CombatTimeLabel { get; private set; } = null!;
    public Frame CombatPlayerIndicatorFrame { get; private set; } = null!;
    public Image CombatCurrentPlayerImage { get; private set; } = null!;
    public Panel CombatPanel { get; private set; } = null!;
    public Button CombatChatButton { get; private set; } = null!;
    public Label WorldGoldSignLabel { get; private set; } = null!;
    public Label WorldManaIncomeLabel { get; private set; } = null!;
    public Label WorldManaTotalLabel { get; private set; } = null!;
    public Label WorldManaSignLabel { get; private set; } = null!;
    public Label CombatGoldIncomeLabel { get; private set; } = null!;
    public Label CombatGoldTotalLabel { get; private set; } = null!;
    public Label CombatGoldSignLabel { get; private set; } = null!;
    public Label CombatManaIncomeLabel { get; private set; } = null!;
    public Label CombatManaTotalLabel { get; private set; } = null!;
    public Label CombatManaSignLabel { get; private set; } = null!;
    public CheckBox AutoCombatCheckBox { get; private set; } = null!;

    private int _indicatorFrame;
    private int _indicatorStep;

    public int WorldClockDelay { get; set; }

    private int _combatClockDelay;

    public int ChatFlash { get; set; }

    // AoWTBWindow.pas:122
    public void WorldTurnButtonAnimationDone()
    {
        WorldTurnButton.Checked = false;
        UI.Engine.CombatMapOrNull?.EndTurnPending = true;
    }

    // AoWTBWindow.pas:128
    public void WMButtonClick()
    {
        UI.General.PlayButtonSound(0);
        UI.ScannerWindow.MainWindow.Visible = !UI.ScannerWindow.MainWindow.Visible;
    }

    // AoWTBWindow.pas:134
    public void OVButtonClick()
    {
        UI.General.PlayButtonSound(0);
        UI.RealmWindow.Window.Visible = !UI.RealmWindow.Window.Visible;
        if (UI.RealmWindow.Window.Visible)
        {
            UI.RealmWindow.UpdateOverview();
        }
    }

    // AoWTBWindow.pas:141
    public void ConButtonClick()
    {
        UI.General.PlayButtonSound(0);
        UI.ControlWindow.MainWindow.Visible = !UI.ControlWindow.MainWindow.Visible;
    }

    // AoWTBWindow.pas:147
    public void StructButtonClick()
    {
        UI.General.PlayButtonSound(0);
        UI.InfoWindow.MainWindow.Visible = !UI.InfoWindow.MainWindow.Visible;
    }

    // AoWTBWindow.pas:153
    public void TBNextButtonClick()
    {
        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        UI.General.PlayButtonSound(0);
        _ = UI.Engine.StrategicMap.SelectNextArmy();
    }

    // AoWTBWindow.pas:159
    public void UnitButtonClick()
    {
        UI.General.PlayButtonSound(0);
        UI.UnitWindow.MainWindow.Visible = true;
    }

    // AoWTBWindow.pas:165
    public void InfoBtnClick()
    {
        UI.General.PlayButtonSound(0);
        if (UI.PlayerInfoWindow.MainWindow.Visible)
        {
            UI.PlayerInfoWindow.MainWindow.Visible = false;
        }
        else
        {
            UI.PlayerInfoWindow.UpdatePlayer();
        }
    }

    // AoWTBWindow.pas:172
    public void ProdButtonClick() => UI.General.PlayButtonSound(0);

    // AoWTBWindow.pas:177
    public void COButtonClick() => UI.General.PlayButtonSound(0);

    // AoWTBWindow.pas:182
    public void ChatBtnClick()
    {
        UI.General.PlayButtonSound(0);
        UI.ChatWindow.MainWindow.Visible = !UI.ChatWindow.MainWindow.Visible;
    }

    // AoWTBWindow.pas:188
    public void TurnButtonChange()
    {
        StrategicMap strategicMap = UI.Engine.StrategicMap;
        if (strategicMap.SeatedPlayer is null)
        {
            WorldTurnButton.Checked = false;
            return;
        }

        if (!strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).SingleProcessCycle)
        {
            bool endTurn = strategicMap.EndTurn();
            WorldTurnButton.Checked = endTurn;
        }
        else
        {
            bool cancelEndTurn = UI.Engine.StrategicMap.CancelEndTurn();
            WorldTurnButton.Checked = !cancelEndTurn;
        }
    }

    // AoWTBWindow.pas:195
    public void PIndDraw(LockedSurface surface)
    {
        StrategicMap? strategicMap = UI.Engine.StrategicMapOrNull;
        if (strategicMap is not null)
        {
            int position = 0;
            for (int i = 0, last = strategicMap.Players.GetCount() - 1; i <= last; i++)
            {
                if (strategicMap.Players.GetPlayers(i).Status == PlayerStatus.Playing)
                {
                    int race = strategicMap.Players.GetPlayers(i).PlayerRace;
                    if (race == -1)
                    {
                        race = 12;
                    }
                    ImageDraw.Required(UI.Graphics.TaskBar, index: race + 32).ShowClipped(PlayerIndicatorFrame.WinLeft + 3 + (position * 5), PlayerIndicatorFrame.WinTop + 2, lockedSurface: surface);
                    if (strategicMap.PlayMode == PlayMode.Turn)
                    {
                        if (i == PlayerIdExtensions.ToOriginal(strategicMap.CurrentPlayer))
                        {
                            CurrentPlayerImage.WinLeft = PlayerIndicatorFrame.WinLeft + 2 + (position * 5);
                            CurrentPlayerImage.WinTop = PlayerIndicatorFrame.WinTop + 11;
                        }
                    }
                    else
                    {
                        if (strategicMap.Players.GetPlayers(i).SingleProcessCycle)
                        {
                            ImageDraw.Required(UI.Graphics.TaskBar, index: 50).ShowClipped(PlayerIndicatorFrame.WinLeft + 2 + (position * 5), PlayerIndicatorFrame.WinTop + 11, lockedSurface: surface);
                        }
                    }

                    position += 1;
                }
            }
        }
    }

    // AoWTBWindow.pas:222
    public void CurPUpdate()
    {
        _indicatorFrame += _indicatorStep;
        if (_indicatorFrame > 4)
        {
            _indicatorStep = -1;
        }

        if (_indicatorFrame < 1)
        {
            _indicatorStep = 1;
        }

        CurrentPlayerImage.CurrentImage = _indicatorFrame + 45;
        PlayerIndicatorFrame.IsDrawn = false;
    }

    // AoWTBWindow.pas:231
    public void TCTurnButtonChange()
    {
        if (CombatTurnButton.Checked)
        {
            bool endTurn = UI.Engine.CombatMap.EndTurn(false);
            CombatTurnButton.Checked = endTurn;
        }
        else
        {
            UI.Engine.CombatMap.CancelEndTurn();
        }
    }

    // AoWTBWindow.pas:237
    public void CombatTurnButtonAnimationDone()
    {
        UI.General.Manager.OverlayPriority = 0;
        CombatTurnButton.Checked = false;
        UI.Engine.CombatMap.EndTurnPending = true;
    }

    // AoWTBWindow.pas:244
    public void TCPIndDraw(LockedSurface surface)
    {
        int position = 0;
        CombatMap combatMap = UI.Engine.CombatMap;
        for (int i = 0, last = combatMap.Combat.CombatData.TurnOrder.Count - 1; i <= last; i++)
        {
            int turnOrder = combatMap.Combat.CombatData.TurnOrder[i];
            TacticalBattlePlayer player = combatMap.Players.GetPlayers((sbyte)turnOrder);
            int race = UI.Engine.StrategicMap.Players.GetPlayers(player.Player).PlayerRace;
            if (race == -1)
            {
                race = 12;
            }
            ImageDraw.Required(UI.Graphics.TaskBar, index: race + 32).ShowClipped(CombatPlayerIndicatorFrame.WinLeft + 3 + (position * 5), CombatPlayerIndicatorFrame.WinTop + 2, lockedSurface: surface);
            if (combatMap.Combat.CombatData.TurnOrder[i] == combatMap.CurrentCombatPlayer)
            {
                CombatCurrentPlayerImage.WinLeft = CombatPlayerIndicatorFrame.WinLeft + 2 + (position * 5);
                CombatCurrentPlayerImage.WinTop = CombatPlayerIndicatorFrame.WinTop + 11;
            }

            position += 1;
        }
    }

    // AoWTBWindow.pas:264
    public void TCCurPUpdate()
    {
        _indicatorFrame += _indicatorStep;
        if (_indicatorFrame > 4)
        {
            _indicatorStep = -1;
        }

        if (_indicatorFrame < 1)
        {
            _indicatorStep = 1;
        }

        CombatCurrentPlayerImage.CurrentImage = _indicatorFrame + 45;
        CombatPlayerIndicatorFrame.IsDrawn = false;
    }

    // AoWTBWindow.pas:273
    public void TCScannerBtnClick()
    {
        UI.General.PlayButtonSound(0);
        UI.CombatScanner.CombatScannerWindow.Visible = !UI.CombatScanner.CombatScannerWindow.Visible;
    }

    // AoWTBWindow.pas:279
    public void TCNextBtnClick()
    {
        UI.General.PlayButtonSound(0);
        UI.Engine.CombatMap.SelectNextUnit(true);
    }

    // AoWTBWindow.pas:285
    public void TBWorldUpdate()
    {
        if (WorldPanel.Visible && UI.Engine.StrategicMapOrNull is not null)
        {
            WorldClockDelay = (WorldClockDelay - 1).TruncateToInt16();
            if (WorldClockDelay < 0)
            {
                int minute;
                StrategicMap strategicMap = UI.Engine.StrategicMap;
                if (strategicMap.TurnTime != 0)
                {
                    WorldClockDelay = 10;
                    minute = (strategicMap.TurnTimeLeft / 60_000).TruncateToUInt16();
                    int second = (strategicMap.TurnTimeLeft % 60_000 / 1_000).TruncateToUInt16();
                    WorldTimeLabel.TextColor = minute == 0 && second is > 0 and <= 10 ? Color.Red : Color.Black;

                    WorldTimeLabel.Text = $"{minute.ToString(CultureInfo.InvariantCulture)}:";
                    if (second < 10)
                    {
                        WorldTimeLabel.Text = $"{WorldTimeLabel.Text}0";
                    }

                    WorldTimeLabel.Text = WorldTimeLabel.Text + second.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    WorldClockDelay = 900;
                    DateTime now = Clock.Now;
                    int hour = now.Hour.TruncateToUInt16();
                    minute = now.Minute.TruncateToUInt16();
                    if (hour > 12)
                    {
                        hour = (hour - 12).TruncateToUInt16();
                    }

                    if (hour == 0)
                    {
                        hour = 12;
                    }

                    WorldTimeLabel.Text = $"{hour.ToString(CultureInfo.InvariantCulture)}:";
                    if (minute < 10)
                    {
                        WorldTimeLabel.Text = $"{WorldTimeLabel.Text}0";
                    }

                    WorldTimeLabel.Text = WorldTimeLabel.Text + minute.ToString(CultureInfo.InvariantCulture);
                }
            }
        }
    }

    // AoWTBWindow.pas:317
    public void TBCombatUpdate()
    {
        if (CombatPanel.Visible && UI.Engine.CombatMapOrNull is not null)
        {
            _combatClockDelay = (_combatClockDelay - 1).TruncateToInt16();
            if (_combatClockDelay < 0)
            {
                _combatClockDelay = 900;
                DateTime now = Clock.Now;
                int hour = now.Hour.TruncateToUInt16();
                int minute = now.Minute.TruncateToUInt16();
                if (hour > 12)
                {
                    hour = (hour - 12).TruncateToUInt16();
                }

                if (hour == 0)
                {
                    hour = 12;
                }

                CombatTimeLabel.Text = $"{hour.ToString(CultureInfo.InvariantCulture)}:";
                if (minute < 10)
                {
                    CombatTimeLabel.Text = $"{CombatTimeLabel.Text}0";
                }

                CombatTimeLabel.Text = CombatTimeLabel.Text + minute.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    // AoWTBWindow.pas:337
    public void OV2BtnClick()
    {
        if (UI.MagicWindow.Window.Visible)
        {
            UI.General.PlayButtonSound(0);
            MagicWindow.HideMagic(UI.MagicWindow);
            return;
        }

        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        UI.General.PlayButtonSound(0);
        ShowMagicWindow(UI.MagicWindow);
    }

    // AoWTBWindow.pas:344
    public void TCUnitBtnClick()
    {
        UI.General.PlayButtonSound(0);
        UI.CombatUnitInfo.MainWindow.Visible = !UI.CombatUnitInfo.MainWindow.Visible;
    }

    // AoWTBWindow.pas:350
    public void StartMenuBarChange() => UI.General.PlayButtonSound(3);

    // AoWTBWindow.pas:355
    public void RelationsBtnClick()
    {
        RelationWindow relationWindow = UI.RelationWindow;
        if (relationWindow.MainWindow.Visible)
        {
            UI.General.PlayButtonSound(0);
            relationWindow.MainWindow.Visible = false;
            return;
        }

        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        UI.General.PlayButtonSound(0);
        relationWindow.ShowRelations(UI.Engine.StrategicMap.SeatedPlayer);
    }

    // AoWTBWindow.pas:363
    public void ChatBtnUpdate(Button sender)
    {
        if (ChatFlash > 0)
        {
            switch (ChatFlash)
            {
                case 1:
                case 31:
                case 61:
                case 91:
                case 121:
                    sender.IsDrawn = false;
                    sender.ImageLibraryIndexUp = 14;
                    break;
                case 16:
                case 46:
                case 76:
                case 106:
                case 136:
                    sender.IsDrawn = false;
                    sender.ImageLibraryIndexUp = 20;
                    break;
                default:
                    break;
            }

            ChatFlash = (ChatFlash - 1).TruncateToInt16();
        }
    }

    // AoWTBWindow.pas:377
    public void AutoCombatCheckBoxChange()
    {
        CombatMap combatMap = UI.Engine.CombatMap;
        if (combatMap.SeatedCombatPlayer > -1)
        {
            combatMap.Players.GetPlayers(combatMap.SeatedCombatPlayer).SetAuto(AutoCombatCheckBox.Checked);
        }
    }

    internal static void ShowMagicWindow(MagicWindow window)
    {
        if (!SeatedCommand.Available(window.UI))
        {
            return;
        }

        if (!window.Window.Visible)
        {
            MagicWindow.RefreshMagicWindow(window);
            MagicWindow.RefreshGlobalMagic(window);
        }
        window.Window.Visible = true;
    }
}
