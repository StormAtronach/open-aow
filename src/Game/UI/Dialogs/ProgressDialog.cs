using Aow.Game.UI.Controls;
using Aow.Game.UI.Windows;

namespace Aow.Game.UI.Dialogs;

public sealed partial class ProgressDialog(UIContext ui) : UIModule(ui)
{
    // InitializeComponent sets every layout member before the module runs.
    public Label TitleLabel { get; private set; } = null!;
    public Label StatusLabel { get; private set; } = null!;
    public Window Window { get; private set; } = null!;
    public Gauge ProgressBar { get; private set; } = null!;
}
