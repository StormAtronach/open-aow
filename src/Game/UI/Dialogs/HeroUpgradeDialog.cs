#nullable disable warnings
// Translated from AoWHeroUpgradeDlg.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Rtl;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.UI.Dialogs;

// close callback, referenced hero, list sort orders, live hero, editable copy
public sealed partial class HeroUpgradeDialog(UIContext ui) : UIModule(ui)
{
    public Window Window { get; private set; }
    public Label HeaderLabel { get; private set; }
    public ListBox AvailableAbilitiesList { get; private set; }
    public VerticalScrollBar AvailableAbilitiesScrollBar { get; private set; }
    public ListBox SelectedAbilitiesList { get; private set; }
    public VerticalScrollBar SelectedAbilitiesScrollBar { get; private set; }
    public ListBox AvailableAbilitiesCostList { get; private set; }
    public Edit UnitNameEdit { get; private set; }
    public Panel TopPanel { get; private set; }
    public Label AttackValueLabel { get; private set; }
    public Label DamageValueLabel { get; private set; }
    public Label DefenseValueLabel { get; private set; }
    public Label ResistanceValueLabel { get; private set; }
    public Label HitsValueLabel { get; private set; }
    public Label MovesValueLabel { get; private set; }
    public Label AttackAddedLabel { get; private set; }
    public Label DamageAddedLabel { get; private set; }
    public Label DefenseAddedLabel { get; private set; }
    public Label ResistanceAddedLabel { get; private set; }
    public Label HitsAddedLabel { get; private set; }
    public Label MovesAddedLabel { get; private set; }
    public Label AttackBaseLabel { get; private set; }
    public Label DamageBaseLabel { get; private set; }
    public Label DefenseBaseLabel { get; private set; }
    public Label ResistanceBaseLabel { get; private set; }
    public Label HitsBaseLabel { get; private set; }
    public Label MovesBaseLabel { get; private set; }
    public ListBox SelectedAbilitiesCostList { get; private set; }
    public Label LevelLabel { get; private set; }
    public Label SkillPointsLabel { get; private set; }

    private ExecuteDoneEvent? _close;
    private HeroUpgradeEventLog? _referencedHero;
    private int _selectedSort;
    private int _availableSort;
    private Hero _hero;
    private Hero? _editedHero;

    // AoWHeroUpgradeDlg.pas:287
    public void ClearHero()
    {
        ExecuteDoneEvent? onClose = _close;
        HeroUpgradeEventLog? hero = _referencedHero;
        _close = null;
        _referencedHero = null;
        Hero? editedHero = _editedHero;
        TeardownSequence teardown = new();
        teardown.Step("close callback", step: () => onClose?.Invoke(hero));
        teardown.Step("hero upgrade event", step: () => _ = hero?.Release());
        teardown.Step("edited hero", step: () => editedHero?.Dispose());
        _editedHero = null;
        teardown.Finish();
    }

    // AoWHeroUpgradeDlg.pas:280
    public bool ValidateHero()
    {
        _hero = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay<Hero>(_referencedHero.UnitId);
        bool result = _hero is not null;
        if (!result)
        {
            Window.Visible = false;
        }

        return result;
    }

