// Layout translated from recovered Delphi forms.
using Aow.Game.Layout;

namespace Aow.Game.UI.Controls;

public sealed partial class Memo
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
