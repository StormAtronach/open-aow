// Layout translated from recovered Delphi forms.

namespace Aow.Game.UI.Dialogs;

public sealed partial class FastBattleWindow
{
    private bool _hasLayout;

    public override void Dispose()
    {
        Destroying();
        try
        {
            if (_hasLayout)
            {
                FastBattleWindowDestroy();
            }
        }
        finally
        {
            base.Dispose();
        }
    }
}