    // AoWHeroUpgradeDlg.pas:257
    public void UpdateStatistics()
    {
        int inherentAttack = _hero.GetInherentAttack();
        AttackBaseLabel.Text = inherentAttack.ToString(CultureInfo.InvariantCulture);
        int inherentDefense = _hero.GetInherentDefense();
        DefenseBaseLabel.Text = inherentDefense.ToString(CultureInfo.InvariantCulture);
        int inherentDamage = _hero.GetInherentDamage();
        DamageBaseLabel.Text = inherentDamage.ToString(CultureInfo.InvariantCulture);
        int inherentResistance = _hero.InherentResistance;
        ResistanceBaseLabel.Text = inherentResistance.ToString(CultureInfo.InvariantCulture);
        int hits = _hero.GetHits();
        HitsBaseLabel.Text = hits.ToString(CultureInfo.InvariantCulture);
        int moves = _hero.Moves;
        MovesBaseLabel.Text = moves.ToString(CultureInfo.InvariantCulture);
        AttackAddedLabel.Text = (_editedHero.UnitAttack - _hero.UnitAttack).ToString(CultureInfo.InvariantCulture);
        DefenseAddedLabel.Text = (_editedHero.UnitDefense - _hero.UnitDefense).ToString(CultureInfo.InvariantCulture);
        DamageAddedLabel.Text = (_editedHero.UnitDamage - _hero.UnitDamage).ToString(CultureInfo.InvariantCulture);
        ResistanceAddedLabel.Text = (_editedHero.UnitResistance - _hero.UnitResistance).ToString(CultureInfo.InvariantCulture);
        HitsAddedLabel.Text = (_editedHero.UnitHits - _hero.UnitHits).ToString(CultureInfo.InvariantCulture);
        MovesAddedLabel.Text = (_editedHero.UnitMoves - _hero.UnitMoves).ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentAttack = _editedHero.GetInherentAttack();
        AttackValueLabel.Text = fEditedHeroInherentAttack.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentDefense = _editedHero.GetInherentDefense();
        DefenseValueLabel.Text = fEditedHeroInherentDefense.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentDamage = _editedHero.GetInherentDamage();
        DamageValueLabel.Text = fEditedHeroInherentDamage.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentResistance = _editedHero.InherentResistance;
        ResistanceValueLabel.Text = fEditedHeroInherentResistance.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroHits = _editedHero.GetHits();
        HitsValueLabel.Text = fEditedHeroHits.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroMoves = _editedHero.Moves;
        MovesValueLabel.Text = fEditedHeroMoves.ToString(CultureInfo.InvariantCulture);
        int skillPoints = _editedHero.GetSkillPoints();
        int fHeroSkillPoints = _hero.GetSkillPoints();
        SkillPointsLabel.Text = $"{skillPoints.ToString(CultureInfo.InvariantCulture)}/{fHeroSkillPoints.ToString(CultureInfo.InvariantCulture)}";
    }

    // AoWHeroUpgradeDlg.pas:252
    public void RefreshStatistics() => UpdateStatistics();

    // AoWHeroUpgradeDlg.pas:242
    public void SortSelected()
    {
        switch (_selectedSort)
        {
            case 0:
                SelectedAbilitiesList.Items.SortStringsAscending(linkedStrings: [SelectedAbilitiesCostList.Items]);
                break;
            case 1:
                SelectedAbilitiesList.Items.SortStringsDescending(linkedStrings: [SelectedAbilitiesCostList.Items]);
                break;
            case 2:
                SelectedAbilitiesCostList.Items.SortStringsNumericalAscending(linkedStrings: [SelectedAbilitiesList.Items]);
                break;
            case 3:
                SelectedAbilitiesCostList.Items.SortStringsNumericalDescending(linkedStrings: [SelectedAbilitiesList.Items]);
                break;
            default:
                break;
        }
    }

    // AoWHeroUpgradeDlg.pas:232
    public void SortAvailable()
    {
        switch (_availableSort)
        {
            case 0:
                AvailableAbilitiesList.Items.SortStringsAscending(linkedStrings: [AvailableAbilitiesCostList.Items]);
                break;
            case 1:
                AvailableAbilitiesList.Items.SortStringsDescending(linkedStrings: [AvailableAbilitiesCostList.Items]);
                break;
            case 2:
                AvailableAbilitiesCostList.Items.SortStringsNumericalAscending(linkedStrings: [AvailableAbilitiesList.Items]);
                break;
            case 3:
                AvailableAbilitiesCostList.Items.SortStringsNumericalDescending(linkedStrings: [AvailableAbilitiesList.Items]);
                break;
            default:
                break;
        }
    }

    // AoWHeroUpgradeDlg.pas:170
    public void RefreshAbilities()
    {
        AvailableAbilitiesList.Items.Clear();
        AvailableAbilitiesCostList.Items.Clear();
        Ability? ability;
        foreach (CatalogSlot<Ability?> abilityRow in CatalogSequence.Range(UI.Engine.GamePack.AbilityControl.Abilities, first: 1, last: UI.Engine.GamePack.AbilityControl.GetCount() - 1))
        {
            int i = abilityRow.Slot;
            ability = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(i)];
            if (ability is not null && ability.CanExpand(_editedHero) && ability.SelectionTypes.Contains(AbilitySelectionTypes.HeroUpgrade))
            {
                string expandName = ability.ExpandName(_editedHero);
                _ = AvailableAbilitiesList.Items.AddObject(expandName, item: IntToObject(i));
                int expandCost = ability.ExpandCost(_editedHero);
                _ = AvailableAbilitiesCostList.Items.Add(expandCost.ToString(CultureInfo.InvariantCulture));
            }
        }

