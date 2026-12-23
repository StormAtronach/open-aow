namespace Aow.Rtl;

/// <summary>
/// An object that carries the stand-in for its Delphi address (issue 417). The original read an
/// object's address as a number: an animation phase, a texture variant, <c>Integer(Obj)</c>. The
/// port gives each such object a number from <see cref="ObjectAddress"/> instead, so the value
/// depends on the order in which the game first reads addresses on the thread since the engine
/// was created, and on no identity hash.
/// </summary>
public interface IAddressed
{
    /// <summary>The stand-in for the object's address: non-negative, fixed for the object's life.</summary>
    int Address { get; }
}

/// <summary>
/// The address stand-in (issue 417). An object that takes one draws the next number of a
/// sequence of the calling thread (an engine object when the game first reads its address), and
/// a new game engine restarts the sequence, so the same run gives the same numbers in a fresh
/// process and in a process that ran it before. The readers that count are drawing (animation
/// phases, texture variants, water and shimmer phases), the move sound and Integer(Obj) reads,
/// and any other first read, a diagnostic one included. Under port rules no game rule reads a
/// stand-in: sounds pick their samples from a generator of their own (deviations.md section 10). The
/// number is spread over the positive integers as heap addresses were, because the readers take
/// bit fields of it. No identity hash, thread id or hash order enters it.
/// </summary>
public static class ObjectAddress
{
    [ThreadStatic]
    private static int t_count;

    /// <summary>The next address of the calling thread's sequence.</summary>
    public static int Next() => Spread(++t_count);

    /// <summary>Starts the calling thread's sequence again, as a new game engine does.</summary>
    public static void Restart() => t_count = 0;

    /// <summary>The address of an object: 0 for null, the stand-in of an addressed object.</summary>
    public static int Of(IAddressed? instance) => instance?.Address ?? 0;

    // A multiplicative spread: the odd factor maps the sequence one to one onto 32 bits, and the
    // mask keeps the value non-negative for the modulo readers.
    private static int Spread(int sequence) => unchecked((int)((uint)sequence * 0x9E37_79B1u)) & int.MaxValue;
}
