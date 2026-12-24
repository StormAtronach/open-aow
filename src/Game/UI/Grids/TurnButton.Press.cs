namespace Aow.Game.UI.Grids;

public sealed partial class TurnButton
{
    // A left click toggles the button. While the button animates a click does nothing.
    internal bool Press()
    {
        if (Animating)
        {
            return false;
        }

        ButtonChecked = !ButtonChecked;

        IsDrawn = false;
        Changed?.Invoke(this);

        return true;
    }
}
