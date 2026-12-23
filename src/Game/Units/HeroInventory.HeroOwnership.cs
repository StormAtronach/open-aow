
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

public sealed partial class HeroInventory
{
    // The hero constructor sets it in the initializer. Only the base constructor runs before that.
    internal Hero Hero { get; init; } = null!;

    // Hero is null while the base constructor runs.
    public override GameEngine GetEngine() => Hero is not null ? Hero.GetEngine() : base.GetEngine();
    public MapCoordinate GetLocation() => Hero.GetLocation();
}
