#nullable disable warnings
// Translated from AoWNewTurnDialog.pas.
using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.UI.Dialogs;

// done callback, new-turn event
public sealed partial class NewTurnDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Label ClickMessageLabel { get; private set; }
    public Image LeftShield { get; private set; }
    public Label PlayerNameLabel { get; private set; }
    public Label TurnMessageLabel { get; private set; }
    public Label PlayerRaceLabel { get; private set; }
    public Label TurnLabel { get; private set; }
    public Image RightShield { get; private set; }

    private ExecuteDoneEvent? _done;
    private NewTurnEventLog? _newTurn;

    // AoWNewTurnDialog.pas:50
    public void FinishDialog()
    {
        UI.General.Manager.OverlayPriority = 0;
        if (_newTurn is null)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            strategicMap.SetSeatedPlayer(strategicMap.CurrentPlayer);
            if (PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer) > -1)
            {
                UI.PlayerInfoWindow.UpdateEvents();
            }
        }

        ExecuteDoneEvent? done = _done;
        NewTurnEventLog? eventValue = _newTurn;
        _done = null;
        _newTurn = null;
        done?.Invoke(eventValue);

        _ = (eventValue?.Release());
    }

    // AoWNewTurnDialog.pas:69
    public void ShowNewTurn(NewTurnEventLog eventValue, ExecuteDoneEvent done)
    {
        switch (eventValue.Mode)
        {
            case NewTurnEventLogMode.Dialog:
                if (KeepsOpenTurn(eventValue))
                {
                    done?.Invoke(eventValue);
                    return;
                }

                EventWindows.CloseForNextLog(Window, holdsLog: () => _done is not null, finish: FinishDialog);
                _ = (_newTurn?.Release());
                _newTurn = null;

                _done = done;
                _ = eventValue.AddRef();
                _newTurn = eventValue;
                TurnMessageLabel.Text = eventValue.Text;
                string name = UI.Engine.StrategicMap.Players.GetPlayers(eventValue.TurnPlayer).GetName();
                PlayerNameLabel.Text = name;
                if (eventValue.TurnPlayer != PlayerId.Independent)
                {
                    Player? player = UI.Engine.StrategicMap.Players.GetPlayers(eventValue.TurnPlayer);
                    string raceNamesPlural = UI.Engine.TranslateResourceString(GameTables.RaceNamesPluralTexts[player.PlayerRace]);
                    PlayerRaceLabel.Text = raceNamesPlural;
                }
                else
                {
                    PlayerRaceLabel.Text = "";
                }

                int day2 = UI.Engine.StrategicMap.Day > 0 ? UI.Engine.StrategicMap.Day : 1;

                string day = UI.Engine.TranslateResourceString(GameText.DayText);
                TurnLabel.Text = $"{day} {day2.ToString(CultureInfo.InvariantCulture)}";
                int race = UI.Engine.StrategicMap.Players.GetPlayers(eventValue.TurnPlayer).PlayerRace;
                if (race == -1)
                {
                    race = 12;
                }

                LeftShield.CurrentImage = race + 26;
                RightShield.CurrentImage = race + 26;
                Window.IsDrawn = false;
                Window.Visible = true;
                if (_newTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable))
                {
                    string clickToBegin = UI.Engine.TranslateResourceString(s_clickToBeginText);
                    ClickMessageLabel.Text = clickToBegin;
                }
                else
                {
                    string hiddenMovementPleaseWait = UI.Engine.TranslateResourceString(s_hiddenMovementPleaseWaitText);
                    ClickMessageLabel.Text = hiddenMovementPleaseWait;
                }

                break;
            case NewTurnEventLogMode.Close:
                Window.Visible = false;
                break;
            default:
                break;
        }
    }

    // "X is moving" takes the place of the window that gives the turn to X in the original, and nobody can
    // sit down any more (docs/specs/deviations.md section 165).
    private bool KeepsOpenTurn(NewTurnEventLog next)
        => !GateSwitches.EmulateOriginalBugs && _done is not null && _newTurn is not null && _newTurn.TurnPlayer == next.TurnPlayer
            && _newTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable) && !next.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable);

    // AoWNewTurnDialog.pas:106
    public void NewTDlgMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (UI.Engine.CombatMap is null && _newTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable))
        {
            Window.Visible = false;
        }
    }

    // AoWNewTurnDialog.pas:111
    public void NewTDlgKeyPress(in byte key)
    {
        if (_newTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable) && (key is 32 or 13 or 27))
        {
            Window.Visible = false;
        }
    }

    // AoWNewTurnDialog.pas:116
    public void FaceFramePreDraw(LockedSurface surface)
    {
        Rect r;
        CombatMap combatMap = UI.Engine.CombatMap;
        if (combatMap is not null)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (strategicMap.Players.GetPlayers(combatMap.SeatedPlayer).Leader is not null)
            {
                r = new Rect(Window.WinLeft + 188, Window.WinTop + 40, Window.WinLeft + 188 + 103, Window.WinTop + 40 + 128);
                strategicMap.Players.GetPlayers(combatMap.SeatedPlayer).Leader.ShowFace(r, lockedSurface: surface);
            }
        }
        else
        {
            StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
            if (engineStrategicMap.Players.GetPlayers(_newTurn.TurnPlayer).Leader is not null)
            {
                r = new Rect(Window.WinLeft + 188, Window.WinTop + 40, Window.WinLeft + 188 + 103, Window.WinTop + 40 + 128);
                engineStrategicMap.Players.GetPlayers(_newTurn.TurnPlayer).Leader.ShowFace(r, lockedSurface: surface);
            }
        }
    }

    // AoWNewTurnDialog.pas:136
    public void NewTDlgHide() => FinishDialog();

    private static readonly string s_clickToBeginText = "Click to begin";
    private static readonly string s_hiddenMovementPleaseWaitText = "Hidden movement, please wait";
}
