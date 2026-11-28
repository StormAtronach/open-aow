using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Invariants.Rules;

/// <summary>
/// A field holds each of its sprites once, within its sprite array bounds, and no empty slot below
/// its count. HSEngine.pas:2087 raises on a second add of a sprite and swallows the exception, so
/// the add goes on.
/// </summary>
public sealed class FieldSpriteListRule : InvariantRule
{
    public override string Name => "field-sprite-list";

    public override IEnumerable<InvariantViolation> Check(InvariantWorld world)
    {
        foreach (MapField field in world.Fields)
        {
            int count = field.Count;
            int length = field.HexSpriteList.Length;
            if (count < 0 || count > length)
            {
                yield return Violation(world, key: $"bounds:f{field.HexX},{field.HexY},{field.HexLevel}", subject: field, message: $"has sprite count {count} outside its sprite array length {length}");
            }

            int limit = Math.Clamp(count, min: 0, max: length);
            if (limit < 2 && (limit == 0 || field.HexSpriteList[0] is not null))
            {
                continue;
            }

            for (int i = 0; i < limit; i++)
            {
                if (field.HexSpriteList[i] is not HexSprite sprite)
                {
                    yield return Violation(world, key: $"null:f{field.HexX},{field.HexY},{field.HexLevel}:i{i}", subject: field, message: $"holds no sprite in slot {i} of {count}");
                    continue;
                }

                for (int j = 0; j < i; j++)
                {
                    if (ReferenceEquals(field.HexSpriteList[j], sprite))
                    {
                        yield return Violation(world, key: $"dup:f{field.HexX},{field.HexY},{field.HexLevel}:i{i}", subject: field, message: $"holds {sprite} twice");
                        break;
                    }
                }
            }
        }
    }
}
