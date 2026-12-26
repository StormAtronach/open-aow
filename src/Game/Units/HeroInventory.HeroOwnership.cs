
using System.Diagnostics.CodeAnalysis;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Map;

namespace Aow.Game.Units;

public sealed partial class HeroInventory
{
    // The hero constructor sets it in the initializer. Null while the base constructor runs, for which a
    // reader asks HeroOrNull.
    [AllowNull]
    internal Hero Hero { get; init; }

    private Hero? HeroOrNull => Hero;

    public override GameEngine GetEngine() => HeroOrNull is not null ? Hero.GetEngine() : base.GetEngine();
    public MapCoordinate GetLocation() => Hero.GetLocation();
}
