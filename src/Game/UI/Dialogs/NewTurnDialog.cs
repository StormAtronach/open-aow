// Translated from AoWNewTurnDialog.pas.
using System.Diagnostics.CodeAnalysis;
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
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label ClickMessageLabel { get; private set; } = null!;
    public Image LeftShield { get; private set; } = null!;
    public Label PlayerNameLabel { get; private set; } = null!;
    public Label TurnMessageLabel { get; private set; } = null!;
    public Label PlayerRaceLabel { get; private set; } = null!;
    public Label TurnLabel { get; private set; } = null!;
    public Image RightShield { get; private set; } = null!;

    private ExecuteDoneEvent? _done;

    // The log that the open window shows. ShowNewTurn sets it and the hide clears it.
    [AllowNull]
    private NewTurnEventLog NewTurn { get => field!; set; }

    private NewTurnEventLog? NewTurnOrNull => NewTurn;

    // AoWNewTurnDialog.pas:50
    public void FinishDialog()
    {
        UI.General.Manager.OverlayPriority = 0;
        if (NewTurnOrNull is null)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            strategicMap.SetSeatedPlayer(strategicMap.CurrentPlayer);
            if (PlayerIdExtensions.ToOriginal(UI.Engine.StrategicMap.SeatedPlayer) > -1)
            {
                UI.PlayerInfoWindow.UpdateEvents();
            }
        }

        ExecuteDoneEvent? done = _done;
        NewTurnEventLog? eventValue = NewTurnOrNull;
        _done = null;
        NewTurn = null;
        // The dialog stores the callback and its event together.
        done?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWNewTurnDialog.pas:69
    public void ShowNewTurn(NewTurnEventLog eventValue, ExecuteDoneEvent? done)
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
                _ = (NewTurnOrNull?.Release());
                NewTurn = null;

                _done = done;
                _ = eventValue.AddRef();
                NewTurn = eventValue;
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
                if (NewTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable))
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
        => !GateSwitches.EmulateOriginalBugs && _done is not null && NewTurnOrNull is not null && NewTurn.TurnPlayer == next.TurnPlayer
            && NewTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable) && !next.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable);

    // AoWNewTurnDialog.pas:106
    public void NewTDlgMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        // The window is open only while it holds its event.
        if (UI.Engine.CombatMapOrNull is null && NewTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable))
        {
            Window.Visible = false;
        }
    }

    // AoWNewTurnDialog.pas:111
    public void NewTDlgKeyPress(in byte key)
    {
        // The window is open only while it holds its event.
        if (NewTurn.DialogStyle.Contains(NewTurnEventLogDialogStyles.Closeable) && (key is 32 or 13 or 27))
        {
            Window.Visible = false;
        }
    }

    // AoWNewTurnDialog.pas:116
    public void FaceFramePreDraw(LockedSurface surface)
    {
        Rect r;
        CombatMap? combatMap = UI.Engine.CombatMapOrNull;
        if (combatMap is not null)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (strategicMap.Players.GetPlayers(combatMap.SeatedPlayer).Leader is not null)
            {
                r = new Rect(Window.WinLeft + 188, Window.WinTop + 40, Window.WinLeft + 188 + 103, Window.WinTop + 40 + 128);
                // The test above read the leader.
                strategicMap.Players.GetPlayers(combatMap.SeatedPlayer).Leader!.ShowFace(r, lockedSurface: surface);
            }
        }
        else
        {
            StrategicMap engineStrategicMap = UI.Engine.StrategicMap;
            // The window is open only while it holds its event.
            if (engineStrategicMap.Players.GetPlayers(NewTurn.TurnPlayer).Leader is not null)
            {
                r = new Rect(Window.WinLeft + 188, Window.WinTop + 40, Window.WinLeft + 188 + 103, Window.WinTop + 40 + 128);
                // The test above read the leader.
                engineStrategicMap.Players.GetPlayers(NewTurn.TurnPlayer).Leader!.ShowFace(r, lockedSurface: surface);
            }
        }
    }

    // AoWNewTurnDialog.pas:136
    public void NewTDlgHide() => FinishDialog();

    private static readonly string s_clickToBeginText = "Click to begin";
    private static readonly string s_hiddenMovementPleaseWaitText = "Hidden movement, please wait";
}
