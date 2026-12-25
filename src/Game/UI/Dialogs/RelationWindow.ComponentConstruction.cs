// Layout translated from recovered Delphi forms.

namespace Aow.Game.UI.Dialogs;

public partial class RelationWindow
{
    private bool _hasLayout;

    public override void Dispose()
    {
        Destroying();
        try
        {
            if (_hasLayout)
            {
                RelationWindowDestroy();
            }
        }
        finally
        {
            base.Dispose();
        }
    }
}
