using Aow.Game.Draw;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// An army on the map holds one to eight units. The selection masks reach eight units
/// (Combat.pas:582, read at Army.PAS:1213), and an army whose last unit leaves is freed.
/// </summary>
public sealed class ArmySizeRule : InvariantRule
{
    /// <summary>The most units an army holds.</summary>
    public const int MaximumCount = 8;

    public override string Name => "army-size";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        foreach ((MapField field, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (sprite.Army is not Army army)
            {
                continue;
            }

            if (army.IsDisposed)
            {
                yield return Violation(world, key: $"disposed:{ArmyKeyPart(army, field: field)}", subject: Describe(army), message: "is disposed while still on the map");
            }
            else if (army.Count is 0 or > MaximumCount)
            {
                yield return Violation(world, key: $"count:{ArmyKeyPart(army, field: field)}", subject: Describe(army), message: $"holds {army.Count} units");
            }
        }
    }
}
