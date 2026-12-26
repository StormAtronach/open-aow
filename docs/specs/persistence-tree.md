# Persistence

The persistence layer is the tree in `src/Formats/Tree`, namespace `Aow.Formats.Tree`. One `Persist` method per class stores and loads through `IPersister`. `DocumentBackend` reads and writes an own document. `OriginalBackend` reads and writes an original image. Formats does not reference Units. An engine object takes part through `IPersistable`. Units supplies the factory and the child collection.

Own loads and saves of the in-scope profiles use the document backend (section 12). Import, export and the packet adapter use the original backend (sections 12, 15 and 16). The game set files, the system hero and item libraries and the e-mail game index stay original files (section 13). Port-only state lives in the own document (section 17). The public surface of the tree is the interface in section 18.

The own document is version 15. A document of any other version is refused. There is no migration from an older own document.

Steps 1 to 4 of the exit (`own-formats.md` 6.3) are done. Step 5 is done for port-only state, one extended array, validation through the document backend, and the inventory of section 18. The migration chain is dropped. Own formats are not stable yet, so there is no chain to keep. There is no pinned schema and no `versions.json` history for a migration.

## 1. The serializer

One method per class serves both directions, the same shape as `ReadWrite`. The field hook is
`PersistFields`. `IPersistable.Persist` on `EngineObject` (Delphi `TEObject`) is explicit. It refuses a class the tree
cannot store, then calls `MainPersist`. On load, `MainPersist` calls `Clear` and then
`PersistFields`. `CustomNode.MainPersist` (Delphi `TECustomNode`) does that and then calls
`PersistChildren`, the tree form of `ReadWriteChildren`, which persists `Children`.
`ReferenceNode.PersistChildren` (Delphi `TEReferenceNode`) persists them through `ReferenceChildren`: a
child with no owner or with the list as owner is stored, which is the set the stream write stores after
it makes the list the owner of each child without one. The tree write leaves every owner as it is. The
load attaches and places each child as a node's children are placed, so the list takes its reference
through `AddChild`, and then releases the reference each loaded child took when it was created, as
`ReadWriteChildren` does.
`ObservableNode.MainPersist` (Delphi `TEChangeNotifyNode`) calls `BeginUpdate` before that load and `EndUpdate` after it,
the same bracket as `MainReadWrite`. `UnitList.MainPersist` (Delphi `TUnitList`) then calls `Release` on every child,
the same loop as `MainReadWrite`. `Army.MainPersist` does the same, because an army no longer derives from `UnitList`
(issue 158 part 4) and keeps the unit list's part itself. Its children are its troops, written through
`NodeChildren` with the same slots, class ids and stored-child test. `AIGroup.MainPersist` does the same release,
because an AI group no longer derives from `UnitUserList` (issue 158 part 7) and keeps the unit list's part itself.
Its children are its troops, written through `NodeChildren` with the same slots, class ids and stored-child test
(a child the group owns). A group holds its troops as references, so a troop whose owner is its army is not stored
on the group. `UnitUserList.MainPersist` does the same release, because a unit user list no longer derives from `UnitList` (issue 158 part 8) and keeps the unit list's part itself. Its children are its troops, written through `NodeChildren` with the same slots, class ids and stored-child test. A list holds its troops as references and does not set their owner, so a troop whose owner is its army is not stored on the list. `AIGroupManager` no longer derives from `AIGroupList`. It stores the groups it owns as node children of an `OwningNode`, with the same slots, class ids and stored-child test, because `AIGroupList` did not override the child write. `HeroInventory.MainPersist`,
`HeroItems.MainPersist` and `ItemLibrary.MainPersist` do the same release, because a hero's inventory,
the items a hero wears and an item library no longer derive from `ItemList` (issue 158 part 5) and keep
the item list's part themselves. Their children are their items, written through `NodeChildren` with the
same slots, class ids and stored-child test. `HeroLibrary` (Delphi `THeroLibrary`) no longer derives from
`HeroList` (issue 158 part 6). Its heroes stay its node children, written through `ReferenceChildren` with
the same slots, class ids and stored-child test, because it derives from `ReferenceNode` and keeps that
write. The game's loads and saves of the
in-scope profiles (section 12) and its copies, assignments, comparisons and original object files
(section 13) go through the tree, and so do the packets (sections 15 and 16).

Nothing is refused. `TreePersistenceRefusal` returns null, and `PersistRefusalTests` pins every
product engine class as persisting through the tree. `Enchantment` (Delphi `TEnchantment`),
`ObservableNode`, `UnitList`, `ArmyView` (Delphi `TArmyView`) and, since PE-3-b, `Unit`
(Delphi `TUnit`) persist with the classes around them, so an army that owns a unit persists on the tree.

```csharp
public interface IPersistable
{
    void Persist(IPersister persister);
}

public interface IPersistableFactory
{
    string ClassName(IPersistable objectValue);
    IPersistable Create(string className);
    void Release(IPersistable objectValue) { }
}

public interface IPersister
{
    bool Loading { get; }
    bool Preview { get; }
    IPersistableFactory Factory { get; }
    bool Has(string name);
    int Int32(string name, int value, int fallback = 0);
    byte Byte(string name, byte value, byte fallback = 0);
    sbyte SByte(string name, sbyte value, sbyte fallback = 0);
    ushort UInt16(string name, ushort value, ushort fallback = 0);
    short Int16(string name, short value, short fallback = 0);
    uint UInt32(string name, uint value, uint fallback = 0);
    TEnum Enum<TEnum>(string name, TEnum value, TEnum fallback = default) where TEnum : struct, Enum;
    Set<E> Set<E>(string name, Set<E> value) where E : unmanaged, Enum;
    bool Boolean(string name, bool value);
    string String(string name, string value);
    void Lines(string name, IList<string> lines);
    void LinesWithObjects(string name, IList<string> lines, IList<int> objects);
    void Bytes(string name, Span<byte> data);
    int RawInt32(string name, int value);
    byte RawByte(string name, byte value);
    sbyte RawSByte(string name, sbyte value);
    bool RawBool(string name, bool value);
    void BitArray(string name, int count, Span<byte> bits);
    BitListImage? BitList(string name, BitListImage value);
    float Single(string name, float value);
    byte[]? Blob(string name, byte[] data);
    void SBytePairs(string name, IList<(sbyte First, sbyte Second)> pairs);
    void ImageSequences(string name, IList<IReadOnlyList<SequenceLayer>?> entries);
    void Object(string name, IPersistable objectValue);
    IPersistable? Created(string name, IPersistable? objectValue);
    T? Created<T>(string name, T? objectValue) where T : class, IPersistable;
    IPersistable? CreatedSlot(string name, int slot, IPersistable? objectValue);
    T? CreatedSlot<T>(string name, int slot, T? objectValue) where T : class, IPersistable;
    void ObjectSlot(string name, int slot, IPersistable objectValue);
    void Skip(string name);
    int Int32List(string name, IList<int> items, int defaultValue);
    byte ByteList(string name, IList<byte> items, byte defaultValue);
    void Children(string name, IChildCollection children);
    void Grid(string name, int width, int height, IReadOnlyList<IPersistable> fields, Action<int>? visited = null);
    void CreatedSequence(string name, IChildCollection items);
    NestedDocumentNode? NestedDocument(string name, string profile, NestedDocumentNode? document);
    int Reference(string name, string domain, int key, int fallback = 0);
    void Record(string name, Action<IPersister> body);
    void List<T>(string name, IList<T> items, ItemTransfer<T> transfer);
}
```

A value member takes the value to save and returns the value to keep: the loaded value on load,
the same value on save. The caller assigns the result, so a property works where a field had to
be passed by `ref`: `Gold = persister.Int32("Gold", Gold)`. The assignment also runs on save, with
the value the property already holds, so a setter with side effects runs them on save as well. A
value call therefore targets a field or an auto-property. The `PersistFields` generator writes a
value call only for a field, a local or an array element passed by `ref`, so no setter runs. The
members that move many values in place keep their shape: `Bytes` and `BitArray` take spans,
`Lines`, `LinesWithObjects`, `List` and `Children` take collections, and `Object` and `Record`
run against an object or a body. `PersistSupport.Record`, `PersistSupport.UnsignedByte` and
`RecordValues.Transfer` follow the same style.

The storage streams of the original image (`StorageStream`, `StorageReader` and `StorageWriter`,
Delphi `TEStorageStream`, `TEReadStorageStream` and `TEWriteStorageStream`) name their members
by the same CLR types: `Int32`, `Byte`, `SByte`, `UInt16`, `Boolean`, `String`, `Lines`,
`LinesWithObjects`, `Bytes` (Delphi `rwData`), `Object` (`rwEObject`), `Created`
(`rwCreateEObject`), `Children` (`rwChildren`), `SizedObject` (`rwEObjectStream`), `Payload`
(`rwStreamProc`) and `OpenProperty` (`OpenPropertyStream`). A Delphi `Ex` method is the same name
with a `fallback` argument. A `ReadWrite` call and the `PersistFields` call of the same member
differ only in the member name argument.

`Preview` is true on a preview load or save (Delphi `smPreview`, set by the partial storage reader
and writer). `TreeReader.Read` and `TreeWriter.Write` take `preview`, and every nested object and
record of that call sees the same flag. `CustomAbilityList.PersistFields` skips its cleanup of
missing abilities on a preview, and `ItemControl.PersistFields` moves no item on a preview and leaves
a stored `Items` member unread, as their `ReadWrite` does. On a map in preview mode
`MapContainer.MainPersist` (Delphi `TMapContainer`) persists the container's own members only and
skips its stored levels, as `MainReadWrite` runs `ReadWrite` only.

A Roslyn rewrite tool generates `PersistFields` from `ReadWrite`, `MainPersist` from `MainReadWrite` and `PersistChildren` from
`ReadWriteChildren`. Each storage call becomes the persister call of the same CLR name, named by the
schema's member name for the class and the id, in value style. A mode test of `Read` becomes
`Loading`, of `Write` its negation, of `Preview` the preview flag, and the text, translate, compare
and setup-compare tests become false, after which constant branches fold away. `TransferSet` becomes
`Set` and `TransferRecord` becomes `PersistSupport.Record` with the same image and value types
(issue #192, LY-7, which generated `Animation` and `DamageCombatAction`). A call it cannot map
is a refusal, and the class keeps no generated code. A run with `--regenerate` replaces a tree method
that is the generated code apart from its member names, so the generated methods follow a rename of
the schema's member names.

`Has` reports presence on load and does not consume the member. On save it is false. A second
call of the same name on save is an error (`Codes.Duplicate`) with the path. After `Persist`
returns, a member the serializer did not consume is an error (`Codes.Required`) with the path.
`Skip` consumes a member on load without reading it, the way `ReadWrite` leaves a stored property
unread, and does nothing on save or for a member already read.

`Int32List` and `ByteList` move a list with a stored default (Delphi `TIntegerList` and
`TByteList`, stored by `rwStreamProc` with `LoadFromStream` and `SaveToStream`). They take the
items as a collection and the default as a value, and return the default to keep. The default is
state, not a fallback: a read past the end of the list returns it, and shipped campaigns store
different defaults for the same member. On save the member is always stored, an empty list
included. On load a present member replaces the items and returns the stored default. An absent
member leaves the items as they are and returns the caller's default, because
`TEReadStorageStream.rwStreamProc` does not call the load when the id is absent.

`CreatedSlot` moves one created object of a keyed dynamic member. The stored id is the slot plus
the schema's `slotBase`, so the slot is the object's identity: the ability id for
`AbilityOwner.AbilityData` (ids from 50) and the item's position for `ItemControl.Items` (ids
from 10). On save the calls of one member add their slots in call order, a null object is the
stored null, and a slot stored twice is `Codes.Slot` and a negative slot `Codes.Range`, with the
path. On load the call returns the object at that slot, created through the factory with the
rules of `Created`, or null when the slot is absent or holds the stored null. The first call takes
the member. A slot the load does not ask for stays unread, and a slot asked for twice is created
twice, as `ReadWrite` does with the same ids. `AbilityOwner.PersistFields` mirrors `ReadWrite`: on
load it reads `AbilityDataIds` and then one slot per stored id, in that order, so an original whose two
members disagree loads the same on both paths, and it skips both members when the ability bits
(property 3) are absent. `ItemControl.PersistFields` reads slots 0 and on until the first absent
or null slot and writes the items that have no owner at slots 0 and on.

`Grid` moves the fields of a map level (Delphi `TMapLevel` property 6, one `rwEObjectStream` per
field): `height` rows of `width` fixed objects in row order. Each field persists in place, as
`Object` persists a fixed object, and a failure follows the `Object` rule: a handler that
continues leaves the field as it is and the load goes on. The member is always stored on save, an
empty grid included, because `OpenPropertyStream` always adds the entry. On load an absent member
leaves the fields, because `ReadWrite` reads them only when the property exists, and a stored grid
of another width or height is `Codes.Dimensions`. The caller sizes the field list before the call,
and a list whose count is not the width times the height is `Codes.Dimensions`.
`MapLevel.PersistFields` creates the fields from the loaded width and height when the width is not
0, as `ReadWrite` does. `visited` runs after each field on save and on load, so the level reports
its progress per tenth of its fields where `ReadWrite` reports it.

`CreatedSequence` moves the created objects of a dynamic member without slots (Delphi `TMapField`
sprites, ids 50 and on). It takes the `IChildCollection` that `Children` takes. On save each item
the collection stores (this node as owner, `Stored`, not `Shared`) is written in index order, and
the member is absent when no item is stored. On load each stored object is created, attached,
persisted and placed in stored order. That is what `rwCreateEObject` does with an owner: it sets
the owner without notice, loads the object, and then sets the owner, so a sprite enters the sorted
list of its field after its own members are loaded. A stored null creates nothing. A failure
follows the `Created` rule. The stored id carries no identity, so an item has no slot.

`NestedDocument` moves a whole file held as a tree (Delphi `TAoWCampaign` ids 5 and 6, the campaign
map, an HSM file as `SaveHSMtoStream` writes it). Null is omitted, because a size of 0 and no bytes
store no entry. On load an absent member returns null. The node keeps the profile name, and the
load refuses another profile. The original backend reads the bytes of the file into the tree and
writes them from it. The document backend writes the tree as a nested document.

`MapLevel.PersistFields` takes the engine of the load from the factory (`PersistSupport.Engine`),
where `ReadWrite` reads `Stream.Engine`. A factory that names its engine implements
`IEnginePersistableFactory` (section 7).

`IChildCollection` is the stored children of one node: count, the child at an index, whether
that child is stored, its slot, whether the node keeps indexes, `Attach` before the child's
`Persist`, and `Place` after it. The engine implementation is `NodeChildren` in
`src/Engine/PersistSupport.cs`. A stored child has this node as owner, has `Stored`, and does
not have `Shared`. The slot is the child's index. `Place` clears the owner set by `Attach`
and then calls `SetArrayOwner` when the node keeps indexes, otherwise `SetOwner`.

`IItemSlot` transfers one list item: `Int32`, `Byte`, `SByte`, `UInt16`, `Int16`, `UInt32`,
`Boolean`, `String`, `Record`, and `Object`. The call stores exactly one value and takes no
fallback. A value call returns the item to keep, as the members of `IPersister` do.
`ItemTransfer<T>` is the delegate `List` takes. It receives the item and returns the item to
keep, so a transfer is a lambda such as `static (IItemSlot slot, int item) => slot.Int32(item)`.

`BitList` moves a bit list (Delphi `TBitList`, stored by `rwStreamProc`) as its image: the
default byte, the count and the bit bytes, bits past the count kept. It is always stored. On load
a present member returns the stored image and an absent one returns null, so the caller leaves
its list. A load takes the stored bits only. With the emulation switch off, the count stays the
stored count. `SetCapacity` and `Put` still raise the count on a growth in play. With the switch
on, the load raises the count to the capacity, a multiple of 32, because `TBitList.SetCapacity`
puts the default into each new bit through `Put` and `Put` past the count raises the count
(`Engine.pas` 4743 to 4789). The bits past the stored ones keep the default on the game's load,
and a save after that load stores the stored count. A save after an emulated load stores the
raised count. A first `Put` on an empty list leaves a short count (the index plus one), and the
original game writes it, so a short count is in original files and in the port's saves. The
schema has three bit lists: `Sign.TextSeen` (property 8), `PlayerStructure.VictoryLocations`
(property 6) and `Player.AIValidAttackPlayers` (property 53).

