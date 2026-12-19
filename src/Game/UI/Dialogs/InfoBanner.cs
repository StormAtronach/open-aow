#nullable disable warnings
using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;
using Aow.Rtl;

namespace Aow.Game.UI.Dialogs;

public sealed partial class InfoBanner(UIContext ui) : UIModule(ui)
{
    public Label HeaderLabel { get; private set; }
    public Memo InfoMemo { get; private set; }
    public Menu BannerMenu { get; private set; }

    // AoWInfoBanner.pas:35
    public void ShowInfo(string header, DelphiStringCollection description)
    {
        HeaderLabel.Text = header;
        string text = description.Text;
        InfoMemo.Items.Text = text;
    }

    // AoWInfoBanner.pas:41
    public void BannerPopupMouseDown(MouseButton button, ShiftStates shift, int X, int Y)
    {
        if (button == MouseButton.Right)
        {
            BannerMenu.Visible = false;
        }
    }
}
