#nullable disable warnings
// Translated from AoWWizardsTowerDlg.pas.
using System.Globalization;
using Aow.Game.Draw;

using Aow.Game.Events;

using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.UI.Dialogs;

// completion callback. tower-entry event
public sealed partial class WizardsTowerDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Label SpellNameLabel { get; private set; }
    public Label SpellClassLabel { get; private set; }
    public Label SpellCostLabel { get; private set; }
    public Memo ResearchMemo { get; private set; }
    public Label PriceLabel { get; private set; }

    private ExecuteDoneEvent? _close;
    private EnterWizardsTowerEventLog? _event;

    // AoWWizardsTowerDlg.pas:54
    public void ClearEvent()
    {
        Window.Visible = false;
        ExecuteDoneEvent? notify = _close;
        EnterWizardsTowerEventLog? eventValue = _event;
        _close = null;
        _event = null;
        notify?.Invoke(eventValue);

        _ = (eventValue?.Release());

        UI.Engine.StrategicMap.TutorialControl.ShowMessage(69, immediate: true, onceOnly: true);
    }

    // AoWWizardsTowerDlg.pas:67
    public void CancelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWWizardsTowerDlg.pas:73
    public void BuyBtnClick()
    {
        UI.General.PlayButtonSound(0);
        if (!_event.Tower.Buy(UI.Engine.StrategicMap.SeatedPlayer, out string reason))
        {
            UI.Engine.StrategicMap.ShowWarning(reason);
        }
        else
        {
            Window.Visible = false;
        }
    }

    // AoWWizardsTowerDlg.pas:82
    public void DlgHide() => ClearEvent();

    // AoWWizardsTowerDlg.pas:87
    public void SpellIcnDraw(Image sender, LockedSurface lockedSurface)
    {
        WizardsTower wizardsTower = _event.Tower;
        if (wizardsTower.SpellId is not null)
        {
            Spell? s = UI.Engine.GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(wizardsTower.SpellId))];
            if (s is not null)
            {
                if (s.CastImages.GetImageSequence(10) is not null)
                {
                    int x = sender.Window.AbsoluteLeft;
                    int y = sender.Window.AbsoluteTop;
                    _ = s.CastImages.Show(10, sender.WinLeft + x, sender.WinTop + y, frame: 0, lockedSurface);
                }
            }
        }
    }

    // AoWWizardsTowerDlg.pas:101
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowTower(WizardsTowerDialog dialog, EnterWizardsTowerEventLog eventValue, ExecuteDoneEvent done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog._event is not null, finish: dialog.ClearEvent);
        _ = (dialog._event?.Release());
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog._event = eventValue;
        WizardsTower tower = dialog._event.Tower;
        if (tower.SpellId is not null)
        {
            int buyCost = dialog._event.Tower.BuyCost();
            string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.ForGoldFormat), arguments: [buyCost.ToString(CultureInfo.InvariantCulture)]);
            // The shipped game ends this price with a comma. That is a slip. The port uses a full stop unless the original-bug switch is on (deviations.md section 117).
            dialog.PriceLabel.Text = GateSwitches.EmulateOriginalBugs ? $"{format}," : $"{format}.";
            Spell? spell = dialog.UI.Engine.GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(tower.SpellId))];
            dialog.SpellNameLabel.Text = spell.SpellName;
            string magicSphere = dialog.UI.Engine.TranslateResourceString(GameTables.MagicSphereTexts[(int)spell.MagicSphere]);
            string level = dialog.UI.Engine.TranslateResourceString(GameText.LevelText);
            dialog.SpellClassLabel.Text = $"{magicSphere}, {level} {spell.SpellLevel.ToString(CultureInfo.InvariantCulture)}";
            string castingCost = dialog.UI.Engine.TranslateResourceString(GameText.CastingCostText);
            string mana = dialog.UI.Engine.TranslateResourceString(GameText.ManaText);
            dialog.SpellCostLabel.Text = $"{castingCost}: {spell.GetCastingManaWithOriginalSlip().ToString(CultureInfo.InvariantCulture)} {mana}";
            string text = spell.SpellText.Text;
            dialog.ResearchMemo.Items.Text = text;
        }
        else
        {
            dialog.PriceLabel.Text = "";
            string none = dialog.UI.Engine.TranslateResourceString(GameText.NoneText);
            dialog.SpellNameLabel.Text = none;
            dialog.SpellClassLabel.Text = "";
            dialog.SpellCostLabel.Text = "";
            dialog.ResearchMemo.Items.Text = "";
        }

        dialog.Window.Visible = true;
    }
}