The original's `LoadFromStream` reads the bit bytes of the raised count, `(FCount + 7) shr 3`,
so a short list takes up to 3 bytes the stream holds after it, inside the owner or outside it,
fewer at the end of the stream, as bits. That is a bug of the original, and the port fixes it
(issue 396, decision of 2026-11-26, `deviations.md`). The stream position after that read does
not matter, because the storage reader seeks to the offset of each member before it reads it
(`rwStreamProc`). A load that emulates the original's bugs reproduces the read for the hosts
that compare the port with the original. The switch is `EmulateOriginalBugs` of the load's
factory (`IEnginePersistableFactory`), which `EnginePersistableFactory` takes from the host's
`GateSwitches.EmulateOriginalBugs` (`AOW_EMULATE_ORIGINAL_BUGS=1` at host entry) unless its
creator sets it. It is off on the game's own loads. `PersistSupport.EmulatesOriginalBugs` reads
it.

The original backend's bit list codec always puts the bytes the image stores after the stored
bits on the node (`BitListNode.ReadPast`), a read-only copy of up to 3 bytes, and
`IPersister.BitList` returns them in the image (`BitListImage.ReadPast`). `PersistSupport.BitList`
hands them to `BitList.LoadImage`, and raises the count, only under the switch. The flag on
`LoadImage` defaults to the raise, so a direct caller that omits it keeps the old count.
`ReadPast` is load state: no backend
writes it, and neither `BitListNode.ValueEquals` nor `BitListImage` equality compares it
(`BitListImage` equality compares the default, the count and the content of the bit bytes). The
image is the original file's payload as G1 rebuilds it, the payload of the map in an original
campaign, a network map, a packet or a written object. The map in an own campaign comes from the
document, so it has no such bytes. For an original file the game loads the rebuilt
image, so an emulated read takes the rebuilt image's bytes. A G1 match that is exact gives the
file's bytes. A match outside marks or as a document (a reordered or non-canonical table, a
skipped property, a gap) rebuilds the members after the list in canonical form, and the read
then takes the canonical bytes where the file holds others. Every original of the corpus and the
oracle inputs that holds a short bit list matches G1 byte for byte. The `Sign.TextSeen` of the
Northern Trade Route sign in the user's `cmp12` save and in the `campaign_transfer` oracle start
(count 2, bit 1) is the last sprite of its map field, so the bytes after it are the field's
`FieldFlags` (`03 00`) and the first byte of the next field's image (`1F`). An emulated load sets
bits 8, 9 and 24 to 28, as the original does, and the game's load sets bit 1 only.