        SelectedAbilitiesList.Items.Clear();
        SelectedAbilitiesCostList.Items.Clear();
        for (int i = 1, last = _editedHero.OwnAbilityCount - 1; i <= last; i++)
        {
            if (_editedHero.GetInherentAbility(AbilityId.FromInt32(i)))
            {
                ability = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(i)];
                string name = ability.GetName(_editedHero);
                string cost;
                if (_hero.GetOwnAbilityEnabled(AbilityId.FromInt32(i)) && _hero.GetInherentAbilityLevel(AbilityId.FromInt32(i)) == _editedHero.GetInherentAbilityLevel(AbilityId.FromInt32(i)))
                {
                    name = $"{name} ({UI.Engine.TranslateResourceString(GameText.FixedText)})";
                    cost = "-";
                }
                else
                {
                    cost = (ability.GetSkillPoints(_editedHero) - ability.GetSkillPoints(_hero)).ToString(CultureInfo.InvariantCulture);
                }

                _ = SelectedAbilitiesCostList.Items.Add(cost);
                _ = SelectedAbilitiesList.Items.AddObject(name, item: IntToObject(i));
            }
        }

        int count = AvailableAbilitiesList.Items.Count;
        AvailableAbilitiesScrollBar.Max = count - 1;
        int itemsCount = SelectedAbilitiesList.Items.Count;
        SelectedAbilitiesScrollBar.Max = itemsCount - 1;
        SortAvailable();
        SortSelected();
    }

    // AoWHeroUpgradeDlg.pas:226
    public void SetAvailableIndex(int index)
    {
        AvailableAbilitiesList.Selected = index;
        AvailableAbilitiesCostList.Selected = index;
    }

    // AoWHeroUpgradeDlg.pas:220
    public void SetSelectedIndex(int index)
    {
        SelectedAbilitiesList.Selected = index;
        SelectedAbilitiesCostList.Selected = index;
    }

    // AoWHeroUpgradeDlg.pas:212
    public bool CanAddAbility(AbilityId abilityId)
    {
        GamePack gamePack = UI.Engine.GamePack;
        return gamePack.AbilityControl[abilityId].CanExpand(_editedHero) && gamePack.AbilityControl[abilityId].ExpandCost(_editedHero) <= _editedHero.GetSkillPoints();
    }

    // AoWHeroUpgradeDlg.pas:302
    public void CloseClick()
    {
        UI.General.PlayButtonSound(0);
        Window.Visible = false;
    }

    // AoWHeroUpgradeDlg.pas:308
    public void FaceFramePreDraw(UIComponent sender, LockedSurface lockedSurface)
    {
        if (ValidateHero())
        {
            UIComponent image = sender;
            Rect r = new(TopPanel.AbsoluteLeft + image.WinLeft + 2, TopPanel.AbsoluteTop + image.WinTop, TopPanel.AbsoluteLeft + image.WinLeft + image.WinWidth - 2, TopPanel.AbsoluteTop + image.WinTop + image.WinHeight - 2);

            _hero.GetFace()?.ShowStretched(r, lockedSurface);
        }
    }

    // AoWHeroUpgradeDlg.pas:323
    public void AttUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitAttack((_editedHero.UnitAttack + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:330
    public void AttDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitAttack != _hero.UnitAttack)
        {
            _editedHero.SetUnitAttack((_editedHero.UnitAttack - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:338
    public void DefUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitDefense((_editedHero.UnitDefense + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:345
    public void DefDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitDefense != _hero.UnitDefense)
        {
            _editedHero.SetUnitDefense((_editedHero.UnitDefense - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:353
    public void DamUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitDamage((_editedHero.UnitDamage + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:360
    public void DamDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitDamage != _hero.UnitDamage)
        {
            _editedHero.SetUnitDamage((_editedHero.UnitDamage - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:368
    public void ResUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitResistance((_editedHero.UnitResistance + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:375
    public void ResDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitResistance != _hero.UnitResistance)
        {
            _editedHero.SetUnitResistance((_editedHero.UnitResistance - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:383
    public void HitUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitHits((_editedHero.UnitHits + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:390
    public void HitDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitHits != _hero.UnitHits)
        {
            _editedHero.SetUnitHits((_editedHero.UnitHits - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:398
    public void MovUpClick()
    {
        UI.General.PlayButtonSound(0);
        _editedHero.SetUnitMoves((_editedHero.UnitMoves + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:405
    public void MovDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (_editedHero.UnitMoves != _hero.UnitMoves)
        {
            _editedHero.SetUnitMoves((_editedHero.UnitMoves - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:413
    public void SelectedAbilitiesChange() => SetSelectedIndex(SelectedAbilitiesList.Selected);

    // AoWHeroUpgradeDlg.pas:418
    public void SelectedAbilitiesCostChange() => SetSelectedIndex(SelectedAbilitiesCostList.Selected);

    // AoWHeroUpgradeDlg.pas:423
    public void SelectedAbilitiesSBChange()
    {
        SelectedAbilitiesList.ListOffset = SelectedAbilitiesScrollBar.Position;
        SelectedAbilitiesCostList.ListOffset = SelectedAbilitiesScrollBar.Position;
    }

    // AoWHeroUpgradeDlg.pas:429
    public void AvailableAbilitiesChange() => SetAvailableIndex(AvailableAbilitiesList.Selected);

    // AoWHeroUpgradeDlg.pas:434
    public void AvailableAbilitiesCostChange() => SetAvailableIndex(AvailableAbilitiesCostList.Selected);

    // AoWHeroUpgradeDlg.pas:439
    public void AvailableAbilitiesSBChange()
    {
        AvailableAbilitiesList.ListOffset = AvailableAbilitiesScrollBar.Position;
        AvailableAbilitiesCostList.ListOffset = AvailableAbilitiesScrollBar.Position;
    }

    // AoWHeroUpgradeDlg.pas:445
    public void AddAbilityBtnClick()
    {
        UI.General.PlayButtonSound(0);
        ListBox list = AvailableAbilitiesList;
        int index = list.Selected;
        if (index != -1)
        {
            int abilityId = ObjectToInt(list.Items.Objects[index]);
            if (CanAddAbility(AbilityId.FromInt32(abilityId)))
            {
                _ = _editedHero.ExpandAbility(AbilityId.FromInt32(abilityId));
                RefreshAbilities();
                RefreshStatistics();
            }
        }
    }

    // AoWHeroUpgradeDlg.pas:465
    public void RemoveBtnClick()
    {
        UI.General.PlayButtonSound(0);
        ListBox list = SelectedAbilitiesList;
        int index = list.Selected;
        if (index != -1)
        {
            int abilityId = ObjectToInt(list.Items.Objects[index]);
            if (_hero.GetInherentAbility(AbilityId.FromInt32(abilityId)))
            {
                if (_hero.GetInherentAbilityLevel(AbilityId.FromInt32(abilityId)) == _editedHero.GetInherentAbilityLevel(AbilityId.FromInt32(abilityId)))
                {
                    return;
                }
            }

            _ = _editedHero.RemoveAbility(AbilityId.FromInt32(abilityId));
            RefreshAbilities();
            RefreshStatistics();
        }
    }

    // AoWHeroUpgradeDlg.pas:485
    public void SelectedAbilitiesSortClick()
    {
        UI.General.PlayButtonSound(0);
        _selectedSort = _selectedSort == 0 ? 1 : 0;

        SortSelected();
    }

    // AoWHeroUpgradeDlg.pas:493
    public void SelectedAbilitiesCostSortClick()
    {
        UI.General.PlayButtonSound(0);
        _selectedSort = _selectedSort == 2 ? 3 : 2;

        SortSelected();
    }

    // AoWHeroUpgradeDlg.pas:501
    public void AvailableAbilitiesSortClick()
    {
        UI.General.PlayButtonSound(0);
        _availableSort = _availableSort == 0 ? 1 : 0;

        SortAvailable();
    }

    // AoWHeroUpgradeDlg.pas:509
    public void AvailableAbilityCostSortClick()
    {
        UI.General.PlayButtonSound(0);
        _availableSort = _availableSort == 2 ? 3 : 2;

        SortAvailable();
    }

    // AoWHeroUpgradeDlg.pas:517
    public void DoneClick()
    {
        if (ValidateHero())
        {
            if (!UI.Engine.StrategicMap.Players.GetPlayers(_hero.Player).GetBusy())
            {
                TokenControl eventValueControl = null;
                HeroUpgradeTokenEvent eventValue = RefCountedInitialization.Run(
                    () => new HeroUpgradeTokenEvent(null),
                    initialize: built =>
                    {
                        built.Holder = UI.Engine;
                        built.Setup(_hero);
                        built.Attack = (_editedHero.UnitAttack - _hero.UnitAttack).TruncateToSByte();
                        built.Defense = (_editedHero.UnitDefense - _hero.UnitDefense).TruncateToSByte();
                        built.Damage = (_editedHero.UnitDamage - _hero.UnitDamage).TruncateToSByte();
                        built.Resistance = (_editedHero.UnitResistance - _hero.UnitResistance).TruncateToSByte();
                        built.Hits = (_editedHero.UnitHits - _hero.UnitHits).TruncateToSByte();
                        built.Moves = (_editedHero.UnitMoves - _hero.UnitMoves).TruncateToSByte();
                        built.Abilities.AssignAbility(_editedHero);
                        eventValueControl = UI.Engine.StrategicMap.TokenManager.GetTokenControl(_hero.Player);
                    });
                RefCountedInitialization.HandOffAndRelease(eventValue, handOff: () => eventValueControl.AddEvent(eventValue));
                Window.Visible = false;
            }
        }
    }

    // AoWHeroUpgradeDlg.pas:539
    public void DlgHide() => ClearHero();

    // AoWHeroUpgradeDlg.pas:544
    public void AvailableAbilitiesMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right && AvailableAbilitiesList.Selected != -1)
        {
            object? objectValue = AvailableAbilitiesList.Items.Objects[AvailableAbilitiesList.Selected];
            Ability? ability = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(ObjectToInt(objectValue))];
            if (ability is not null)
            {
                UI.InfoBanner.ShowInfo(ability.GetName(null), description: ability.Description);
            }
        }
    }

    // AoWHeroUpgradeDlg.pas:556
    public void SelectedAbilitiesMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right && SelectedAbilitiesList.Selected != -1)
        {
            object? objectValue = SelectedAbilitiesList.Items.Objects[SelectedAbilitiesList.Selected];
            Ability? ability = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(ObjectToInt(objectValue))];
            if (ability is not null)
            {
                UI.InfoBanner.ShowInfo(ability.GetName(null), description: ability.Description);
            }
        }
    }

    // AoWHeroUpgradeDlg.pas:568
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    internal static void ShowHeroUpgrade(HeroUpgradeDialog dialog, HeroUpgradeEventLog eventValue, ExecuteDoneEvent completed)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog._referencedHero is not null, finish: dialog.ClearHero);
        _ = eventValue.AddRef();
        dialog._referencedHero = eventValue;
        dialog._close = completed;
        if (dialog.ValidateHero())
        {
            dialog._editedHero = dialog._hero.Copy<Hero>(dialog.UI.Engine);
            dialog.UpdateStatistics();
            dialog.RefreshAbilities();
            dialog.UnitNameEdit.Text = dialog._hero.HeroName;
            int level = dialog._hero.GetLevel();
            string levelText = dialog.UI.Engine.TranslateResourceString(GameText.LevelText);
            dialog.LevelLabel.Text = $"{levelText} {level.ToString(CultureInfo.InvariantCulture)}";
            if (dialog._referencedHero.NewLevel - dialog._referencedHero.OldLevel > 1)
            {
                string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.MadeLevelsFormat), arguments: [dialog._hero.HeroName, (dialog._referencedHero.NewLevel - dialog._referencedHero.OldLevel)]);
                dialog.HeaderLabel.Text = $"{format}!";
            }
            else
            {
                string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.MadeLevelFormat), arguments: [dialog._hero.HeroName]);
                dialog.HeaderLabel.Text = $"{format}!";
            }

            dialog.Window.HasSubject = () => dialog._referencedHero is null || dialog.UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(dialog._referencedHero.UnitId) is not null;
            dialog.Window.Visible = true;
        }
        else
        {
            dialog.ClearHero();
        }
    }
}
