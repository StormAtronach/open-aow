// Translated from AoWDisjunctionDlg.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Graphics;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.UI.Dialogs;

// caster, sort order, map location
public sealed partial class DisjunctionDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Window Window { get; private set; } = null!;
    public Label DisjunctionChanceLabel { get; private set; } = null!;
    public Label DisjunctionManaLabel { get; private set; } = null!;
    public ListBox OwnerList { get; private set; } = null!;
    public ListBox EnchantmentList { get; private set; } = null!;
    public VerticalScrollBar EnchantmentsScrollBar { get; private set; } = null!;
    public HorizontalScrollBar ChanceSlider { get; private set; } = null!;
    public UserDrawBox MapView { get; private set; } = null!;

    // The caster that the open window shows. Execute sets it and the hide clears it.
    [AllowNull]
    private DisjunctionSpellCaster Caster { get => field!; set; }

    private DisjunctionSpellCaster? CasterOrNull => Caster;

    private int _sortOrder;

    private MapCoordinate Location { get; set; }

    // AoWDisjunctionDlg.pas:179
    public void ClearCaster()
    {
        UI.General.Manager.OverlayPriority = 0;
        _ = (CasterOrNull?.Release());
        Caster = null;
    }

    // AoWDisjunctionDlg.pas:189
    public void UpdateEnchantments()
    {
        string reason = "";
        GlobalMagicControl? magic = UI.Engine.StrategicMap.GlobalMagicControl;
        EnchantmentList.Items.Clear();
        OwnerList.Items.Clear();
        for (int i = 0, last = magic.Enchantments.Count - 1; i <= last; i++)
        {
            StrategicMap strategicMap = UI.Engine.StrategicMap;
            if (magic.Enchantments.GetEnchantments(i).PlayerIndex != strategicMap.SeatedPlayer)
            {
                if (magic.Enchantments.GetEnchantments(i).VisibleForPlayer(strategicMap.SeatedPlayer))
                {
                    if (magic.Enchantments.GetEnchantments(i).CanDispel(UI.Engine.StrategicMap.SeatedPlayer, ref reason))
                    {
                        reason = magic.Enchantments.GetEnchantments(i).GetName();
                        string name = magic.Enchantments.GetEnchantments(i).GetName();
                        GlobalEnchantment enchantmentEnchantmentId = magic.Enchantments.GetEnchantments(i);
                        _ = EnchantmentList.Items.AddObject(name, item: IntToObject(enchantmentEnchantmentId.EnchantmentId));
                        GlobalEnchantment enchantmentPlayerIndex = magic.Enchantments.GetEnchantments(i);
                        Player? player = UI.Engine.StrategicMap.Players.GetPlayers(enchantmentPlayerIndex.PlayerIndex);
                        // A map with fixed leaders can have a player without one.
                        _ = OwnerList.Items.Add(player.Leader?.HeroName ?? UI.Engine.TranslateResourceString(GameTables.UnknownText));
                    }
                }
            }
        }

        SortEnchantments();
        UpdateChance();
    }

    // AoWDisjunctionDlg.pas:212
    public void SortEnchantments()
    {
        switch (_sortOrder)
        {
            case 0:
                EnchantmentList.Items.SortStringsAscending(linkedStrings: [OwnerList.Items]);
                break;
            case 1:
                EnchantmentList.Items.SortStringsDescending(linkedStrings: [OwnerList.Items]);
                break;
            case 2:
                OwnerList.Items.SortStringsAscending(linkedStrings: [EnchantmentList.Items]);
                break;
            case 3:
                OwnerList.Items.SortStringsDescending(linkedStrings: [EnchantmentList.Items]);
                break;
            default:
                break;
        }
    }

    // AoWDisjunctionDlg.pas:222
    public void UpdateChance()
    {
        DisjunctionManaLabel.TextColor = Caster.GetEnoughMana() ? Color.Silver : Color.Red;

        Spell? spell = UI.Engine.GamePack.SpellControl[SpellId.Disjunction];
        int mana = Caster.GetMana();
        Spell? fSpellControlSpell = UI.Engine.GamePack.SpellControl[SpellId.Disjunction];
        int fCasterMana = Caster.GetMana();
        int spellMana = spell.GetCastingManaWithOriginalSlip();
        // A missing enchantment has mana -1. The line shows the spell cost alone (deviations.md section 160).
        DisjunctionManaLabel.Text = Caster.SelectedEnchantment() is null && !GateSwitches.EmulateOriginalBugs
            ? spellMana.ToString(CultureInfo.InvariantCulture)
            : $"{spellMana.ToString(CultureInfo.InvariantCulture)} + {mana.ToString(CultureInfo.InvariantCulture)} = {(fSpellControlSpell.GetCastingManaWithOriginalSlip() + fCasterMana).ToString(CultureInfo.InvariantCulture)}";
        DisjunctionChanceLabel.Text = $"{Caster.DispelChance.ToString(CultureInfo.InvariantCulture)}%";
        int dispelChanceMax = Caster.DispelChanceMax;
        ChanceSlider.Max = dispelChanceMax;
        ChanceSlider.Position = Caster.DispelChance;
    }

    // AoWDisjunctionDlg.pas:233
    public void SelectEnchantment(int index)
    {
        if (index >= 0 && index < EnchantmentList.Items.Count)
        {
            EnchantmentList.Selected = index;
            OwnerList.Selected = index;
            object? objectValue = EnchantmentList.Items.Objects[index];
            Caster.SetEnchantmentId(ObjectToInt(objectValue));
            GlobalEnchantment? enchantment = Caster.SelectedEnchantment();
            if (enchantment is not null)
            {
                MapCoordinate location = enchantment.GetLocation();
                Location = new MapCoordinate(location.X, location.Y, location.MapLevel);
            }
            else
            {
                Location = Location with { X = -1 };
            }

            // Without a caster the window closes at its next update.
            if (Location.X == -1 && Caster.Source is { } source)
            {
                Location = source.GetLocation();
            }

            UpdateChance();
        }
        else
        {
            EnchantmentList.Selected = -1;
            OwnerList.Selected = -1;
        }
    }

    // AoWDisjunctionDlg.pas:262
    public void Execute(DisjunctionSpellCaster caster)
    {
        _ = (CasterOrNull?.Release());

        _ = caster.AddRef();
        Caster = caster;
        UpdateEnchantments();
        SelectEnchantment(0);
        UI.General.Manager.OverlayPriority = 49;
        Window.HasSubject = () => CasterOrNull is null || Caster.Valid();
        Window.Visible = true;
    }

    // AoWDisjunctionDlg.pas:76
    public void CancelBtnClick() => Window.Visible = false;

    // AoWDisjunctionDlg.pas:82
    public void CastBtnClick()
    {
        string reason = "";
        if (!Window.ValidateSubject())
        {
            return;
        }

        if (Caster.CanCast(ref reason))
        {
            if (Caster.Cast())
            {
                Window.Visible = false;
            }
        }
        else
        {
            UI.Engine.StrategicMap.ShowMessage(reason);
        }
    }

    // AoWDisjunctionDlg.pas:94
    public void EnchantmentListChange() => SelectEnchantment(EnchantmentList.Selected);

    // AoWDisjunctionDlg.pas:100
    public void OwnerListChange() => SelectEnchantment(OwnerList.Selected);

    // AoWDisjunctionDlg.pas:106
    public void ChanceSliderChange()
    {
        Caster.SetDispelChance(ChanceSlider.Position);
        UpdateChance();
    }

    // AoWDisjunctionDlg.pas:113
    public void EnchantmentsScrollBarChange()
    {
        EnchantmentList.ListOffset = EnchantmentsScrollBar.Position;
        OwnerList.ListOffset = EnchantmentsScrollBar.Position;
    }

    // AoWDisjunctionDlg.pas:120
    public void SortEnchantmentClick()
    {
        UI.General.PlayButtonSound(0);
        _sortOrder = _sortOrder == 0 ? 1 : 0;

        SortEnchantments();
        KeepHeldEnchantment(intoView: true);
    }

    // AoWDisjunctionDlg.pas:128
    public void SortClick()
    {
        UI.General.PlayButtonSound(0);
        _sortOrder = _sortOrder == 2 ? 3 : 2;

        SortEnchantments();
        KeepHeldEnchantment(intoView: true);
    }

    // The list changes while the window is open. MapEvents calls this from the global magic event.
    public void RefreshWhileOpen()
    {
        // A dialog without its layout has no window.
        if (GateSwitches.EmulateOriginalBugs || Window is null || !Window.Visible || CasterOrNull is null)
        {
            return;
        }

        bool intoView = HeldRow.IsInView(index: EnchantmentList.Selected, list: EnchantmentList);
        UpdateEnchantments();
        KeepHeldEnchantment(intoView: intoView);
    }

    // The original leaves the highlight on the index after a sort (deviations.md section 160).
    private void KeepHeldEnchantment(bool intoView)
    {
        if (GateSwitches.EmulateOriginalBugs || CasterOrNull is null)
        {
            return;
        }

        int held = Caster.EnchantmentId;
        int index = HeldRow.IndexOf(EnchantmentList.Items, holds: item => ObjectToInt(item) == held);
        if (index >= 0)
        {
            SelectEnchantment(index);
            HeldRow.Show(index, bar: EnchantmentsScrollBar, list: EnchantmentList, intoView: intoView, linked: [OwnerList]);
            return;
        }

        Caster.SetEnchantmentId(-1);
        SelectEnchantment(-1);
        UpdateChance();
        HeldRow.Show(index: -1, bar: EnchantmentsScrollBar, list: EnchantmentList, intoView: false, linked: [OwnerList]);
    }

    // AoWDisjunctionDlg.pas:136
    public void DlgHide() => ClearCaster();

    // AoWDisjunctionDlg.pas:142
    public void DlgKeyDown(in int key, ShiftStates shift)
    {
        if (key == 27)
        {
            Window.Visible = false;
        }
    }

    // AoWDisjunctionDlg.pas:148
    public void MapViewDraw(UIComponent sender, LockedSurface lockedSurface)
    {
        Rect r = new(Window.WinLeft + sender.WinLeft + 1, Window.WinTop + sender.WinTop + 1, Window.WinLeft + sender.WinLeft + sender.WinWidth - 2, Window.WinTop + sender.WinTop + sender.WinHeight - 2);
        int w = r.Right - r.Left;
        int h = r.Bottom - r.Top;
        HexGeometry.HexToPixel(Location.X, Location.Y, out int x, out int y);
        x = x + 16 - (w >>> 1);
        y = y + 16 - (h >>> 1);
        if (x < 16)
        {
            x = 16;
        }

        if (y < 16)
        {
            y = 16;
        }

        LockedSurface mapSurfaceDescription = LockedSurface.CreateFrom(lockedSurface, region: r);
        _ = UI.Engine.StrategicMap.SetViewPort(x, y, mapLevel: Location.MapLevel, r.Right - r.Left, r.Bottom - r.Top);
        UI.Engine.StrategicMap.UpdateStaticScene();
        UI.Engine.StrategicMap.UpdateDynamicScene();
        UI.Engine.StrategicMap.DrawStaticScene(in mapSurfaceDescription);
        UI.Engine.StrategicMap.DrawDynamicScene(ref mapSurfaceDescription);
    }

    // AoWDisjunctionDlg.pas:170
    public void MapViewUpdate()
    {
        UI.General.Manager.OverlayPriority = 49;
        MapView.IsDrawn = MapView.IsDrawn && (UI.Engine.StrategicMap.Frame & 1) != 0;
    }
}