A load from a document has no image. Under the switch `PersistSupport.BitListOverRead` rebuilds
the bytes inside the owner: the original backend writes the data of the owner's members that
follow the list (`OriginalBackend.WriteData`, the data of an object image without its table), and
its first bytes become the bits past the stored ones. It does nothing without the switch or when
the image supplied the bytes. `Player.AIValidAttackPlayers` (stored count 13 in a shipped save,
5 in the play-by-email oracle start, 2 to 6 in the port's own saves) is followed by
`PbemSettings`, `HeroEmerging`, `BaseHeroJoinDay` and `DiplomaticRelations`, so an emulated load
takes the start of the image of the e-mail settings, as the stream load does. `Sign.TextSeen` and
`PlayerStructure.VictoryLocations` read past their owner or into members of subclasses, which a
document load does not rebuild, so those bits stay at the default there even under the switch.
`Single` moves an `rwData` single with its exact bits, stored even when zero. An absent
member returns the caller's value. `Blob` moves a whole payload a callback reads and writes, the
ILB library of a map object resource. It is always stored, empty bytes included, and an absent
member returns null. `SBytePairs` moves a terrain list (Delphi `TTerrainList`) as pairs of signed
bytes, and `ImageSequences` an image sequence list (Delphi `TImageSequenceList`) as one entry per
index, null for an index without a sequence, otherwise the `SequenceLayer` records of its chain.
Both are always stored. A present member replaces the caller's collection and an absent one
leaves it. A `SequenceLayer` holds the library name, the layer, speed and mode bytes, the image
index, the offsets and, for the modes 4 and 5, a `FrameTable` of the stored default and the image
indices. The member refuses an empty chain and a frame table on another mode.

`ObjectSlot` moves one fixed object of a keyed dynamic member (Delphi `TAbilityControl` and
`TSpellControl`, ids from 10). The stored id is the slot plus the schema's `slotBase`. On save the
calls of one member add their slots in call order, and a slot stored twice is `Codes.Slot`. On
load a present slot persists into the object the caller holds, with the `Object` error rule, and
an absent slot leaves it. A slot the load does not ask for stays unread when the serializer skips
the member. `AbilityControl.PersistFields` and `SpellControl.PersistFields` mirror `ReadWrite`:
one slot per registered object, then `Skip`.

From version 4 the four `UnitIndexList` properties are `int-list` and the two legacy
relation lists of `Player` (Delphi `TDiplomaticRelationList`, now a `List<byte>`) `byte-list`, so `Int32List`,
`ByteList` and the `PersistSupport` adapters store them. A unit index list collection is its
flat list on the tree, so `Int32List` stores it too.

## 2. The tree

`TreeWriter.Write` builds an `ObjectNode` with no class name and no slot and calls
`IPersistable.Persist`. `TreeReader.Read` calls `Persist` and then checks that every member was
consumed. The tree knows no schema.

| type | stores |
|---|---|
| `IntegerNode` | width, signed, value |
| `EnumNode` | C# enum type name, width, signed, integer value |
| `SetNode` | element enum type name, width, little-endian mask |
| `BooleanNode` | value |
| `StringNode` | text |
| `LinesNode` | line list, or raw text when the block is not an array of lines |
| `LinesWithValuesNode` | the same text plus one signed 32-bit object value per line |
| `BytesNode` | exact bytes: an `rwData` value, the flood's terrain grid or a whole ILB library |
| `SingleNode` | the exact bits of a single |
| `PairListNode` | pairs of signed bytes in stored order |
| `ImageSequenceListNode` | one entry per index, null or the `SequenceLayer` records of a chain |
| `ObjectNode` | optional class name, optional slot, ordered named members |
| `NullNode` | the stored null of `rwCreateEObject` |
| `ChildListNode` | child object nodes |
| `RecordNode` | ordered named fields, no class and no slot |
| `ListNode` | a variable-length list of values |
| `ReferenceNode` | domain and integer key |
| `BitArrayNode` | count, ascending set-bit indices across all stored bytes |
| `DefaultListNode` | width (4 for signed 32-bit values, 1 for bytes), the stored default, the items |
| `SlotListNode` | the slots of a keyed dynamic member in stored order, each an object node with class name and slot, or the stored null. A slot of a fixed member holds an object node with a slot and no class name |
| `GridNode` | width, height, and the fields row after row, each an object node with no class name and no slot |
| `SequenceNode` | the objects of a dynamic member without slots in stored order, each an object node with a class name and no slot, or the stored null |
| `NestedDocumentNode` | the root object of a whole file, its class, the name of its profile, its compression level, and whether the tree comes from an own document. The last fact is no part of the value |
| `BitListNode` | the default byte, the count, the set bits in ascending order |

`ObjectNode` members stay in call order. The document backend reorders them. `ObjectNode.References(domain)` walks every `ReferenceNode` of that domain and yields the path and the key.

## 3. Presence and fallbacks

Presence follows `persistence.md` 1.4.

| call | omitted on save | absent on load |
|---|---|---|
| `Int32`, `Byte`, `SByte`, `UInt16`, `Int16`, `UInt32`, `Reference` | value equals the fallback | the fallback is assigned |
| `Boolean` | false | false |
| `String` | empty string | empty string |
| `Lines`, `LinesWithObjects`, `List` | empty | the list is cleared |
| `Bytes` | length zero | the caller's span is left as it is |
| `RawInt32`, `RawByte`, `RawSByte` | never, including zero | the caller's value is left as it is |
| `RawBool` | never, including false | the caller's value is left as it is |
| `BitArray` | the byte length is zero | the caller's span is left as it is |
| `Enum` | never, including zero | the fallback |
| `Set` | never, including an empty mask | the caller's value is left as it is |
| `Object` | never | `Persist` runs against an empty object node |
| `Created` | never. Null is stored as JSON null | null |
| `Children` | never. An empty child list is stored | no children are placed |
| `Int32List`, `ByteList` | never. An empty list is stored with its default | the items and the default are left as they are |
| `BitList`, `Blob` | never. An empty list or payload is stored | null, and the caller leaves its object |
| `SBytePairs`, `ImageSequences` | never. An empty list is stored | the caller's collection is left as it is |
| `Single` | never, including zero | the caller's value is left as it is |
| `ObjectSlot` | the member is absent when no slot is stored | the object is left as it is |
| `CreatedSlot` | the member is absent when no slot is stored. A null object is stored as the stored null | the slot reads as null |
| `Grid` | never. An empty grid is stored | the fields are left as they are |
| `CreatedSequence` | the member is absent when no item is stored | nothing is placed |
| `NestedDocument` | null | null |
| `Record` | never. The call always stores the record | the body runs against an empty record |

A named field inside a record follows the same row. A list item does not. Inside a list, false and integer 0 are stored. The caller sizes a `Bytes` span before the call. A length that differs from the stored bytes is `Codes.Range`. A fixed `data` size in the schema, including a single zero byte, is stored. Only length zero is absence.

An explicit false on an `rwBool` member is read as absence. A raw boolean keeps an explicit false, and a raw integer keeps an explicit zero. An explicit integer equal to the fallback of `Int32`, `Byte`, `SByte`, `UInt16`, `Int16` or `UInt32` is applied and then omitted on the next save. The tree follows the engine writer. It does not keep a hand-edited default that the converter leaves in the JSON. Equivalence is against that engine rewrite.

`String` and line text go through code page 1252. A line list whose block is an array of lines (each line ends in CR LF, and no line holds CR, LF or NUL) is a JSON array under `lines` for `rwStringsEx` and a JSON array for `rwStrings`. Any other block is `{ "$text": ... }`, with `objects` beside it for `rwStringsEx`. On load, noncanonical text is split the way `DelphiStringCollection.SetTextStr` (Delphi `TStrings`) splits it (CR, LF, or CR LF, and NUL ends the text). The raw line is not preserved. Both sides of an equivalence check pass through that split.

`Object` on load persists into the object the caller already holds. It does not replace that object. A missing member still runs `Persist` on an empty node, which is what `MainReadWrite` does with an empty property table.

`Created<T>` boxes through the non-generic call and requires the runtime class to be `T` (`Codes.ClassFamily`). A non-null created object needs the factory. Absent means null. JSON null is the stored null. `{ "$class": null }` is refused.

## 4. Identity and references

A created object and a child carry a class name. A child also carries its slot, a non-negative integer, which the document gives in the form of its list (`own-formats.md` 2.3). A fixed object carries neither. A cross reference is an integer key plus a domain name. Version 1 writes the key as a plain integer and records no domain in the document. The tree keeps the domain on `ReferenceNode`. `Reference` on load accepts a `ReferenceNode` whose domain matches, or an `IntegerNode` of signed 32-bit width. PE-1 does not validate keys. The domain the game checks today is `player-slot` (`own-formats.md` 2.7). No pilot uses `Reference`. The test schema proves it.

## 5. Records and lists

`Record` is a group of named fields with no identity and no class. `List` is a variable-length sequence of values, records or objects. Version 1 has neither shape, so the version 1 backend refuses both, before it reports an unknown member. The message is `Version 1 does not store a list.` or `Version 1 does not store a record.`, with the document path. `ChildListNode` is not a `ListNode` and version 1 stores it.

Version 2 stores a list only for a fixed integer array. Any other list, and every record, is refused with the path. The list message is `Version 2 stores a list only for a fixed integer array.` The record message is `Version 2 does not store a record.` A bit array is refused with `Version 2 does not store a bit array.` A generic list is stored when the schema sets `lists` true. The test schema sets that flag. Product code does not name a later version to decide that a list is stored.

Version 3 stores a catalog record, a counted bit array and a raw primitive. A record field that a new serializer reads and an older document omits takes that field's zero value. Document field order is field-offset order. The serializer names no offset and no width. A catalog record is an I/O image: a `[StoredLayout]` struct bound to its record name by `[StoredRecord(name)]` and mapped to the game value by `IRecordImage<TImage, TValue>` (`From` and `ToValue`, without loss). `PersistSupport.Record<TImage, TValue>` maps the game value to the image and moves the image through `RecordValues.Transfer`, which reads the record catalog and refuses a type without `[StoredLayout]`. `ReadWrite` moves the same image bytes through `RtlUnit.TransferRecord<TImage, TValue>(ref value, size, id, stream.Bytes)`, the counterpart of `TransferSet`, and the `PersistFields` generator maps that call to `PersistSupport.Record` with the same two types, after checking that the image's binding is the schema's record and its size the schema's size.

A catalog record is a JSON object of its named fields. Each field uses the shape of its C# type: an integer, an enum name, a set's name array, a nested record, or a fixed array as a list. Integer zero is omitted. An enum and a set are stored, including zero and an empty set. `Rect` (Delphi `TRect`, image `RectImage`) is `{"Left":..,"Top":..,"Right":..,"Bottom":..}`. `PackedDamageTypes` (Delphi `TP3PackedDamageTypes`) is the image of a `Set<DamageType>`, a one-field wrapper of the set with no padding, so the value is that set's name array and not a wrapper object. `SetupPlayerBehavior` (Delphi `TSetupPlayerBehavior`, image `SetupPlayerBehaviorImage`) stores `PlayerType` and `Flags` and declares bytes 1 to 3 with `[StoredPadding(offset: 1, length: 3)]`. Declared padding bytes are ignored on read, written as 0 and never enter the document. `RecordCatalog` refuses a struct whose fields and `[StoredPadding]` spans overlap, leave any byte uncovered or exceed the struct size. `$reserved` is refused as an unknown reserved member.

The ability count and the ability bits are two schema properties. `AbilityCount` is id 2, an `rwInteger`, omitted when 0. `AbilityBits` is id 3, the bits, and its byte length is `(count + 7) >> 3`. A zero count stores no bits. A nonzero length is stored even when every bit is clear, as `[]`. The document is always a JSON array of the set-bit indices in ascending order across every stored byte (0 to `(length * 8) - 1`). Bits past `AbilityCount` inside the last byte are ordinary game state (`TAbilityOwner.AssignAb` can shrink the count and leave them, `CompareAb` compares whole bytes and growing the count reveals them). An index past the stored bytes, a duplicate, and an index out of order are refused, and the duplicate and the unsorted index are reported on the item path. The indices stay integers. Ability identity is content data, and a mod extends it. No C# enum names those indices.

A raw primitive is a plain JSON integer or boolean at the C# width and signedness. `raw` true on `u8`, `i8` or `i32` marks an `rwData` integer, so zero is present. That is the `rwData` rule of `persistence.md` 1.4, not the `rwByte` or `rwInteger` fallback rule. `raw-bool` is an `rwData` bool. 0 and 1 are `false` and `true`. Any other byte is that integer. A C# `bool` stores the raw byte. A load of 0 or 1 writes that byte. A load of any other byte writes that byte back, so a stored 02 writes back as 02.

The parser accepts `list`, `record`, `bit-array`, `raw-bool`, `raw` on an integer, and an optional domain on an `i32`. An explicit-field `record` in a test schema still has no image. A catalog record does.

## 6. Direct document backend

The backend reads and writes the version of `versions.json` only. An older or a newer `$version` is refused with `Codes.Version`. The notes below name the version that introduced each shape. Version 9 keeps those shapes and renames the four Cosmetic Surgery schema classes to the game's Cosmagic Surgery names (issue 363). The hashes named with each version are the schema hashes of that step. `versions.json` holds the current version and the hash of its schema. It holds no migration history. From version 13 the document leaves out a member at its default and names lists, slots and places for a person who edits the file. From version 14 it leaves out the values that repeat the rest of the document, and `ComputedRule` gives them. The tree is the same as before these versions. `src/Formats/Mapping` holds the rules between the two, and `own-formats.md` 2.3 to 2.6 state the form.

```csharp
public static class DocumentBackend
{
    public static JsonObject Write(ObjectNode node, SchemaClass cls, FormatSchema schema, string engine, DocumentNodePath? path = null);
    public static ObjectNode Read(JsonObject document, SchemaClass cls, FormatSchema schema, string engine, DocumentNodePath? path = null);
}
```

`Write` and `Read` use `FormatSchema` for names, order and codecs. There is no engine image and no property table on this path. Member order is schema order. Reserved members keep the order in `own-formats.md` 2.4. `$class` is written for a created object and a child, and refused on a fixed object. `$original` is the last member of an object. It keeps what the document form does not say. Four kinds of it are state that the game reads (`own-formats.md` 2.3). `$slot` and `$absent` are its two reserved members, and `$slot` is refused elsewhere. `$layout` is refused as an unknown reserved member and is never written. Duplicate JSON members are refused.

The backend refuses a class or member the schema does not name, a value whose type does not fit the member's codec, and a list or record the version does not store. On binary image read (`ImageTree.ReadBody`), any property id declared in `skippedIds` on the schema class (`StrategicMap` id 57) is ignored, while every other undeclared id stays refused (`Codes.UnknownProperty`). Since PE-3-c a mapped class is stored on its case mapping: the tree holds the stored members, the write names the case the stored discriminator selects with `$case` and its fields (refusing nonzero values on unused members listed in `refuse` and ignoring other unused members), and the read turns the case back into the stored members with the converter's checks (`CaseCodec`). `$residue` is refused as an unknown reserved member.

A list with a stored default is a JSON array of its items. The default is a fact of the property in the schema (`fill`), and another stored default is in `$original`. The default and each item are integers in the storage range of the width (signed 32-bit, or 0 to 255). The children of a node and a keyed member (`AbilityOwner.AbilityData`, `ItemControl.Items`) are arrays of objects in stored order. The `slots` fact of the list in the schema says how the document gives a slot: by the position, by a member of the item, by a number with a name of its own, by a named place, or not at all for a node with one child. A slot that the form does not give is `$slot` in the `$original` of the item. A stored null is `{"$class": null}` with no other member. A slot outside the range of the list is `Codes.Range`, a slot stated twice is `Codes.Slot`, and a class outside the member's family is `Codes.ClassFamily`, each with the item path. The fields of a map level are the converter's `Fields[y][x]`, one row per line: as many rows as the level's `Height` and as many fields in a row as its `Width`, each an object of the field class the level's class names (`fieldClass`), with no `$class`. A row count or a row length that differs is `Codes.Dimensions`, and a row that is not an array or a field that is not an object is `Codes.Type`, with the path. A write checks the grid against the `Width` and `Height` members of the same tree object. A created sequence (`MapField.HexSpriteList`) is an array of created objects in stored order with `$class`, and a stored null is `{"$class": null}`. A member beside a null `$class` is `Codes.UnknownMember`. The campaign map is the converter's nested document `{"$container", "root"}` of profile `world-hsm`. The backend writes it by importing the stored file through that profile, and reads it by exporting the nested document through that profile and compressing the payload again at the level its container names. Neither path keeps `$layout` or nested-compression bytes. A missing `$container` or `root` is `Codes.MissingMember`, another profile is `Codes.Profile`, and another member is `Codes.UnknownMember` or `Codes.ReservedMember`. A fixed dynamic member is an array of objects in stored order with no `$class`, with the slot errors of a keyed created member. The resource payloads have the shapes of `own-formats.md` 2.3, with ILB header bytes 5 to 7 and 16-bit RLE sprite reserved dwords normalized to 0 from version 8. A collection is written from its flat list as groups and read back flat. The flood's terrain grid takes its width and height from the `Width` and `Height` members of the same object, on write from the tree object and on read from the document object, and a grid of other bytes is `Codes.Dimensions`. `DiplomaticAction` (Delphi `TDiplomaticAction`) and `ProductionItem` (Delphi `TProductionItem`) are the mapped classes, and the pilot census excludes them. A case field the case does not keep is `Codes.UnknownMember`, an unknown case is `Codes.Case`, and a kind that does not write back a case field is `Codes.Mapping`, each with its path. Each error carries the document path (`root`, then `.name` or `[index]`).

Version 1 requires a created or child class to have an id that resolves to that class in the named engine table. A later schema version requires the class to exist and, when a family is set, to inherit that family. It does not require engine enlistment. A fixed root is the class the caller passes and is not looked up that way, so a class with no engine row can still be a fixed root (`MessageEventLog` (Delphi `TMessageEventLog`), `FloodControl` (Delphi `TFloodControl`)).

Each document value rule is `WriteTree` and `ReadTree` on the codec. There is no switch on a kind. The rules with an implementation of their own are:

- `TextCodec.Problem` checks code page 1252 and the string length limit.
- `HexText.IsLowerHex` and `HexText.Decode` check and decode lowercase hex.
- `StringsCodec.Join`, `Lines`, `LineCount`, `TextValue` and `TextOf` own the `rwStrings` block rule.
- `HexText.Encode` formats `rwData`.

Version 2 keeps the version 1 classes and properties. An enum property is `codec` `enum` with `enum` naming the C# type, plus `width` and `signed`. A set property is `codec` `set` with `set` naming the element type and `width`. A fixed integer array is `codec` `int-array` with `width`, `signed` and `count`. `PropertyCodec.Create` accepts widths 1, 2 and 4 for those three codecs and refuses any other width with the schema path. Version 1 and version 2 keep their historical hashes.

Version 3 keeps the version 2 classes and properties and reannotates 39 `data` properties. Five are `codec` `record` with `record` naming the C# struct and `size` the image width. One is `codec` `bit-array` with `count` naming the sibling `AbilityCount`. Twenty-eight are `u8` with `raw` true, one is `i8` with `raw` true, three are `i32` with `raw` true, and one is `raw-bool`. `DiplomaticAction.ActionType` and `FloodControl.OriginalTerrain` stay `data`. `versions.json` current is 3. Its schema hash is `550a5553edce148e835a87eadd81a8063874bbc2167118c4099c3731e4f60df3`. The added contracts are `record-1`, `bit-array-1` and `raw-1`. The mapping contracts stay as they were.

Version 4 keeps the version 3 classes and properties and reannotates the lists. The four unit index lists and the move path change from `stream` to `int-list`, the three unit index list collections to `int-list` with `groups` 8, and the two legacy relation lists to `byte-list` with `enum` `DiplomaticRelation`. The move path names `record` `MapCoordinate`. The three bit lists gain `indices` true. `Leader.Spheres`, `PlayerDiplomaticRelations.Relations` and `Race.DefaultRelations` gain `enum` `MagicSphere`, `DiplomaticRelation` and `Status`. Twenty-seven list properties gain `domain`, an annotation of what their values refer to. `versions.json` current is 4. Its schema hash is `8a00a8f9d948640b5b025b244383f0a3a9812c82cd3eedfaefa6fdfcd776da94`. The added contracts are `list-element-1`, `grouped-list-1` and `bit-list-1`. A list's element is a `ListElement`: `EnumListElement` writes the member name or the integer and reads either, `RecordListElement` writes the 4-byte value as a catalog record and reads it back. `RunListCodec` writes the default and each item through it in the document, on the converter and on the tree, and keeps the stored numbers on the image and in the `DefaultListNode`. `GroupedListCodec` reads the flat run list and writes `{"default", "groups", "count"}` (`own-formats.md` 2.3). `BitListCodec` with `indices` writes `{"default", "count", "bits"}` with each index below the count, and from version 7 checks that bits past the count in the last byte equal the default bit (refusing mismatches on load and writing the default on save). The direct path refuses a grouped list and a bit list. The move path's record `MapCoordinate` stores `X`, `Y`, `MapLevel` and `Tag`. Since issue #191 it is the image `PathStepImage` of a `PathStep`, whose `MoveCost` is `Tag`, and the catalog refuses a record whose fields overlap.

Version 5 keeps the version 4 classes and properties and reannotates the resource payloads. The five image sequence lists change from `stream` to `image-sequences`, the terrain list to `terrain-list` and the ILB library to `ilb`. `FloodControl.OriginalTerrain` changes from `data` to `terrain-grid`, which names its `width` and `height` members, and `AIPlayerControl.DefenseStrengthMultiplier` from `float32` to `single`. The fixed dynamic members keep their declaration and their items gain `$slot` (`FixedObjectCodec.SlotVersion`). `versions.json` current is 5. Its schema hash is `4b7d69b9b5c313a92f8256dab2ca3682edc65ce6749f13e4a3962bd35ab932a9`. The added contracts are `single-1`, `terrain-list-1`, `terrain-grid-1`, `ilb-1`, `image-sequences-1` and `fixed-slot-1`. The codecs are in `src/Formats/Original/ResourceCodecs.cs`: `SingleCodec`, `TerrainListCodec`, `TerrainGridCodec`, `ImageLibraryCodec` and `ImageSequencesCodec`, each with its converter rules and its tree rules over `SingleNode`, `PairListNode`, `BytesNode` and `ImageSequenceListNode`. The JSON reader keeps a number with a fraction or an exponent as a `JsonNumber` with its text, and every codec but the single refuses it as the wrong type. `$ilb` joins the reserved members, after `$bits`.

Formats does not reference Units, so it does not hold a name table. `EnumCatalog.Register` and `EnumCatalog.RegisterReflection` take catalogs. `ClassRegistry`'s module initializer registers the units assembly by reflection, one registration for every enum in that assembly, and the converter's `UnitCatalog.Register` calls the same method. That call does not run the units module initializer. `Program` runs it with `RuntimeHelpers.RunModuleConstructor` before a conversion. A second registration of the same assembly is ignored. Two catalogs that both name one type fail at the lookup. Formats tests register `SampleRank` and `OtherRank` beside that. The tree itself does not use the catalog. `Enum` and `Set` carry `typeof` at the call. The catalog is for the converter and the backends, where no object exists. `EnumCodec` and `SetCodec` keep the catalog entry after the first successful lookup.

`RecordCatalog` is the same seam for explicit-layout structs. `Register` takes a catalog and `RegisterReflection` scans one assembly. `ClassRegistry` registers the units assembly and the runtime assembly that holds `RectImage`. A second registration of the same assembly is ignored. Two catalogs that both name one record fail at the lookup. Formats tests register `SampleBehavior`, `SamplePacked` and `EveryWidth`, each under its stored type name. The scan keeps a struct that carries `[StoredRecord(name)]` and catalogs it under that name, so the stored record name stays fixed while the game type the image maps changes. The move path's record `MapCoordinate` is bound to `PathStepImage`. The struct's layout is explicit and its size positive. Field names are the C# field names, in `FieldOffset` order, and the field type is the C# type. A set stored as an image field plus a property of type `Set<E>` takes the property name. Padding bytes are declared with `[StoredPadding(offset, length)]`, and the catalog refuses overlapping spans or uncovered bytes. `Find` and `Require` resolve a schema record name where no game object exists.

An enum value is the C# member name from `Enum.GetName`, exactly as declared. A value with no member is stored as its integer, so a byte the enum does not declare is not dropped. Strict reading refuses a name the enum does not have, including a name of a different enum. A set is a JSON array of member names in ascending ordinal order, and an unnamed bit is its integer. Duplicate bits and a bit outside the width are refused. A fixed integer array is a JSON array of integers in index order. Trailing zeros stay. The tree and the own format accept a list longer than `count`. Export to the original format refuses it with the path and does not truncate. A shorter list fills the rest with zero on export.

```csharp
public static class OriginalBackend
{
    public static byte[] Write(ObjectNode node, SchemaClass cls, FormatSchema schema, string engine);
    public static ObjectNode Read(byte[] image, SchemaClass cls, FormatSchema schema, string engine);
}
```

`OriginalBackend` writes a tree value straight to the original image and reads that image back. `WriteImage` and `ReadImage` on the codec do the value. `ImageTree` walks the schema property table: ids, order, presence, and the engine class table for a created object and a child. There is no JSON document on this path and no `ReadWrite`. `WriteImage` and `ReadImage` on each leaf the tree stores move bytes and tree nodes, except the bit array. Its write builds the JSON value `Pack` already takes and then writes those bytes. Its read unpacks the bytes into the node. The base refuses a codec that does not override them (`<type> has no image writer.` and `<type> has no image reader.`). A codec with an image refusal still reports that message. Since PE-3-c a mapped class writes and reads its stored members as `ReadWrite` does, with no case on this path. A dynamic member of fixed objects writes one table entry per slot at id slot plus `slotBase`, each the object image with no class id, and reads the entries in data order. A generic list is refused. Since PE-2c-4 a bit list (`BitListNode`: the default byte, the count and the set bits) is stored on both backends with the converter's rules, because a sign, a sprite of a field, holds one. Since PE-2c-5 `BitList` moves it. A grouped list writes and reads the flat run list. A single writes its 4 bytes. A terrain list writes the count and the pairs. The flood's terrain grid writes its bytes, `Width` times `Height` pairs from the same object. An ILB library writes its bytes after the header check. An image sequence list writes the stream of `SaveToStream`, with 0 and 1 for the nil and has-next bytes, and reads any byte other than 0 as true. Map fields write each field as its 32-bit length and its object image, row after row, and read them back with the count the level's `Width` and `Height` give, refusing a length of 0 or less, a field past the end and bytes after the last field. A created sequence writes one entry per item at ids from the member's dynamic minimum (50) in order, each a class id and the object image, and reads the entries in data order whatever their ids. The campaign map writes its size at id 5 and its bytes at id 6, and reads both, refusing one without the other and a size that differs from the bytes. The bytes stay as stored on this path. A list with a stored default writes the canonical runs of `TIntegerList.SaveToStream` and `TByteList.SaveToStream`: the default, the 32-bit count, then each item, where a run of defaults is the default followed by the run length, and a byte run longer than 255 splits into runs of 255 and the rest. The read accepts any run split the stream decodes and refuses a run past the count and bytes after the items. A keyed created member writes one table entry per slot at id slot plus `slotBase`, each a class id and the object image, and reads the entries in data order. An explicit-field test record has no image (`A record has no image.`). A catalog record, a bit array, a raw primitive, an enum, a set, a fixed integer array and the PE-1 value codecs do. The one remaining `data` property, `DiplomaticAction.Kind`, belongs to a mapped class, and since PE-3-d `DiplomaticAction` stores it through `Bytes` on the tree. The direct path writes a canonical property table and does not keep `$layout`. Class id 0 is null. A stored child is never nil. Bytes after a nil object are corrupt. The serializers name members only. They do not mention an id or a width.

Import and export go through the tree (issue 466). `FileProfile` reads the root of an original file with `ImageTree`, and `DocumentBackend` writes its document. An export reads the document's root with `DocumentBackend`, and `ImageTree` writes the image. The profile keeps the container around the object: headers, compression and the check sums. No codec maps an image to a document directly. The nested map of a campaign goes the same way with the budgets and the legacy rules of the file that holds it, and an original file holds no own document there. A refusal of the original backend has a member path and no line. `DocumentPlace` finds the line and the column of that path in the document, for an export and for the validation.

`PilotImage.Decode` and `PilotImage.Encode` (`src/Formats/Original/PilotImage.cs`) are internal. They give the document of one object image under a class, and the image of one document, through the two backends. Tests use them. They are not public API.

## 7. Factory

`EnginePersistableFactory` in `src/Engine/PersistSupport.cs` implements `IPersistableFactory`. It indexes `EngineClass.All` by `StorageKey` once. Two classes with the same name throw. `StorageKey` uses `TObject.ClassNameOf`, which is the type name with a leading `@` removed. The name index is every class `ClassRegistry` registers, including classes with no engine enlistment.

The factory is constructed with the engine of the load. It implements `IEnginePersistableFactory` (`src/Engine/IEnginePersistableFactory.cs`), which names that engine, the engine `ReadWrite` reads as `Stream.Engine`. `PersistSupport.Engine` returns it and refuses a factory that names no engine. `Create` looks the class up in that engine's table, the same lookup `GetEngineClass` uses, and creates the class the table holds at the class id of the stored class, as `rwCreateEObject` creates the class of a stored id. Since PE-3-h a class that keeps its parent's id (`TacticalBattleUnit` and `TacticalBattlePlayer` keep the ids of `CombatUnit` and `CombatPlayer`) comes back as the class the table holds there. An unknown name throws `The engine has no class <name>.` A null engine throws `The engine is not running.` `ClassTable.Find` must return that same class at the class id. A missing id, or an id owned by a different class, throws `Unregistered E-ClassID found (<id>)`. That is the message `TEngine.GetEClass` raises (`Engine.pas` 8864, `Engine.cs`). `TEReadStorageStream.rwCreateEObject` wraps creation and `MainReadWrite`. It frees the new object and sets it nil when `HandleException` returns true, and it rethrows when `OnError` sets continue false (`Engine.pas` 10208). The default `OnError` is null, so continue stays true and the exception is swallowed (`Engine.pas` 10191). `rwChildren` calls `rwCreateEObject` for each child and continues when that child is nil (`Engine.pas` 10263). `Created`, `Children` and a list object's slot use the same rule. Any exception is passed to the load's error handler after `RtlUnit.Wrap`. A null handler continues. The object is released and the slot stays nil. A handler that sets continue false makes the load throw the original exception. Once a handler stops, later exceptions stop too. An empty message is reported as `Error Reading EngineObject`. `rwEObject` wraps `MainReadWrite` of an object the caller already holds (`Engine.pas` 10277). Continue leaves that instance in place. The load does not free it and does not set it nil. The rest of the parent then continues. Stop rethrows the original exception. `Object` follows that rule. A null handler continues, so a refusal inside a fixed object, a created object or a child is swallowed. The fixed instance stays. A created object or a child is released and its slot stays nil, and the parent continues. The root read is not wrapped, so a refusal on the root still fails the load. A test that asserts a strict nested refusal passes a handler that sets continue false. A list object's slot keeps the created-object rule. A test replaces the creation delegate on an `EngineClass` and restores it. `Create` does not check a fault flag. A fixed object is that instance. A test root that is not in the live table is created from `EngineClass.All`. A child still goes through this factory. The game's factory is `EnginePersistableFactory` in `src/Engine/EnginePersistableFactory.cs`, which creates a class the way `rwCreateEObject` creates a class id: the class the engine table holds at that id, with the engine as holder. It also names the progress handler of the load (`IEnginePersistableFactory.Progress`, the stream's `OnProgress`), which `PersistSupport.ShowProgress` calls where `ReadWrite` calls `Stream.ShowProgress` (`StrategicMap` and `GamePack`) and which `GameMap` passes to the scenario set load where `ReadWrite` passes `Stream.ProgressHandler`. A map loaded for editing (`LoadHsm`, `LoadHsmMap` and `LoadHsmFromStream` with `edit`) passes a handler that calls `OnStreamError`, the handler `TAoWHSMap.ReadWrite` assigns to `Stream.OnError` when the status contains `msEditting`. `TreeReader.ReadObject` and `TreeReader.ReadCreated` read a root the way `TEngine.ReadEObject` and `TEngine.RetrieveEObject` read one (`rwEObject` and `rwCreateEObject` with id 0): a failure of the root goes to the handler as a nested failure does, and continuing leaves the object as the load left it, or gives null for a created root.

`PersistSupport` also moves the engine shapes the serializer cannot name directly. `ImageSequences`, `TerrainList`, `ImageLibrary`, `BitList` and `UnitIndexListCollection` mirror the `LoadFromStream` and `SaveToStream` of their engine classes. The save of an image sequence list reduces its count and the save of a terrain list packs its trailing pairs of none first, as the stream saves do. A present member loads as the stream load does and an absent member leaves the engine object. The image sequence load builds the chains in entry and layer order and draws `Random(frameTable.Count)` for each frame-table layer right after its frame table, before the next layer, so a load through the tree consumes the shared random sequence at the same point as `TImageSequence.LoadFromStream`. The ILB library saves through `SaveToStream` into memory and loads through `LoadFromStream`. `Int32List` moves a `List<int>` (Delphi `TIntegerList`) with the default its caller passes. On a load of a present member it replaces the items and returns the stored default, as `LoadFromStream` does, and otherwise it returns the caller's default. The caller keeps the returned value, so a stored default round-trips. The one caller that does not is `AbilityOwner`, which builds a fresh list of ability slot ids on each visit, writes the default 0 and discards the return, as the fresh `TIntegerList` of the base code wrote 0 and dropped the loaded default with the local. `ByteList` moves a `List<byte>` (Delphi `TByteList`) by the same rules, and each caller keeps the returned default beside its list. The two legacy relation lists of `Player` are the exception: they are read on load only, never saved, and nothing reads their default. `UnitIndexList` (Delphi `TUnitIndexList`) is a list of integers and its default, -1 from the constructor, and keeps a stored default that differs from it. `UnsignedByte` stores an `sbyte` through `Byte` (the source byte of `rwByte`, including 255 for -1). `Int32Array` and `UInt16Array` copy a fixed array into a list, call `List`, and on load write the list back, filling a short list with zero and refusing a list longer than the array. `Lines` and `LinesEx` copy a `StringCollection` into lists, call the persister, and copy back only on load. `ObjectToInt(null)` is 0 and `IntToObject(0)` is null. The collection classes `Int32List`, `ByteList`, `UInt16List` and `SByteList` are gone (issue 456). An integer list is a `List<int>`, a byte list is a `List<byte>`, a word list is a `List<ushort>` and a shortint list is a `List<sbyte>`. `DiplomaticRelationList` went with `ByteList`. The persister methods `Int32List` and `ByteList` stay.

## 8. Scope

The tree stores every shape the schema declares. Own loads and saves of the in-scope profiles go through `DocumentBackend` (section 12). Import of an original file, export of a tree the original image can carry, and the packet adapter go through `OriginalBackend` (sections 12, 15 and 16). The game set files, the system hero and item libraries and the e-mail game index stay original files and go through the same backend (section 13). A bit-list load reads up to three bytes past the stored bits through `OriginalBackend.WriteData` and writes no file (section 18).

Steps 1 to 4 of `own-formats.md` 6.3 are in place. Step 5 is in place for port-only state (section 17), one extended array, validation through `DocumentBackend`, and the inventory of section 18. The migration chain from version 1 is dropped (user decision), and G1, G2 and G-own stay covered by the converter and persistence layers of the gate. Own formats are not stable yet. There is no pinned schema and no `versions.json` history for a migration.

## 9. Pilot census

A class is eligible when every effective property (`SchemaClass.Complete`) uses a PE-1 codec, and the same holds for every fixed-object class it embeds and every class in a created family it names. The PE-1 codecs are `i32`, `u8`, `i8`, `u16`, `bool`, `string`, `strings`, `strings-ex`, `data`, `object`, `created` and `children`. An unbounded created member fails eligibility. A children member is a PE-1 codec and is not expanded to every class the engine can attach, because the schema names no child family. Treating every engine class as a possible child leaves no eligible class that uses children.

The schema has 970 classes. 582 use only PE-1 codecs on their own effective properties. 554 stay eligible after the object and created closure. Among those 554, the classes that use each codec are: `i32` 273, `u8` 224, `data` 138, `children` 117, `string` 55, `bool` 27, `object` 27, `strings` 18, `i8` 7, `u16` 6, `created` 6, `strings-ex` 1. Across every class, effective uses outside that set include `stream` 584, `int-list` 39, `bit-list` 27, `byte-list` 15, `map-fields` 3, `campaign-map` 2 and `float32` 1. Those counts are the PE-1 census. Version 2 reannotates 92 declared `data` properties as `enum` (60), `set` (27) and `int-array` (5). The extended eligibility rule treats those three codecs as closed and still excludes a class with a case mapping.

Created families that are fully eligible are `Animation` (Delphi `TAnimation`) (13), `DiplomaticAction` (1), `GlobalEnchantment` (Delphi `TGlobalEnchantment`) (16), `ProductionItem` (1) and `UnitEnchantment` (Delphi `TUnitEnchantment`) (2, itself and `CosmagicSurgeryEnchantment` (Delphi `TCosmeticSurgeryEnchantment`)). Mapped classes and `Animation` are not piloted. The global-enchantment pilot is the exact class plus the nested `FloodControl`, not every subclass.

`ItemLibrary` (Delphi `TItemLibrary`) and `HeroLibrary` (Delphi `THeroLibrary`) are eligible as classes (`children`, `i32`, `string`). The files are not a closed PE-1 graph: their children are `Item` and `Hero`, which use `int-list`. They are not piloted. No eligible class is a corpus-safe home for a non-zero `i32`, `u8` or `u16` fallback. `rwByteEx` is only on ineligible `Structure` (Delphi `TStructure`) and `Leader`. `rwWordEx` is never called. The test schema proves those fallbacks.

The pilots, and the codecs they add:

| classes | codecs |
|---|---|
| `MessageEventLog`, `EventLog` (Delphi `TEventLog`) | `strings`, `string`, `enum` (`Layout`, `Buttons`), `i32`, `u8` |
| `ResourceEditSettings` (Delphi `TEResourceEditSettings`), `ControlStyleObject` (Delphi `TEControlStyleObject`) | `strings-ex`, `set` (`ControlStyle`, including a zero mask) |
| `ItemGraphics` (Delphi `TItemGFX`), `EngineResource` (Delphi `TEResource`) | `bool`, `string`, `i32`, `enum` (`ItemType`) |
| `AIBudgetManager` (Delphi `TAIBudgetManager`), `AIBudgetList` (Delphi `TAIBudgetList`), `AIBudget` (Delphi `TAIBudget`) and the budgets that do not override `ReadWrite` (`AISavingsBudget` (Delphi `TAISavingsBudget`), `AITransporterBudget` (Delphi `TAITransporterBudget`), `AICityUpgradeBudget` (Delphi `TAICityUpgradeBudget`), `AICityResearchBudget` (Delphi `TAICityResearchBudget`), `AICityFortifyBudget` (Delphi `TAICityFortifyBudget`)) | `object`, `children`, `i32` with fallback 0 |
| `UnitEnchantmentAbilityData` (Delphi `TUnitEnchantmentAbilityData`), `UnitEnchantment`, `Enchantment`, `CosmagicSurgeryEnchantment` | `created` (present and null), `u16` fallback 0, `i8` fallback -1, `i32`, `u8` |
| `FrozenWaterHexSprite` (Delphi `TFrozenWaterHS`) | `i8` fallback 0 |
| `FloodEnchantment` (Delphi `TFloodEnchantment`), `GlobalEnchantment`, `FloodControl` | variable `data`, embedded `object`, `bool`, `i8` fallback -1, `u8`, `i32`, `string`, `enum` (`EnchantmentType`) |
| `DiplomaticRelationHistoryItem` (Delphi `TDiplomaticRelationHistoryItem`) | `enum` (`DiplomaticRelation` (Delphi `TDiplomaticRelation`)), `i32` |
| `ChangeGlobalMagicTokenEvent` (Delphi `TChangeGlobalMagicTE`), `TokenEvent` (Delphi `TTokenEvent`) | `enum` (`ChangeGlobalMagicTokenEventMode` (Delphi `TChangeGlobalMagicMode`)), `u8`, `i32` (`TokenCounter` included) |
| `UnitSpellCombatAction` (Delphi `TUnitSpellCA`) | `int-array` width 4 count 2, `i32`, `u8` |
| `GlobalMagicControl` (Delphi `TGlobalMagicControl`), `CityEnchantment` (Delphi `TCityEnchantment`), `HatredEnchantment` (Delphi `THatredEnchantment`), `HarmonyEnchantment` (Delphi `THarmonyEnchantment`) | `int-array` width 4 count 9, `object`, `enum` (`CityEnchantmentId` (Delphi `TCityEnchantmentID`)), `i32` |
| `SingleTargetCombatAction` (Delphi `TSingleTargetCA`) | `set` (`SingleTargetModeElement` (Delphi `TSingleTargetModeElement`)), `u8` |
| `Army` (Delphi `TArmy`), `ArmyView` (constructed only) | `set`, `enum` (`GroupBehavior` (Delphi `TGroupBehavior`)), `int-array` width 2 count 8 and width 4 count 8, `u8`, `u16` |
| `Animation` | `record` (`Rect` as `Dimensions`), `u8` (`HexX`, `HexY`, `HexLevel`), `i32` |
| `DamageCombatAction` (Delphi `TDamageCA`) and subclasses that do not declare `ReadWrite` | `record` stored as the set `DamageType` (Delphi `TDamageType`) (`Effects`, `DamageTypes`), `u8` |
| `RemotePlayer` (Delphi `TRemotePlayer`) | raw `i32` (`RemoteID`), `enum` (`MapValidationInfo` (Delphi `TMapValidationInfo`)), `string`, `u8`, `i32` |
| `AIGroup` (Delphi `TAIGroup`) and subclasses that do not declare `ReadWrite` | raw `i8` (`IndependentRelation`), raw `u8` (`TargetMode`), `enum`, `i32`, `u8` |
| `SetupSettings` (Delphi `TSetupSettings`) | raw `u8` (`PlayMode`, `VictoryCondition`, `IndependentAIMode`, `ConnectionType`, `TacticalCombatAvailability`), `bool`, `string`, `i32`, embedded `object` |
| `CustomAbilityList`, `AbilityList` (Delphi `TAbilityList`) | `bit-array` (`AbilityBits`, count sibling `AbilityCount`) |

Constructor defaults are not stream fallbacks. `Enchantment` constructs dispel resistance 10, upkeep 1 and source -1, and those values are stored. Stream fallback 0 omits only a real 0. `UnitEnchantmentAbilityData` constructs player and duration as -1, which matches the `rwShortintEx` fallback, so those members are omitted until they change. Since PE-2c-2 `AbilityData` (Delphi `TAbilityData`) has `PersistFields`, and the class is in the equivalence. `ControlStyleObject` constructs the set bit `csSaveLoad`. The const alias `Stored` is not an enum member, so the document stores `csSaveLoad` and the image byte stays `01`. `ArmyView` is not a corpus pilot. The only width-2 array sits on it, and its child closure is the unit tree. `Army.PersistFields` mirrors `ReadWrite`. On a save with connection type 1 it omits the three destinations and `UserMode`, and on load it reads those members when they are present and clears `amMoving` from `Mode`. The required corpus asserts name `Army` since PE-3-b and do not name `ArmyView`. An army is proved when its closure finishes and blocked when a child refuses. A constructed test covers connection type 1, a load that clears `amMoving`, and an army that owns a unit with a resource. The army tests install a map marked `msDestroying` so `Army.Destroy` does not touch a null map.

`PlayerSetupSettings` (Delphi `TPlayerSetupSettings`) is not a pilot. Its `ReadWrite` stores both behavior records and then a `Leader`, and the leader closure uses an integer list and dynamic ability data. `SetupPlayerBehavior`, with declared padding at bytes 1 to 3 ignored on read and written as 0, round-trips in `RecordShapeTests` through the document backend and the original backend on the real schema. A stub `IPersistable` in `PersistEquivalenceTests` calls `PersistSupport.Record<SetupPlayerBehaviorImage, SetupPlayerBehavior>` and checks that nonzero padding bytes are ignored on load and written as 0. `CustomAbilityList.PersistFields` mirrors the cleanup in `ReadWrite`. After the bits are stored, an in-range bit whose ability is missing is cleared. A constructed case places abilities in the fixture's ability list, so several in-range bits survive both paths. A second case sets a bit whose ability is missing, together with bits past the count, and both paths clear the missing ability bit and keep the bits past the count as state in the bit array. `ReadWrite` skips the cleanup when `smPreview` is set, and `PersistFields` skips it when `Preview` is set. A constructed case loads a missing ability's bit through the partial storage reader and through a preview tree load, and both keep it. `Animation` and `AIGroup` are not in the live engine table. `HuntAIGroup` (Delphi `THuntAG`), `AbilityOwner`, `AnimationTokenEvent` (Delphi `TAnimationTE`), `StrikeCombatAction` (Delphi `TStrikeCA`) and `RangedAttackCombatAction` (Delphi `TRangedAttackCA`) declare their own `ReadWrite` and stay refused. `SelfDestructCombatAction` (Delphi `TSelfDestructCA`) and `TurnUndeadCombatAction` (Delphi `TTurnUndeadCA`) do not, so they are eligible through `DamageCombatAction`.

## 10. Proof

`src/Game.Tests/PersistEquivalenceTests.cs` builds every pilot, old and new, at zero, default, nondefault and boundary values. It covers each stored enum's declared members, an undeclared byte, an empty set, a full set, fixed arrays at zero, mixed and boundary values, a record residue, and a bit past the ability count. `Persist` through the tree writer and `DocumentBackend` matches `PilotImage.Decode` of the image `MainReadWrite` writes. The same tree through `OriginalBackend` matches that image byte for byte. The read comparison is against a `MainReadWrite` load of that same image. When the object has no dropped child, the tree read also matches `PilotImage.Encode` of the converter document. Three constructed states own a child the live table does not enlist (`AIBudgetManager` with budgets, `GlobalMagicControl` with a city enchantment, and `GlobalMagicControl` with hatred and harmony). Both loads drop that child, and the converter document still holds it, so those three compare the tree read only with the `MainReadWrite` load. A child whose persist throws is dropped when the handler continues, and the load throws when the handler stops, on the tree and on `MainReadWrite` with the same handler. An image read through `OriginalBackend` and the tree reader matches the same load. The same original image loaded through `MainReadWrite` into a fresh object, then written with `MainReadWrite`, matches that rewrite. An overlong `SpellData` list is kept by the document backend and refused by `OriginalBackend` at `root.SpellData`. `UnitEnchantmentAbilityData` is in that equality since PE-2c-2. The list cases cover both widths: an empty list, an all-default list, a list with the extreme values, a default that differs from the constructor's, a byte run of 255, 256 and over 255 (written as runs of 255 and the rest, the bytes `MainReadWrite` writes), and an absent member, which leaves the list and its default on `MainReadWrite`, the original backend and the document backend alike. `PlayerDiplomaticRelations` resets its default to `Unknown` after a load on both paths. A `UnitIndexList` keeps a stored default other than -1. `Item` with nine ability data objects of every family member, and `ItemControl` with items that carry ability data, match the converter and both loads. A document whose `AbilityDataIds` name an absent slot and leave a stored slot unread, a document without the ability bits, an item list with a gap at slot 1 and an item list whose slot 0 is the stored null load the same through `MainReadWrite`, the original backend and the document backend.

`MapLevelMatchesTheConverter` builds a level and a combat level of 5 by 3 fields from the converter's image: field [0][0] is empty and the others hold up to three frozen water sprites and nonzero flags. The level sits in a container of a map that records its progress reports. Loads through `MainReadWrite`, the original backend and the document backend give the same progress reports, the same sprite owners and the fixture's engine, and write the same image. The tree write of a loaded level matches the converter's document and the image of `MainReadWrite`, with the same progress reports on save. A level whose grid is absent loads the same on both paths. A sprite whose load throws is dropped when the handler continues and stops the load when the handler stops, on both paths. A load puts a sprite of the same priority before the sprites already in its field, so a load reverses such sprites, on both paths.

`src/Game.Tests/PersistCorpusTests.cs` walks every instance whose `TreePersistenceRefusal` is null, in the corpus files the converter reads, when `AOW_GAME_ROOT` has `Release/Release.hss` and `Scenario/Custom`. The files are `Scenario/Custom/*.hsm`, `Scenario/Campaign/*.csm`, `Scenario/Campaign/*.cam`, `Release/*.ahl`, `Release/*.hss` and `TCMaps/*.hsm`, plus the four played saves in `testdata/saves`. Since PE-3-b the walk also reads the nine game set files `GameSetTests` reads (`Ability.pfs`, `Spells.pfs`, `Unitgfx.pfs`, `Unitres.pfs`, `HERORES.PFS`, `ITEMGFX.PFS`, `FACERES.PFS`, `TEXT.pfs` and `comb_res.pfs`), each a written object between two CRC words, because no map, campaign, hero list or save holds the resources of units, heroes, items and abilities. `ArmyView` stays out of that walk's assertions. The comparison is the converter equivalence and the original-backend equivalence, against the engine rewrite of each instance, not against the imported document, because an import can carry `$layout`, an explicit default, or a non-dense slot. The same original image is loaded through `Persist` and through `MainReadWrite`, and the two `MainReadWrite` images are equal. The walk enters a class only when `TreePersistenceRefusal` is null. An instance is proved only when its write comparison and both read comparisons finish. A refusal anywhere in its closure blocks that instance. Both loads use a handler that stops, so a nested part that fails to load fails the comparison instead of vanishing from both sides. The fixture loads no game resources and registers no editor classes, so an instance whose original load needs one (an unregistered class id, a library file beside the scenario set) is blocked under a `fixture:` label and proves nothing. Since PE-3-b the walk reads the installed `Unitres.pfs` into the game set's unit resources first and puts the fixture's empty list back after, because a unit's load looks its resource up there. An image sequence draws `Random` once per frame-table layer when it loads, so every load of one instance starts from the same `RandSeed`. A tree refusal names the refusing class. A direct-path refusal names its diagnostic. A byte mismatch fails the test. `UnitEnchantmentAbilityData` stays refused through `AbilityData` and is not counted. Every import is version 5. Each corpus file is also imported with the frozen version 1 schema of main `a7eb5da` and the frozen version 2, 3 and 4 schemas, and each migrated document equals the direct version 5 import. Import decodes with `FormatSchema.Current`. The version 2 step decodes the 39 pinned properties, the version 3 step the 16 and the version 4 step the 9 through embedded codec specs, so those comparisons are not one codec compared with itself. Every step recomputes `$layout` fingerprints. The test asserts a proved instance of `GuardAIGroup` (Delphi `TGuardAG`), `PassiveAIGroup` (Delphi `TPassiveAG`), `FortifyAIGroup` (Delphi `TFortifyAG`), `NormalAIGroup` (Delphi `TNormalAG`), `SkirmishAIGroup` (Delphi `TSkirmishAG`), `AIBudgetManager`, `ResourceEditSettings`, `GlobalMagicControl`, `Item`, `ItemControl`, `PlayerDiplomaticRelations`, `TutorialControl`, `RaceResource`, `DiplomaticActionList`, and since PE-3-b `Army`, `DefendersArmy`, `PrisonersArmy`, `Unit`, `Hero` and `Leader`. It prints proved and blocked counts for every tree-persistable class the corpus holds, the watched names even at zero, and the refusing classes. The class line keeps the first label. A later line sums each refusing class and each direct-path diagnostic. Since PE-2c-2 `CustomAbilityList.PersistFields` has corpus coverage through `Item`: 4,620 items prove the bit array, the ability-id list and the keyed ability data, and 68 item controls prove the keyed items. 125 `PlayerDiplomaticRelations` prove the byte list, 67 `TutorialControl` the integer list, and the ability data classes 5,000 more instances (`DispelMagicAbilityData` 285, `DurationAbilityData` 50, `HealingAbilityData` 61, `LeadershipAbilityData` 1,023, `MultiLevelAbilityData` 3,521, `UnitEnchantmentAbilityData` 60). `CommandAbilityData`, `CommandedAbilityData`, `PossessedAbilityData` and `ItemExplorationSiteEventLog` are absent from these files, and the constructed tests cover them. Since PE-2c-3 12 `RaceResource` instances of `Release.hss` prove the two unit index lists of each race through the `UnitIndexList` adapter. Since PE-2c-5 375 `AIPlayerControl` instances of the saves prove the single. Since PE-3-a the reference lists and the engine nodes are walked: 358 `DiplomaticActionList` instances prove the reference children of `ReferenceNode` (17 more are blocked by `DiplomaticAction`, a mapped class), 36 `HeroList`, 9 `CombatActionList`, 1 `PluginControl` and 1 `RaceResourceList` are proved, and the test asserts a proved `DiplomaticActionList`. `AbilityControl` and `SpellControl` print 0, because these files hold none, and `GameSetTests` proves their slots on the direct path. No line names `PE-2c still needs a run-length list` or a dynamic member. Class id 80 is shared with `EngineObject`, so a created object is not named `AbilityList`, and these files hold no instance of that class. Since PE-3-b every army, unit, hero and leader of these files is proved: 1,696 `Army`, 526 `DefendersArmy`, 99 `PrisonersArmy`, 6,776 `Unit`, 2,215 `Hero` and 624 `Leader`, with no blocked instance, and the game set files prove 142 `UnitResource`, 36 `HeroResource`, 89 `FaceResource`, 123 `ItemGraphics` and 106 `Ability`. `SfxSequence` (`Game/Audio`, PE-3-d) still blocks 41 abilities, the 182 unit graphics resources and the sound libraries that hold a sequence, `FastBattleUnit` (PE-3-e) 36 unit nodes, and `ProductionItem` (PE-3-c, a mapped class) 66 production queues and 3 world levels. A descendant that declares `ReadWrite` stays refused until it has `PersistFields`. `RaidAIGroup` (Delphi `TRaidAG`), `ScoutAIGroup` (Delphi `TScoutAG`) and the other behavior groups are absent while sibling AI groups are counted. Storm and animation sprites are absent from these file kinds. `SetupSettings` is a setup-screen node and is not a member of a map, campaign, hero list or save. `AIGroup` itself is zero because the files instantiate subclasses. A map level and its fields have no engine proof in that walk: the fixture loads no resources, so every hexagon sprite fails its resource link, and a level reports its progress to a map. The direct path proves each level instead. The converter's image of the level, read by the original backend, writes back the canonical image. The converter's document of that image equals the converter's document of the stored image less its `$layout` parts, so the read keeps every value. The document backend writes that document, and the document read back writes the same image. The test prints the levels, fields and sprites proved per level class and the blocked levels per diagnostic, and fails when a level is refused for its fields or sprites. In the installed files 59 combat levels (226,265 fields, 263,125 sprites) and 125 world levels (1,072,915 fields, 1,274,912 sprites) are proved, and 3 world levels of the installed saves are blocked by `ProductionItem`, a mapped class of PE-3. Since PE-3-c the walk enters the world and drawing classes, and no level is blocked: 128 world levels (1,121,302 fields, 1,342,855 sprites) and 59 combat levels are proved on the direct path. 66 `ProductionItem` instances prove the case mapping, and every production queue is proved (2,935 `ProductionQueue`, 2,935 `ProductionSettings`, 10,719 `UnitProduction`). Also proved: 2,110 `CityProductionControl`, 825 `ProductionPlaceControl`, 67 `StructureControl`, 112 `TextControlItem` (and so every `TextControl`), 1,696 `ArmyHexSprite`, 2,741 `UnitPositionHexSprite`, 1 `ItemHexSprite`, 49 `CombatImageLibraryTerrainResource` and 17 `MountainMapObjectResource`. The test asserts a proved `ProductionItem`, `ProductionQueue` and `UnitProduction`. The map sprites, structures and terrain of the maps prove nothing on the engine side, because the fixture registers no plugin class and loads no map object resource: their stream load fails its resource link before the tree is involved, and the walk blocks them under `fixture: Resource Missing <class>` (the resource id dropped from the label), or `fixture: null reference in HexBridge.LinkToResource`, where a bridge reads the resource it did not find. A map container loads only into its map, and the walk blocks it under its own `fixture:` label. A map root loads its hexagon sprite set beside the scenario set, which the fixture's root does not hold (`fixture: no hexagon sprite set RELEASE.HSS`), and the game set root of `Release.hss` holds a class the fixture does not register. `Player` (PE-3-d) blocks the player lists. The constructed tests of PE-3-c prove every world and drawing class. Since PE-3-d the walk enlists the classes of the session, event, AI, magic, interface and audio namespaces that the fixture engine does not hold, because the game enlists them when its screens and the AI start, and takes them out after. It runs with the destroying map current, because a player's write reads the seat, the connection type and the view of the current map. 350 `Player` instances are proved, with 65 `PlayerCollection`, 375 `PlayerMagicControl`, `PlayerStatistics`, `PbemPlayerSettings` and `EmailGame`, 816 `Race` and 68 `RaceList`. 84 `DiplomaticAction` instances prove the case mapping, and every diplomatic action list is proved (375). The campaign files prove 2 `WorldMapCampaign` with their maps, 84 `WorldMapCampaignScenario`, 1,680 `CampaignScenarioPage` and 2 `CampaignTransferSettings`. 363 `EventLogbook` and 363 `EventLogList` are proved with their event logs (among them 144 `LocationTextEventLog`, 120 `NewDayEventLog`, 37 `CityProductionEventLog`, 32 `DiplomaticActionEventLog` and 18 `ProductionPlaceEventLog`), and so are 375 `AIBudgetManager`, 68 `AIGroupManager`, 32 `GuardAreaAIGroup` and 8 `PatrolAIGroup`. `SfxSequence` no longer blocks: 147 `Ability`, 182 `UnitGraphicsResource`, 1,165 `SfxLibrary`, 1,255 `SfxSequence` and 2,843 `Sfx` are proved, and 108 `Spell`. The test asserts a proved `Player`, `PlayerCollection`, `DiplomaticAction`, `WorldMapCampaign`, `WorldMapCampaignScenario`, `CampaignScenarioPage`, `CampaignTransferSettings`, `EventLogbook`, `EventLogList`, `AIGroupManager`, `GuardAreaAIGroup`, `PatrolAIGroup`, `SfxSequence`, `SfxLibrary` and `UnitGraphicsResource`. What still blocks: 25 players, 3 player lists, 12 logbooks and 12 event log lists. Their event logs hold a `CombatLogbook` (PE-3-e), which also blocks 18 combat event logs, or a combat action the fixture does not enlist (`fixture: Unregistered E-ClassID found (131778)`, `CombatSpellCombatAction`). 14 instances (players and the player lists that hold them) hold a bit list whose stored count does not fill its last 32-bit word. `TBitList.LoadFromStream` raises the count to the capacity, a multiple of 32, before it reads the bits, so the stream load reads past the stored bytes into the data that follows, and the tree, which holds the stored bytes, loads other bits past the stored count. The walk blocks those instances as `a bit list load reads past its stored bytes`. 30 song lists fail their stream load, because the fixture has no music files and the list drops a song it cannot read while it loads (`fixture: List index out of bounds (0)`). Since PE-3-e the walk also enlists the classes of the combat namespaces, because the game enlists the combat spell actions with the combat spells. Every combat instance of these files is proved: 18 `CombatLogbook` with 36 `CombatData`, 18 `CombatActionList` and their actions (51 `CombatObjectTurnDoneCombatAction`, 54 `NewCombatTurnCombatAction`, 83 `RangedAttackCombatAction`, 79 `StrikeCombatAction`, 27 `UpdateHeaderCombatAction`, 8 `CombatSpellCombatAction`), 86 `CombatParty`, 36 `CombatPartyList`, 72 `CombatPlayer`, 36 `CombatPlayerList`, 60 `CombatUnit`, 186 `FastBattleUnit`, 2 `CombatWall` and 18 `CombatEventLog`. The combat object nodes no longer block (161 `OwningNode`), and every event logbook and event log list is proved (375 each). 362 players and 67 player lists are proved. Only the 13 players and the 1 player list that hold the over-read bit list stay blocked, under their own label. The test asserts a proved `CombatParty`, `CombatPlayer`, `CombatUnit`, `FastBattleUnit` and `CombatLogbook`. The test skips when `AOW_GAME_ROOT` is unset, when `Release/Release.hss` or `Scenario/Custom` is missing, or when a played save is missing from `testdata/saves`. The skip names that missing file. The game root is `InstalledSave.Root`.

`src/Game.Tests/StoredNameBindingTests.cs` pins the naming rule of issue 230. Every own member of every schema class names a field or property of its C# class or a base, or the private field `_name`, unless the test lists it with what it holds (array elements such as `UnitResource.SilverRankAbilities`, locals the storage method copies such as `Unit.UnitResourceIndex`, the case fields of the two mapped classes, and `StrategicMap.HeroControlCopy`). Each registered class whose blank object writes an image is filled with distinct values in the integer fields its schema members name, and the converter's document of that image holds each value under the name of its field. Every record field the schema reaches is a member of its struct, and every stored enum's names are its C# member names.

`src/Formats.Tests/TreeTests.cs` loads `TreeSchema.json` (version 3) and `TreeSchemaV1.json`. Every value type round trips in schema order. Presence and fallbacks hold, including a non-zero fallback and each width's minimum and maximum. An unconsumed member, an unknown member and a duplicate member are refused with the path. `Has` does not consume. A list of 300 integers, including 0, round trips. A record that gains a field reads an older document with the fallback. Version 1 refuses a list and a record with the path, and writes a reference as a plain integer. Version 2 refuses a list on a non-array member and a record, with the path.

`src/Formats.Tests/ListAndSlotTests.cs` round-trips both list widths through the document and the original image on a test schema, with the canonical runs and the split of a byte run over 255 checked byte for byte, stores an empty list with its default, leaves an absent list and its default, and refuses an out-of-range item or default, a non-integer item and an object with the path. It refuses a run past the stored count on the image. A keyed member round-trips its slots in stored order, the stored null included, through both backends. A load asks for slots in any order, gets null for an absent slot and a fresh object for a slot asked twice, and leaves an unasked slot unread only when the serializer skips the member. A slot stored twice or below zero is refused on save, and a duplicate slot, a negative or missing slot number, a member on a stored null, a class outside the family and a member that is not an array are refused on load with the path. Slots asked of a sequence member are refused with `Codes.Type` on both backends, and a created object in a fixed slot is refused on the image, and on the document of a version before 5.

`src/Formats.Tests/SymbolicTests.cs` round trips names and lists through the original backend and refuses an unknown name, a name of the wrong enum, a non-integer list item, a list longer than the original count, a missing catalog entry and an unsupported width with the path.

`src/Formats.Tests/RecordShapeTests.cs` round-trips a catalog record with declared padding, a bare set record, a bit array (including bits past the count inside the last stored byte) and a raw boolean through the document and the original image. It refuses a record field of the wrong type, an unknown record field, a nonsorted or duplicate bit index, a bit index past the stored bytes, `$reserved` on a record or bit array, and an out-of-range primitive. A raw boolean of byte 02 round-trips through the persister. Every integer width the catalog accepts transfers, including `u32` maximum and `i16` minimum. An unsigned 32-bit record field at `0x80000000` and `0xFFFFFFFF` round-trips through `IntegerCodec`, the original image and the document.

`src/Formats.Tests/MapShapeTests.cs` proves the map shapes on the real schema with test objects. A level and a combat level of 3 by 2 fields round-trip through both backends and match the converter's document and image. A shared sprite is not stored, a stored sprite has `$class` and no slot, and the sprites of a field sit at ids 50, 51 and 52 before the flags at id 4. An empty grid is stored as `[]`, an absent grid leaves the fields, and a stored null sprite round-trips and loads nothing. Twelve malformed grids are refused with code and path, a grid that disagrees with the level's width and height is refused on both backends, on save and on load, and a field of length 0 and bytes after the last field are refused on the image. A campaign save whose nested map is raw or CFS at levels 0 to 3 passes both backends: the image read keeps the stored bytes, the document read writes the converter's nested document, and that document read back writes the canonical compressed image. A map compressed by another deflater comes back from export and the direct document path as this port's canonical compression of the same payload, and passes G1 as a document comparison. An empty map is omitted and an absent one loads empty. Six malformed nested documents, a size that differs from the bytes, a size without bytes and stored bytes that are not a map are refused. A sign's bit list round-trips through both backends, and malformed bit lists (including `$reserved` and wrong tail bits) are refused with code and path.

`src/Formats.Tests/ListShapeTests.cs` decodes and encodes the lists through the real schema's codecs: a bit list with set indices, a default byte 0 or 2 (with matching tail bits past the count), enum lists of `DiplomaticRelation` and `MagicSphere` with an undeclared value as its integer, collections with trimmed groups, an inner -1, a count that is not a multiple of 8, a default other than -1 and no groups, a move path of map coordinates, and a unit index list. It refuses a bit index at the count, an unsorted index, a duplicate index, tail bits that differ from the default, `$reserved`, hex bits and an unknown member, an unknown enum name in an item and in a default, a group of 9, a count that does not fit the groups, a last group longer than the count leaves, a non-integer value, a non-array group, missing groups, a reserved member and an unknown record field, each with its code and path.

`src/Formats.Tests/ResourceShapeTests.cs` decodes and encodes the resource shapes through the real schema's codecs. A single is its shortest number for zero, one, 0.1, -1.5, 1e-5, the largest and the smallest single, and keeps `$bits` for negative zero, both infinities and a NaN payload. Any number text and `$bits` read as the nearest single, and a string, an overflow, short `$bits` and an extra member are refused. A terrain list of three pairs and an empty one round-trip. A flood grid of 3 by 2 lists its two changed hexagons, and an unsorted, repeated, unchanged, outside or incomplete hexagon, an unknown member, a value outside a signed byte and a grid of other bytes are refused. An ILB library is its base64 with header bytes 5 to 7 and 16-bit RLE sprite reserved dwords normalized to 0, and a false identifier, version, header size, index end and size are refused on decode and on encode, as are base64 without padding, with white space or with stray bits, an unknown member, a missing `$ilb` and a hex string. An image sequence list of a chain of a `FrameTable` layer and a plain layer, a nil entry and a layer of the undeclared mode 9 round-trips on all five properties, and nil and has-next bytes other than 0 or 1 read as true and write back as 1. Nine malformed lists are refused with code and path. The tree stores each shape on both backends against the converter, a grouped list as its flat list, and the fixed objects of the ability and spell controls at their slots through `ObjectSlot`, where an unasked slot stays unread and an absent slot leaves its object. A missing, repeated or negative number and a `$class` on a fixed item are refused.

`src/Formats.Tests/GameSetTests.cs` reads the scenario set and the game set files of the install. A game set file is a written object between two CRC words. `Ability.pfs`, `Spells.pfs`, `Unitgfx.pfs`, `Unitres.pfs`, `HERORES.PFS`, `ITEMGFX.PFS`, `FACERES.PFS` and `TEXT.pfs` read through a written-object profile of their root class in the game engine table, and `comb_res.pfs` in the tactical one. `HEROES.PFS` and `ITEMS.PFS` are written objects without CRC words, which the system hero and item libraries load (section 13), and `General.pfs` holds more than the root. This test reads none of the three. Each file and `Release.hss` pass rule-based G1 through the converter, and each root passes both backends: the direct read of its image writes the canonical image, whose converter document equals the stored document, the document backend writes that document, and the document read writes the canonical image again.

`src/Game.Tests/ResourcePayloadTests.cs` loads an image sequence list of three entries with three frame-table layers through `LoadFromStream` and through the tree on both backends from the same `RandSeed`. Both end on the seed three draws later with the same image indices and the same saved stream, and the tree save draws nothing and writes the stream of `SaveToStream`. An absent list keeps its sequences and draws nothing. A terrain list saves packed and loads the pairs of its stream load, an ILB library loads through its stream load, a unit index list collection is its flat list with the groups of its document, each through both backends. A bit list of count 13 saves its two bytes, and one of count 32 with the default byte 2 loads the image of its stream load through both backends. A stream load extends the count to the capacity in whole 32-bit words, as Delphi's `TBitList.SetCapacity` does through `Put`, so the load test uses a whole word. `PersistEquivalenceTests` adds the single of `AIPlayerControl` at zero, 0.1, one, one half, 1e-5, the largest single, negative zero, both infinities and a NaN payload, and the empty ability and spell controls.

PE-3-a adds to `PersistEquivalenceTests` the engine nodes (`EngineNode`, `ResourceCollection`, `ControlStyleNode` with stored children, `PluginControl`), a sort node of each kind, whose stream and tree writes both throw the same `NotSupportedException`, and a reference list. The reference list holds a child with no owner, a child it owns and a child another list owns. The tree write stores the first two and leaves all three owners as they were. The stream write stores the same two and leaves the owned child with no owner. Both writes give the same bytes, and the stream load and both tree loads leave each loaded child with no owner and one reference. A preview tree load keeps a missing ability's bit as the partial storage reader does, and a preview write or load of an item control moves no item.

PE-3-b adds `PersistEquivalenceTests.Units.cs`: an army holding a unit with a resource placed in the game set, a unit with no resource (both writes store 65535, both loads throw `unit resource missing (-1)`), a hero updating from its library (both writes leave out the inventory and the worn items, and both loads into an updating hero keep its player and load no item, where a plain hero takes the stored player and item), an older hero whose experience both loads derive from its old experience, `ArmyId`, `ItemLibrary` with items, `UnitGraphicsResource`, and the two library managers, which write and read the same system library file on both paths in the fixture's temporary root.

PE-3-c adds `PersistEquivalenceTests.World.cs`: a production item of each order case and of a kind no case registers (the document names the case the stored kind selects, and both loads give the same order), a stored field the case does not keep, which both loads drop, a production queue with two items, a map container that loads into its map on both paths, and a sign on a network map, whose write leaves out `TextSeen` and whose loads both leave a stored one unread. A theory over every world and drawing class on the tree (266 classes, the maps, the game set, the map container, the map levels and fields, the dynamic isometric hexagon and the flag control excepted) writes a blank instance through the tree, compares the document with the converter's and the original backend's bytes with `MainReadWrite`'s, and loads that image on both paths, which end alike: with the same image, or with the same error. A hexagon sprite's load needs its resource, which the fixture does not hold, so both loads refuse it with the same message. An item sprite holds one item, because one with none removes itself when its list changes. `SymbolicTests` stores a production item on both backends: the document names the case, the unknown case keeps every stored member, both reads write back the image, and a field the case does not keep is refused with its path. `GamePack` has no constructed case: both of its storage methods write the nine game set files beside the engine's scenario set, which the fixture shares with other tests. `StrategicMap` and `CombatMap` hold classes of PE-3-d and PE-3-e and are proved with those families.

PE-3-d adds `PersistEquivalenceTests.Session.cs`: a diplomatic action of each proposal case and of a kind no case registers (the document names the case, and both loads give the same proposal), both sides of each game-state branch of `Player` (the chosen leader stored as the leader setup while the map is edited and the leader setup otherwise, a stored leader setup of player 0 that both loads leave unread, the view center of the seated player on a local map and a network map that leaves out the view and the hero join day, a preview load that leaves the logbook unread, and a stored leader that both loads take only while the engine loads a map), transfer settings that carry a leader, a race enabled and not enabled, a campaign with no map, and an event log list with two logs. A theory over every class of the family on the tree and `EmailGame` (335 classes) writes a blank instance through the tree, compares the document and the image, and loads that image on both paths, which end alike. The campaign classes use the campaign engine's table. The tests enlist the classes of the family that the fixture engine does not hold and take them out after. The corpus proves a campaign with its map. No constructed `StrategicMap` loads in the fixture, because its hexagon sprite set is absent.

PE-3-e adds `PersistEquivalenceTests.Combat.cs`: a combat wall stored with its activated flag, which both loads clear, and a combat unit that holds a hero, which both loads hand to `SetUnit` and end holding with the same reference count. A theory over every class of `Game/Combat` and `Game/Combat/Actions` on the tree (58 classes) writes a blank instance through the tree, compares the document and the image, and loads that image on both paths, which end alike. The tests enlist the combat classes that the fixture engine does not hold and take them out after. The corpus proves the logbooks, combat data, parties, players, units and the actions it holds.

PE-3-h adds `PersistEquivalenceTests.Copies.cs`. A theory over every class on the tree (830 classes, all families) fills each integer member a schema name binds with a value of its own and compares with the stream path that `Assign`, `Copy` and `Compare` replaced: the copy, an assignment into an object holding other values, an assignment of a blank object, the comparisons with the copy and with the other object, and the object image of the game set files with its load, each from the same random seed and ending on the same seed, with the same state or the same error. Constructed cases cover an army with a unit, a hero with an item and `Hero.CompatibleHero`, a diplomatic action log that copies its action, combat data with a party and a combat unit assigned into a logbook, combat data holding a tactical battle unit, which both assignments load as a combat unit, a player list assigned player by player, a reference list whose owners the tree copy leaves as they were, a game set file between its CRC words with a changed byte refused, and the installed game set files with the system hero and item libraries, which load and write through the original backend as the stream did. The corpus walk also copies each proved instance through the tree and compares it with the stream copy.

## 11. rwData census

The census is every `Bytes` and `TransferSet` site of the storage streams (Delphi `rwData` and `RwSet`) under `src/Game` and `src/Engine`, joined to the schema property of that class and id. 142 sites. 7 of them are stream callbacks or the campaign map bytes and have no `data` property. The other 135 match a schema property.

| shape | sites | what version 3 does |
|---|---:|---|
| enum byte | 60 | member name, or the integer when the enum has no member. All 60 are unsigned bytes. Unchanged from version 2 |
| set | 27 | names in ascending ordinal order, unnamed bits as integers. Width 1 except `Ability.SelectionTypes` (Delphi `TAbility`), `CombatData` (Delphi `TCombatData`) damage types and `WizardsTower.MagicSpheres` (Delphi `TWizardsTower`), which are 2 bytes. Unchanged from version 2 |
| fixed integer array | 5 | a JSON array of the original length. Width 4 except `ArmyView.UnitConcealment`, which is 8 unsigned words. Unchanged from version 2 |
| opaque integer or bool | 33 | a plain integer or boolean, present even when zero or false. 28 unsigned bytes, one signed byte (`AIGroup.IndependentRelation`), three signed 32-bit values (`RangedAttackCombatAction.AbilityID`, `RemotePlayer.RemoteID`, `WizardsTower.SpellID`) and one raw boolean (`UnitResource.Champion` (Delphi `TUnitResource`)). `City.WallType` (Delphi `TCity`), `CombatWall.WallType` (Delphi `TCombatWall`) and `CombatData.WallType` are bytes, not `WallType` (Delphi `TWallType`). A raw boolean other than 0 or 1 stays that integer, and the object keeps that byte |
| padded record | 5 | named fields. `Animation.Dimensions` (`Rect`, 16), `DamageCombatAction.Effects` and `DamageTypes` (`PackedDamageTypes`, 2, stored as the set), `PlayerSetupSettings.Behavior` and `OriginalBehavior` (`SetupPlayerBehavior`, 8, bytes 1 to 3 declared padding). Each moves through its I/O image |
| bit array | 2 sites, 1 property | ascending bit indices. `CustomAbilityList.AbilityBits` is the bits and `AbilityCount` the separate count |
| variable byte array | 1 | `FloodControl.OriginalTerrain`, hex up to version 4 and the changed hexagons of its grid from version 5. It stays a PE-1 `Bytes` pilot on the tree |
| mapped discriminator | 1 | `DiplomaticAction.Kind`, the one-byte kind. The class stays on its case mapping |
| variable blob | 7 | Two sites of the Delphi `TAoWCampaign` stream are the campaign map member (`Campaign.Map`), a nested document on the tree since PE-2c-4 and held as a tree since version 13. The other five are the storage-stream callbacks (`StorageStream` (Delphi `TEStorageStream`), `StorageReader` (Delphi `TEReadStorageStream`), `StorageWriter` (Delphi `TEWriteStorageStream`), and Delphi `TCompareStorageStream` twice, which the port does not have). Since PE-2c-5 the tree and the direct path store the resource payloads in their version 5 shapes |

Declared schema codecs after version 3: `data` 2, `record` 5, `bit-array` 1, `raw-bool` 1, plus `raw` true on 28 `u8`, 1 `i8` and 3 `i32`. `enum` 60, `set` 27, `int-array` 5, `stream` 17, `int-list` 17, `byte-list` 12 and `bit-list` 3 are unchanged. After version 4: `stream` 7 (the resource payloads), `int-list` 25 (3 with `groups`, 1 with `record`), `byte-list` 14 (5 with `enum`) and `bit-list` 3 (all with `indices`). The list and stream figures are declarations, not the inherited uses of the PE-1 census. `AIPlayerControl.DefenseStrengthMultiplier` (Delphi `TAIPlayerControl`) is `float32`, not `data`. After version 5: `stream` 0, `data` 1 (`DiplomaticAction.ActionType`), `float32` 0, `image-sequences` 5, `terrain-list` 1, `ilb` 1, `terrain-grid` 1 and `single` 1. The full site table of the earlier shapes is in the PE-2a status file. The stream callbacks, the map blobs (`OriginalTerrain`, map fields, the campaign map) and the run-length lists are on the tree. Mapped classes and dynamic members are on the tree. `Persist` is the storage method. The C# record structs stay explicit-layout at the I/O boundary. The catalog names the fields. It does not replace the struct with a plain record.

## 12. The game's loads and saves

The six in-scope profiles of `own-formats.md` 1.1 (world maps and saves, tactical maps,
campaigns and campaign saves, the scenario set, hero lists and item lists) load and save through the tree. No
`ReadWrite` runs on these paths.

- An own load reads the document, checks its profile and kind, and runs
  `DocumentValidation.Check` with `FormatMapping.Validators` before any destructive step: a
  `DocumentBackend` read of the root, then the game validators. The first finding refuses and
  leaves the current game and the file as they were (`own-formats.md` 2.7). A document the
  original image can carry is then exported, and `DocumentBackend.Read` reads the root.
  `TreeReader` loads it into the engine. A document the image cannot carry stays valid and has
  no image (section 17).
- An original load imports the file, validates the document the same way and keeps the
  converter's G1 check. `OriginalBackend.Read` then reads the root object of the image the G1
  check passed, and `TreeReader` loads it.
- A save writes the root with `TreeWriter` and `EnginePersistableFactory`, `DocumentBackend.Write`
  writes the document under the profile's root class (with `$class` for a root that stores it,
  the stored class of the object), the boundary adds the container the game writes (`HSM` in CFS
  level 2, a scenario set with its header name), validates the document as a load does,
  serializes it and replaces the file atomically (`own-formats.md` 4.2).
- A preview loads with the preview flag (`CreatePreviewHsm`). A preview of the session cache
  (`own-formats.md` 4.3) holds the validated image, and the original backend reads its tree. A
  document with no image is not cached.
- A map a network host sent loads through `LoadHsmFromStream`. An original image inflates and its
  root goes through `OriginalBackend.Read`. A network host sends an image only, because a map with
  no image is refused before anything is sent.
- A campaign holds its map as the tree of a nested document. `SaveCampaign` writes the tree of the
  live map into `Campaign.Map`, and `LoadCampaignMap` reads the live map from it. A save that fails
  puts the tree back that the campaign held before. The campaign file
  nests it as `Map` (`$container` and `root`), and the root keeps the port-only members.

`GameBoundary` (`src/Formats/GameBoundary.cs`) does the conversion: `PrepareLoad` returns the
validated document and, when the original image can carry it, that image. A document the image
cannot carry leaves the image bytes null and records the export finding. `ReadTree` and
`ReadImageTree` return the tree, `WriteImage` the image of a tree in the profile's container and
`PrepareSave` the document bytes of a tree. `FileBoundary.Open`
(`src/Game/Saves/FileBoundary.cs`) returns the tree of a file. `FileBoundary.Load` returns the
engine image, or null when the document has none, and it never returns the file bytes in that
image's place. A header listing reads the image header or, when there is no image, the header
fields of the validated document. The save and load dialogs read the preview tree. The CRC of an
image is `Engine.GetCRC32` of that image. The CRC of a document with no image is
`Engine.GetCRC32` of the canonical document bytes. A network transfer of a document with no image
refuses through the packet profile and sends nothing. `FileBoundary.Save` takes the object. The engine routines
(`LoadHsm`, `LoadHsmMap`, `CreatePreviewHsm`, `LoadPreviewHsm`, `SaveHsm`, `LoadHss`, `SaveHss`,
`RetrieveFromFile`, `StoreInFile`, `ReadFromFile` and `WriteToFile` with a profile) create the
root by the class id of the tree and load it with `GameEngine.ReadTree` or
`GameEngine.RetrieveFromTree`.

An own campaign save of a representable map holds that map as a nested document without the
engine's compressed bytes, so after a reload the campaign's map stream holds the converter's CFS
bytes, not the game's. A map the image cannot carry reloads as the map's own document bytes.
Only `LoadHsmFromStream` reads that stream. No CRC and no byte comparison reads it. Strict
export of the campaign still refuses the port-only member and names its path.

The gate's save shadow of PE-3-f compared every save of the oracle, frames and scenarios layers
through the tree with the document of the engine image and found no difference. PE-3-g removed
it, with `GameBoundary.ImportObjectImage` and the gate's `AOW_SAVE_SHADOW`.

## 13. Copies, assignments, comparisons and the original object files

PE-3-h moves the last game callers of `ReadWrite` outside the token events and the packets onto
the tree.

- `EngineObject.Assign` (Delphi `TEObject.Assign`) wrote the source with `TEngine.WriteEObject`
  and read that image into the target with `ReadEObject`. It now writes the source with
  `TreeWriter.WriteObject` and loads the tree into the target with `TreeReader.ReadObject`, with
  no image between them. The load runs `MainPersist`, so the target is cleared first and a member
  the source leaves out takes its fallback, as the stream load did. A failure of the load goes to
  the load's handler, and an assignment has none, so the load goes on as `rwEObject` went on.
  `CustomNode.Assign` still clears the node first, and `ObservableNode.Assign` still calls
  `BeginUpdate` and `EndUpdate` around the load.
- `TreeWriter.WriteObject` writes as `rwEObject` with id 0 writes: a failure of the root leaves
  the root out, and the tree is an empty object node, which loads as an object with no stored
  member. A failure inside a nested object still throws, where the stream writer left that
  member out.
- `EngineObject.Copy` creates an object of the class and loads the tree of this one into it the
  same way.
- `EngineObject.Compare` compared the two images. It now compares the two trees with
  `TreeValue.ValueEquals`: the same node kinds and values, with members, items and children in
  the same order. Two objects of one class with equal trees write equal images.
- A tree write changes no owner. The stream write of a reference list made the list the owner of
  each child without one while it wrote, and cleared the owners equal to the list after, so a
  child the list owned ended with no owner. A copy or comparison of an object that holds a
  reference list (a combat logbook's actions, a player's diplomatic actions) now leaves those
  owners as they were. Image sequences draw `Random` at the same points of the load as before.
- The load of a stream callback's payload (`PersistSupport.Int32List`, `ByteList`, `BitList`,
  `ImageSequences`, `TerrainList` and `ImageLibrary`) ignores a failure of the engine's load, as
  `TEReadStorageStream.rwStreamProc` runs the load procedure inside an exception block with an
  empty handler. The object keeps what the load did, and its load goes on.
