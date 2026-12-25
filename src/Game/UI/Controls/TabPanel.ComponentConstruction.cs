// Layout translated from recovered Delphi forms.
using Aow.Game.Layout;

namespace Aow.Game.UI.Controls;

public sealed partial class TabPanel
{
    public LayoutStrings LayoutItems
    {
        set => value.CopyTo(Items);
    }

    public LayoutStrings LayoutToolTipText
    {
        set => value.CopyTo(ToolTipText);
    }
}
