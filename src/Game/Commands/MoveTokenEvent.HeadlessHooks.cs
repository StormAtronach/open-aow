namespace Aow.Game.Commands;

public partial class MoveTokenEvent
{
    public virtual void InitializeMove()
    {
        MoveIndex = Path.Count - 1;
        FindEngine()?.Hooks.BeforeMove?.Invoke(this);
    }
}