- The game set files (`TEngine.WriteToFileCRC` and `ReadFromFileCRC`), the system hero and item
  libraries (`Heroes.PFS` and `ITEMS.PFS`) and the e-mail game index (`EmailIn\egames.pfs`,
  `WriteToFile` and `ReadFromFile` without a profile) keep their original format (`own-formats.md`
  1.1). `GameEngine.WriteObjectImage` writes the tree of the object through the original backend
  under its class, inside the outer table of id 0 (`GameBoundary.WriteWrittenObject`), the image
  `WriteEObject` wrote. `GameEngine.ReadObjectImage` reads that image through the original
  backend (`GameBoundary.ReadWrittenObject`) and loads the tree with `TreeReader.ReadObject`. The
  CRC words and their checks are unchanged. The class ids of created objects resolve in the game
  engine table, and in the tactical table for `COMB_RES.PFS`, whose resources are combat classes.
  A structural fault the original backend finds raises before the object changes.
- An in-memory tree names the runtime class of each created object. `EnginePersistableFactory`
  creates the class the engine table holds at that class's id (section 7), so a tactical battle
  unit copied with the battle's combat data comes back as a combat unit in the game's table, as
  the stream copy made it.
- `GameEngine.WriteEngineObject` and `ReadEngineObject` lost their last caller and are deleted.
  `StoreEngineObject` and `RetrieveEngineObject` stay for the packets.

