// Translated from AoWArmyEventDlg.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Collections;
using Aow.Game.Combat;
using Aow.Game.Draw;

using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Rtl;

using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.UI.Dialogs;

// completion callback. army event. frame. visible unit indices
public sealed partial class ArmyEventDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window ArmyEventWindow { get; private set; } = null!;
    public Panel UnitPanel { get; private set; } = null!;
    public Label EventTextLabel { get; private set; } = null!;
    public Image DamagePicture { get; private set; } = null!;

    private ExecuteDoneEvent? _close;

    // The log that the open window shows. ShowArmyEvent sets it and the hide clears it.
    [AllowNull]
    private ArmyEventLog Event { get => field!; set; }

    private ArmyEventLog? EventOrNull => Event;

    private int _frame;
    // ArmyEventDialogCreate sets it.
    private List<byte> _units = null!;

    // AoWArmyEventDlg.pas:113
    public void DrawUnits(int X, int Y, in LockedSurface lockedSurface)
    {
        List<byte> units = _units;
        int offset = X - (units.Count * 16);
        for (int i = 0, last = units.Count - 1; i <= last; i++)
        {
            DrawUnit(i, (i * 32) + offset, Y, lockedSurface);
        }
    }

    // AoWArmyEventDlg.pas:121
    public void DrawUnit(int index, int X, int Y, LockedSurface lockedSurface)
    {
        UnitShowInfo info;
        ArmyEventLog eventValue = Event;
        byte unit = _units[index];
        // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
        if (eventValue.DamageValues.ItemOrDefault(unit, defaultValue: eventValue.DamageValuesDefault) != 0)
        {
            // { The original staggers animation by bits of the unit object's address. }
            byte unit2 = _units[index];
            Troop? fArmyViewUnit = eventValue.ArmyView.Units.GetUnit(unit2);
            int frame = _frame - FrameFixtureInputs.ArmyStagger(fArmyViewUnit);
            info = default;
            info.Frame = (frame >>> 1) - 1;
            info.Direction = 3;
            info.Animation = UnitAnimation.Hit;
            byte unit3 = _units[index];
            _ = eventValue.ArmyView.Units.GetUnit(unit3).Show(X, Y, lockedSurface, info);
            if (frame == 5)
            {
                byte unit4 = _units[index];
                if (eventValue.ArmyView.Units.GetUnit(unit4).GetHitPoints() != 0)
                {
                    byte unit5 = _units[index];
                    int unitGraphicsResourceIndex = eventValue.ArmyView.Units.GetUnit(unit5).UnitGraphicsResourceIndex;
                    UnitGraphicsResource? unitGraphicsResource = UI.Engine.GamePack.UnitGraphicsResources.GetUnitGraphicsResource(unitGraphicsResourceIndex);
                    _ = unitGraphicsResource.SfxLibraries[3].Play(0);
                }
                else
                {
                    byte unit5 = _units[index];
                    int unitGraphicsResourceIndex = eventValue.ArmyView.Units.GetUnit(unit5).UnitGraphicsResourceIndex;
                    UnitGraphicsResource? unitGraphicsResource = UI.Engine.GamePack.UnitGraphicsResources.GetUnitGraphicsResource(unitGraphicsResourceIndex);
                    _ = unitGraphicsResource.SfxLibraries[4].Play(0);
                }
            }

            if (frame > 5)
            {
                byte unit4 = _units[index];
                // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
                int damageValue = eventValue.DamageValues.ItemOrDefault(unit4, defaultValue: eventValue.DamageValuesDefault);
                byte unit5 = _units[index];
                // A log with fewer damage types than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
                int damageType = eventValue.DamageTypes.ItemOrDefault(unit5, defaultValue: eventValue.DamageTypesDefault);
                AbilityRules.ShowDamageIcon(UI.Engine, X, Y + 8, surface: lockedSurface, damage: damageValue, damageType: (DamageType)damageType);
                byte unit6 = _units[index];
                int hitPoints = eventValue.ArmyView.Units.GetUnit(unit6).GetHitPoints();
                byte unit7 = _units[index];
                // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
                int damageValue2 = eventValue.DamageValues.ItemOrDefault(unit7, defaultValue: eventValue.DamageValuesDefault);
                byte unit8 = _units[index];
                HitChance.ShowHitPercent(percent: HitChance.HitPointsToHitPercent((hitPoints - damageValue2).TruncateToSByte(), hits: eventValue.ArmyView.Units.GetUnit(unit8).GetHits()), x: X, y: Y, surface: lockedSurface, engine: UI.Engine);
            }
            else
            {
                byte unit4 = _units[index];
                int hits = eventValue.ArmyView.Units.GetUnit(unit4).GetHits();
                byte unit5 = _units[index];
                HitChance.ShowHitPercent(percent: HitChance.HitPointsToHitPercent(eventValue.ArmyView.Units.GetUnit(unit5).GetHitPoints(), hits), x: X, y: Y, surface: lockedSurface, engine: UI.Engine);
            }
        }
        else
        {
            byte unit2 = _units[index];
            eventValue.ArmyView.Units.GetUnit(unit2).Show(X, Y, lockedSurface);
        }
    }

    // AoWArmyEventDlg.pas:153
    public void ClearEvent()
    {
        UI.General.Manager.OverlayPriority = 0;
        for (int i = 0, last = _units.Count - 1; i <= last; i++)
        {
            byte unit = _units[i];
            int resource = Event.ArmyView.Units.GetUnit(unit).UnitGraphicsResourceIndex;
            if (resource != -1)
            {
                _ = UI.Engine.GamePack.UnitGraphicsResources.GetUnitGraphicsResource(resource).Release();
            }
        }

        ExecuteDoneEvent? notify = _close;
        ArmyEventLog? eventValue = EventOrNull;
        _close = null;
        Event = null;
        // The Show method sets the callback and the log together.
        notify?.Invoke(eventValue!);

        _ = (eventValue?.Release());
    }

    // AoWArmyEventDlg.pas:171
    public void ArmyEventDialogCreate() => _units = [];

    // AoWArmyEventDlg.pas:176
    // TByteList.Destroy cleared the list. A session without create events never made it.
    public void ArmyEventDialogDestroy() => _units?.Clear();

    // AoWArmyEventDlg.pas:181
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        ArmyEventWindow.Visible = false;
    }

    // AoWArmyEventDlg.pas:187
    public void UnitPnlDrawBack(LockedSurface lockedSurface)
    {
        if (_frame < 1_000)
        {
            _frame += 1;
        }

        DrawUnits(ArmyEventWindow.WinLeft + 203, ArmyEventWindow.WinTop + 100, lockedSurface);
    }

    // AoWArmyEventDlg.pas:193
    public void UnitPnlUpdate()
    {
        UnitPanel.IsDrawn = false;
        ArmyEventWindow.IsDrawn = false;
    }

    // AoWArmyEventDlg.pas:198
    public void ArmyEventWinHide() => ClearEvent();

    // AoWArmyEventDlg.pas:203
    public void ArmyEventWinKeyDown(in int key, ShiftStates shift)
    {
        if (key is 27 or 32)
        {
            ArmyEventWindow.Visible = false;
        }
    }

    internal static void ShowArmyEvent(ArmyEventDialog dialog, ArmyEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.ArmyEventWindow, holdsLog: () => dialog.EventOrNull is not null, finish: dialog.ClearEvent);
        Assert(dialog.EventOrNull is null, message: "", file: "AoWArmyEventDlg.pas", line: 92);
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog.Event = eventValue;
        ArmyEventLog log = dialog.Event;
        dialog.DamagePicture.CurrentImage = log.ArmyIcon;
        string text = log.ArmyMessages.Text;
        dialog.EventTextLabel.Text = text;
        ArmyView army = log.ArmyView;
        dialog._units.Clear();
        for (int i = 0, last = army.Units.Count - 1; i <= last; i++)
        {
            // A log with fewer damage values than units (the tornado log stores none) reads the stored default, as TByteList.Get does.
            if (!army.GetUnitConcealedForPlayer(i, player: dialog.UI.Engine.StrategicMap.SeatedPlayer) || log.DamageValues.ItemOrDefault(i, defaultValue: log.DamageValuesDefault) != 0)
            {
                dialog._units.Add(i.TruncateToByte());
                int image = log.ArmyView.Units.GetUnit(i).UnitGraphicsResourceIndex;
                if (image != -1)
                {
                    _ = dialog.UI.Engine.GamePack.UnitGraphicsResources.GetUnitGraphicsResource(image).AddRef();
                }
            }
        }

        dialog.ArmyEventWindow.Visible = true;
        dialog._frame = 0;
    }
}
