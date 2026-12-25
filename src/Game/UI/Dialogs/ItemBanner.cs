// Translated from AoWItemBanner.pas.
using System.Globalization;
using Aow.Game.Draw;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.UI.Dialogs;

public sealed partial class ItemBanner(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Label ItemNameLabel { get; private set; } = null!;
    public Menu BannerMenu { get; private set; } = null!;
    public Image AttackIcon { get; private set; } = null!;
    public Image DefenseIcon { get; private set; } = null!;
    public Image DamageIcon { get; private set; } = null!;
    public Image ResistanceIcon { get; private set; } = null!;
    public Label AttackLabel { get; private set; } = null!;
    public Label DefenseLabel { get; private set; } = null!;
    public Label DamageLabel { get; private set; } = null!;
    public Label ResistanceLabel { get; private set; } = null!;
    public UserDrawBox ItemView { get; private set; } = null!;
    public ListBox AbilityList { get; private set; } = null!;

    // AoWItemBanner.pas:46
    public void IBannerPopupShow()
    {
        Item? item = UI.Engine.StrategicMap.ItemControl.FindItem(ItemId);
        if (item is not null)
        {
            ItemNameLabel.Text = item.OwnerName;
            AttackIcon.Visible = false;
            DamageIcon.Visible = false;
            DefenseIcon.Visible = false;
            ResistanceIcon.Visible = false;
            AttackLabel.Visible = false;
            DamageLabel.Visible = false;
            DefenseLabel.Visible = false;
            ResistanceLabel.Visible = false;
            int x = 30;
            int y = 100;
            if (item.Attack != 0)
            {
                AttackLabel.Text = item.Attack.ToString(CultureInfo.InvariantCulture);
                AttackLabel.Visible = true;
                AttackIcon.Visible = true;
                AttackIcon.WinLeft = x + 10;
                AttackLabel.WinLeft = x + 30;
                AttackIcon.WinTop = y;
                AttackLabel.WinTop = y + 5;
                x += 50;
                if (x == 130)
                {
                    x = 30;
                    y += 20;
                }
            }

            if (item.Damage != 0)
            {
                DamageLabel.Text = item.Damage.ToString(CultureInfo.InvariantCulture);
                DamageLabel.Visible = true;
                DamageIcon.Visible = true;
                DamageIcon.WinLeft = x + 10;
                DamageLabel.WinLeft = x + 30;
                DamageIcon.WinTop = y;
                DamageLabel.WinTop = y + 5;
                x += 50;
                if (x == 130)
                {
                    x = 30;
                    y += 20;
                }
            }

            if (item.Defense != 0)
            {
                DefenseLabel.Text = item.Defense.ToString(CultureInfo.InvariantCulture);
                DefenseLabel.Visible = true;
                DefenseIcon.Visible = true;
                DefenseIcon.WinLeft = x + 10;
                DefenseLabel.WinLeft = x + 30;
                DefenseIcon.WinTop = y;
                DefenseLabel.WinTop = y + 5;
                x += 50;
                if (x == 130)
                {
                    x = 30;
                    y += 20;
                }
            }

            if (item.Resistance != 0)
            {
                ResistanceLabel.Text = item.Resistance.ToString(CultureInfo.InvariantCulture);
                ResistanceLabel.Visible = true;
                ResistanceIcon.Visible = true;
                ResistanceIcon.WinLeft = x + 10;
                ResistanceLabel.WinLeft = x + 30;
                ResistanceIcon.WinTop = y;
                ResistanceLabel.WinTop = y + 5;
                x += 50;
                if (x == 130)
                {
                    x = 30;
                    y += 20;
                }
            }

            if (x != 30)
            {
                y += 20;
            }

            AbilityList.Items.Clear();
            AbilityList.Alignment.TopOffset = y + 10;
            foreach (CatalogSlot<Ability?> abilityRow in CatalogSequence.Range(UI.Engine.GamePack.AbilityControl.Abilities, first: 1, last: 169))
            {
                x = abilityRow.Slot;
                if (item.GetOwnAbilityEnabled(AbilityId.FromInt32(x)))
                {
                    string name = UI.Engine.GamePack.AbilityControl[AbilityId.FromInt32(x)].GetName(item);
                    _ = AbilityList.Items.AddObject(name, item: IntToObject(x));
                }
            }

            int count = AbilityList.Items.Count;
            BannerMenu.WinHeight = (count * AbilityList.ItemHeight) + y + 50;
            if (BannerMenu.WinHeight > 200)
            {
                BannerMenu.WinHeight = 200;
            }
        }
    }

    // AoWItemBanner.pas:140
    public void IBannerPopupMouseDown(int sender, int button, int shift, int X, int Y)
    {
        if (button == 1)
        {
            UI.ItemBanner.BannerMenu.Visible = false;
        }
    }

    // AoWItemBanner.pas:145
    public void DrawBoxPreDraw(LockedSurface lockedSurface)
    {
        Item? item = UI.Engine.StrategicMap.ItemControl.FindItem(ItemId);
        item?.Show(ItemView.WinLeft, ItemView.WinTop, surface: lockedSurface);
    }

    internal int ItemId { get; set; }
}