## 14. ReadWrite retired (PE-3-i)

PE-3-i deletes the storage methods family by family, in the order of PE-3-b to PE-3-e. The first
pull request takes the family of PE-3-b, `Game/Units` and `Game/Magic/Abilities`: 41 methods (38
`ReadWrite`, 3 `MainReadWrite` of `ArmyView`, `ItemList` and `UnitList`) go, and the tree methods
of these classes are the only stored form. Each tree method carries the Delphi line of the
method it replaces. No payload stream method lost its last caller: the lists and image sequence
lists of these classes are engine types that the other families still store through the stream.

The storage streams stay for the packets and for the families that still have `ReadWrite`. A
packet stores objects of this family (the army id of several token events, the abilities of a
hero upgrade, the leader of a setup message), and an object of a later family stores them as
created objects and children. So `StorageWriter` and `StorageReader` store an object whose class
is retired through the tree, where they called `MainReadWrite`:

- `EngineObject.StreamRetired` is true when a class of the type's chain declares `PersistFields`
  without `ReadWrite`, `MainPersist` without `MainReadWrite`, or `PersistChildren` without
  `ReadWriteChildren`. A class of a later family that derives from this family (an AI group, the
  cosmagic surgery enchantment) is retired with it, because its base no longer writes through
  the stream.
