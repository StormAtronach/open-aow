// Layout translated from recovered Delphi forms.

namespace Aow.Game.UI.Dialogs;

public sealed partial class EmailGameSettingsDialog
{
    private bool _hasLayout;

    public override void Dispose()
    {
        Destroying();
        try
        {
            if (_hasLayout)
            {
                EmailGameSettingsDialogDestroy();
            }
        }
        finally
        {
            base.Dispose();
        }
    }
}
