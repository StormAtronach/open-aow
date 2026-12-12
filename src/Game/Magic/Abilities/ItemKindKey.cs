namespace Aow.Game.Magic.Abilities;

/// <summary>
/// The lookup address of a library item template: a library name and a <see cref="LibraryId"/> inside that library.
/// <see cref="Units.ItemLibraryManager.FindItem(ItemKindKey)"/> resolves the name half case-insensitively to a library and then
/// matches the id inside it. Key equality compares the name ordinally, so it is not template identity: two keys that
/// differ only in letter case find one template and compare unequal, and the name stored on a template is not kept equal to
/// the name of the library that holds it. The hash is <see cref="LibraryId"/> only. A string hash changes from run to run.
/// </summary>
public readonly record struct ItemKindKey(string LibraryName, int LibraryId)
{
    /// <summary>The library id. Equal keys share it, so the hash contract holds. Two names with one id can collide.</summary>
    public override int GetHashCode() => LibraryId;
}