- The writer writes the object with `TreeWriter.Write` (the preview flag on a partial stream) and
  the original backend under the object's stored class, and puts the image's property table and
  data into the object's own table and buffer, where `MainReadWrite` would have written them.
  The bytes are the bytes the tree's original image holds.
- The reader reads the object's image from the start of its property table to the next larger
  offset of the table that holds it, or to the end of that table's object (the bound the original
  backend gives a stored value), reads it with the original backend and loads the tree with
  `TreeReader.Read`. A failure inside goes to the stream's error handlers. An object the table
  does not hold loads an empty tree, as the stream load of an absent object reads no member.
- The class ids of the created objects inside resolve in the game engine table when it enlists
  the stored class, otherwise in the first table that does.

`TranslateStorageStream` (the stream of `GameEngine.TranslateEngineObject`, which translates the
strings of a loaded map) visits an object of a retired class through its tree methods. It runs
`MainPersist` with `TranslatePersister`, which loads and saves nothing: a string goes through
`TranslateString`, a string list (`PersistSupport.Lines` and `LinesWithValues`) through
`TranslateStrings`, and an object, a created object and the children the node owns go back to the
stream, which visits a class that still has `ReadWrite` through `MainReadWrite`. The stream's mode
is read, text only and translate, and the deleted `ReadWrite` methods visit other members under it
than a save does. The tree methods ask `PersistSupport.Translating` there and keep each condition:
a hero, a face resource, an item graphic, a unit graphics resource and a leadership ability datum
leave out their library names, image library names or external source, an item of a library is
visited only for its owner name and only inside an item library, the library managers visit their
system library in place instead of reading or writing a file, an ability owner visits no ability
data, and the army (its moving flag), the army view (the morale of its units) and the unit
resource (the validation of its abilities) do the work of the read branch, because the mode holds
read. A tree write, a string map and a read back would visit every string the tree holds and run
the load's side effects (the clear, new children, the releases), so the stream does not take that
way.

