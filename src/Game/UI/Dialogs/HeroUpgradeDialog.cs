// Translated from AoWHeroUpgradeDlg.pas.
using System.Diagnostics.CodeAnalysis;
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
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label HeaderLabel { get; private set; } = null!;
    public ListBox AvailableAbilitiesList { get; private set; } = null!;
    public VerticalScrollBar AvailableAbilitiesScrollBar { get; private set; } = null!;
    public ListBox SelectedAbilitiesList { get; private set; } = null!;
    public VerticalScrollBar SelectedAbilitiesScrollBar { get; private set; } = null!;
    public ListBox AvailableAbilitiesCostList { get; private set; } = null!;
    public Edit UnitNameEdit { get; private set; } = null!;
    public Panel TopPanel { get; private set; } = null!;
    public Label AttackValueLabel { get; private set; } = null!;
    public Label DamageValueLabel { get; private set; } = null!;
    public Label DefenseValueLabel { get; private set; } = null!;
    public Label ResistanceValueLabel { get; private set; } = null!;
    public Label HitsValueLabel { get; private set; } = null!;
    public Label MovesValueLabel { get; private set; } = null!;
    public Label AttackAddedLabel { get; private set; } = null!;
    public Label DamageAddedLabel { get; private set; } = null!;
    public Label DefenseAddedLabel { get; private set; } = null!;
    public Label ResistanceAddedLabel { get; private set; } = null!;
    public Label HitsAddedLabel { get; private set; } = null!;
    public Label MovesAddedLabel { get; private set; } = null!;
    public Label AttackBaseLabel { get; private set; } = null!;
    public Label DamageBaseLabel { get; private set; } = null!;
    public Label DefenseBaseLabel { get; private set; } = null!;
    public Label ResistanceBaseLabel { get; private set; } = null!;
    public Label HitsBaseLabel { get; private set; } = null!;
    public Label MovesBaseLabel { get; private set; } = null!;
    public ListBox SelectedAbilitiesCostList { get; private set; } = null!;
    public Label LevelLabel { get; private set; } = null!;
    public Label SkillPointsLabel { get; private set; } = null!;

    private ExecuteDoneEvent? _close;

    // The log that the open window shows. ShowHeroUpgrade sets it and the hide clears it.
    [AllowNull]
    private HeroUpgradeEventLog ReferencedHero { get => field!; set; }

    private HeroUpgradeEventLog? ReferencedHeroOrNull => ReferencedHero;

    private int _selectedSort;
    private int _availableSort;

    // The hero in play. ValidateHero sets it, and closes the window when the hero is gone.
    [AllowNull]
    private Hero Hero { get => field!; set; }

    private Hero? HeroOrNull => Hero;

    // The copy that the open window edits. ShowHeroUpgrade sets it and the hide clears it.
    [AllowNull]
    private Hero EditedHero { get => field!; set; }

    private Hero? EditedHeroOrNull => EditedHero;

    // AoWHeroUpgradeDlg.pas:287
    public void ClearHero()
    {
        ExecuteDoneEvent? onClose = _close;
        HeroUpgradeEventLog? hero = ReferencedHeroOrNull;
        _close = null;
        ReferencedHero = null;
        Hero? editedHero = EditedHeroOrNull;
        TeardownSequence teardown = new();
        // The Show method sets the callback and the log together.
        teardown.Step("close callback", step: () => onClose?.Invoke(hero!));
        teardown.Step("hero upgrade event", step: () => _ = hero?.Release());
        teardown.Step("edited hero", step: () => editedHero?.Dispose());
        EditedHero = null;
        teardown.Finish();
    }

    // AoWHeroUpgradeDlg.pas:280
    public bool ValidateHero()
    {
        Hero = UI.Engine.StrategicMap.UnitControl.FindUnitInPlay<Hero>(ReferencedHero.UnitId);
        bool result = HeroOrNull is not null;
        if (!result)
        {
            Window.Visible = false;
        }

        return result;
    }

    // AoWHeroUpgradeDlg.pas:257
    public void UpdateStatistics()
    {
        int inherentAttack = Hero.GetInherentAttack();
        AttackBaseLabel.Text = inherentAttack.ToString(CultureInfo.InvariantCulture);
        int inherentDefense = Hero.GetInherentDefense();
        DefenseBaseLabel.Text = inherentDefense.ToString(CultureInfo.InvariantCulture);
        int inherentDamage = Hero.GetInherentDamage();
        DamageBaseLabel.Text = inherentDamage.ToString(CultureInfo.InvariantCulture);
        int inherentResistance = Hero.InherentResistance;
        ResistanceBaseLabel.Text = inherentResistance.ToString(CultureInfo.InvariantCulture);
        int hits = Hero.GetHits();
        HitsBaseLabel.Text = hits.ToString(CultureInfo.InvariantCulture);
        int moves = Hero.Moves;
        MovesBaseLabel.Text = moves.ToString(CultureInfo.InvariantCulture);
        AttackAddedLabel.Text = (EditedHero.UnitAttack - Hero.UnitAttack).ToString(CultureInfo.InvariantCulture);
        DefenseAddedLabel.Text = (EditedHero.UnitDefense - Hero.UnitDefense).ToString(CultureInfo.InvariantCulture);
        DamageAddedLabel.Text = (EditedHero.UnitDamage - Hero.UnitDamage).ToString(CultureInfo.InvariantCulture);
        ResistanceAddedLabel.Text = (EditedHero.UnitResistance - Hero.UnitResistance).ToString(CultureInfo.InvariantCulture);
        HitsAddedLabel.Text = (EditedHero.UnitHits - Hero.UnitHits).ToString(CultureInfo.InvariantCulture);
        MovesAddedLabel.Text = (EditedHero.UnitMoves - Hero.UnitMoves).ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentAttack = EditedHero.GetInherentAttack();
        AttackValueLabel.Text = fEditedHeroInherentAttack.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentDefense = EditedHero.GetInherentDefense();
        DefenseValueLabel.Text = fEditedHeroInherentDefense.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentDamage = EditedHero.GetInherentDamage();
        DamageValueLabel.Text = fEditedHeroInherentDamage.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroInherentResistance = EditedHero.InherentResistance;
        ResistanceValueLabel.Text = fEditedHeroInherentResistance.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroHits = EditedHero.GetHits();
        HitsValueLabel.Text = fEditedHeroHits.ToString(CultureInfo.InvariantCulture);
        int fEditedHeroMoves = EditedHero.Moves;
        MovesValueLabel.Text = fEditedHeroMoves.ToString(CultureInfo.InvariantCulture);
        int skillPoints = EditedHero.GetSkillPoints();
        int fHeroSkillPoints = Hero.GetSkillPoints();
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
            if (ability is not null && ability.CanExpand(EditedHero) && ability.SelectionTypes.Contains(AbilitySelectionTypes.HeroUpgrade))
            {
                string expandName = ability.ExpandName(EditedHero);
                _ = AvailableAbilitiesList.Items.AddObject(expandName, item: IntToObject(i));
                int expandCost = ability.ExpandCost(EditedHero);
                _ = AvailableAbilitiesCostList.Items.Add(expandCost.ToString(CultureInfo.InvariantCulture));
            }
        }

        SelectedAbilitiesList.Items.Clear();
        SelectedAbilitiesCostList.Items.Clear();
        for (int i = 1, last = EditedHero.OwnAbilityCount - 1; i <= last; i++)
        {
            if (EditedHero.GetInherentAbility(AbilityId.FromInt32(i)))
            {
                ability = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(i)];
                string name = ability.GetName(EditedHero);
                string cost;
                if (Hero.GetOwnAbilityEnabled(AbilityId.FromInt32(i)) && Hero.GetInherentAbilityLevel(AbilityId.FromInt32(i)) == EditedHero.GetInherentAbilityLevel(AbilityId.FromInt32(i)))
                {
                    name = $"{name} ({UI.Engine.TranslateResourceString(GameText.FixedText)})";
                    cost = "-";
                }
                else
                {
                    cost = (ability.GetSkillPoints(EditedHero) - ability.GetSkillPoints(Hero)).ToString(CultureInfo.InvariantCulture);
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
        return gamePack.AbilityControl[abilityId].CanExpand(EditedHero) && gamePack.AbilityControl[abilityId].ExpandCost(EditedHero) <= EditedHero.GetSkillPoints();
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

            Hero.GetFace()?.ShowStretched(r, lockedSurface);
        }
    }

    // AoWHeroUpgradeDlg.pas:323
    public void AttUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitAttack((EditedHero.UnitAttack + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:330
    public void AttDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitAttack != Hero.UnitAttack)
        {
            EditedHero.SetUnitAttack((EditedHero.UnitAttack - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:338
    public void DefUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitDefense((EditedHero.UnitDefense + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:345
    public void DefDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitDefense != Hero.UnitDefense)
        {
            EditedHero.SetUnitDefense((EditedHero.UnitDefense - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:353
    public void DamUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitDamage((EditedHero.UnitDamage + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:360
    public void DamDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitDamage != Hero.UnitDamage)
        {
            EditedHero.SetUnitDamage((EditedHero.UnitDamage - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:368
    public void ResUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitResistance((EditedHero.UnitResistance + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:375
    public void ResDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitResistance != Hero.UnitResistance)
        {
            EditedHero.SetUnitResistance((EditedHero.UnitResistance - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:383
    public void HitUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitHits((EditedHero.UnitHits + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:390
    public void HitDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitHits != Hero.UnitHits)
        {
            EditedHero.SetUnitHits((EditedHero.UnitHits - 1).TruncateToSByte());
        }

        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:398
    public void MovUpClick()
    {
        UI.General.PlayButtonSound(0);
        EditedHero.SetUnitMoves((EditedHero.UnitMoves + 1).TruncateToSByte());
        RefreshStatistics();
    }

    // AoWHeroUpgradeDlg.pas:405
    public void MovDnClick()
    {
        UI.General.PlayButtonSound(0);
        if (EditedHero.UnitMoves != Hero.UnitMoves)
        {
            EditedHero.SetUnitMoves((EditedHero.UnitMoves - 1).TruncateToSByte());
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
                _ = EditedHero.ExpandAbility(AbilityId.FromInt32(abilityId));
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
            if (Hero.GetInherentAbility(AbilityId.FromInt32(abilityId)))
            {
                if (Hero.GetInherentAbilityLevel(AbilityId.FromInt32(abilityId)) == EditedHero.GetInherentAbilityLevel(AbilityId.FromInt32(abilityId)))
                {
                    return;
                }
            }

            _ = EditedHero.RemoveAbility(AbilityId.FromInt32(abilityId));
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
            if (!UI.Engine.StrategicMap.Players.GetPlayers(Hero.Player).GetBusy())
            {
                // The initialize step below sets it.
                TokenControl eventValueControl = null!;
                HeroUpgradeTokenEvent eventValue = RefCountedInitialization.Run(
                    () => new HeroUpgradeTokenEvent(null),
                    initialize: built =>
                    {
                        built.Holder = UI.Engine;
                        built.Setup(Hero);
                        built.Attack = (EditedHero.UnitAttack - Hero.UnitAttack).TruncateToSByte();
                        built.Defense = (EditedHero.UnitDefense - Hero.UnitDefense).TruncateToSByte();
                        built.Damage = (EditedHero.UnitDamage - Hero.UnitDamage).TruncateToSByte();
                        built.Resistance = (EditedHero.UnitResistance - Hero.UnitResistance).TruncateToSByte();
                        built.Hits = (EditedHero.UnitHits - Hero.UnitHits).TruncateToSByte();
                        built.Moves = (EditedHero.UnitMoves - Hero.UnitMoves).TruncateToSByte();
                        built.Abilities.AssignAbility(EditedHero);
                        eventValueControl = UI.Engine.StrategicMap.TokenManager.GetTokenControl(Hero.Player);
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

    internal static void ShowHeroUpgrade(HeroUpgradeDialog dialog, HeroUpgradeEventLog eventValue, ExecuteDoneEvent? completed)
    {
        EventWindows.CloseForNextLog(dialog.Window, holdsLog: () => dialog.ReferencedHeroOrNull is not null, finish: dialog.ClearHero);
        _ = eventValue.AddRef();
        dialog.ReferencedHero = eventValue;
        dialog._close = completed;
        if (dialog.ValidateHero())
        {
            dialog.EditedHero = dialog.Hero.Copy<Hero>(dialog.UI.Engine);
            dialog.UpdateStatistics();
            dialog.RefreshAbilities();
            dialog.UnitNameEdit.Text = dialog.Hero.HeroName;
            int level = dialog.Hero.GetLevel();
            string levelText = dialog.UI.Engine.TranslateResourceString(GameText.LevelText);
            dialog.LevelLabel.Text = $"{levelText} {level.ToString(CultureInfo.InvariantCulture)}";
            if (dialog.ReferencedHero.NewLevel - dialog.ReferencedHero.OldLevel > 1)
            {
                string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.MadeLevelsFormat), arguments: [dialog.Hero.HeroName, (dialog.ReferencedHero.NewLevel - dialog.ReferencedHero.OldLevel)]);
                dialog.HeaderLabel.Text = $"{format}!";
            }
            else
            {
                string format = AbilityRules.Format(dialog.UI.Engine.TranslateResourceString(GameText.MadeLevelFormat), arguments: [dialog.Hero.HeroName]);
                dialog.HeaderLabel.Text = $"{format}!";
            }

            dialog.Window.HasSubject = () => dialog.ReferencedHeroOrNull is null || dialog.UI.Engine.StrategicMap.UnitControl.FindUnitInPlay(dialog.ReferencedHero.UnitId) is not null;
            dialog.Window.Visible = true;
        }
        else
        {
            dialog.ClearHero();
        }
    }
}
