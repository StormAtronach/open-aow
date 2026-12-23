// Translated from Engine.pas.

namespace Aow.Engine.Nodes;

// Events, notified by Changed
public class ObservableEventList(CustomNode? owner) : ObservableNode(owner)
{

    // Engine.pas:8131
    public override void Dispose()
    {
        Changed = null;
        base.Dispose();
    }

    // Engine.pas:8137
    protected override void OnChange()
    {
        EventHandler? handlers = Changed;
        EventChecks.AtMostOneHandler(handlers, owner: this, eventName: nameof(Changed));
        handlers?.Invoke(this, e: EventArgs.Empty);
    }

    public event EventHandler? Changed;
}
