namespace Aow.Game.World.Map;

/// <summary>The hex a map field walk visits a sprite on: the field and the sprite's hex number there.</summary>
public readonly record struct MapFieldVisit(MapField Field, int HexNumber)
{
    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public bool Equals(MapFieldVisit other)
        => throw new NotSupportedException("MapFieldVisit does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("MapFieldVisit does not support identity hashing on the game thread (issue 417).");
}

public partial class MapField
{
    /// <summary>
    /// Asks the sprites on the field that are a <typeparamref name="TSource"/>, from the last
    /// index of the sprite list down, and returns the first answer that is not null. This
    /// visiting order is intended behavior, not an accident of the loop: where two sprites
    /// answer, the first in this order wins. Conversion rule for queries of the original field
    /// message dispatch (HSEngine.pas:2279): a receiver returns null exactly where the original
    /// left the result equal to the sender's preset (such as -1 or 0), and returns a non-null
    /// value only where the result changed. The walk reads the count once and skips the indexes
    /// a receiver removed, as the original dispatch does.
    /// </summary>
    public TResult? Ask<TSource, TResult>(Func<TSource, MapFieldVisit, TResult?> ask)
        where TSource : class
        where TResult : struct
    {
        ArgumentNullException.ThrowIfNull(ask);
        for (int i = StoredCount; i != 0;)
        {
            i--;
            if (i < Count && _hexSpriteList[i] is TSource source
                && ask(source, new MapFieldVisit(Field: this, HexNumber: _directions[i])) is { } answer)
            {
                return answer;
            }
        }

        return null;
    }

    /// <summary>
    /// Asks the sprites on the field that are a <typeparamref name="TSource"/>, from the last
    /// index of the sprite list down, and returns the first reference answer that is not null.
    /// This visiting order is intended behavior, not an accident of the loop: where two sprites
    /// answer, the first in this order wins. Conversion rule for queries of the original field
    /// message dispatch (HSEngine.pas:2279): a receiver returns null exactly where the original
    /// left the result equal to the sender's preset, and returns a non-null reference only where
    /// the result changed. The walk reads the count once and skips the indexes a receiver
    /// removed, as the original dispatch does.
    /// </summary>
    public TResult? AskReference<TSource, TResult>(Func<TSource, MapFieldVisit, TResult?> ask)
        where TSource : class
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(ask);
        for (int i = StoredCount; i != 0;)
        {
            i--;
            if (i < Count && _hexSpriteList[i] is TSource source
                && ask(source, new MapFieldVisit(Field: this, HexNumber: _directions[i])) is { } answer)
            {
                return answer;
            }
        }

        return null;
    }

    /// <summary>
    /// Calls every sprite on the field that is a <typeparamref name="TSource"/>, from the last
    /// index of the sprite list down. This visiting order is intended behavior, not an accident
    /// of the loop: where two receivers write the same slot without stopping the walk, the last
    /// in this order (the lowest sprite) decides. For combining queries (sums, boolean "any", or
    /// last non-null), prefer <see cref="Fold{TSource, TAccumulate}"/> with a static lambda and
    /// no captured state. The walk reads the count once and skips the indexes a receiver removed,
    /// as the original field message dispatch (HSEngine.pas:2279) does.
    /// </summary>
    public void Visit<TSource>(Action<TSource, MapFieldVisit> visit)
        where TSource : class
    {
        ArgumentNullException.ThrowIfNull(visit);
        for (int i = StoredCount; i != 0;)
        {
            i--;
            if (i < Count && _hexSpriteList[i] is TSource source)
            {
                visit(source, new MapFieldVisit(Field: this, HexNumber: _directions[i]));
            }
        }
    }

    /// <summary>
    /// Combines the answers of every sprite on the field that is a <typeparamref name="TSource"/>,
    /// from the last index of the sprite list down, starting from <paramref name="seed"/>. This
    /// visiting order is intended behavior, not an accident of the loop. A sender uses this with
    /// a static lambda and no captured state for sums, boolean "any" folds (such as concealment,
    /// magic shield and road connection) and last-write-wins queries where a receiver that does
    /// not write returns null and leaves the running value unchanged so the last non-null answer
    /// in walk order decides. The walk reads the count once and skips the indexes a receiver
    /// removed, as the original field message dispatch (HSEngine.pas:2279) does.
    /// </summary>
    public TAccumulate Fold<TSource, TAccumulate>(TAccumulate seed, Func<TAccumulate, TSource, MapFieldVisit, TAccumulate> fold)
        where TSource : class
    {
        ArgumentNullException.ThrowIfNull(fold);
        TAccumulate accumulator = seed;
        for (int i = StoredCount; i != 0;)
        {
            i--;
            if (i < Count && _hexSpriteList[i] is TSource source)
            {
                accumulator = fold(accumulator, source, new MapFieldVisit(Field: this, HexNumber: _directions[i]));
            }
        }

        return accumulator;
    }
}
