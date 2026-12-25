// Translated from AoWMagic.pas.
using System.Globalization;
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.Events;

using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;

using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.UI.Dialogs;

// enchantment sort, global sort, power sort
public sealed partial class MagicWindow(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label ResearchPointsLabel { get; private set; } = null!;
    public ListBox<Enchantment> EnchantmentList { get; private set; } = null!;
    public ListBox UpkeepList { get; private set; } = null!;
    public ListBox BindingList { get; private set; } = null!;
    public Label NetManaLabel { get; private set; } = null!;
    public ListBox<GlobalEnchantment> GlobalEnchantmentList { get; private set; } = null!;
    public ListBox GlobalUpkeepList { get; private set; } = null!;
    public ListBox GlobalNameList { get; private set; } = null!;
    public Label SpellNameLabel { get; private set; } = null!;
    public Button GlobalDispelButton { get; private set; } = null!;
    public Button DispelButton { get; private set; } = null!;
    public Label ResearchTurnsLeftLabel { get; private set; } = null!;
    public Label SpellClassLabel { get; private set; } = null!;
    public Panel SpellPanel { get; private set; } = null!;
    public Label SpellCostLabel { get; private set; } = null!;
    public Label PowerLabel { get; private set; } = null!;
    public ListBox PowerValueList { get; private set; } = null!;
    public ListBox<PowerSource> PowerSourceList { get; private set; } = null!;
    public VerticalScrollBar EnchantmentScrollBar { get; private set; } = null!;
    public VerticalScrollBar GlobalEnchantmentScrollBar { get; private set; } = null!;
    public VerticalScrollBar PowerScrollBar { get; private set; } = null!;

    private int _enchantmentSort;
    private int _globalEnchantmentSort;
    private int _powerSort;

    // AoWMagic.pas:133
    public void SelectEnchantment(int index)
    {
        if (index >= EnchantmentList.Items.Count)
        {
            index = EnchantmentList.Items.Count - 1;
        }

        EnchantmentList.Selected = index;
        BindingList.Selected = index;
        UpkeepList.Selected = index;
        DispelButton.Visible = index != -1;
    }

    // AoWMagic.pas:142
    public void SelectGlobalEnchantment(int index)
    {
        if (index >= GlobalEnchantmentList.Items.Count)
        {
            index = GlobalEnchantmentList.Items.Count - 1;
        }

        GlobalEnchantmentList.Selected = index;
        GlobalNameList.Selected = index;
        GlobalUpkeepList.Selected = index;
        if (index != -1)
        {
            GlobalEnchantment? enchantment = GlobalEnchantmentList.Items.Objects[index];
            string reason = "";
            StrategicMap? map = UI.Engine.StrategicMapOrNull;
            // No map or no enchantment means the dispel action is not possible.
            bool canRemove = enchantment is not null && map is not null && enchantment.CanRemove(map.SeatedPlayer, reason: ref reason);
            GlobalDispelButton.Visible = canRemove;
        }
        else
        {
            GlobalDispelButton.Visible = false;
        }
    }

    // AoWMagic.pas:160
    public void SelectPowerSource(int index)
    {
        if (index >= PowerSourceList.Items.Count)
        {
            index = PowerSourceList.Items.Count - 1;
        }

        PowerSourceList.Selected = index;
        PowerValueList.Selected = index;
    }

    // AoWMagic.pas:167
    public void SortEnchantments()
    {
        switch (_enchantmentSort)
        {
            case 0:
                EnchantmentList.Items.SortStringsAscending(linkedStrings: [BindingList.Items, UpkeepList.Items]);
                break;
            case 1:
                EnchantmentList.Items.SortStringsDescending(linkedStrings: [BindingList.Items, UpkeepList.Items]);
                break;
            case 2:
                BindingList.Items.SortStringsAscending(linkedStrings: [EnchantmentList.Items, UpkeepList.Items]);
                break;
            case 3:
                BindingList.Items.SortStringsDescending(linkedStrings: [EnchantmentList.Items, UpkeepList.Items]);
                break;
            case 4:
                UpkeepList.Items.SortStringsNumericalAscending(linkedStrings: [EnchantmentList.Items, BindingList.Items]);
                break;
            case 5:
                UpkeepList.Items.SortStringsNumericalDescending(linkedStrings: [EnchantmentList.Items, BindingList.Items]);
                break;
            default:
                break;
        }
    }

    // AoWMagic.pas:179
    public void SortGlobalEnchantments()
    {
        switch (_globalEnchantmentSort)
        {
            case 0:
                GlobalEnchantmentList.Items.SortStringsAscending(linkedStrings: [GlobalNameList.Items, GlobalUpkeepList.Items]);
                break;
            case 1:
                GlobalEnchantmentList.Items.SortStringsDescending(linkedStrings: [GlobalNameList.Items, GlobalUpkeepList.Items]);
                break;
            case 2:
                GlobalNameList.Items.SortStringsAscending(linkedStrings: [GlobalEnchantmentList.Items, GlobalUpkeepList.Items]);
                break;
            case 3:
                GlobalNameList.Items.SortStringsDescending(linkedStrings: [GlobalEnchantmentList.Items, GlobalUpkeepList.Items]);
                break;
            case 4:
                GlobalUpkeepList.Items.SortStringsNumericalAscending(linkedStrings: [GlobalEnchantmentList.Items, GlobalNameList.Items]);
                break;
            case 5:
                GlobalUpkeepList.Items.SortStringsNumericalDescending(linkedStrings: [GlobalEnchantmentList.Items, GlobalNameList.Items]);
                break;
            default:
                break;
        }
    }

    // AoWMagic.pas:191
    public void SortPowerSources()
    {
        switch (_powerSort)
        {
            case 0:
                PowerSourceList.Items.SortStringsAscending(linkedStrings: [PowerValueList.Items]);
                break;
            case 1:
                PowerSourceList.Items.SortStringsDescending(linkedStrings: [PowerValueList.Items]);
                break;
            case 2:
                PowerValueList.Items.SortStringsNumericalAscending(linkedStrings: [PowerSourceList.Items]);
                break;
            case 3:
                PowerValueList.Items.SortStringsNumericalDescending(linkedStrings: [PowerSourceList.Items]);
                break;
            default:
                break;
        }
    }

    // The row stays with its enchantment across a sort and a rebuild (deviations.md section 160).
    private Enchantment? HeldEnchantment()
    {
        int selected = EnchantmentList.Selected;
        return (uint)selected >= (uint)EnchantmentList.Items.Count ? null : EnchantmentList.Items.Objects[selected];
    }

    private GlobalEnchantment? HeldGlobalEnchantment()
    {
        int selected = GlobalEnchantmentList.Selected;
        return (uint)selected >= (uint)GlobalEnchantmentList.Items.Count ? null : GlobalEnchantmentList.Items.Objects[selected];
    }

    private PowerSource? HeldPowerSource()
    {
        int selected = PowerSourceList.Selected;
        return (uint)selected >= (uint)PowerSourceList.Items.Count ? null : PowerSourceList.Items.Objects[selected];
    }

    private void FinishEnchantmentSort()
    {
        Enchantment? held = HeldEnchantment();
        SortEnchantments();
        KeepEnchantment(held, rebuilt: false, intoView: true);
    }

    private void FinishGlobalSort()
    {
        GlobalEnchantment? held = HeldGlobalEnchantment();
        SortGlobalEnchantments();
        KeepGlobalEnchantment(held, rebuilt: false, intoView: true);
    }

    private void FinishPowerSort()
    {
        PowerSource? held = HeldPowerSource();
        SortPowerSources();
        KeepPowerSource(held, intoView: true);
    }

    private void KeepEnchantment(Enchantment? held, bool rebuilt, bool intoView)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            if (rebuilt)
            {
                SelectEnchantment(EnchantmentList.Selected);
            }

            return;
        }

        int index = held is null ? -1 : HeldRow.IndexOf(EnchantmentList.Items, holds: item => ReferenceEquals(item, held));
        SelectEnchantment(index);
        HeldRow.Show(index, bar: EnchantmentScrollBar, list: EnchantmentList, intoView: intoView, linked: [BindingList, UpkeepList]);
    }

    private void KeepGlobalEnchantment(GlobalEnchantment? held, bool rebuilt, bool intoView)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            if (rebuilt)
            {
                SelectGlobalEnchantment(GlobalEnchantmentList.Selected);
            }

            return;
        }

        int index = held is null ? -1 : HeldRow.IndexOf(GlobalEnchantmentList.Items, holds: item => ReferenceEquals(item, held));
        SelectGlobalEnchantment(index);
        HeldRow.Show(index, bar: GlobalEnchantmentScrollBar, list: GlobalEnchantmentList, intoView: intoView, linked: [GlobalNameList, GlobalUpkeepList]);
    }

    private void KeepPowerSource(PowerSource? held, bool intoView)
    {
        if (GateSwitches.EmulateOriginalBugs)
        {
            return;
        }

        int index = held is null ? -1 : HeldRow.IndexOf(PowerSourceList.Items, holds: item => ReferenceEquals(item, held));
        SelectPowerSource(index);
        HeldRow.Show(index, bar: PowerScrollBar, list: PowerSourceList, intoView: intoView, linked: [PowerValueList]);
    }

    // AoWMagic.pas:203
    public void EnchantmentListDoubleClick()
    {
        bool condition = EnchantmentList.Selected >= 0;
        if (condition)
        {
            int count = EnchantmentList.Items.Count;
            condition = EnchantmentList.Selected < count;
        }

        if (condition)
        {
            // Each row keeps the object that it shows.
            EnchantmentList.Items.Objects[EnchantmentList.Selected]!.Select();
        }
    }

    // AoWMagic.pas:210
    public void EnchantmentListMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right)
        {
            bool condition = EnchantmentList.Selected >= 0;
            if (condition)
            {
                int count = EnchantmentList.Items.Count;
                condition = EnchantmentList.Selected < count;
            }

            if (condition)
            {
                // Each row keeps the object that it shows.
                _ = EnchantmentList.Items.Objects[EnchantmentList.Selected]!.CenterToLocation();
            }
        }
    }

    // AoWMagic.pas:218
    public void DispelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        bool condition = EnchantmentList.Selected >= 0;
        if (condition)
        {
            int count = EnchantmentList.Items.Count;
            condition = EnchantmentList.Selected < count;
        }

        if (condition)
        {
            Enchantment? enchantment = EnchantmentList.Items.Objects[EnchantmentList.Selected];
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            _ = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).MagicControl.DispelEnchantment(enchantment);
        }
    }

    // AoWMagic.pas:227
    public void EnchantmentListChange() => SelectEnchantment(EnchantmentList.Selected);

    // AoWMagic.pas:233
    public void BindingListChange() => SelectEnchantment(BindingList.Selected);

    // AoWMagic.pas:239
    public void UpkeepListChange() => SelectEnchantment(UpkeepList.Selected);

    // AoWMagic.pas:245
    public void GlobalDispelBtnClick()
    {
        UI.General.PlayButtonSound(0);
        bool condition = GlobalEnchantmentList.Selected >= 0;
        if (condition)
        {
            int count = GlobalEnchantmentList.Items.Count;
            condition = GlobalEnchantmentList.Selected < count;
        }

        if (condition)
        {
            // Each row keeps the object that it shows.
            GlobalEnchantment globalEnchantment = GlobalEnchantmentList.Items.Objects[GlobalEnchantmentList.Selected]!;
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            _ = strategicMap.GlobalMagicControl.RemoveEnchantment(strategicMap.SeatedPlayer, enchantment: globalEnchantment);
        }
    }

    // AoWMagic.pas:254
    public void GlobalEnchantmentListChange() => SelectGlobalEnchantment(GlobalEnchantmentList.Selected);

    // AoWMagic.pas:260
    public void GlobalNameListChange() => SelectGlobalEnchantment(GlobalNameList.Selected);

    // AoWMagic.pas:266
    public void GlobalUpkeepListChange() => SelectGlobalEnchantment(GlobalUpkeepList.Selected);

    // AoWMagic.pas:272
    public void PowerSourceListChange() => SelectPowerSource(PowerSourceList.Selected);

    // AoWMagic.pas:278
    public void PowerValueListChange() => SelectPowerSource(PowerValueList.Selected);

    // AoWMagic.pas:284
    public void ResearchBtnClick()
    {
        UI.General.PlayButtonSound(0);
        UI.SpellBook.ShowResearch();
    }

    // AoWMagic.pas:290
    public void ChangePowerButClick()
    {
        UI.General.PlayButtonSound(0);
        UI.PowerDialog.Execute();
    }

    // AoWMagic.pas:296
    public void SpellIcnDraw(Image sender, LockedSurface surface)
    {
        if (!SeatedCommand.Available(UI))
        {
            return;
        }

        StrategicMap strategicMap = UI.Engine.StrategicMap;
        PlayerMagicControl magic = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).MagicControl;
        if (magic.ResearchSpellId is not null)
        {
            Spell? spell = UI.Engine.GamePack.SpellControl.FindSpell(SpellId.FromInt32(SpellIdExtensions.ToOriginal(magic.ResearchSpellId)));
            if (spell is not null)
            {
                if (spell.CastImages.GetImageSequence(10) is not null)
                {
                    int x = sender.Window.AbsoluteLeft;
                    int y = sender.Window.AbsoluteTop + sender.WinTop;
                    _ = spell.CastImages.Show(10, sender.WinLeft + x, y, frame: 0, lockedSurface: surface);
                }
            }
        }
    }

    // AoWMagic.pas:316
    public void PowerSourceListDoubleClick()
    {
        bool condition = PowerSourceList.Selected >= 0;
        if (condition)
        {
            int count = PowerSourceList.Items.Count;
            condition = PowerSourceList.Selected < count;
        }

        if (condition)
        {
            // Each row keeps the object that it shows.
            PowerSourceList.Items.Objects[PowerSourceList.Selected]!.Select();
        }
    }

    // AoWMagic.pas:323
    public void PowerValueListMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right)
        {
            if (PowerSourceList.Selected >= 0)
            {
                int count = PowerSourceList.Items.Count;
                if (PowerSourceList.Selected < count)
                {
                    // Each row keeps the object that it shows.
                    PowerSourceList.Items.Objects[PowerSourceList.Selected]!.CenterToLocation();
                }
            }
        }
    }

    // AoWMagic.pas:331
    public void PowerSBChange()
    {
        PowerSourceList.ListOffset = PowerScrollBar.Position;
        PowerValueList.ListOffset = PowerScrollBar.Position;
    }

    // AoWMagic.pas:338
    public void GlobalEnchantmentSBChange()
    {
        GlobalEnchantmentList.ListOffset = GlobalEnchantmentScrollBar.Position;
        GlobalNameList.ListOffset = GlobalEnchantmentScrollBar.Position;
        GlobalUpkeepList.ListOffset = GlobalEnchantmentScrollBar.Position;
    }

    // AoWMagic.pas:346
    public void EnchantmentSBChange()
    {
        EnchantmentList.ListOffset = EnchantmentScrollBar.Position;
        BindingList.ListOffset = EnchantmentScrollBar.Position;
        UpkeepList.ListOffset = EnchantmentScrollBar.Position;
    }

    // AoWMagic.pas:354
    public void EnchantmentSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _enchantmentSort = _enchantmentSort == 0 ? 1 : 0;

        FinishEnchantmentSort();
    }

    // AoWMagic.pas:363
    public void BindingSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _enchantmentSort = _enchantmentSort == 2 ? 3 : 2;

        FinishEnchantmentSort();
    }

    // AoWMagic.pas:372
    public void UpkeepSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _enchantmentSort = _enchantmentSort == 4 ? 5 : 4;

        FinishEnchantmentSort();
    }

    // AoWMagic.pas:381
    public void GlobalEnchantmentSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _globalEnchantmentSort = _globalEnchantmentSort == 0 ? 1 : 0;

        FinishGlobalSort();
    }

    // AoWMagic.pas:390
    public void GlobalNameSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _globalEnchantmentSort = _globalEnchantmentSort == 2 ? 3 : 2;

        FinishGlobalSort();
    }

    // AoWMagic.pas:400
    public void GlobalUpkeepSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _globalEnchantmentSort = _globalEnchantmentSort == 4 ? 5 : 4;

        FinishGlobalSort();
    }

    // AoWMagic.pas:410
    public void PowerSourceSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _powerSort = _powerSort == 0 ? 1 : 0;

        FinishPowerSort();
    }

    // AoWMagic.pas:419
    public void PowerValueSortBtnClick()
    {
        UI.General.PlayButtonSound(0);
        _powerSort = _powerSort == 2 ? 3 : 2;

        FinishPowerSort();
    }

    // AoWMagic.pas:428
    public void HeaderTabChange() => UI.General.PlayButtonSound(0);

    // AoWMagic.pas:434
    public void DlgResize()
    {
        Window.Alignment.AlignWidth = AlignWidth.Left;
        Window.Alignment.AlignHeight = AlignHeight.Top;
        Window.Alignment.LeftOffset = Window.WinLeft;
        Window.Alignment.TopOffset = Window.WinTop;
    }

    // AoWMagic.pas:447
    public void DlgShow() => UI.General.RegisterDialog(Window);

    // AoWMagic.pas:453
    public void DlgHide() => UI.General.UnregisterDialog(Window);

    // AoWMagic.pas:459
    public void HelpClick() => UI.HelpWindow.ShowHelp(506);

    // AoWMagic.pas:470
    public void MinimizeClick()
    {
        UI.General.PlayButtonSound(0);
        HideMagic(this);
    }

    // AoWMagic.pas:462
    public void GlobalEnchantmentMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right)
        {
            bool condition = GlobalEnchantmentList.Selected >= 0;
            if (condition)
            {
                int count = GlobalEnchantmentList.Items.Count;
                condition = GlobalEnchantmentList.Selected < count;
            }

            if (condition)
            {
                // Each row keeps the object that it shows.
                GlobalEnchantmentList.Items.Objects[GlobalEnchantmentList.Selected]!.CenterToLocation();
            }
        }
    }

    internal static void RestoreMagic(MagicWindow window, bool visible)
    {
        if (visible && window.UI.Engine.StrategicMapOrNull is not null && window.UI.Engine.StrategicMap.GlobalMagicControlOrNull is not null)
        {
            RefreshMagicWindow(window);
            RefreshGlobalMagic(window);
        }

        window.Window.Visible = visible;
    }

    internal static void HideMagic(MagicWindow window)
    {
        if (window.Window.Visible)
        {
            window.Window.Visible = false;
        }
    }

    internal static void RefreshMagicWindow(MagicWindow window)
    {
        StrategicMap strategicMap = window.UI.Engine.StrategicMap;
        if (strategicMap.SeatedPlayer is not null)
        {
            PlayerMagicControl control = strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).MagicControl;
            Enchantment? heldEnchantment = window.HeldEnchantment();
            PowerSource? heldPower = window.HeldPowerSource();
            bool enchantmentInView = HeldRow.IsInView(index: window.EnchantmentList.Selected, list: window.EnchantmentList);
            bool powerInView = HeldRow.IsInView(index: window.PowerSourceList.Selected, list: window.PowerSourceList);
            window.EnchantmentList.Items.Clear();
            window.BindingList.Items.Clear();
            window.UpkeepList.Items.Clear();
            for (int i = 0, last = control.Enchantments.Count - 1; i <= last; i++)
            {
                string name = control.Enchantments.GetEnchantments(i).GetName();
                Enchantment enchantment = control.Enchantments.GetEnchantments(i);
                _ = window.EnchantmentList.Items.AddObject(name, item: enchantment);
                string binding = control.Enchantments.GetEnchantments(i).GetBinding();
                _ = window.BindingList.Items.Add(binding);
                Enchantment enchantmentUpkeep = control.Enchantments.GetEnchantments(i);
                _ = window.UpkeepList.Items.Add(enchantmentUpkeep.Upkeep.ToString(CultureInfo.InvariantCulture));
            }

            window.PowerSourceList.Items.Clear();
            window.PowerValueList.Items.Clear();
            for (int i = 0, last = control.PowerSources.Count - 1; i <= last; i++)
            {
                if (control.PowerSources.GetItems(i).Power() > 0)
                {
                    string name = control.PowerSources.GetItems(i).Name();
                    PowerSource powerSource = control.PowerSources.GetItems(i);
                    _ = window.PowerSourceList.Items.AddObject(name, item: powerSource);
                    int power = control.PowerSources.GetItems(i).Power();
                    _ = window.PowerValueList.Items.Add(power.ToString(CultureInfo.InvariantCulture));
                }
            }

            int controlPower = control.GetPower();
            window.PowerLabel.Text = controlPower.ToString(CultureInfo.InvariantCulture);
            int manaIncome = control.GetManaIncome();
            int manaUpkeep = control.GetManaUpkeep();
            int controlManaIncome = control.GetManaIncome();
            int controlManaUpkeep = control.GetManaUpkeep();
            window.NetManaLabel.Text = $"{manaIncome.ToString(CultureInfo.InvariantCulture)}-{manaUpkeep.ToString(CultureInfo.InvariantCulture)}={(controlManaIncome - controlManaUpkeep).ToString(CultureInfo.InvariantCulture)}";
            int netPowerToResearch = control.GetNetPowerToResearch();
            window.ResearchPointsLabel.Text = netPowerToResearch.ToString(CultureInfo.InvariantCulture);
            if (control.ResearchSpellId is not null)
            {
                Spell? spell = window.UI.Engine.GamePack.SpellControl[SpellId.FromInt32(SpellIdExtensions.ToOriginal(control.ResearchSpellId))];
                window.SpellNameLabel.Text = spell.SpellName;
                string magicSphere = window.UI.Engine.TranslateResourceString(GameTables.MagicSphereTexts[(int)spell.MagicSphere]);
                string level = window.UI.Engine.TranslateResourceString(GameText.LevelText);
                window.SpellClassLabel.Text = $"{magicSphere}, {level} {spell.SpellLevel.ToString(CultureInfo.InvariantCulture)}";
                string castingCost = window.UI.Engine.TranslateResourceString(GameText.CastingCostText);
                string mana = window.UI.Engine.TranslateResourceString(GameText.ManaText);
                window.SpellCostLabel.Text = $"{castingCost}: {spell.GetCastingManaWithOriginalSlip().ToString(CultureInfo.InvariantCulture)} {mana}";
                StrategicMap engineStrategicMap = window.UI.Engine.StrategicMap;
                int turns = engineStrategicMap.Players.GetPlayers(engineStrategicMap.SeatedPlayer).MagicControl.GetResearchTurnsLeft();
                if (turns < 999)
                {
                    string formatTurnsLeftString = DurationText.FormatTurnsLeftString(window.UI.Engine, turns: turns);
                    window.ResearchTurnsLeftLabel.Text = formatTurnsLeftString;
                }
                else
                {
                    string format = AbilityRules.Format(window.UI.Engine.TranslateResourceString(GameText.TurnsFormat), arguments: [(byte)63]);
                    window.ResearchTurnsLeftLabel.Text = format;
                }

                window.SpellPanel.Visible = true;
            }
            else
            {
                window.SpellPanel.Visible = false;
            }

            window.SortEnchantments();
            window.KeepEnchantment(heldEnchantment, rebuilt: true, intoView: enchantmentInView);
            window.KeepPowerSource(heldPower, intoView: powerInView);
        }

        window.Window.IsDrawn = false;
    }

    internal static void RefreshGlobalMagic(MagicWindow window)
    {
        GlobalMagicControl? control = window.UI.Engine.StrategicMap.GlobalMagicControl;
        GlobalEnchantment? held = window.HeldGlobalEnchantment();
        bool inView = HeldRow.IsInView(index: window.GlobalEnchantmentList.Selected, list: window.GlobalEnchantmentList);
        window.GlobalEnchantmentList.Items.Clear();
        window.GlobalNameList.Items.Clear();
        window.GlobalUpkeepList.Items.Clear();
        for (int i = 0, last = control.Enchantments.Count - 1; i <= last; i++)
        {
            if (control.Enchantments.GetEnchantments(i).VisibleForPlayer(window.UI.Engine.StrategicMap.SeatedPlayer))
            {
                string name = control.Enchantments.GetEnchantments(i).GetName();
                GlobalEnchantment enchantment = control.Enchantments.GetEnchantments(i);
                _ = window.GlobalEnchantmentList.Items.AddObject(name, item: enchantment);
                GlobalEnchantment enchantmentPlayerIndex = control.Enchantments.GetEnchantments(i);
                Player? player = window.UI.Engine.StrategicMap.Players.GetPlayers(enchantmentPlayerIndex.PlayerIndex);
                // Every player above the independents has a leader, and a leader that fell stays with his player.
                _ = window.GlobalNameList.Items.Add(player.Leader!.HeroName);
                int upkeep = control.Enchantments.GetEnchantments(i).GetUpkeep();
                _ = window.GlobalUpkeepList.Items.Add(upkeep.ToString(CultureInfo.InvariantCulture));
            }
        }

        window.SortGlobalEnchantments();
        window.KeepGlobalEnchantment(held, rebuilt: true, intoView: inView);
        window.Window.IsDrawn = false;
    }

    internal static void ShowMagicEvent(MagicWindow window, PlayerMagicEventLog eventValue, ExecuteDoneEvent? done)
    {
        TaskBar.ShowMagicWindow(window);
        done?.Invoke(eventValue);
    }
}
