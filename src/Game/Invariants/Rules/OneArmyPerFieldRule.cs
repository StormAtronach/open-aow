using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Invariants.Rules;

/// <summary>A field owns at most one army sprite. An army that moves onto a field joins the army there or fights it.</summary>
public sealed class OneArmyPerFieldRule : InvariantRule
{
    public override string Name => "one-army-per-field";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        MapField? previous = null;
        ArmyHexSprite? first = null;
        foreach ((MapField field, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (ReferenceEquals(field, previous))
            {
                string currentName = sprite.Army is { } current ? Describe(current) : "no army";
                string firstName = first?.Army is { } existing ? Describe(existing) : "no army";
                yield return Violation(world, key: $"f{field.HexX},{field.HexY},{field.HexLevel}", subject: field, message: $"owns a second army sprite of {currentName} beside {firstName}");
            }
            else
            {
                previous = field;
                first = sprite;
            }
        }
    }
}
