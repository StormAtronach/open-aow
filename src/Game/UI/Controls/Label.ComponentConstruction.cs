// Layout translated from recovered Delphi forms.
using Aow.Game.Layout;

namespace Aow.Game.UI.Controls;

public sealed partial class Label
{
    public LayoutStrings LayoutToolTipText
    {
        set => value.CopyTo(ToolTipText);
    }
}
