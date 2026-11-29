using Aow.Game.Magic.Abilities;
namespace Aow.Game.Units;

/// <summary>The item reported by ItemControl.ItemChanged (issue 326).</summary>
public sealed class ItemEventArgs(Item item) : EventArgs
{
    public Item Item { get; } = item;
}
