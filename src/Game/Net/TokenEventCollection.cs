using System.Collections;
using Aow.Game.Commands;

namespace Aow.Game.Net;

/// <summary>
/// The token events of a token event reference list, in the list's child slots and their stored
/// order. The list holds references and does not dispose the events. This collection reads them
/// typed. A default value has no list and throws on use, as a missing list does.
/// </summary>
public readonly struct TokenEventCollection : IReadOnlyList<TokenEvent>
{
    internal TokenEventCollection(TokenEventReferenceList list) => Holder = list;

    /// <summary>The list that holds the events.</summary>
    public TokenEventReferenceList Holder { get; }

    public int Count => Holder.GetCount();

    // The event in slot index, read as the original reads the list, without a range check. The
    // list admits only token events.
    public TokenEvent this[int index] => Holder.GetChild<TokenEvent>(index);

    public IEnumerator<TokenEvent> GetEnumerator()
    {
        for (int index = 0; index < Count; index++)
        {
            yield return this[index];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
    public override bool Equals(object? obj)
        => throw new NotSupportedException("TokenEventCollection does not support value equality or identity hashing (issue 417).");

    public override int GetHashCode()
        => throw new NotSupportedException("TokenEventCollection does not support identity hashing on the game thread (issue 417).");
}
