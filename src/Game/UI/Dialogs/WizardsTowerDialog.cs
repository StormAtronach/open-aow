// Translated from AoWWizardsTowerDlg.pas.
using System.Diagnostics.CodeAnalysis;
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
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label SpellNameLabel { get; private set; } = null!;
    public Label SpellClassLabel { get; private set; } = null!;
    public Label SpellCostLabel { get; private set; } = null!;
    public Memo ResearchMemo { get; private set; } = null!;
    public Label PriceLabel { get; private set; } = null!;

    private ExecuteDoneEvent? _close;

    // The log that the open window shows. ShowTower sets it and the hide clears it.
    [AllowNull]
    private EnterWizardsTowerEventLog Event { get => field!; set; }

    private EnterWizardsTowerEventLog? EventOrNull => Event;

    // AoWWizardsTowerDlg.pas:54
    public void ClearEvent()
    {
        Window.Visible = false;
        ExecuteDoneEvent? notify = _close;
        EnterWizardsTowerEventLog? eventValue = EventOrNull;
        _close = null;
        Event = null;
        // The dialog stores the callback and its event together.
        notify?.Invoke(eventValue!);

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
        if (!Event.Tower.Buy(UI.Engine.StrategicMap.SeatedPlayer, out string reason))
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
        WizardsTower wizardsTower = Event.Tower;
        if (wizardsTower.SpellId is not null)
        {
            Spell? s = UI.Engine.GamePack.SpellControl.FindSpell(SpellId.FromInt32(SpellIdExtensions.ToOriginal(wizardsTower.SpellId)));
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

    internal static void ShowTower(WizardsTowerDialog dialog, EnterWizardsTowerEventLog eventValue, ExecuteDoneEvent? done)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.EventOrNull is not null, finish: dialog.ClearEvent);
        _ = (dialog.EventOrNull?.Release());
        dialog._close = done;
        _ = eventValue.AddRef();
        dialog.Event = eventValue;
        WizardsTower tower = dialog.Event.Tower;
        if (tower.SpellId is not null)
        {
            int buyCost = dialog.Event.Tower.BuyCost();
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
