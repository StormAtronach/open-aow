namespace Aow.Game.Magic.Abilities;

/// <summary>
/// The kind of a library item template. Equality is the library name, compared ordinally, and <see cref="LibraryId"/>.
/// The hash is <see cref="LibraryId"/> only. A string hash changes from run to run.
/// </summary>
public readonly record struct ItemKindKey(string LibraryName, int LibraryId)
{
    /// <summary>The library id. Equal keys share it, so the hash contract holds. Two names with one id can collide.</summary>
    public override int GetHashCode() => LibraryId;
}