### 14.1 The world family

The second pull request takes the family of PE-3-c, `Game/World` and its folders and `Game/Draw`: 70
methods (65 `ReadWrite`, 5 `MainReadWrite` of `GameMap`, `GamePack`, `MapContainer`, `MapField` and
`StrategicMap`, none of them a `ReadWriteChildren`) go. Two pairs of payload stream methods lost
their last caller and are deleted: `TerrainList.LoadFromStream` and `SaveToStream`, and
`UnitIndexListCollection.LoadFromStream` and `SaveToStream`. The tree writes the same bytes through
`PersistSupport.TerrainList` and `PersistSupport.UnitIndexListCollection`. The other payloads of
the family (`ByteList`, `Int32List`, `BitList`, `ImageSequenceList` and the ILB library) keep their
stream methods, which other families, the ILB files and the image sequence list itself still call.

The translate stream visits the maps, the game set and their objects when a map or the game set
loads (`GamePack.MainPersist`, `StrategicMap.MainPersist`). The tree methods keep the conditions of
the deleted methods under its mode:

- The game set visits its unit, unit graphics, hero, item graphics and face resources, its spells,
  abilities and texts in place (the text-only branch, ids 111 to 119), where a load or a save reads
  or writes the files beside the scenario set. It links its image sequences and takes the CRC of
  the hexagon sprite set, because the mode holds read.
- A map leaves out its hexagon sprite set's file name, and initializes the set of the name it holds
  when that name is not empty, as the read branch does. A strategic map does not reset its modified
  flag, leaves out its startup and game songs, and sets the editor's error handler on the stream
  when the map is being edited.
- A map level notifies no progress and visits every field. A field visits its stored sprites. A map
  object visits nothing. A text item leaves out its name and a structure resource its sound. A
  player structure resource generates its flag positions, a structure resource calculates its pad
  index and a production item sets its order, because the mode holds read.
- `PersistSupport.ImageSequences`, `TerrainList` and `ImageLibrary` visit nothing, as the stream's
  `rwStreamProc` visits no payload there, so the image sequence list is not reduced and the terrain
  list is not packed.

The map's timer node (`TETimerNode`, class 264) is deleted with `GameMap.Timer`,
`EngineObject.TimerEvent`, the empty override of `UnitHexSprite`, its registration, its schema
class and its name table row. No installed file, oracle input or own document stores the class, and
nothing in the game raised a timer event. The original map's node children are the selection, the
four visibility lists and the timer at slots 0 to 5, so the map container a map creates stores at
slot 6. `GameMap.PersistChildren` gives its child collection a slot table: a child after the
visibility lists stores one slot past its index, and a stored slot after 5 loads one index lower.
The live list holds no placeholder, and the slot in the tree and the original image's id of the
map container stay 6. The document holds the map container itself, as `Map`. Only the tree writes a map (every class of the map chain is retired), so no
writer derives the slot from the list index. An own document never stored the timer, which is
stored and shared and so is never written.

The tests that used the stream as the reference of these families now reach these classes through
the same bridge (`StorageStream.PersistObject`), so their stream side is the tree. What still
proves a retired family: the converter's document of the tree's original image equals the document
backend's document, and the converter's encoding of a document equals the tree's image of the
object the document loads, in the constructed tests and for every instance of the corpus walk.
The walk leaves out its two byte comparisons with the stream's write and load for a retired
class, because both sides are the tree. The oracle compares the game with the native game. A
constructed test proves that a map stores its container at slot 6 on both backends and loads it
back at index 5, and another that the translate stream visits the world classes as the original
did.

### 14.2 The session family

