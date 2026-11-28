using Aow.Game.Draw;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// An owned army sprite on a field carries an army whose location is that field (Army.PAS:2690),
/// and any draw-overlap army sprite entry on a neighbouring field (HXSPRITE.PAS Connect) points
/// back to a real owning field that holds it at a different location.
/// </summary>
public sealed class ArmyLocationRule : InvariantRule
{
    public override string Name => "army-location";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        foreach ((MapField field, ArmyHexSprite sprite) in world.ArmySprites)
        {
            if (sprite.Army is not Army army)
            {
                yield return Violation(world, key: $"no-army:f{field.HexX},{field.HexY},{field.HexLevel}", subject: field, message: "owns an army sprite without an army");
            }
            else if (army.Location != field.Location)
            {
                yield return Violation(world, key: $"mismatch:{ArmyKeyPart(army, field: field)}", subject: Describe(army), message: $"stands on the field at {Describe(field.Location)} and has the location {Describe(army.Location)}");
            }
        }

        foreach ((MapField field, ArmyHexSprite sprite) in world.UnownedArmySprites)
        {
            string fieldKey = $"f{field.HexX},{field.HexY},{field.HexLevel}";
            if (sprite.Owner is not MapField ownerField)
            {
                object subject = sprite.Army is Army ownedArmy ? Describe(ownedArmy) : field;
                yield return Violation(world, key: $"no-owner:{fieldKey}", subject: subject, message: $"stands in the sprite list of {Describe(field.Location)} and has no owning field");
            }
            else if (!FieldHoldsSprite(ownerField, sprite: sprite))
            {
                object subject = sprite.Army is Army ownedArmy ? Describe(ownedArmy) : field;
                yield return Violation(world, key: $"stale-owner:{fieldKey}", subject: subject, message: $"stands in the sprite list of {Describe(field.Location)} and names owner {Describe(ownerField.Location)}, which does not hold it");
            }
            else if (sprite.Army is Army army && army.Location == field.Location)
            {
                yield return Violation(world, key: $"wrong-owner:{ArmyKeyPart(army, field: field)}", subject: Describe(army), message: $"stands in the sprite list of {Describe(field.Location)} at its army's location and has the owner {Describe(ownerField.Location)}");
            }
        }
    }

    private static bool FieldHoldsSprite(MapField field, ArmyHexSprite sprite)
    {
        int limit = Math.Clamp(field.Count, min: 0, max: field.HexSpriteList.Length);
        for (int i = 0; i < limit; i++)
        {
            if (ReferenceEquals(field.HexSpriteList[i], sprite))
            {
                return true;
            }
        }

        return false;
    }
}