The third pull request takes the family of PE-3-d, `Game/Session`, `Game/Events`, `Game/AI`,
`Game/Magic` without its abilities, `Game/UI`, `Game/Audio` and `EmailGame` of `Game/Net`: 63
methods (62 `ReadWrite` and `EventLogList.MainReadWrite`, none of them a `ReadWriteChildren`) go.
The `ReadWrite` methods of the AI groups and the cosmagic surgery enchantment, dead since their
bases retired in the first pull request, go with them. Two pairs of payload stream methods lost
their last caller and are deleted: `BitList.LoadFromStream` and `SaveToStream` (the player's valid
attack players) and `ImageSequenceList.LoadFromStream` and `SaveToStream` (a spell's cast images).
The tree writes the same bytes through `PersistSupport.BitList` and `PersistSupport.ImageSequences`
over `BitList.SaveImage` and `LoadImage` and `ImageSequenceList.SaveLayers` and `LoadLayers`. The
chain methods of `ImageSequence` and `FrameTableList` stay, because `ImageSequence.Copy` calls them.

This family holds most of what the packets carry. A setup message stores a setup package with its
settings, their remote players and player setups, or a remote player, and a token event stores a
diplomatic action or a global enchantment. The storage streams store each of them through the
tree as section 14 says, and the token events and packets around them keep their `ReadWrite` until
PE-4-a.

The translate stream visits the campaign when it loads and the players, their event logs and the
other objects of a map when a map loads. The tree methods keep the conditions of the deleted
methods under its mode:

- A player leaves out its settings, keeps its view where a save takes the map's view center,
  visits its leader setup where a save in the editor stores the chosen leader, visits its stored
  leader and registers it with the map's hero control, and sets its race, its logbook's player and
  the default of its new relations, because the mode holds read and text only.
- A campaign leaves out its map. A campaign scenario leaves out its name and file name. A world map
  campaign scenario and a campaign page leave out their image library, a race resource its image
  library name, a sound its file name and a song list its songs.
- An event log list brackets the visit with `BeginUpdate` and `EndUpdate` and releases no log. A
  diplomatic action builds its proposal with the translated message. A flood control sizes its
  terrain array, the player relations reset their default and a race resets empty default
  relations, because the mode holds read.

A constructed test proves the visits of a player, an event log list, a diplomatic action, a
campaign page and a sound. Two more send a setup package with its settings and a diplomatic action
token event through `StoreEngineObject` and `RetrieveEngineObject` and compare what arrives with
what was sent, because no gate layer sends a packet end to end.

### 14.3 The combat family and the engine bases

The fourth pull request takes the family of PE-3-e, `Game/Combat` and `Game/Combat/Actions`: 31
`ReadWrite` methods go. With them go the storage methods of the engine base classes that no token
event or packet reaches: `ObservableNode.MainReadWrite` and the `ReadWrite` of
`ControlStyleObject`, `ControlStyleNode`, `EngineNode`, `SortedNode`, `EngineResource`,
`ResourceEditSettings` and `PluginControl`. Every class outside `Game/Commands` and `Game/Net` that
stored through one of them now persists only through the tree. The payload methods
`ByteList.LoadFromStream` and `SaveToStream` lost their last caller (the combat data's leader and
turn order lists and the target list of a multi-target spell) and are deleted. The tree writes the
same bytes through `PersistSupport.ByteList`. `Int32List` keeps its payload methods, which the
token events still call.

Section 15 retires the base storage methods that token events and packets still reached after this family. No class stores through `ReadWrite` after that.

No token event or packet stores an object of the combat family. A battle's logbook reaches the
players as a combat event log in their event logbooks, which the saves store through the tree.

The storage reader now reads more classes through the original backend (every resource list, for
example). Where the image holds a class id that the stored class's engine table does not hold, the
reader fails as `TEngine.CreateEObject` fails, with "Unregistered E-ClassID found". The original
read the other children of such a list and skipped the unknown one. The original backend reads the
whole image or nothing, so the bridge loads nothing of that object. No packet holds such an
object. The original backend's game table does not hold a tactical battle unit, so the bridge
refuses to store combat data that holds one, where the original `ReadWrite` stored it under the
combat unit's class id. No packet holds combat data, and a logbook's copy of the battle's data
holds combat units (section 13).

The translate stream visits the combat data, logbooks, battles and the units of a battle through
the tree methods. They keep the conditions of the deleted methods under its mode: a combat object
clears its activated flag, because the mode holds read, the resource edit settings leave out their
editors (text only), and the plug-in control leaves out its plug-ins (translate), so a
translated name does not reach the check of the plug-in list. A combat unit visits its troop in place,
as the original's translate branch does.

A constructed test proves the visits of a combat unit, combat data, an action, the resource edit
settings and the plug-in control. Another sends a combat logbook with its data, a unit, a player
and an action through `StoreEngineObject` and `RetrieveEngineObject` and compares what arrives with
what was sent.

After this pull request only the token events and the packets use the storage streams. What
PE-4-a still needs from them: `StorageWriter` and `StorageReader` for the packets that
`PlayerCommunicator` and `SetupControl` send through `StoreEngineObject` and
`RetrieveEngineObject`, the bridge (`EngineObject.StreamRetired`, `StorageStream.PersistObject` and
the `PersistTree` of the writer and the reader) for the retired objects inside them (an army id, a
diplomatic action, a global enchantment, a production item, an animation, a hero's abilities, a
setup package with its settings), and `TranslateStorageStream` for `GameEngine.TranslateEngineObject`.
Once the token events and the packets have tree methods, every class is retired, the five base
methods and `StreamRetired` go, the packets go through the original backend with the packet's
class table, and the translate stream visits only through `TranslatePersister`, which then needs
the stream only for its translate methods.

## 15. Token events and packets (PE-4-a)

PE-4-a puts the token events (`Game/Commands`) and the packets (`Game/Net`) on the tree and
deletes the storage streams.

The generator wrote `PersistFields` for 46 storage methods. Two were already on the tree and came
out the same (`TokenEvent`, `ChangeGlobalMagicTokenEvent`). `EmailGame` already had `PersistFields`
and no storage method. Two methods the generator refused are written by hand. `MoveTokenEvent`
stores `Path` as an integer list of `MapCoordinate` through the path step image.
`UnitSpellTokenEvent` stores `TargetUnitIds` as an integer list, `SpellData` as an integer array
and `TargetPlayer` as a byte.

A constructed packet of every token event class and every packet class wrote the same bytes as
its `ReadWrite` and read back equal, before those methods were deleted. After the deletion the
same tests compare the tree with the original backend and with a load of the packet.

`StoreEngineObject` and `RetrieveEngineObject` write and read through the tree and
`OriginalBackend`, with the packet's class table. The stream resolved the class ids inside
through the engine that owned the stream. That engine registered the combat classes, and the
tactical table holds those classes and every class of the strategic table, at the same ids, so a
class enlisted in the tactical table uses it. A class enlisted in no table uses the strategic
table, and any other class uses the first table it lists. The class id is the live `EngineClass.ClassId`.
The outer property id is 0, which is the image the storage writer wrote for a created object. A
null object writes class id 0 inside that table. A failure of the root writes one zero byte. A
failure inside a nested object throws and the packet is not written. `PlayerCommunicator` and
`SetupControl` send and receive through these two methods, so the bytes on the wire stay the same.
Several classes share class id 80. A load uses the engine class table, and a class that is not the
one registered at that id is not read back as its own type.

`ReadWrite`, `MainReadWrite` and `ReadWriteChildren` are deleted, including
`EngineObject.ReadWrite`, `EngineObject.MainReadWrite`, `CustomNode.MainReadWrite`,
`CustomNode.ReadWriteChildren` and `ReferenceNode.ReadWriteChildren`. `StorageReader`,
`StorageWriter`, `StorageStream`, the bridge, `EngineObject.StreamRetired` and
`StorageModeElement` are deleted. `StringsToStreamEx`, `StringsFromStreamEx` and
`RtlUnit.TransferRecord` are deleted. `LinesWithObjects` of the stream classes went with them.
`IPersister.LinesWithObjects` stays.

The collection class `Int32List` is gone (issue 456). `LoadFromStream` and `SaveToStream` went with
it. The persister method `Int32List` writes the canonical runs of `TIntegerList`. `UnitIndexList`
is a list of integers and its default, and the unit index list tests compare the tree with an image
they build. `PathStepList` keeps its payload methods for
the same reason. `ProductionTokenEvent.X`, `Y` and `MapLevel` stay fields, because
`ProductionControl.CreateProductionTokenEvent` passes them to `GetLocation` as `out` arguments.

Map translation no longer uses a storage stream. `TranslateVisit` walks an object through
`MainPersist` and `TranslatePersister`. `TranslateTextStream` derives from it and rewrites strings
through the dictionary. The visit is not a load, so nothing clears and a reference list releases
nothing. The visit reports a failure as "Error reading object" and rethrows unless the handler
continues. The German language frames prove the strings it rewrites.

105 token event fields lost the `ref` use that kept them fields. 103 became properties with the
same names. Five of them take a private setter and four a protected setter, and the rest a public
setter. `TokenEvent._tokenCounter` and `SyncTokenEvent._syncValue` became private, and the
references outside their types go through `TokenCounter` and `SyncValue`, which already stored
them. Sixteen private fields stay private, and the local `location` of four token events stays a
local.

No own-document shape changes. The stored names are the same literals. An own save written before
this step loads after it.

PE-4-b (section 16) is the transport profile of this write. The bytes of a packet the legacy
image carries stay the bytes this section pinned.

## 16. Transport apart from disk (PE-4-b)

A packet and an own document use one schema. `FormatSchema` (`schema.json`) is the class table.
`SchemaClass` holds the names, the parents, the codecs and the stored ids. `PacketClassTable`
picks the engine table of that schema for the class ids inside a packet. The tactical table
holds the combat classes and every class of the strategic table at the same ids, so a class
enlisted there uses `tactical`. A class enlisted in no table uses `game`. Any other class uses
the first table it lists. A second copy of the classes drifts from those names and codecs.

The difference is the profile of the write. `EncodeContext.Profile` names the use. A disk image
uses the engine name. `GameBoundary.WritePacket` writes the object under the profile `packet`
(`TransportProfile.Name`), and the outer property table uses the same name. That name is the
transport profile. It is the packet use of the disk schema. `FileProfile.All` holds the disk
containers, and a packet has no file container.

`TransportProfile.Carries` is the rule of every original image. A present member whose stored
id, data id or dynamic minimum is `0x40000000` or higher is port state or mod state
(own-formats.md 6.2). The own document stores it through `DocumentBackend`. The original image
refuses it with `E_UNREPRESENTABLE` and the member's document path. `WritePacket` returns no
bytes, and `GameFiles.Export` writes no file. An absent member holds no state. The image omits
it. A list longer than a fixed array's count is refused by that array's codec with the path.
The message says that export does not truncate. A member the class does not declare, a value
outside its stored range and a codec the image does not store are refused with the path by the
same image write.

PE-5-a adds the first port-range member on a product class (section 17). The packet tests still
build a `TokenEvent` through a schema, with a port-range integer, a nested port-range integer,
a mod-range integer and a fixed array of two. The packet refuses the port member and names
`root.PortState`. It refuses the nested member and names `root.Detail.Note`. It refuses the mod
member and names `root.ModState`. The own document keeps each integer. The same packet write
refuses three scores and names `root.Scores`. The disk image refuses that port member and those
three scores the same way, and the own document reads the three scores back. A token event that
holds only `TokenCounter` writes the same object bytes under the profile as it writes on the
disk image path, and the schema of that event still declares the port member.

The wire bytes of every packet the adapter carries today stay the bytes section 15 pinned. The
profile changes no codec and no class table.

This is the legacy packet adapter of own-formats.md 6.3 step 4. `docs/specs/networking.md`
replaces it. This specification does not define that file.

## 17. Port-only state

Property ids from `0x40000000` through `0x4FFFFFFF` are port features. The own document stores
a present member in that range. `DocumentValidation.Run` reads the document through
`DocumentBackend` after the profile checks the root class, so a document that holds the member
is valid. `GameFiles.Export`, the disk image and the packet image refuse the member when it
holds state, with `E_UNREPRESENTABLE` and the member's path. A load accepts the member's
absence. A document whose `$version` is not the current version does not load.

Version 10 stores four more members. `AIGroup.Status` is id `1073741825`, the set `AIGroupStatusElement`. `HeroControl.HeroOrder` is id `1073741826`. `Player.StructureOrder` is id `1073741827`. `AIGroup.UnitOrder` is id `1073741828`. Each has projection `drop`. Strict export still refuses a present one. `--allow-lossy` drops it, names `Class.Member` and returns exit code 3. An empty id list is absent. `Player.HeroesOrder` is the exception. Version 11 writes it for every player, and an empty list is stored. A stored empty list and an absent member differ. `Status` is stored even when empty. Ids `1073741829` and `1073741830` are reserved in version 10 and that version does not write them. Version 11 writes them, plus `UnitControl.UnitOrder` (`1073741831`), `Player.GroupOrder` (`1073741832`), `Player.ArmyOrder` (`1073741833`) and `Army.IndependentRelation` (`1073741834`). The relation is absent at default -1, and `Army.Clear` restores that default before assignment into a reused army. Version 12 also writes `ArmyInfoEventLog.Triggers` (`1073741835`), the set `ExecuteTrigger` with projection `drop`. It is absent when it holds all three triggers. A document of another `$version` does not load.

The first member is `PrisonersArmy.Items` (Delphi `TPrisonersArmy`), id `1073741824`
(`0x40000000`), an `ItemList`. A dungeon combat leaves leftover items there, and they stay after a combat that is not
won (deviations.md section 171). No stored property held them, and a save and a load lost them. `PrisonersArmy.PersistFields` stores the list when
it loads or when the list holds an item. An empty list is absent. A dungeon combat that leaves
an item writes the list, and that save is reachable in unmodded play. The load keeps the
document and has no engine image. A campaign save nests the current map, so the same list comes
back from the campaign. Strict export of the campaign refuses the list and names the path. A
campaign whose map the image can carry is unchanged. The save and load dialogs read the preview tree. A header
listing reads the document's header. The CRC form over an image is 0 only for a refused file. For
this document the input is the canonical document bytes. A network transfer refuses through the
packet profile and sends no bytes. A list that holds an item comes back from the own document.
Strict export and the packet refuse that list and name the path.

No fixed array in the game grows past its original count. The five schema integer arrays stay
the original length (`ArmyView.UnitConcealment`, `ArmyView.MoraleValues`,
`GlobalMagicControl.DoubleSphereManaCount` and two on `SpellData`). Growing one changes the
bytes unmodded play writes. The extended-array proof builds a fixed array of count 2 through
`FormatSchema.Load`, stores three values, reads those three back from the own document and sees
the disk image refuse the list with `E_RANGE` at `root.Scores`. The message says that export
does not truncate.

Own formats are not stable yet. The migration chain from an older own document is dropped (user decision): when a format changes, the playtest saves are upgraded instead. There is no pinned schema and no `versions.json` history for a migration. The hash in `versions.json` is the hash of the current schema, which holds `PrisonersArmy.Items`. A save written before that member existed has no port-only member and still loads when the list is absent. A save that stores the list is an unknown member on a schema from before the member.

## 18. The stable interface

`PersistenceInventoryTests` reads the built assemblies that hold `OriginalBackend`, `PersistSupport` and `GameEngine`. The engine persistence types live in `Aow.Game`. It fails when a method outside the allowed sites calls `OriginalBackend`, or calls `ImageTree` from outside the original codecs in `Aow.Formats.Original`. The allowed sites are named in that test, each with its reason:

- `GameBoundary.ReadImageTree` imports an original image the game already holds.
- `GameBoundary.WriteImage` exports the original image of a map the image can carry.
- `GameBoundary.WritePacket` and `GameBoundary.ReadPacket` are the packet adapter.
- `GameBoundary.WriteWrittenObject` and `GameBoundary.ReadWrittenObject` read and write the original files of section 13.
- `PersistSupport.BitListOverRead` rebuilds the bytes a bit-list load from a document reads past the stored bits, inside the owner, on a load that emulates the original. It writes no file.

The same test fails when a public member of `Aow.Formats.Tree` exposes a stored id (`Id`, `PropertyId`, `ClassId` or `ReservedId`), a storage width (a `Width` on a type with no `Height`), a raw image (`Image` or `Data` as bytes, or an integral `Mask`) or residue (`Residue` or `Reserved`). A grid's `Width` stays, because `Height` is beside it. `BitListImage.Bits` stays, because the engine reads the bit bytes by that name. The same rule fails when `Game` or `Engine` uses such a member. A planted call and a planted public id, both in the test project, are found by the same scan.

## Appendix. Step record

This file states the layer as it is. Steps 1 to 4 of the exit are done. Of step 5, port-only state, the extended array, document validation and the inventory are done. The migration chain is dropped, because own formats are not stable yet.
