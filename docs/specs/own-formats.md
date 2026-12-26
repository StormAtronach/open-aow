# Own save and map formats (milestone 9.7)

State: implemented, 2026-11-06. Revised 2026-10-30 with second-opinion findings F1 to F12,
roadmap amendments and the transition decision. The
review's product snapshot is `main` at `41dd67a7e3958181bda692c5fa50144bfa2e3e30`. Each step
records its actual base. The census is reconciled after C10 before the game switches.

Implemented. The 9.7-0 census ran on 2026-10-30. Step 9.7-1 (formats library, converter
and `aowconv`) merged on 2026-11-05 (PR #94), the oracle adapter 9.7-2 the same day, and
the game switch 9.7-3 on 2026-11-06 (PR #111, main `fb52e0c`). Step 9.7-4 read this document
against the code of `fb52e0c` and the gate run on its tree: sections 1 to 6 name the code as it
is, with the deviations of the briefs written in place, section 7 records the briefs, section 8
stays the disposition of the second opinion, and section 9 holds the result and its evidence.

Covers `docs/milestones.md` row 9.7, `docs/design.md` sections 5 and 9 and
`docs/specs/persistence.md`. The user's decisions stand: canonical JSON as the
primary save and map format, always pretty printed for hand editing, map field
rows as arrays on single lines, and conversion without creating game objects.
The original extensions of 9.7 gave way on 2026-11-06 to own extensions, an `o` before the
original one (the user's decision, 1.1, 2.9 and 4.2). The original-format image ships as a transitional engine
backend. Section 6 defines its cost and exit, completed at the latest before any
persistence interface becomes stable mod API in milestone 10.

New milestone row. Work: "Versioned, canonical JSON saves and maps, written pretty
printed, original-format import and export, and the gate through a strict converter".
Done: "All in-scope corpus files satisfy G1, original-representable canonical
documents satisfy G2, own documents satisfy G-own, the game writes JSON for the
in-scope families, and O3 and the scenarios layer hold through strict export".
G1 compares CFS headers and inflated payloads, or exact non-CFS files, as section
3.3 defines. It does not promise identical outer compressed bytes.

## 1. Scope and evidence

### 1.1 File profiles

`GameFiles` takes an explicit profile from each caller. It selects the original
container, engine class table, allowed root family, header and checksum rules,
and document kind. An extension alone does not establish a profile.

Six original profiles exist (`FileProfile.All` in `src/Formats/Original/FileProfile.cs`), six instances of four
virtual profile classes, so a new profile joins without a switch. The kinds are the eight of the
table. A `.hsm` file names its profile through the root class id of its HSM header
(`GameFiles.ProfileFor`): a `AoWHSMap` (Delphi `TAoWHSMap`) root is `world-hsm`, a `CombatMap` (Delphi `TAoWCombatMap`) root is
`tactical-hsm`.

Each kind owns two extensions (`DocumentKind` in `src/Formats/DocumentKind.cs`): the original
one and its own one, an `o` before the original. A profile holds kinds with different extensions,
so the kind, not the profile, owns both. `FileProfile.AllKinds` lists the kind names in the
order of `DocumentKind.All`, and `GameFiles.KindForExtension` asks the kinds for either form.

| family | extension and kind | own extension | profile | engine table and root | 9.7 status |
| --- | --- | --- | --- | --- | --- |
| World saves | `.asg`, `save` | `.oasg` | `world-hsm` | game, `StrategicMap` (Delphi `TAoWHSMap`), HSM header, CFS or raw | Convert. The game writes JSON |
| Custom maps | `.hsm`, `map` | `.ohsm` | `world-hsm` | game, `StrategicMap`, HSM header, CFS or raw | Convert. The game has no map writer, since the editor is out of scope |
| Tactical maps | `.hsm` in `TCMaps`, `map` | `.ohsm` | `tactical-hsm` | tactical, `CombatMap`, HSM header, CFS or raw | Convert with tactical registration context |
| Campaign maps | `.csm`, `campaign-map` | `.ocsm` | `world-hsm` | game, `StrategicMap`, HSM header, CFS or raw | Convert |
| Campaign definitions | `.cam`, `campaign` | `.ocam` | `campaign` | campaign, `Campaign` (Delphi `TAoWCampaign`), stored object with class identity | Convert |
| Campaign saves | `.acg`, `campaign-save` | `.oacg` | `campaign` | campaign, `Campaign`, with an optional embedded compressed HSM image | Convert. The game writes JSON |
| Scenario sets | `.hss`, `scenario-set` | `.ohss` | `scenario-set` | game, `AoWHSSet` (Delphi `TAoWHSSet`), 52-byte HSS header, object body and trailing CRC-32 | Convert this file, not its external resources. `SaveHss` takes the profile and has no caller in the product |
| Hero lists | `.ahl`, `hero-list` | `.oahl` | `hero-list` | game, `HeroLibrary` (Delphi `THeroLibrary`), written object without class id | Convert. The game writes JSON |
| Item lists | `.ail`, `item-list` | `.oail` | `item-list` | game, `ItemLibrary` (Delphi `TItemLibrary`), written object without class id | Convert. The game writes JSON |
| Game-set resources | 12 shipped `.pfs` files | none | none | written objects, CRC-wrapped objects and separate `GENERAL.PFS` flag/string layout | Inventory only, original paths retained until milestone 10 |
| E-mail game index | `EmailIn/egames.pfs` | none | none | written object and external CRC bookkeeping | Inventory only, original path retained |

The census fixes exact root types, headers, checksums, read entries and write
entries from code. Unclassified entries block the switch. Redirecting generic
`ReadFromFile`, `WriteToFile` or CRC methods never implicitly converts excluded
PFS files. Their callers retain original byte behavior and rules CRC calculations.
In the code the game set loads through `ReadFromFileCrc` and `WriteToFileCrc`
(`AoWE.cs`), which take no profile and never reach the file boundary of 4.1.

ILB images, dictionaries, settings, network packets, localization exports and
other assets are outside 9.7. Editor and networking features retain their own
milestones. Existing in-scope writers emit JSON even without an editor. Preview
and listing understand both formats for in-scope profiles.

### 1.2 Code evidence

The numbered protocol includes conditional properties, dynamic ranges, records
and callbacks. At the review snapshot, `HSEngine.MapFields.cs:57-90` adapts dimensions
to bytes and writes fields sequentially in property 6. `Engine.cs:12531` reads
fixed byte counts for `rwData`. Some payload readers swallow exceptions, and
`rwChildren` places `csKeepIndex` children at stored slots. Validation precedes them.

`AoWE.cs:94472-94490` stores campaign map bytes and a size. `SaveCampaign` fills
them through `SaveHsmToStream`. Nested compressed bytes belong to the outer
campaign's exact payload. `Engine.cs:14629-14651` and recovered
`Engine.pas:2185-2206` store `rwStrings` as byte length plus text block. The
count-of-prefixed-strings description in product persistence section 1.4 was stale until 9.7-4
corrected it.

The independent comparator is an external Python `ModelReader`, backed by
recovery metadata rather than the product codec. Its public reader requires an
HSM header. Native load itself changes state, as persistence M1b records.
Conversion never invokes that load or constructs a game object.

### 1.3 Census and pinned corpus

The old baseline is 556 physical files: 23 custom maps, 41 campaign maps, 2 campaign
definitions, `Release/Release.hss`, 2 release hero lists, 4 saves, 59 tactical maps,
7 oracle inputs and 417 native autosaves in the oracle archive (`AOW_ORACLE_ROOT`). These are census
inputs, not verified completion evidence. The 417 native archive saves and 177
behavior-gate saves have separate provenance and counts.

Step 9.7-0 writes a JSON census and Markdown summary. It pins
source-relative identity, kind, profile, size, SHA-256 and provenance. Physical
files, nested objects and synthetic fixtures have separate counts. Excluded PFS
files and their callers are inventoried, not counted as conversion passes.
Verification never silently refreshes the accepted manifest from checked inputs.

Add coverage for missing families and encodings: empty and nonempty hero and item
lists, a nonempty campaign save, nested CFS, levels 0 to 3, raw HSM, HSS headers
and checksum failures, truncation, unknown classes and properties, present defaults,
stored nulls and every layout case of section 2.5. Synthetic fixtures supplement
original files with separate counts. No game data enters the product repository.

The accepted census pins 766 files: the 556 in scope, equal to the baseline (delta 0), and 210
inventory only (the 12 shipped PFS files and 198 rebuilt archive saves). By profile and kind the
556 are `world-hsm` 492 (`save` 428, `campaign-map` 41, `map` 23), `tactical-hsm` 59,
`campaign` 2, `hero-list` 2 and `scenario-set` 1. No original item list or campaign save exists in
the install or the oracle, so those families and the encodings above are synthetic fixtures of
`aowconv check` (`src/Convert/FixtureCases.cs`, 85 cases at the gate). The census was refreshed
over the product tree of each later brief with the census refresh tool and reviewed against the
accepted one. The last refresh is over tree `89a686b`, the tree of main `fb52e0c`, and its corpus
pins are unchanged.

Every persistence site has a rule or named exclusion. Inventory inheritance,
literal/computed ids, dynamic ranges, conditional calls, storage modes,
`OpenPropertyStream`, callbacks, raw byte counts, embedded class resolution, direct
table reads and all oracle file readers. Identify overlaps, floating-point fields
and opaque payload boundaries and reference content. A literal-id grep is insufficient.

## 2. The own format

### 2.1 Encoding and formatting

Own documents are UTF-8 without a BOM, LF endings, two-space indentation and one
final LF. Both writers always emit pretty printed, uncompressed JSON. Members
occupy separate lines and ordinary objects and arrays expand. Empty containers
are `{}` and `[]`. Readers accept bounded user-compressed gzip documents. No
writer emits gzip.

There are three formatting exceptions. The first is a list of numbers, booleans and names. It takes
one line where the whole line stays within 100 columns, and a longer list is filled into lines of
up to 100 columns. A string that is empty or has white space in it is a text and not a name, so a
list that holds one keeps one item per line:

```json
"TurnOrder": [1, 4, 2],
"AIValidAttackPlayers": [1, 2, 3, 5, 8]
```

The second exception is a row of a map level (2.3, levels). Each row of a layer, of a picture and
of the cells of a tactical map takes one line, with compact values inside and one space after
colons and commas. The third is the legend of a layer, with one kind on each line. The writer
(`src/Formats/Json/JsonWriter.cs`) knows these lists by the names of their members: `Rows`,
`Viewed`, `Cells`, `MoveMarks`, the members of `Explored`, and `Legend`. So a parsed document
writes back canonically without marks of the decoder.

Integers use invariant decimal without leading plus signs or zeroes. Integer
negative zero normalizes to `0`. Hex has lowercase digits and even length. Strings
escape quotes, backslashes and controls, using standard short escapes for
backspace, tab, LF, form feed and CR, and lowercase Unicode escapes for other
controls and U+007F to U+009F. Other valid characters remain literal UTF-8. Unpaired
surrogates fail. Floating-point payloads use exact bits as section 2.3 specifies. From version 5
a single that a number carries exactly is a JSON number, and a number with a fraction or an
exponent keeps its text in the document. Only the codec of a single accepts such a number.

### 2.2 Envelope, schema and names

```json
{
  "$format": "OpenAoW",
  "$version": 16,
  "$kind": "save",
  "$container": {
    "profile": "world-hsm",
    "compression": "cfs",
    "level": 2
  },
  "root": {
    "$class": "StrategicMap",
    "Day": 12,
    "DefendersSeed": 123456789,
    "InitialRandomSeed": 123456789
  }
}
```

This illustrates the envelope, not a complete playable save. Kinds come from
section 1.1. Both writers always emit `$container`. Its profile identifies container
and engine context. `compression` is `cfs` or `none`. `level` exists only for CFS
and is 0, 1, 2 or 3. Raw HSM and CFS level 0 remain distinct. New game HSM images
use CFS level 2. Unwrapped profiles use `none`.

Profiles specify further named header fields under `header`, with identical
presence rules in both writers. Fields read by previews or logic remain visible.
Header extensions, HSM reserved bytes and HSS header tail bytes are ignored on
import and written as 0 on export (2.5).
Derived checksums are recomputed, not independently editable. Import verifies them.
An HSM header has no `header` member in the document: its 4 reserved bytes at offset 8 are
constant 0 (ignored on import, written as 0 on export). A scenario set has `header.Name`, the
set name of up to 40 bytes. Its name tail and padding bytes (10 plus name length through 51)
are ignored on import and written as 0 on export, and the HSS CRC-32 is recomputed on export.

`src/Formats/schema.json` is embedded source. The census proposal is reviewed
against call sites before acceptance, then hand-owned. Classes record stable
names, parents and per-engine id mappings. Properties record names, legacy ids,
codecs, size rules, call conditions, storage modes, absence/default/presence rules,
record fields and canonical ordinals. Objects specify allowed families. Reference
properties and list/record elements name domains, null sentinels and missing-target
rules.

What version 1 holds, and versions 2 and 3 keep: 970 classes, generated once from the 9.7-0 census
proposal, the class baseline `src/Game.Tests/EClassBaseline.json`, registration reachability and
corpus order evidence, then hand-owned. A class records
its name, class id, parent, the engine tables that enlist it (game, tactical, campaign) and,
for three classes whose corpus order differs from inherited `ReadWrite` order (`StrategicMap`,
`Hero` (Delphi `THero`), `Leader` (Delphi `TLeader`)), an explicit order. A property records its name, id, codec and, where they
apply, its size, its object class or family, its callback payload, its dynamic id range and its
slot base. Since version 6 (issue 230) a property's name is the name of the C# member its storage
call reads and writes, following the .NET identifier guide (`Id`, whole words). A member that no
single C# member binds, such as an array element (`UnitResource.SilverRankAbilities` is
`Abilities[Unit.Rank.Silver]`), a local the storage method copies, or a second copy of one member
(`StrategicMap.HeroControlCopy`),
says what it holds. `StoredNameBindingTests` pins the rule. No property keeps an earlier name.
Since version 13 the schema also states the facts that the document leaves out (2.3): the `default`
of a member whose default is not zero, `written` for a member that the document always shows,
`optional` for a member whose absence is not its default, `unstored` for a member that the original
leaves out at its default although it stores the default of other members of the kind, `stored`
for one that it stores at its default because it leaves out the zero, `classFact`
for a member that is a fact of the class, `slots` and `list` for the children of a class, `place`
for a number that packs a map position, and `fill` and `count` for a list. Since version 14
`computed` names the rule that gives a member which the document leaves out because the rest of
the document says it, and `names` lists the names of the values of a number. A class can also list
legacy ids under `skippedIds` (`StrategicMap` lists `[57]`): binary readers ignore those ids and
never write them, while every other undeclared id is refused. Version 1 annotates no reference
domain in the schema. The unit validators of 2.7 name the one domain the game checks
(`player-slot`), and the census marks the other reference candidates for review. Two classes carry
case tables (2.3). `legacyShapes` holds the one named legacy rule, `LEGACY_VALLEY01_SPRITE`
(section 9).

`src/Formats/versions.json` pins the current version (16) with the schema's SHA-256
`ea88af052d0cac98fccf82c9268eb7f9618d7d56b6406cbfffca8d97792e3307`, the codec contracts of that
version (`property-table-2`, `cfs-1`, `hsm-header-2`, `hss-header-2`, `stored-object-1`, `written-object-1`, `cp1252-frozen-1`, `enum-1`, `set-1`, `int-array-1`, `record-2`, `bit-array-3`, `raw-1`, `list-element-2`, `grouped-list-2`, `bit-list-3`, `single-1`, `terrain-list-1`, `terrain-grid-1`, `ilb-2`, `image-sequences-2`, `fixed-slot-2`, `coordinate-2`) and the mapping
contracts `DiplomaticProposal-2` and `ProductionOrder-2`. `unitMappings` names the persisted
classes whose game load needs a unit mapping (`Altar`, `City`, `DiplomaticAction`, `Fire`, `GamePack`, `Hero`, `HolyGround`, `MapContainer`,
`PoisonPlant`, `ProductionItem`, `ProductionSettings`, `RaisedMountain`, `Resource`, `Spell`, `StrategicMap`, `UnholyGround`, `UnitEnchantmentAbilityData`, `UnitResource`). `flatMappings`, the kind classes that keep a flat mapping, is
empty. `SchemaTests` fails when the current schema's hash differs from the pinned one. The file
holds no earlier version: own formats are not stable yet (2.6).

Versions 2 to 5 reannotated properties of version 1 in place: the enum, set and fixed integer
array properties (version 2), the record, bit-array and raw primitive properties (version 3), the
list properties with their `enum`, `record` and `domain` annotations (version 4), and the resource
payloads with the fixed dynamic members' `$slot` (version 5). Twenty-seven list properties carry
`domain`, the reference domain of their values (`unit-id`, `unit-resource-index`, `spell-id`,
`player-slot` and the like). A domain is an annotation: no value and no check depends on it yet.
No property is `stream` or `float32`, and `DiplomaticAction.Kind` is the one `data` property, on
its case mapping. Version 6 renames the members to their C# names (issue 230) and, in place,
stores each map position as one `coordinate` member (issue 202). The original image keeps one
entry per present component at the same ids, a present zero included, and writes nothing for an
empty coordinate. The document stores one object `{X, Y, MapLevel}`, omits a zero component and
omits an empty member. Width 1 is an unsigned byte, the two's complement of an `sbyte`. Width 4
is a signed 32-bit integer in the own document. Only `Player.View` uses that full width. Every other coordinate of width 4 is refused outside -128 to 127. The original image refuses such a component of `Player.View` as unrepresentable, and the own document stays loadable without an original image.
`NegotiateRequestEventLog.Hex` is that member, because its parent `JoinEventLog` already stores
a packed `Location` integer. Packed location words stay one `i32`: `ArmyId`, `JoinEventLog`,
`GlobalTargetSpellTokenEvent`, `PlayerMagicEventLog` and `AIGroup.TargetLocation`. A cleared
`TargetLocation` is the integer -1, and a location keeps a zero fourth byte. The change adds the `coordinate` codec
and leaves every original image id in place. Version 7 (issue 192 follow-up) removes `$reserved`
and `$residue`, drops `$container.header` on HSM files, adds declared record padding on
`SetupPlayerBehavior`, keeps ability bits past `AbilityCount` as ordinary bit-array indices,
checks `TBitList` tail bits against the list's default bit, and replaces mapped-case `$residue`
with constant-0 rules (`refuse` on `schema.json` cases where the original reader acts on the
unused member, ignore elsewhere). Version 8 (issue 192 follow-up) removes `$layout`, normalizes
ILB header bytes 5 to 7 and 16-bit RLE sprite reserved dwords to 0 inside `$ilb`, drops HSS
header tail bytes and header extensions on export, removes `StrategicMap.UnknownProperty57` in
favor of `skippedIds: [57]` on `StrategicMap`, and moves G1 to canonical export compared against
originals outside declared per-format don't-care rules. Version 9 (issue 363) renames the four
Cosmetic Surgery schema classes to the game's Cosmagic Surgery names. Own formats are not stable yet, so the schema hash moves with
the file and no older document shape loads. The original bytes do not change.

Version 13 (issue 466) changes the form of the document and no value of the game. The names of
the original storage leave it: `Children`, `ControlStyle`, `default`, `items` and `$slot` go, a
member at its default is left out, a map position is `[x, y]`, and what only an exact original
image needs moves to `$original` (2.3 and 2.4). The persistence tree and the original image are
the same as in version 12.

Version 14 (issue 466) changes the form again and no value of the game. A value that the original
stores a second time leaves the document, and one rule computes it (2.3, computed members). The
number of items in a ruin is `Loot` with five names. The persistence tree and the original image
are the same as in version 13.

Version 15 (issue 674) gives two counters a stricter meaning (`deviations.md` section 276).
`UnitControl.NextUnitId` is the next id that no unit had, so it is also above the ids of dead units
that an event or a group names. A file that says less, from the original or an edit, is corrected at
the load by its living units.
`GlobalMagicControl.NextEnchantmentId` starts at 1 and is always written. An enchantment of the
world or of a city has an id above 0. One that has none, from an original file or an edit, gets the
next id at the load.

Version 16 (issue 466) writes the cells of a map level as layers, pictures and a list of things (2.3,
levels), and names the levels of a map. The class of a map and of a level is left out where it is
the usual one. The move marks of the cells are computed. The persistence tree and the original
image are the same as in version 15.

Class names are the C# names, member names the names of the C# members they bind, and record
fields and enum members their C# names. A type row of `names.csv` can pin a stored class name
that stays while the C# name changes. The ownership-tree classes pin `ECustomNode`, `ENode`,
`EReferenceNode`, `EChangeNotifyNode`, `EChangeNotifyEventList`, `ESortNode`, `EInverseSortNode`,
`ECustomOwner`, `EControlStyleNode`, `EControlStyleInverseSortNode`, `EResourceList` and
`PlayerList`. A C# rename of a class with no pin renames the stored name and bumps the version.
A pinned class keeps its stored name, so the rename leaves own documents and the schema class
names as they are. Cases use explicit registration keys, not
`Type.Name`. Descriptors differ from per-engine enlistment. Resolve ids through
the profile's actual engine table and reject ambiguity. Completeness checks invoke
no creation delegates and demand no global id uniqueness across all descriptors.
Ordinary members use names. Opaque compatibility bytes and unknown-case payloads
retain numbers where lossless conversion requires them.

### 2.3 Values and presence

These rules hold since version 13. The table below them names the value of each operation.

- **Default.** A member at its default is left out. The default is zero, `false`, the empty
  text, the first name of an enum, an empty list, `null` or the empty object, or the `default`
  of the schema (such as -1 for `Hero.LibraryId`). Five members are always written, because
  their default is a number of the rules of the game and not "nothing": `Leader.SpherePicksMax`,
  `StrategicMap.SphereCount`, `PlayerMagicControl.ResearchPercentage`, `AIGroupManager.NextId`
  and `GlobalMagicControl.NextEnchantmentId`. A member that only the port stores is written whenever it is stored,
  since its absence has a meaning of its own (6.2). The schema marks two members of the original
  with the same rule as `optional`: a scenario set without the `SystemLibrary` of its hero or item
  libraries takes them from `Heroes.PFS` and `ITEMS.PFS`.
- **Lists of values.** A list of numbers, names or bits is an array. The value that a read past
  the end returns is a fact of the member (`fill`). A file with another value has it in `$original`.
- **Children.** The children of a node stand in the member that `list` of the class names, such
  as `Units`, `Levels`, `Groups`, `Races` or `Heroes`, and in `Items` where the class names
  none. A member whose object holds only children is the list itself, so a map has
  `"Players": [...]`.
- **Class facts.** `ControlStyle` follows from the class. A document that states it is refused.
- **Computed members.** Some values of the original repeat what the rest of the file says. The
  document leaves them out, and a document that states one is refused with `E_COMPUTED`. So a
  document cannot contradict itself in them, and an edit has one place. The table below names
  them. `ComputedRule` holds one class for each rule, and the load, the export and the validation
  call the same method. An original file whose stored value is another one than the computed one is
  refused with both values. The save of a running game writes the computed value and names the
  difference in the log, because a player loses more by a game that cannot be saved.
- **Names of a number.** `ItemExplorationSite.ItemCount` stands as `Loot`: `Listed` for the items
  of the list, then `OneRandomItem`, `TwoRandomItems`, `ThreeRandomItems` and
  `OneToThreeRandomItems`. Another number is refused. It is no count of the list.
- **Slots.** `slots` of the schema says what the slot of an item means. It is the position in
  the list, or a member of the item (`Position`), or a number with a name of its own
  (`"Ability": 158`, `"Spell": 12`, and `"Place": 3` in the bag of a hero), or a name. A player
  and a race have the number of their position, so a player that leaves the middle of the list
  gives the players after it another number. The items that a hero wears are an object of names, and the order of its members means
  nothing:

```json
"Worn": {
  "Head": {"$class": "Item", "Name": "Crown"},
  "RightRing": {"$class": "Item", "Name": "Ring of Life"}
}
```

- **Places.** A map position is `[x, y]`. The level follows as `"Surface"`, `"Underground"`,
  `"Depths"` or a number where it is not the level of the object that holds the position, or
  where the object is on no level: `[12, 40, "Underground"]`. A reader accepts the longer form
  everywhere. A member that is left out holds no position. `AIGroup.TargetLocation` has three
  states: a target, `null` for a target that was dropped, and left out for a group that never
  had one. `Player.View` is left out at the corner of the first level.
- **Classes.** An object in a list names its class as `$class`. A schema class can name the usual
  class of its children (`childClass`), and a child of this class leaves it out: `MapContainer` for
  the map of a game and `MapLevel` for a level. A document that states it is read too.
- **Residue.** `$original` is the last member of an object. It holds what an exact original
  image needs beside the values: `$slot`, a slot that the rule of the list does not give,
  `$absent`, the names of the members that the original file did not store, and under the name of
  a member a stored form that differs from the usual one. A document that a person edits keeps
  working, because the residue of a value that no longer fits is ignored, and a member that the
  document states is not absent. Most residue has no effect on the game. **Four kinds are state
  that the game reads**, so a document without them can load as another game, and a person who
  edits a file leaves them in place:
  - `default` under a list of numbers, bits or groups: what the game reads past the end of the
    list, where the file has another value than the usual one. Every such list can have it. Among
    the original files only `WorldMapCampaignScenario.Paths` has it.
  - `count` under a list of bits or of groups: how many entries the list has. The document ends at
    the last entry that is set. The members are `Player.AIValidAttackPlayers`,
    `PlayerStructure.VictoryLocations`, `Sign.TextSeen`, and in the resources of structures
    `Defenders`, `DefenderCollections` and `PrisonerCollections`.
  - `$slot`: the number under which the game finds the object, such as the slot of a hero in
    `HeroControl.Heroes`.
  - `$absent` with a member whose value in a new object is not its default. The object keeps that
    value. These members are the `SelectionTypes` of an ability, `AIGroup.IndependentRelation`,
    the `Path` of a move token, `SummonSpellTokenEvent.UnitIndices`, `NegotiateTokenEvent.Mode`,
    `CombatLogbook.InitialData` and `FinalData`, `SetupSettings.PlayMode` and
    `TacticalBattleAvailability`, the `ControlStyle` of a list in the editor, and in the classes
    of structures and resources `DefenderLevel`, `DefendersMode`, `PrisonersMode`, `ItemCount`,
    `Size`, `Mode`, `Entrance`, `GenerateMode`, `MagicSpheres`, `Enchantment` and `ImageLibrary`.
    No original file names one of them in `$absent`.

**Levels.** `Levels` of a map holds each level under its name: `Surface`, `Underground`, `Depths`. A
level needs the ones before it. The cells of a level are not one list. Each kind of thing that a
person looks for has a form of its own:

```json
"Surface": {
  "Ground": {
    "Legend": {
      "H05": {"$class": "Hex", "ResourceId": 5},
      "W00": {"$class": "WaterHex"}
    },
    "Rows": [
      "W00 H05 H05",
      "H05 H05 ."
    ]
  },
  "Explored": {
    "Player[1]": [
      "##.",
      "#.."
    ]
  },
  "Viewed": [
    "#..",
    "..."
  ],
  "Things": [
    {
      "$class": "City",
      "At": [2, 0],
      "Name": "Primas"
    }
  ]
}
```

- `Ground`, `Cover` and `Roads` are the layers, from the bottom. A layer holds the objects that have
  no other value than their class and their `ResourceId`. `Legend` gives each kind a code, and
  `Rows` has one line for each row of the map with one code for each cell and `.` for a cell without
  an object of this layer. The rows go from y = 0 and the cells from x = 0. Any number of spaces
  stands between two codes. The writer makes a code from the first letter of the class and the last
  two digits of the number in base 36, and takes one more digit where two kinds share it. Two classes
  that share the letter and the number take the letters and digits of their whole names, and where
  those are the same too, a name with other signs adds the place and the number of each such sign.
  The reader takes any code of letters and digits, so a person can add a kind with a name such as
  `swamp`. A kind that no cell has is accepted, and the next save leaves it out. A number that the
  scenario set does not have is a kind as any other.
- `Explored` has a picture for each player who explored a cell, `#` for an explored cell. The name
  counts from 1, so `Player[1]` is the player with the bit 0.
- `Viewed` is the picture of the cells where an object that sees stands or stood, such as an army or a
  tower (`MapField.ViewerFlag`). A load sets it for the objects that are there and clears it nowhere,
  so it is state.
- `Things` holds every other object, in the order of the rows, then the columns, then from the
  bottom of the cell. `At` is its cell. The objects of the layers lie below the things of a cell. An
  object that lies out of the order of the layers is a thing, and so is each object above it, so the
  order in a cell is never lost.
- A level of a tactical map has no layers and no things. `Cells[y][x]` lists the objects of each
  cell from the bottom.
- A member without content is left out, so an empty level is `{}`. `Width` and `Height` stand at the
  map. A row of another length and another number of rows are refused with `E_DIMENSIONS`, a code
  that is not in the legend with `E_LEGEND` and its column, and a class that belongs to another
  layer with `E_CLASS_FAMILY`.
- The move marks of a cell (`MoveOver`, `MoveOn` and `MoveExclusive`) follow from the objects on it.
  The game clears them and sets them again at each load (`MapField.UpdateMapField`, called for each
  cell by `MapContainer.AttachToEngineAfterChildren`), so they have no effect in a file. The marks
  of a file that its objects do not give are residue: `"$original": {"Fields": {"MoveMarks": [...]}}`
  has `.` for a cell whose marks are the computed ones, a digit for other ones and `z` for a stored
  zero. A picture of another size is ignored. Nearly all of these marks are in tactical maps, where
  the marks of terrain follow from the images and the document does not compute them.

The schema says which class is on which layer (`layer`), which layers a level has (`layers`) and
which marks a class sets (`moveMarks`). A class has the layer and the marks of its base. The reader
and the writer know no class of a layer by name, so a new class needs an entry in the schema and no
other change here. The schema is the one that is built into the game. No mod input for it exists
today, so a mod cannot add a class to a layer yet.

The computed members are these. A member that stands at another place than the one of the table is
an ordinary member, such as the `Player` of a hero in a list of heroes.

| member | place | value |
| --- | --- | --- |
| `HexX`, `HexY` | an object on a cell | the column and the row of its cell |
| `Army.Location` | the army of an `ArmyHexSprite` on a level | the cell and the level |
| `Unit.Player` | a unit in `Units` of an army, and the `LeaderSetup` of a player | the player of the army, the number of the player |
| `Player.PlayerIndex`, `Race.RaceIndex` | the list of players, the list of races | the position |
| `MapLevel.HexLevel`, `Width`, `Height` | a level in a map | the position, the size of the map |
| `MapContainer.LevelCount` | everywhere | the number of its levels |
| `StructureControl.CityCount` | a world map | the number of cities on its cells |
| `StrategicMap.HeroControlCopy` | everywhere | `HeroControl` |
| `AbilityOwner.AbilityDataIds` | everywhere | the abilities of `AbilityData`, in their order |
| `AbilityId`, `LevelAbilityId`, `EnchantmentAbilityId` | the data of an ability | its `Ability` |
| `UnitEnchantment.EnchantmentAbilityId`, `UnitId` | an enchantment in the data of a unit | the `Ability` of the data, the `UnitId` of the unit |
| `CustomAbilityList.AbilityCount` | everywhere | the highest bit of `AbilityBits` and one more |

Two of them leave residue that the game does not see. A list of abilities can be longer than its
highest ability. An army in column 0 has the place -1, -1, -1 in the original, because its
activation takes 0 for no place, and each load does the same again. `AbilityCount` is
stated in one case: a list that is shorter than its highest bit. The bits past the count are no
abilities, and they are again when the list grows inside its last byte, so this count is state
and no copy. Three values look like copies and are none, so they stay: the `Player` of an event,
the counters such as `NextUnitId`, and `ItemCount` above.

The table names each operation by its Delphi method, the codec name the schema keeps. The C#
storage streams name the same operations by CLR type (`persistence-tree.md` 1): `rwData` is
`Bytes`, `rwEObject` is `Object`, `rwCreateEObject` is `Created`, `rwChildren` is `Children`,
`rwStreamProc` is `Payload`, and an `Ex` method is the plain name with a `fallback` argument.

| original operation | document and rule |
| --- | --- |
| Integer, byte, word and shortint, including `Ex` | Version 12 stores the model's signed 32-bit integer. Original storage keeps its declared width and is checked on export. A member with `mapping: twos-complement` stores a logical signed value in an unsigned field, so -1 exports as 255. Plain unsigned members use no mapping |
| `rwBool` | `true` for presence. Explicit `false` normalizes to absence |
| `rwString` | String through frozen `Cp1252`. `IsMapped` checks every character. Strict input refuses unmapped characters with locations |
| `rwStrings` | Array of lines only when the block rule below reproduces exact bytes, otherwise `{ "$text": "..." }` |
| `rwStringsEx` | `lines` and signed 32-bit `objects` arrays of equal length. Noncanonical text uses `$text` plus `objects`, with decoded line count checked |
| `rwData` | Named fields with explicit layout, otherwise a classified exact lowercase hex payload. A fixed integer array of zeros is left out. Version 1 stores every value as exact hex. Version 2 stores an enum as the C# member name, or as its integer when the enum declares no such member, a set as member names in ascending ordinal order with unnamed bits as integers, and a fixed integer array as a JSON array of the original length. Version 3 stores a catalog record as a JSON object of its C# field names (a one-field set wrapper as that set's name array) and a primitive `rwData` integer or bool as that integer or boolean, zero and false included. From version 7 a record's declared padding bytes (`[StoredPadding]`) are ignored on read, written as 0 and omitted from the document, and the ability bit array (`CustomAbilityList.AbilityBits`) stores every set bit index of its stored bytes in ascending order, including bits past `AbilityCount` which remain game state. `DiplomaticAction.ActionType` stays exact hex. `FloodControl.OriginalTerrain` (Delphi `TFloodControl`) is exact hex up to version 4. From version 5 it is the array of the hexagons the flood changed, in row order, each `{"X", "Y", "Terrain", "Overlay"}` with all four members, read from the `Width` by `Height` grid of terrain and overlay pairs where 0 0 marks a hexagon the flood left alone. A hexagon listed twice, out of row order, outside the grid or holding 0 0 is refused. Envelope `$padding` does not occur. A longer list is kept and refused on export with the path. A shorter list fills the rest with zero on export |
| Floating-point field | `{ "$bits": "..." }` with exact original little-endian bytes at declared width, retaining negative zero, infinities and NaN payloads. Version 1 has one, `AIPlayerControl.DefenseStrengthMultiplier` (Delphi `TAIPlayerControl`). From version 5 that single is a JSON number in the shortest text that reads back to the same bits: an integral value as an integer, any other value as a decimal with a lowercase `e` and no `+` where it needs an exponent. Negative zero, the infinities and NaN keep `$bits`. Any number text reads as the nearest single, `$bits` reads as its exact bits, and a number outside the single range is refused |
| Overlapping record | One authoritative schema field set. Other views derive from it. Uninterpreted bits stay exact, never independently editable aliases |
| `rwStreamProc` | Typed arrays or codec-specific objects. A `TIntegerList` or `TByteList` (C# `List<int>` and `List<byte>`) is an array of its items. Its stored default, which a read past the end returns, is `fill` of the member, and another one is the residue `{"default": n}`. `WorldMapCampaignScenario.Paths` has two usual ones: 0 with its four paths (`full`) and -1 otherwise. Since PE-2c-2 the tree and the direct original path store it too, writing the canonical runs. From version 4 an enum list stores the default and each item as the C# member name, or as the integer when the enum declares no such member, and a move path stores each step as a place with its level, followed by its move cost where that is not 0: `[12, 40, "Surface", 4]`. A `TUnitIndexList` is an integer list. A `TUnitIndexListCollection` is `[[...], ...]`, its list cut into groups of 8, each group without its trailing -1 entries. A stored length that is not 8 times the groups is the residue `{"count": n}`. A group of more than 8 values is refused, and a count that does not end inside the last group is ignored. Up to version 3 a bit list keeps `default`, stored `count` and exact hex `bits`, and the list payloads above are exact hex. From version 13 a bit list is the array of the set bit indices in ascending order. Its stored count is the next multiple of 32, or `count` of the member when that is more, and another count or a default bit of true is residue. From version 7 bits past the count in the last byte equal the list's default bit (0 when default is false, 1 when default is nonzero): a mismatch is refused on load, and save writes the default. A bit list stores the count the list holds, a short one included (a count that does not fill 32 bits, such as the count 2 a first `Put` leaves), and never the bytes the original load reads past the stored bits (`persistence-tree.md`, `BitList`): those bytes are the data that follows the list in an image, so a document that stores the image's count and bits stands for the same image. The game's load of a bit list, from a document or an image, takes the stored bits only (issue 396, `deviations.md`). Up to version 4 the resource payloads are exact hex. From version 5 an image sequence list (`TImageSequenceList`) is an array with `null` for a nil entry and otherwise the layers of its chain in stored order, each `{"Library", "Layer", "Speed", "Mode", "ImageIndex", "OffsetX", "OffsetY", "Frames"}` with zero members omitted, `Mode` a `SequenceMode` name or the integer of an undeclared mode, and `Frames`, the list of image indices, exactly on a `FrameTable` or `RandomFrameTable` layer. A frame table stores every item, with no runs. The load of a frame-table layer draws its image index from `Random` and never reads the stored one, which the document keeps for G1. A nil or has-next byte other than 0 or 1 reads as true on import and writes back as 1. An empty chain, `Frames` on another layer and a frame-table layer without `Frames` are refused. A terrain list (`TTerrainList`) is the array of `[terrain, overlay]` pairs of signed bytes, -2 for none. An ILB library (`TImageLibrary`) is `{"$ilb": "<base64>"}` in the standard alphabet with padding, and only that text decodes. Every path checks its 24-byte header: the short string `ILB` and a zero, the single 4 for the version, the header size 24, an index end inside the library and a size equal to the payload. Every path zeroes header bytes 5 to 7 (`TCustomImageLibrary.SaveToStream`, `ImageLib.pas:10044-10070`) and the unused last dword of each 16-bit RLE sprite entry (classes 17 and 18, `TRLESprite16.WriteImageData`, `ImageLib.pas:2945-2971`), so documents carry no uninitialized memory. The rest of the library stays opaque because the ILB pixel, palette and layout asset format is outside this specification. Since PE-2c-5 the tree holds a collection as its flat list, and the tree and the direct original path store the collections and the resource payloads |
| `rwEObject` | Object with fixed class from schema context, no editable `$class` |
| `rwCreateEObject` | Object with `$class`, `null` for stored class id 0, absent for absent property |
| `rwChildren` | The list of the class in semantic traversal order, with the slot rule of the class |
| Map property 6 | The layers, the pictures and the things of a level (2.3, levels). Since PE-2c-4 the tree and the direct original path store it too, as a grid of the level's width and height |
| Dynamic sprites | The objects of a cell in original table order. The sprite ids carry no identity. Since PE-2c-4 the tree and the direct original path store them too, at ids 50 and on |
| Keyed dynamic members | `AbilityOwner.AbilityData` and `ItemControl.Items`: an array of created objects in stored order, each with `$class`. An ability has its number as `Ability`, and the slot of an item is its position. The fixed objects of `AbilityControl.Abilities` and `SpellControl.RegisteredSpells` are an array in stored order with `Ability` and `Spell`, and no `$class`. A stored null is `{"$class": null}`. Since PE-2c-2 and PE-2c-5 the tree and the direct original path store them too |
| Campaign map stream | `Map`, a nested document with `$container`. Empty and absent states remain distinct under the profile. `Campaign` ids 5 (size) and 6 (bytes) form the one member. Export compresses the payload again at the level the container names. Since PE-2c-4 the tree holds the file's bytes and the direct original path stores them. The direct document path imports and exports the nested document through its profile |
| Production item and diplomatic action | `$case`, the case name of the registered kind, then that case's fields. Stored members the case does not use are constant 0 (refused on load where the original reader acts on them, ignored elsewhere, written as 0 on export). An unregistered key reads as the case `Unknown`, which keeps the discriminator as `Kind` and every value |
| Absent property | Absent member, which reads as its default. Whether the original stored a default is residue where the kind of the value does not say it |

For `rwStrings`, an empty array encodes a zero-length block. A nonempty array
encodes each element followed by CR LF, including the last element. Elements
contain no CR, LF or NUL. An empty string element encodes one empty terminated
line. `$text` covers blocks not reproduced by this rule, including NULs and other
newline conventions. The prefix is a 32-bit byte length, not a line count.
`rwStringsEx` appends per-line 32-bit object values after that block. Its codec
retains all values and rejects inconsistent lengths. Fixtures distinguish absent
properties, empty blocks, empty lines and present defaults.

Unknown property ids, classes and ordinary members fail with class, path and
location, except legacy ids explicitly listed under `skippedIds` on their schema
class (`StrategicMap` id 57), which binary readers ignore and writers never emit.
Duplicate JSON members and unknown reserved members fail too. Opaque
payloads are classifications, not an escape for unknown ids. Unknown production
and diplomatic cases have an explicit form retaining discriminator, values and
property presence. They never become known cases by dropping data.

In version 7 every unused stored member of a registered `ProductionItem` or `DiplomaticAction`
case is constant 0. Delphi never writes `GroupId` for `ResearchSpell` and reads it in
`TProductionQueue.IndexOf`, and never writes `Gold` or `Mana` for the five non-bribe diplomatic
actions (`DeclareWar`, `SendMessage`, `ThreatenToAttack`, `BreakAlliance`, `SendMessageAsY`)
while reading them in `CanSend` and `ExecuteSend`. Those members are listed under `refuse` on
their case in `schema.json` and a nonzero stored value is refused on load with `Codes.Range`.
Every other unused member (`GroupId` on `Trade` and `Migrate`, `Parameter` and `GroupId` on
`Upgrade`, `Fortify` and `Loot`) is never written and never read in Delphi, so load ignores a
nonzero value and export writes 0 (omitted). Neither `$reserved` nor `$residue` exists.

The 9.6 census found a shared extra value only in the other player of a diplomatic action, which
the model keeps in the common part of `DiplomaticAction` (`unions-and-kinds.md` 3.7), so no case
field carries it. The case tables live in `schema.json` (`ProductionOrder`: keys 1, 2 and 10 to
14, `DiplomaticProposal`: kinds 0 to 9). `CaseCodec` (`src/Formats/Original/CaseCodec.cs`) turns
the stored members into the case and back, and asks the unit side, `ProductionOrderCases` and
`DiplomaticProposalCases` in `src/Game/Saves/ProductionOrderCases.cs` and
`src/Game/Saves/DiplomaticProposalCases.cs`, what the kind writes back through `FromFields` and
`ToFields`. A document never keeps a case field the kind drops. An unknown case name, a field the
case does not keep, `$residue`, and a registered key under `Unknown` are refused, and a mapped
class whose unit side is not registered fails with `E_MAPPING`. `aowconv check` finds 0 case
residues.

### 2.4 Graph identity and canonical order

The stored graph is a tree of owned children, embedded and created objects. Shared
children retain existing skip rules. Original cross references stay integers,
annotated with domains (in version 1 by the unit validators of 2.7, not by the
schema). Instance and class-kind identities differ. A slot that is an identity is a
member of its item, so deleting an item never renumbers survivors. In every other list the slot
is the position, and a gap of the original is residue. Duplicate slots and ids fail.

Preserve child and sprite order wherever iteration affects behavior. Do not sort
those arrays by slot for appearance. Unordered collections use stable schema keys
and reject duplicate keys. A new hash collection does not inherit arbitrary
runtime iteration order.

Reserved members have this total order wherever permitted by schema: `$format`,
`$version`, `$kind`, `$mods`, `$record`, `$container`, `$class`, `$case`, `$ext`,
`$padding`, `$bits`, `$ilb`, `$text`. `$original` stands behind the ordinary members, and `$slot`
and `$absent` stand only inside it. `$mods` is an array and `$record` an object of the envelope.
The reader carries both and nothing uses them yet. `$ext` is reserved for a later version and
refused in version 16. `$reserved`, `$residue` and `$layout` are refused as unknown reserved members. Envelope `root` follows
reserved members. Ordinary properties follow frozen schema ordinals, initially
inherited `ReadWrite` order with base fields first. Mapped record fields have their
own ordinals. Future extension maps sort keys by ordinal Unicode scalar value.
This is format ordering, not game-text collation.

Refactorings do not change JSON order. An order change requires a version bump.
No timestamp, host path, tool version or process identity enters a
document. The same persisted state, including semantic order,
writes the same bytes.

### 2.5 Canonical original encoding, don't-care regions and skipped ids

The port writes one canonical original encoding matching 1.36 itself: short property
table entries followed by long entries in declared schema write order, data without
gaps, short string prefixes below 255, canonical run-length lists, 0 and 1 sequence
booleans, standard header sizes (16 bytes for HSM, 52 bytes for HSS) with zeroed
reserved and tail bytes, normalized ILB libraries with zeroed header bytes 5 to 7
and zeroed 16-bit RLE sprite reserved dwords, and fresh CFS compression for nested
campaign maps.

The own document keeps no encoding residue. `$layout` does not exist and is refused
as an unknown reserved member (`Codes.ReservedMember`) on any object, `$container` or
nested campaign map. `--exact-layout` does not exist. Declared padding bytes of a
catalog record (`[StoredPadding]`) are ignored on read, written as 0 and omitted from
the document. Envelope `$padding` does not occur.

A class in `src/Formats/schema.json` lists legacy property ids that 1.36 never reads
or writes under `skippedIds`. The image reader (`ImageTree.ReadBody`) ignores listed ids on
binary read, the image writer omits them, and the reader refuses every other undeclared id
(`Codes.UnknownProperty`). In
version 8, `StrategicMap` lists `"skippedIds": [57]`, because `TAoWHSMap.ReadWrite`
(`AoWEPACK/inc/AoWHSMap.PAS:2228-2230`) jumps from `$38` to `$3A` and never reads or
writes id 57 (`$39`), which appears only in `Scenario/Custom/Tutorial.hsm` as a
zero-length entry written by an earlier tool.

Check G1 (`OriginalComparison` in `src/Formats/Original/OriginalComparison.cs`)
compares an original file with its exported round trip structurally, per format,
outside declared don't-care rules backed by 1.36 Delphi evidence:

| rule | region | Delphi 1.36 evidence |
| --- | --- | --- |
| `hsm-header-reserved` | `THSMHeader` bytes 8 to 11 | `HSEPack/HSEngine.pas:5298-5327` writes 0, readers at `:5100-5289` never read it |
| `hsm-header-extension` | `THSMHeader` bytes 16 to `Size` | `HSEPack/HSEngine.pas:5100-5289` skips to `Size`, 1.36 always writes `Size = 16` |
| `hss-header-tail` | `THSSHeader` bytes `10 + nameLength` to 51 | `HSEPack/HSEngine.pas:5060-5076` writes an unzeroed local record, `GetHSSetFiles` (`:4984-4995`) and `LoadHSS` (`:5043-5046`) read only `Size`, `ID` and `Name` up to its length |
| `hss-header-extension` | `THSSHeader` bytes 52 to `Size` | `HSEPack/HSEngine.pas:5043-5046` skips to `Size`, 1.36 always writes `Size = 52` |
| `file-crc` | Trailing 4-byte CRC-32 of `.hss` | `HSEPack/HSEngine.pas:5076-5094`. Masked only when another declared rule fired on bytes 0 to `Length - 4` and both original and exported CRCs match their respective bodies. Re-exported `.hss` files carry a different CRC from shipped files (original multiplayer peers compare it and the port does not speak the original network protocol) |
| `ilb-header-padding` | `TILBHeader` bytes 5 to 7 inside `$ilb` | `Ilpack/ImageLib.pas:10044-10070` writes an unzeroed local header, `LoadFromStream` (`:9964-10030`) never reads bytes 5 to 7. Normalized to 0 in documents |
| `ilb-sprite-dword` | Unused last dword of `TRLESprite16` (class 17) and `TTransparentRLESprite16` (class 18) image data inside `$ilb` | `Ilpack/ImageLib.pas:2945-2971` writes an uninitialized local `Reserved` dword and discards it on read. Normalized to 0 in documents |
| `skipped-property` | Table entry and bytes of an id listed in `skippedIds` (`StrategicMap` id 57) | `AoWEPACK/inc/AoWHSMap.PAS:2228-2230` never reads or writes id 57, `TEReadStorageStream` (`Engine.pas:10145-10189`) skips unrequested ids |
| `table-entries` | Property table holding the same values in the same data order without gaps, differing only in entry order, short/long entry form, empty long marker or sequential dynamic sprite ids | `TPropertyTable.FindOffset` (`Engine.pas:2291-2313`) looks properties up by id, and `TMapField.ReadWrite` (`HSEPack/HSEngine.pas:2051-2055`) iterates dynamic sprite entries using each id only to fetch its value |

When an original file differs from its canonical export due to a non-canonical layout
encoding that in-place marks cannot express (out-of-order property data such as
`Valley01.CSM` storing `StrategicMap` id 31 after id 30, gap bytes such as the seven
oracle inputs prepared by the seed-map tool, a long string prefix for
a string below 255 bytes, a non-canonical run-list or image-sequence boolean byte, or
nested compressed bytes of a campaign map), G1 verifies the CFS prefix where present,
decodes both files and compares their canonical documents byte-for-byte. Any difference
outside declared rules or non-canonical encodings fails G1 with the first differing
byte offset.

Over the 556-file pinned corpus, G1 passes on all 556 files: 494 are byte-exact with no
mark, 54 are exact outside declared marks (52 `TCMaps/*.hsm` under `table-entries`,
`Release/Release.hss` under `hss-header-tail`, `ilb-header-padding`, `ilb-sprite-dword`
and `file-crc`, and `Scenario/Custom/Tutorial.hsm` under `skipped-property`), and 8 are
compared as documents (`Scenario/Campaign/Valley01.CSM` and the 7 prepared oracle
inputs). The check expectation file pins all three file counts, the masked bytes per
rule, the per-profile counts and the legacy rules.

Fixtures cover the long prefix of a short string, `Tutorial.hsm` property 57 skipped on
read, long table entries with a gap after a Boolean, a noncanonical table order, the
HSM and HSS header extensions, refusal of `$layout` as an unknown reserved member, and
a campaign save whose nested map round-trips canonically. `OriginalComparisonTests`
verifies every don't-care rule, ILB normalization of header padding and sprite dwords,
skipped id 57 on read, and failure on any byte difference
outside declared regions. `RecordShapeTests` proves declared padding on
`SetupPlayerBehavior` (bytes 1 to 3 ignored on read and written as 0) and refuses
`$reserved`. A class change is `GameSwitchTests.AllowedClassChangeValidatesTheNewClassFields`.

### 2.6 Versioning and code page

`$version` is a positive integer. Writers emit the current one. Own formats are not stable yet
(the user's decision, 2026-11-12): readers accept the current version only, there are no
migrations and no back-compatibility. A newer version fails with both numbers. An older version
fails with both numbers and says where the file comes from (`Codes.Version`, classified
`UnsupportedVersion`): an older version of the game wrote a save, and an original map, campaign or
scenario set is converted again. A list of heroes or items can be either, and the text says both.
Opening never rewrites an input file. The playtest saves the
driver keeps are converted from their originals again after a format change.

Changes to schema meaning, names, order or mapping behavior bump the version. Cosmetic source
changes do not. `versions.json` pins the normalized schema hash and the mapping contract
identifiers of the current version. A test checks them. Golden binary/document pairs pin behavior
too, since unchanged mapping names do not prove unchanged code. Mapping implementation changes
receive format-change review.

Version 16 is the current version (2.2). Version 12 stores natural-width integers and logical signed values in own documents. A member marked `mapping: twos-complement` uses the original unsigned byte or word only as storage. Its JSON value is the signed model value, and original import and export apply that mapping once. Plain unsigned members do not use it. Original-image writers refuse values outside their declared Delphi fields (`deviations.md` section 132). Version 11 adds the persisted order lists of `Player`, `PlayerMagicControl`, `UnitControl`, `AIGroup`, and `Army.IndependentRelation`. Version 10 adds `AIGroup.Status`, `AIGroup.UnitOrder`, `HeroControl.HeroOrder`, and `Player.StructureOrder`. Version 9 renames the four Cosmetic Surgery schema classes to the game's Cosmagic Surgery names (issue 363). Issue 230 deleted the migration chain of versions 1 to 5 (`1-symbolic-enum-set-array`, `2-record-bit-primitive`, `3-lists`, `4-resources` and the member name step), the pinned schemas `schema-v1.json` to `schema-v4.json`, the schema's `oldNames`, the enum member aliases of `names.csv`, the golden historical hero lists, and the per-version history of `versions.json`. `VersionTests` check that the current version reads and that a newer and an older one fail. The production order and diplomatic proposal mappings landed inside 9.7-3, before any game wrote a document, so they were part of version 1.

9.7-1 uses `Aow.Rtl.Cp1252` from 9.5-P1b, including `IsMapped`, never `AnsiString`.
It does not wait for 9.5-1. The table is frozen from 9.7-1 onward. Fixtures cover
all 256 bytes, the five undefined-byte mappings, NULs and 9.5's binary-valued
strings. Strict JSON input refuses unmapped characters. Explicit lossy conversion
reports every replacement and is outside G2. This strengthens the roadmap's
report-only wording without changing 9.5 font/input normalization.

### 2.7 Validation before game load

Original import validates container and codec structure without game behavior.
Game load additionally validates the read tree against read-only content
context before destructive engine load steps. Formats owns structural validation.
Units supplies data-only family, ownership, reference and content validators.
The converter never constructs game objects.

| edit or inconsistency | game-load result |
| --- | --- |
| Remove unreferenced child | Accept if owner permits absence, retaining surviving identities |
| Remove referenced child | Refuse at referring value and name target, unless field explicitly permits absence |
| Unknown `$class` | Refuse with name and location |
| Known incompatible `$class` | Refuse against root, owner or property family |
| Allowed class change | Validate new inherited and own fields, never reinterpret old fields by numeric coincidence |
| Duplicate slot, id or JSON member | Refuse and locate both declarations |
| Dimensions or rows disagree | Refuse before allocation, including wrong row lengths and coordinates |
| Stated computed member | Refuse with location (`E_COMPUTED`), also when its value is the computed one |
| Invalid storage range, enum or reference value | Refuse with applicable constraint |
| Remove property | Apply schema absence rule, including constructor-backed `rwData` defaults rather than assumed zero |
| Required child missing, invalid owner or dangling reference | Refuse before engine image loading |
| Unknown ordinary or reserved member | Refuse, including mistyped names |

Validation protects loading and execution invariants, not strategic sense. It
never guesses a repair. Legacy exceptions and compatibility normalization are
narrow named rules backed by original fixtures, not blanket integer exemptions.

What runs in version 1. `DocumentValidation.Run` and `DocumentValidation.Check`
(`src/Formats/Validation.cs`) run before every destructive game load and before every game save
is written. Structural validation is a `DocumentBackend` read of the root, after the profile's
root-class check. Unknown members, classes and properties, incompatible families, duplicate
slots, dimensions and row lengths, storage ranges and mistyped reserved members fail there. A
document that holds port-only state is valid. The original export still refuses that state
(`persistence-tree.md` 17). The game validators are `FormatMapping.Validators`, one `unit-content` validator over the
rules that `ClassRegistry` registers in its third block: `StrategicMap.CurrentPlayer` and
`StrategicMap.TurnOrder` name players of the `player-slot` domain (`root.Players`), a
`StrategicMap` needs its `MapContainer` child, and a `MapContainer` has a width and a height of 1 to 255 and
holds 1 to 3 `MapLevel` (Delphi `TMapLevel`) children, one for each name. An original file or a map of a
network host with a fourth level is refused with `E_RANGE` when it is read ("A map has at most three
levels."), because no save can hold it. The size and the index of a level and the count of
the levels are computed (2.3). The codec of the levels proves the cell count
before these content rules run. A combat-party `Position` equals the stored slot. In a tree that comes from an
image the load checks the same for an ability data id, `PlayerIndex` and `RaceIndex`. A hero inventory has at most 9 slots, worn items 6, players 13,
and races 128. An oversized slot refuses the whole file with the member path and slot. A nested document, a campaign's `Map`, validates in its own scope.
`UnitResource.Level`, `Spell.SpellLevel` and a city `Resource` size are 1 to 4. A value outside that
range is refused, and the message names the value, the field and the unit, the spell or the city.
A spell slot names its `Spell`. A unit or a city with no name names its list position at the file
boundary. Spell slots in a document carry no `$class`, so the `GamePack` rule reads `RegisteredSpells`.
A game-set file skips these rules, and the same check runs when the object loads. A session saves only after the
game set loaded the spell levels. An unloaded slot is `SpellLevel` 0 and the save refuses it by
slot id. `GameSwitchTests` load the played save in `testdata/saves`,
edited twenty ways (removed referenced child, unknown and incompatible class, duplicate slot,
row length, row count, storage range, unknown member, mistyped reserved member, missing
required child, dangling turn order, zero, oversized and mismatched container widths, and six
stated computed members) and check each refusal's code and location and that the
live map and the source file stay as they were. A removed unreferenced child is accepted, and a
removed `rwData` property keeps the constructor default.

Initial limits are 128 MiB decompressed bytes per import including embedded streams,
depth 256, 8 million decoded nodes, 8 million decoded values across the import,
1 million items per collection and 16 MiB decoded bytes per string. An identity-bearing slot is below the
collection limit, and a bit-list count uses that same limit. Check arithmetic for sizes, offsets and dimension
products before allocation. 9.7-0 reports maxima. Any required limit adjustment
is explicit and fixed before 9.7-1 fixtures are accepted. Limit errors are located
and never yield partial loads.

Preflight validation and conversion errors leave the current game and source
file intact. Preflight finishes before existing routines clear the map or set.
Later rule-execution errors are distinct and never fall back to the original bytes.
This contract does not claim rollback of arbitrary game execution.

`LoadHsm`, `LoadHsmMap`, the previews, `LoadHss`, `AoWEngine.LoadCampaign` (Delphi `TAoWEngine`) and
`AoWWinMan.LoadCampaign` keep the current state on a refusal. The file dialog runs the attempt
that can fail before it closes anything, and that attempt installs nothing. A refusal leaves
the map and the campaign. A failed load clears the exit flag, so the player stays and reads the error. A success closes the current game and
loads. A map or save is previewed once, and the load still reads the file again. A campaign is
read into locals, including a started campaign's map, and both are installed only after those
reads succeed. A stream load reads beside the installed map and installs only when that read
returns a map. A failure of that read names the file and leaves the previous map in place.
A refused tactical map leaves the strategic game in place. Combat setup stops with no combat
map installed, and the file and the reason are shown. A faction start that refuses the campaign
or the scenario preview does the same and starts nothing. A subscriber of the loaded-map event
that throws records the file and leaves the installed map in place.
The deferred load compares the file length and the last write time with the
attempt, and a mismatch prepares again, which can refuse and keep the installed game.
`FileDialogPreviewErrorTests` covers a refused open, a refused campaign, a good
load, a vanished file and a load that fails after a good preview.

### 2.8 Diagnostics

Parsing retains spans for names, values and array items, including valid JSON
that later fails. Diagnostics include file, JSON
path, one-based line and column, stable code, rejected value and constraint.
Missing members point to owners. Dangling references point to the reference and
name its domain. Gzip locations explicitly refer to decompressed text. Binary
errors give byte offset and profile, never fabricated line numbers.

```text
Save/edited.asg:42:19 E_REFERENCE root.Players[1].LeaderId
Leader id 17 is absent from root.Leaders. Use an existing id or the documented null value.
```

That path illustrates the contract, not a fixed member. Game, CLI and logs share
a diagnostic type. Fixtures pin syntax and valid-JSON semantic errors exactly.

The type is `FormatDiagnostic` (`src/Formats/Diagnostics.cs`), with 36 stable codes from
`E_SYNTAX` to `E_UNKNOWN_FORMAT`. Its text is `file:line:column CODE path` for a JSON location,
`file:0xoffset CODE path [profile]` for a binary one, with `(decompressed)` after the location
of an inflated or gunzipped input, then the message and the rejected value and the constraint
where they exist. Issue 230 removed the migration provenance with the migrations. A dangling reference reads, for example,
`The player-slot 1 is absent from root.Players. Use an existing one.` The game logs
the same text in its file log (4.2), and a refused load raises `GameFileErrorException` (Delphi `EGameFileError`) with it.

### 2.9 Content detection

Own documents take their own extensions (1.1). The extension never decides the format. It only
selects candidates: which files a listing shows and which names a path search tries. A file
under either extension classifies by its content, so an own document under an original name (the
saves of 9.7 before own extensions) loads, and so does an original under an own name.
Classification yields own JSON, gzip own JSON, supported
original profile, malformed own input, unsupported version, unsupported kind or
unknown format. It never retries binary after a JSON error.

Readers accept one leading UTF-8 BOM and JSON whitespace, arbitrary member order,
then exactly one object with `$format: "OpenAoW"`. Comments, trailing commas,
duplicates and non-whitespace trailing content fail. Writers remove BOMs. A first
non-whitespace `{` identifies a JSON candidate even when truncated. Gzip magic
selects bounded decompression followed only by own-JSON parsing. Missing or wrong
markers, unsupported kinds and unsupported versions never fall back to binary.

CFS magic selects a validated original container. Unwrapped originals require a
matching profile. Extensions select candidates, but ambiguous headerless input
requires caller context or CLI `--kind` and `--profile`. Invalid candidates are
unknown or corrupt, not guessed. Kind, profile and root family must agree. G2
retains that same context.

### 2.10 Hand edits and canonicalization

These fragments illustrate normalization. Full fixtures carry schema context.
Editing canonical `"Day": 12` to `"Day": 13` changes only that value through the
document codec, apart from invalidated residue. Input members `DefendersSeed`
then `Day` return to schema order `Day` then `DefendersSeed`, with whitespace and
escapes normalized.

Removing player 5 from the players 2, 5 and 9 leaves players 2 and 9, not 0 and 1. References to
player 5 fail unless their policy permits absence.

A layer of two by two cells is:

```json
"Ground": {
  "Legend": {
    "H05": {"$class": "Hex", "ResourceId": 5},
    "W00": {"$class": "WaterHex"}
  },
  "Rows": [
    "W00 H05",
    "H05 H05"
  ]
}
```

Editing the first row to `"W00 W00"` changes that line alone. Removing a code is a dimension
error, and a code outside the legend is refused with its column. Codec normalization is
idempotent. Native load changes and game actions prevent any promise of a minimal
diff after game load/save. Canonical ordering makes real changes visible.

## 3. Converter architecture and contracts

### 3.1 Projects and registration

- `src/Formats`, `Aow.Formats`, references only `Aow.Rtl`. It contains the versioned
  document model, profiles, schema, original codecs, transitional image adapter,
  validation interfaces, writer and `GameFiles`. Engine-image generation
  and original export are separate operations. Images containing port state are
  not original-game exports.
- Unit-dependent mappings live in `Aow.Game`, registered by persisted name in
  the third block of `ClassRegistry`'s one module initializer. Descriptors come
  first, kinds second, format mappings third, one registration call per mapped
  class in one form. The game library references Formats with no reverse reference.
- `ProductionItem` maps to `Order` with stable `$case`, through
  `ProductionOrder.ToFields` and `FromFields`. `DiplomaticAction` uses its proposal
  twins. They arrive with 9.6-6 and 9.6-7. Registration invokes no creation delegate
  and draws no random number or instance id. `ClassRegistryTests` checks every
  schema class requiring a unit mapping. In the code the item object itself carries
  `$case` and the case fields (2.3), and `FormatMapping.Register` in `ClassRegistry`'s third
  block registers `StrategicMap` and `MapContainer` with content rules,
  `ProductionItem` and `DiplomaticAction` with their case units, `UnitResource`, `Spell`,
  `Resource` and `GamePack` with the level and city-size rules, and `Altar`, `City`, `Fire`, `Hero`, `HolyGround`, `PoisonPlant`, `ProductionSettings`, `RaisedMountain`, `UnholyGround` and `UnitEnchantmentAbilityData` with the stored-count domains. The test checks that the
  registered classes are exactly `unitMappings` of `versions.json`, that every rule names
  members of its schema class, that no `flatMappings` class has a line, and that every class
  with a case table has its case unit, which `CaseMappings` then holds for the converter.
- Units supplies data-only game validation. Built-in mappings run without engine
  object construction. Future mod fragments remain declarative, and conversion
  never loads mod assemblies.
- `src/Convert`, `Aow.Convert`, executable `aowconv`, references the game library for built-in
  mapping registration. It calls `SetErrorMode` with the repository's required
  flags first, opens no window and plays no sound. New test hosts follow the same
  process rule.
- `src/Formats.Tests` holds codec and contract fixtures. `Aow.Game.Tests` covers real
  registrations, game validation and integration when 9.7-3 wires them.

9.7-1 needs no Units edit. It tests validation interfaces with data fixtures and
uses its accepted flat mappings. Unit mappings and the Units project reference
enter with integration. Later mappings bump the format version.

9.7-3 wired the game library. `Aow.Formats` references only `Aow.Rtl`, `Aow.Game` references
`Aow.Formats`, and `Aow.Convert` references `Aow.Rtl`, `Aow.Formats` and `Aow.Game`. `aowconv`
runs the `Aow.Game` module initializer before any command, so a mapped class never converts
without its mapping, and `check` runs the unit validators over every imported document. The
case mappings landed in version 1 with 9.7-3 (2.6).

### 3.2 CLI and safe output

```text
aowconv to-own <in> <out> [--kind <kind>] [--profile <profile>] [--overwrite]
aowconv to-original <in> <out> [--allow-lossy] [--overwrite]
aowconv to-own --dir <in> --out <dir> [--profiles <manifest>] [--overwrite]
aowconv to-original --dir <in> --out <dir> [--allow-lossy] [--overwrite]
aowconv normalize <in> <out> [--overwrite]
aowconv check <file or directory>... [--expect <census.json>]
aowconv info <file> [--kind <kind>] [--profile <profile>]
```

`to-original` is strict. It refuses unrepresentable state and names its paths
before writing. It never drops port properties, mod references or unmapped text
and reports success. `--allow-lossy` permits only schema-defined projections,
reports every dropped or replaced value and returns code 3 when loss occurs.
Essential state without a coherent defined projection still fails. The oracle
never uses this option.

`normalize` parses, validates structure and writes canonical JSON. It does not assert
playability without game-content context. `info` reports profile, kind, version,
representability, legacy rules and validation coverage. `check` separates G1, eligible
G2, G-own and supported G3. Unavailable checks are reported with reasons, not passes.

Version 1 defines no schema projection, so `--allow-lossy` is accepted and never loses, and
exit code 3 does not occur on a version 1 document. Version 10 defines a drop projection on
`AIGroup.Status`, `AIGroup.UnitOrder`, `HeroControl.HeroOrder` and `Player.StructureOrder`.
`--allow-lossy` drops each present member, prints `dropped Class.Member` and returns exit code 3.
`PrisonersArmy.Items` has no projection and stays a hard refusal. `check` prints the summary lines of 5.2, a `Validation:` line for
the unit validators, the pinned census files, per-profile counts, masked bytes by rule, the
legacy rules that fired, a `G3:` line that names the independent reader and the profiles
without one, and timed `Measure:` lines. With `--expect` and the check expectation file it
fails on any drift of the pinned G1 counts, masked bytes by rule, per-profile counts or legacy
rules. Section 9 quotes its output at the gate.

The directory forms derive each output name from the input name and the document kind:
`to-own --dir` gives the output the kind's own extension (`Foo.asg` becomes `Foo.oasg`,
`Keepers.CAM` becomes `Keepers.ocam`), `to-original --dir` its original extension (`Foo.oasg`
becomes `Foo.asg`). The single-file forms keep the explicit output path as given.

Exit codes: 0 complete success, 1 comparison difference, 2 error, 3 successful
explicit lossy conversion. Errors outrank differences, which outrank losses in
batch results. Enumeration is sorted, each file is converted once per direction
in one process, and every result is reported. Ambiguous directory inputs need a
profile manifest, never a guessed kind.

CLI output refuses existing destinations unless `--overwrite` is given. It
replaces only after complete valid serialization. Refuse input/output identity,
case aliases, overlapping directory trees and resolved symlink collisions.
A resolved path walks to a fixed point. Each part takes the listed case, and
the parts of a link target go back through that listing. A dangling final
link resolves by its target text. More than 40 link steps is refused and the
path is named. A cycle reaches that same bound. A tail that no listing holds
compares ignoring case on every host, so two new outputs that differ only in
case are one output, including on a case-sensitive volume. A precomposed name
and a canonically equivalent decomposed name are one name. `/var` and
`/private/var` are one directory.
Normalization writes a separate output, never edits its input in place. Batches
report completed and failed files without claiming a directory-wide transaction.

### 3.3 Guarantees

Let I(F, P) import original file F under profile context P, E(D, P) strictly export
document D in canonical original encoding, and N(D) parse and write canonical JSON.
P includes kind and root context absent from headerless original files.

- G1: for every supported, structurally valid original F under P, `B(E(I(F, P), P))`
  equals `B(F)` outside the declared per-format don't-care rules of section 2.5, or
  satisfies canonical document equality when F carries a declared non-canonical layout
  encoding (out-of-order property data, gaps, long string prefix below 255, non-canonical
  run-list or sequence boolean encoding, or nested compressed stream bytes). For CFS, B
  is the exact five-byte prefix plus inflated payload. For non-CFS, B is the entire file.
  There are no timer masks. Raw HSM and CFS level 0 differ. Any difference outside a
  declared rule fails G1. Unknown or malformed inputs are errors, not counted passes.
- G2: for every current-version canonical original-representable D,
  `I(E(D, P), P)` has exactly D's bytes under the same context. Both writers share
  canonical encoding rules. G2 excludes lossy export, obsolete versions and hand
  edits before normalization.
- G-own: `N(N(D)) = N(D)` for every valid supported own document, including future
  port-only state. It never passes through original export. Game load/save is a
  separate behavior check because loading changes state.
- G3: the independent reader finds model equality for supported original families.
  Existing `asg.ModelReader` covers HSM world and tactical payloads with its
  registered schema. Other profiles explicitly report model checking unavailable
  until an independent reader exists. G1 still covers every in-scope profile.
  `aowconv` runs no G3. The gate runs it in the model mode of the oracle and scenarios
  comparisons (177 saves and 92 states, all `world-hsm` saves). `campaign`,
  `scenario-set`, `hero-list` and `item-list` have no independent reader, so G3 is unavailable
  for them (section 9).

The corpus and generated documents receive every eligible check. Unknown classes,
properties and invalid checksums fail rather than becoming untyped catch-all
residue. The census names supported legacy exceptions. Canonical documents accepted
as representable satisfy G2, including defaults, empty containers and nested images.

## 4. How the game uses the format

### 4.1 Preflight and the transitional backend

For in-scope profiles, `GameFiles` is the only file boundary. Original loads read
through `IRtlHost.Files`, import to a document, validate for game context, export
for rule-based G1 comparison (section 2.5), then read the tree of that image through the original
backend. Own loads classify, parse, validate and read the tree through the document
backend. No conversion step creates game objects. The engine loads the tree only after
the preflight succeeds (`persistence-tree.md` 12).

G1 mismatch, unknown members and conversion failures are load errors. There is
no automatic original-byte fallback or recovery bypass in 9.7. Report the first
differing offset for reconstructed-original mismatches. Preflight failures preserve
the current game and source file.

Saves write the tree of the saved object, write its document through the document
backend, validate and finish serialization before replacement. Until PE-3-g the engine
wrote an image through `ReadWrite` and the boundary imported it. Since PE-3-g no engine
image is on the own disk path (section 6.3). Since version 13 a campaign holds its map as a
tree (`Campaign.Map`), and the campaign document nests that tree as `Map`. No load and no
save of a campaign document converts the map through an image. The export of a campaign
writes the image of the map, and a strict export refuses the port-only member and names its
path.

In-scope callers of `LoadHsm`, `LoadHsmMap`, `CreatePreviewHsm`, `SaveHsm`, `LoadHss`,
`RetrieveFromFile`, `StoreInFile`, `ReadFromFile`, `WriteToFile` and CRC forms take
profiles. Census coverage includes direct header listing such as `GetHexSpriteSetFiles`,
previews and nested campaigns. Excluded PFS callers retain their original paths.
New direct opens of in-scope files must enter this inventory and boundary.

In the code the boundary has two halves. `GameBoundary` in `src/Formats/GameBoundary.cs`
converts: `PrepareLoad` takes the file's bytes and a caller profile and returns the validated
document and its image or the refusal, `ReadTree` returns the tree the engine loads, and
`PrepareSave` takes the tree the game wrote, writes and validates the document and returns the
canonical bytes. `FileBoundary` in `src/Game/Saves/FileBoundary.cs` reads and writes through
`IRtlHost.Files`, runs the unit validators, logs and caches previews. A caller profile
(`GameProfile`) names the original profile, the kinds it accepts and the kind it writes:
`world-map` (`world-hsm`, kinds `save`, `map` and `campaign-map`, writes `save`),
`tactical-map`, `campaign` (writes `campaign-save`), `scenario-set`, `hero-list` and
`item-list`. `LoadHsm`, `LoadHsmMap`, `CreatePreviewHsm`, `LoadPreviewHsm`, `SaveHsm`, `LoadHss`,
`SaveHss`, `RetrieveFromFile`, `StoreInFile`, `ReadFromFile` and `WriteToFile` take a
`GameProfile` parameter, and every product caller passes one. `FileBoundary.Load` returns the
engine image, or null on a refusal and when the document has no image. It does not return the
file bytes in the image's place. `LoadOrRaise` raises `GameFileErrorException` for the routines
whose original raised on a failed open. For a document with no image it raises the packet
profile's refusal at the member path and returns no bytes. `GetHexSpriteSetFiles` reads its 52
header bytes through `FileBoundary.ListingHeader`, from the image or from the document's header
when there is no image. The save and load dialogs take their listing from the preview tree.

The CRC forms run over the engine image, so an original and its own document give one CRC.
A document with no image has no image CRC. `FileBoundary.ImageCrc32` then covers the canonical
document bytes. It serves the map CRCs of the multiplayer setup (`AoWSetup.cs` `ValidateMap` and
`PickMap`). The host sends the engine image of its map, so the client's CRC of the received
stream agrees. A map with no image is not sent. `FileBoundary.ImageTailInt32` reads the stored
CRC of `RELEASE.HSS` for `GamePack.RetrieveHssCrc`. A scenario set with no image has no stored
CRC and the call refuses through the packet profile. The PFS CRCs keep their original routines.

### 4.2 User data and atomic replacement

Keep existing relative paths: `Save/`, `User/`, `Scenario/Custom/`,
`Scenario/Campaign/`, `TCMaps/`, `EmailIn/`, `EmailOut/` and `DEBUG/` where used.
The root is read only, the user layer shadows it by case-insensitive relative
path and listings merge. Opening, listing or previewing never copies shipped data.

Retain `%LOCALAPPDATA%/OpenAoW` on Windows, `$XDG_DATA_HOME/openaow` with the
existing XDG fallback on Linux, and `~/Library/Application Support/OpenAoW` on
macOS. Preserve host overrides and the oracle's single-directory mode. Resolve
casing, aliases and future mod layers through the file service, not a second
Formats lookup.

Original saves copied to the user layer load normally. The choice of written extensions is a
fact of the host, `IRtlHost.WritesOwnExtensions` (`RtlHost.WritesOwnExtensions` once the host is
installed), read by `FileBoundary.WriteName` and `FileBoundary.WriteExtension`. It defaults to
own. The desktop SDL host and the headless host write own extensions. The frame-fixture host
(`FrameFixture.FixtureHost`, also used by `FrameFixtureChecks`) writes original extensions,
since it replays native scripts and compares frames exactly with the original game. Reading and
listing do not depend on it. The headless host redirects the autosave it writes
(`autosave.oasg`) to the run's day file, which keeps its harness name `day-NN.asg`. Under the shipped hosts the game writes only own extensions
for the files it writes in the own format: saves and autosaves (`Save/autosave.oasg`), campaign
saves and autosaves (`.oacg`, `Save/autosave.oacg` and the names of `GetAutoSaveFileName`), the hero and
item lists (`User/*.oahl`, `User/*.oail`) and the debug saves under `DEBUG`. Saving under the name
of an original (`Foo.asg`) writes `Foo.oasg` beside it and leaves the original untouched. The
default name of the save dialog and the "save game to" question name the file the save writes
(`FileBoundary.WriteName`). Original-game files come from explicit export. The files that stay
original keep their names: the play-by-e-mail game files under `EmailIn` and `EmailOut` (`FileBoundary.IsEmailExchange`)
and the PFS files of 1.1.

A read of a name the game derives (the tutorial, the campaign definitions and their maps by
name, the tactical maps under `TCMaps`, the scenario set a map names and `RELEASE.HSS`, the map
a network host names) opens the own sibling first and falls back to the original name. A
derived name with an own extension whose file is missing opens its original sibling
(`FileBoundary.ReadName`). A name the user picks in a dialog opens as picked. The load and save
dialogs list each family under both extensions and show the full name with its extension, so the
two forms of a name stand side by side (`FileDialogWindow.ListsFile` (Delphi `TFileDlgWindow`)). The user hero and item lists
load each name once, its own document when both forms exist (`FileBoundary.FindDocuments`), and
deleting a list deletes both forms.

After serialization and validation, write a sibling temporary through the file
service, finish and close it, then replace atomically. Failure retains the old
save and cleans up the temporary. Add the replacement primitive and host support
to 9.7-3. Do not truncate before conversion. Inject serialization, write and replace
failures in tests, including replacement of original-format user saves.

In the code `FileBoundary.Replace` writes `<name>.openaow-tmp` through the file service,
flushes it to the disk (`FileStream.Flush(true)`), closes it and calls
`IFileSystem.ReplaceFile`, which moves the temporary over the target in one step. A file
service without the primitive returns false and the save is refused. `LayeredFileSystem`
resolves both paths in the user layer, so the move stays on one volume and a shipped file is
shadowed, never written (`platform.md` 7). `GameSwitchTests` inject a serialization, a write
and a replacement failure, replace an original-format user save with its document, shadow a
shipped file and refuse a file service without replacement. The user-facing statement that a
save under an original's name becomes JSON is not written yet (section 9).

Hosts gain `--file-log <path>`. Opens and writes record logical path, resolved
layer, profile, kind, detected format, version, G1 result or not-applicable reason,
validation outcome and error code. Physical paths belong in diagnostics/logs,
never documents. Failed preflight operations are logged too.

`OpenAoW` (`src/Aow`) and the Headless host take `--file-log <path>` and write one JSON line per
open, preview, listing, CRC read and write (`FileLogRecord.ToJson`): `operation`, `path` (as the
engine names the file), `layer` (`root`, `user`, `single` or `none` in the layered file service, `input` in the Headless host), `profile`, `use` (the caller
profile), `kind`, `format`, `version`, `g1` (`equal`, `equal outside marks`,
`equal as document`, `different at 0x...` or `not applicable:`
and the reason), `validation` (`passed`, `refused`, `not reached` or not applicable), `error`,
`diagnostic` and `cached`. A header listing of an original logs its open with G1 and validation
not applicable.

### 4.3 Previews and resource use

Measure size, latency and peak memory for the largest map, largest oracle save
and a nonempty campaign. Record the multiple live representations during load,
gate time before/after and pacing results. Conversion never runs per frame.

9.7-3 measures the 23-map scenario listing. Above one second on the recorded
machine, add a session preview cache and repeat the measurement. Identity includes
resolved layer, profile, schema version and content hash, or a change token proven
to detect every write and layer change. Path, length and write time alone do not
suffice. Without a reliable token, re-read and hash before reuse. Final load
validates actual bytes regardless of preview. Same-length hand edits and new
shadowing invalidate the cache. A corrupt preview reports that file and leaves
other entries usable.

The listing of the 23 maps of `Scenario/Custom` through the preview preflight took 3.2 s for
the originals and 3.3 to 3.5 s for their own documents on the recording machine (9.7-3, with
another implementer run on the same machine), so the session cache is in: `FileBoundary.Previews`,
a `PreviewCache` bounded by 64 MiB of image bytes that drops the oldest entry first. Its key is
the resolved layer, the path, the profile, the schema version and the SHA-256 of the bytes just
read. No change token is trusted, so every lookup reads and hashes the file. Only successful
preflights enter it, and previews, listings and CRC reads use it, never a final open. With the cache
the first pass took 3.8 s for originals and 2.5 s for own documents, the second 5 ms and 53 ms,
with 23 entries and a peak of 138 to 160 MiB. `PreviewCacheTests` cover the second preview, the
final open, a same-length hand edit, new shadowing, a forty-file listing, the byte bound and a
corrupt preview. Section 9 records the load and save measurements.

## 5. Gate and evidence

### 5.1 Independent oracle boundary

Native references remain untouched and go directly to Python readers. Only port
own documents undergo strict `aowconv to-original`, once in a batch per run
directory, into a separate output directory. A manifest links source path and
SHA-256, kind and profile to output path and SHA-256, recording zero losses.
Expected originals are never imported and re-exported for comparison.

Resolve artifacts once for every comparison and diagnostic reader. Inventory
`compare_saves`, `normalized_save`, `state_fields`, `compare_runs`' direct
`inflate` for `raw_equal`, the scenarios checker's direct source/state reads,
frame-state readers and all other save readers. Adapt only the actual own-document
side. Native scenario sources and expected states stay native. Never reuse stale
outputs without matching source hashes and current conversion contracts.

Keep `asg.ModelReader` independent of Formats. Retain coverage reports and require
zero unknown fields for promised model coverage. Opaque bytes have explicit entries.
Shared recovery metadata does not prove JSON naming. Add mapping anchors with
expected original ids and bytes reviewed independently of the product schema.
Edits to seeds, cases, strings, defaults, slots and map coordinates reach the
independently specified fields. Never generate expected values from the mapping
being tested. Check game behavior where relevant.

G1 uses rule-based B equality outside the declared don't-care rules of section 2.5.
Behavior byte comparison in the oracle and scenarios layers retains today's strict
unmasked comparison (apart from the existing timer normalization for root ids 0x37 and
0x3A and existing listed normalizations, all reported), because every game-written 1.36
and port save uses the canonical encoding and carries no don't-care residue. These are
separate measures. No new mask hides port state or conversion loss. Pixel comparisons
stay independent of save conversion.

Before export, require every expected port file to exist as current own JSON,
with no port-only state in the unmodded oracle. Errors, unknown fields, loss,
skipped artifacts and incomplete runs fail. Negative checks change a seed,
remove a required child and introduce port-only state. They fail at comparison,
validation or strict export respectively, never vanish through normalization.

The oracle artifact resolver (9.7-2) does this. It detects own documents by content,
stages them, runs one strict `aowconv to-original --dir` batch per run directory into
`<run>.export/original` and writes `<run>.export/manifest.json` with each source and output
SHA-256, kind, profile, version and zero losses, plus the SHA-256 of `aowconv.dll`,
`Aow.Formats.dll` and `Aow.Rtl.dll`. A later resolution reuses outputs only when every hash
matches. A refused batch writes `failure.json` and leaves nothing readable. `asg.inflate` and
`ModelReader` refuse an own document, so a reader that skips the resolution fails. Since 9.7-3
the verification suite passes `--require-own` in the oracle, frames, language-frames and scenarios layers.
Two of the negative checks differ from the plan above: the removed child is a map field, refused
at validation with `E_DIMENSIONS`, and the port-only state is a non-empty `PrisonersArmy.Items`, refused at strict export with
`E_UNREPRESENTABLE` and the member's path. The mapping anchors take their ids and bytes from the engine's `ReadWrite` methods, the
case anchors included (a `Migrate` order, an `OfferPeace` proposal and an unknown kind).

Own-document resumption checks load actual own saves through the game. Compare
subsequent states against established native reload behavior, including known
reload effects. Where current references do not establish it, record a separate
native reload fixture under the harness rules. An uninterrupted native run does
not prove a reload. Keep existing resumption cases and add own cases with separate
counts. Codec G2 is not game resumption evidence.

The own-resumption runner (9.7-3) takes the native evidence the oracle already has: every
native run loaded its prepared input, an original save, and played on. Each of the seven cases
converts that input with `aowconv to-own`, checks that the strict export preserves the five-byte
CFS prefix and satisfies G2 (the seven prepared inputs come from the map seeder, not 1.36, and
compare as documents under G1), loads the own document through the Headless host, plays three turns
and compares the four day saves with the native run's in byte and model modes. A port-written own
save loaded in the middle of a run had no native evidence, because the native runs never reload.
A native reload fixture was recorded on 2026-11-06:
the original game loads `small50-original-a/day-05.asg` and plays three turns, with the harness's
isolation and the registry restored. The port, loading its own day-05 document with the view size
of that native run (416 by 408), writes days 06 to 08 equal to it in byte and model modes. The
view size matters because the map view follows play and its scroll origin and player 0's last view
location are saved. The original takes its window state from the user's settings, so the harness
pins it for every native reference (issue #112, closed).

### 5.2 Summaries and assertions

The accepted census fixes N original physical files, S synthetic cases, the three G1
file counts (E byte-exact, M exact outside declared marks with masked bytes per rule,
D compared as documents), per-profile counts and supported G3 counts. The
old 556 is a baseline, not the final count. Explain additions individually and
check pinned hashes as well as counts.

```text
Corpus: N original files, N G1 passed (E exact, M masked, D document), N imported documents G2 equal, 0 unknown properties
Fixtures: S cases, all expected results matched
Own: all eligible documents G-own equal, 0 strict export losses
G1: E byte-exact, M exact outside marks, D compared as documents
Masked bytes by rule: <rule> <bytes>, ...
Schema: 0 unclassified sites, 0 registration ambiguities
```

Reports substitute actual command output for symbols and enumerate G3 checked
and unavailable families. Counts reduced by skipped inputs fail.

| layer | assertion after 9.7 |
| --- | --- |
| Product | Zero warnings. Formats tests cover codec pairs, canonical bytes, edits, diagnostics, limits, the version check, rule-based G1 and schema hashes. Units tests cover profiles, mappings and game validation |
| Persistence | Existing three summary lines retained, plus census-based summaries above. Rule-based G1 for every in-scope original (pinned exact, masked and document counts and masked bytes per rule), G2 for eligible documents, G-own for all own fixtures, explicit G3 coverage |
| Oracle | Seven scenarios, 177 of 177 saves are current own documents. Strict exports lose nothing and equal native saves in byte and model modes. All 177 satisfy G2 and G-own |
| Frames and language-frames | Existing frame counts and masks unchanged. Every in-scope actual state is own JSON, compared through strict export. Pixels remain independently compared |
| Scenarios | `Scenarios: PASS`, 23 shipped scenarios, 92 complete states equal in byte/model modes and 92 frames equal. Native source-map identity retained and every original open passes G1 |
| Integration | Zero fallback loads. Valid edits preserve identity. Invalid preflight leaves the live game intact. Failed writes preserve prior files. Hand edits and changed layers invalidate previews |
| Additional own checks | Separate exact counts for native-backed own resumptions, mapping anchors and negative adapter checks, without replacing or reducing the 177-save or 92-state measures |

The external schema checker verifies the entire section 1.3 inventory. Dynamic
and conditional sites name reviewed rules. Drift, unexplained size changes and
unclassified readers fail. Missing G3 support never reduces G1 coverage.

Section 9 gives the lines each layer printed at the verification run. Two assertions of the table
have no separate line there: G2 and G-own of the 177 game-written oracle saves (the layer exports
them strictly and compares the exports), and the mapping anchors and negative checks, which run as
cases of the comparator tests inside the oracle layer's test totals.

## 6. Transition cost, exit and adjacent specifications

### 6.1 What 9.7 retains

The driver chooses the binary-image bridge for 9.7. It bounds the initial engine
change and retains current adapters, but every own load/save still passes through
Delphi widths, property numbers, call order, record layout and stream behavior.
It also costs conversion time and memory. JSON alone removes none of these
internal constraints and does not make persisted `rwData` records plain.

9.6 adapters remain in `ReadWrite`, as 9.6-6 does for production orders.
`ToFields`, `FromFields` and proposal twins remain the original-kind bridge.
Documents name stable cases and their fields. Unknown cases retain original
discriminators and presence. A mapping merged after 9.7-3 adds a version and
migration from flat fields. Amend 9.6 assumption 2 to name both the converter
and transitional adapter as owners of numeric legacy knowledge.

The mappings merged inside 9.7-3, so version 1 holds them and no migration from flat fields
exists. 9.7-4 amended assumption 2 in `unions-and-kinds.md` 4. The cost is measurable: a load holds the file bytes,
the inflated payload, the JSON tree, the engine image, the engine's memory stream copy and
then the game objects, and a save adds the engine image, its JSON tree, the re-encoded image of
the check and the UTF-8 text (section 9).

A persisted array resize before retirement requires an original-size projection,
extra-entry storage, absence defaults, shrinking behavior and reference remapping.
Extra entries survive own save/reload. Token events sharing images need compatible
handling too. Essential state is never silently truncated for original export.
Strict export refuses it. This is the concrete cost behind X28 and issue #72.

### 6.2 Port state and mods

Property ids `0x40000000` to `0x4FFFFFFF` are port features. Mod property ids start
at `0x50000000`. Unmodded play writes the port range when a lost dungeon combat leaves an item on
the prisoners. It writes no mod-range id. The `rw*Ex` zero rule omits extension state and
rules identity when empty. The oracle's scenarios leave the prisoners list empty and need no
extension mask. Own documents name this state.
The original image refuses a present member in either range and names its document path
(`persistence-tree.md` 17). It writes no such id. `PrisonersArmy.Items` is the first member
in the port range. An empty list is absent. A list that holds an item is stored, and that save
has no engine image. Version 10 adds `AIGroup.Status` (`1073741825`), `HeroControl.HeroOrder`
(`1073741826`), `Player.StructureOrder` (`1073741827`) and `AIGroup.UnitOrder` (`1073741828`),
each with a drop projection. Version 11 writes `Player.HeroesOrder` (`1073741829`), `PlayerMagicControl.EnchantmentOrder` (`1073741830`), `UnitControl.UnitOrder` (`1073741831`), `Player.GroupOrder` (`1073741832`), `Player.ArmyOrder` (`1073741833`) and `Army.IndependentRelation` (`1073741834`), each with a drop projection. `Player.HeroesOrder` is written for every player, Independent included, and an empty list is stored. Every id list in this range is absent when it is empty. No port id is reserved. `Army.IndependentRelation` is absent at default -1, and `Army.Clear` restores that default before assignment into a reused army. Version 12 also writes `ArmyInfoEventLog.Triggers` (`1073741835`) with a drop projection. It is absent when the log opens on all three triggers, and a version 12 document written before the member loads with all three (`deviations.md` section 161). A campaign save nests the current map's document, so the list is there
after the campaign loads. Strict export of that campaign refuses the list and names the path.

The stronger F5 and F10 contract overrides roadmap amendment 4 and X15: strict
export refuses unrepresentable state rather than dropping it with a report or
masking it. Only explicit schema-defined lossy export drops values, reports every
loss and stays outside G2 and the gate. Reserved ids are not a claim that original
games accept them.

Future mod persistence adds qualified class, case and resource names under a
version bump. Original references remain integers. Domain annotations start in
9.7 and later cover names in properties, lists, records and payloads. Decode a
reference-bearing payload before allowing mod ids into it. The facade assigns
numeric ids and registers fragments. Mods never choose numbers or call internal
catalogs directly.

Future `$mods` entries are rules dependencies even when a mod only patched stats
and no object names it. Missing or incompatible gameplay dependencies refuse
normal loading. Any explicit recovery action is separate and reports changed
rules. Port migrations precede mod migrations in dependency/load order, with
stable names and source provenance. Conversion never executes mod assemblies.
These contracts supersede the weaker missing-mod rule in the mod design notes (section 5.2).

PFS conversion remains milestone 10 game-set work, including CRC semantics and
non-property data. It is not already shipped by 9.7. The race lift adds port-owned
race data without altering shipped files, a stable race reference domain, and
array and bit-field widening before a 14th race is accepted. Fixed player count
is a scope choice, not a logical consequence of G1.

### 6.3 Exit from the Delphi image

Complete this exit at the latest before any persistence interface becomes stable
mod API in milestone 10. It is a dependency of that API and its SDK baseline,
not an unowned cleanup after milestone 10. 9.7 ships the transition and specifies
the exit, without claiming its implementation complete.

1. Define a typed persistence tree API with stable names, identity, presence,
   defaults, references and extensible records and lists. Give it a direct document
   backend. Renaming numeric `rw*` methods alone is insufficient.
2. Move original ids, widths, raw layouts, order and compression into legacy codec
   adapters over the tree. Replace raw persisted record copies with explicit
   field serialization. Retain unknown original values and semantic residue
   without imposing legacy layout on C# types.
3. Migrate engine serializers class by class. Move own load/save onto the direct
   backend, preserving construction and load semantics in the engine. Retain
   historical document decoders/migrations and independent original import/export.
   Conversion still creates no game objects.
4. Separate token-event transport from disk persistence where they share images.
   Keep explicit legacy packet adapters until networking changes them. Transport
   widths never silently limit new own state.
5. Finish migration before marking an interface stable. Prove extended arrays and
   richer cases beyond original layouts, lossless own reload, strict refusal of
   unrepresentable exports, historical migrations, G1/G2/G-own and the native gate.
   Inventory checks show no Delphi binary image on the own disk path and no raw
   legacy persistence requirement in the stable mod interface.

Milestone 10 planning allocates named implementation briefs for these steps before
publishing a persistence API baseline. Until then `ReadWrite`, numeric `rw*` and
raw `rwData` are transitional reachable APIs, not stable contracts. This replaces
the mod design notes' proposal to stabilize them and the roadmap's deferral of named
persistence until after milestone 10. 9.6 is not blocked by exit implementation.
Mod work that still uses the bridge carries the stated temporary costs.

Step 1 is implemented for the pilot classes in `persistence-tree.md`. Step 2 is implemented.
Version 2 stores enum bytes, sets and fixed integer arrays as names
and lists. Version 3 stores padded records, the ability bit array and raw primitive values, and
the original backend writes one object's tree to the property-table image and back with no
`ReadWrite` on that path (`persistence-tree.md`). PE-2c-2 adds the integer and byte lists and
the keyed dynamic members to the tree and the direct path, with no document change. PE-2c-3,
version 4, stores the list-typed `stream` callbacks, the bit lists and the enum lists as lists,
indices and names. PE-2c-4 adds the map fields, the sprites and the campaign map to the tree and
the direct path, with no document change. PE-2c-5, version 5, stores the image sequence lists as
layers, the terrain list as pairs, the ILB library as base64, the flood terrain as changed
hexagons, the single as a number and the fixed dynamic items with their slot, and puts these
shapes, the grouped lists and a bit list member on the tree and the direct path. With it step 2
is implemented: the mapped classes are the only shapes the direct path refuses, and PE-3 owns
them. PE-3-b to PE-3-e put the engine classes on the tree, and PE-3-g moves the game's own
loads and saves onto it: no engine image remains on the own disk path, and an original load reads
its tree through the original backend after the converter's G1 check (`persistence-tree.md` 12).
PE-3-h moves copies, assignments and comparisons onto the tree and reads and writes the game set
files, the system hero and item libraries and the e-mail game index, which stay original files,
through the original backend (`persistence-tree.md` 13). PE-3-i retires `ReadWrite` family by
family: the units, abilities and items have none since its first pull request, the world map,
terrain, structures, production and drawing none since its second, the players, campaigns,
diplomacy, event logs, spells, AI, interface and sound classes none since its third, the combat
classes none since its fourth, and the engine base methods no token event or packet
reaches none since that same pull request (`persistence-tree.md` 14). PE-4-a retires `ReadWrite`
for the token events and the packets and for the five base methods they reach, deletes the
storage streams, and writes the packets through the original backend with the packet's class
table (`persistence-tree.md` 15).
That is the legacy packet adapter of step 4. PE-4-b gives that adapter the transport profile of
the same schema classes (`persistence-tree.md` 16). A packet is a profile of that schema. The
disk containers stay the file profiles, and the class table stays the one schema. A value the
legacy image cannot carry, including port-range state and a list longer than its original array,
is refused with its document path and is not truncated. The own document keeps it. The same
refusal applies to the disk image (`persistence-tree.md` 17). The adapter stays that legacy
image until `docs/specs/networking.md` replaces it. This specification does not define that
file. Steps 1, 2, 3 and 4 are done. Step 5 is done for port-only state, one extended array,
validation through the document backend, and the inventory of the own disk path and the public
persistence interface (`persistence-tree.md` 18). The migration chain (PE-5-b) is dropped. Own
formats are not stable yet, so there is no chain to keep. There is no pinned schema and no
`versions.json` history for a migration. `milestones.md` section 10 names the done part of the exit
as step 10.4's prerequisite. 10.4 itself is not done.

### 6.4 Cross-document reconciliation

Step 9.7-4 records these resolutions in the named documents.

| document | resolution | recorded by 9.7-4 in |
| --- | --- | --- |
| 9.6 specification | Current step numbers, stable case names, lossless unknown cases, meaningful unused values in the model, numeric knowledge in the transitional adapter as well as converter | `unions-and-kinds.md` 4 |
| Construction form | Third `ClassRegistry` block and completeness checks. Descriptors before kinds before mappings. The mod facade owns allocation rather than mod module initializers | design notes |
| 9.5 specification | P1b supplies frozen `Cp1252` and `IsMapped`. Engine byte boundaries remain during transition. Strict JSON refusal does not change font/input normalization | `strings.md` 2.7 |
| Mods design | PFS stays milestone 10 work. Reference annotations, qualified names, declared rules dependencies, strict export and the API exit prerequisite apply | modding plan |
| Roadmap | Split ranges, zero rule, C10 dependency, strict export, transitional adapters and exit before stable milestone 10 persistence API | `../milestones.md` section 10 |
| Product persistence | Correct `rwStrings`, specify profiles and G1 domains, distinguish JSON disk format from retained image, defer plain persisted records until explicit adapters exist | `persistence.md` 1 and 5 |
| Product testing | Independent Python model reads, untouched native references, strict actual-side export, exact corpus checks versus timer-normalized behavior, own resumptions | `testing.md` 3.2 |
| Product design, platform and milestones | Primary JSON for scoped families, PFS exclusion, safe user writes, extensions, export rules, transition cost and exit | `../design.md` 5 and 9, `platform.md` 7, `../milestones.md` row 9.7 and section 10 |

These stronger contracts resolve conflicts. Older wording in another document
never authorizes automatic loss, stable numeric persistence API or an oracle bypass.

## 7. Step sequence and done measures

Each implementation step records command output, file scope and actual base.
The commands here are acceptance criteria for each step. Product changes keep the
verification suite passing, build with zero warnings and run relevant tests. The 13
layers retain their established counts, with new fixture counts reported separately.
A changed established count is a finding, not an automatic pass.

| step | scope | done beyond the existing suite |
| --- | --- | --- |
| 9.7-0 census | External census tool, schema draft, JSON census and Markdown summary. Profile, site, oracle-reader, reference-domain, opaque-data and residue inventories, pinned corpus and fixture plan | Census reports baseline files by kind/hash, explains additions to 556, inventories 12 shipped PFS files and the e-mail list as excluded, lists zero unexplained sites and registration ambiguities, and identifies missing fixtures. Reports data maxima and model coverage |
| 9.7-1 formats and CLI | `src/Formats`, `src/Formats.Tests`, `src/Convert`, solution/project entries. No Units edit. Data-only validation interfaces, schema, profiles, codecs, source spans, diagnostics, residue, normalization, migrations and safe CLI output | `dotnet test src/Formats.Tests` passes. `aowconv check --expect <census.json>` over corpus and fixtures prints section 5.2 with actual counts. All profiles pass G1, eligible documents pass G2 and all own fixtures pass G-own. Fixtures pin edits, locations, limits, nested compression and migration chains. Report size, latency and peak memory |
| 9.7-2 oracle adapter | External oracle readers and comparator tests from census, plus schema check and verification runner | Comparator tests pass with native/own pairs, independent anchors and negative cases. Reference hashes remain unchanged and exports lose nothing. Verification suite passes on unchanged product with native actuals still supported. Full own-output and game-resumption assertions activate at 9.7-3 |
| 9.7-3 game switch | Profiled Engine/HSEngine and census calls after C10, Units project reference and registration, content validation and tests, atomic replacement in file service and hosts, Headless/Game logs, preview measurement and any required cache. Native reload fixtures and resumption checks where existing evidence is insufficient | Full verification passes with section 5 assertions, 177 current own saves and 92 current own scenario states, zero fallback and zero losses. Valid-edit and every 2.7 refusal test passes before live mutation. Write-failure and cache tests pass. Own resumed play matches established native reload evidence, with separate counts |
| 9.7-4 documents | Product design 5/9, persistence 1/5, testing 3.2, platform 7, milestone row and report | All dispositions and cross-document resolutions describe implemented code and actual evidence. Reports carry command outputs, counts, supported/unavailable G3 families, PFS exclusion, transition cost and milestone 10 exit prerequisite |

Before 9.7-3, reconcile the early schema and inventory against main after C10 and
9.6-4. Record moved symbols and changed codecs while retaining persisted names.
Never silently regenerate accepted expectations. The reconciled inventory and
actual reference validators form part of 9.7-3 acceptance.

9.7-0 starts alongside other work because it changes no product code. 9.7-1 waits
for 9.7-0 and 9.5-P1b, and merges between whole-tree passes outside the 9.5 freeze.
9.7-2 starts when 9.7-1 has a working strict exporter and merges after it.

9.7-3 starts after 9.7-1, 9.7-2, CF-3 (former 9.4-7), 9.5-1, C10 and 9.6-4 merge.
CF-3 establishes the registry, 9.5-1 moves file entries to `string`, C10 finishes
file/member renames, and 9.6-4 finishes Engine/HSEngine message slots. Work beside
9.6-5 to 9.6-7 requires coordinated disjoint edits. The second merge rebases and
reruns affected checks. Registry and project edits also overlap, so file-access-only
overlap descriptions do not replace inspection of those changes.

Order and proposal mappings land with whichever of 9.7-3, 9.6-6 and 9.6-7 lands
later. A mapping added after the switch carries a version bump and migration from
flat fields. 9.7-4 follows both 9.7-3 and 9.6-7.

How the steps ran:

| step | landed | notes |
| --- | --- | --- |
| 9.7-0 census | 2026-10-30 | The census reproduced the 556-file baseline with delta 0 and was refreshed over the trees of 9.7-3, last over `89a686b` |
| 9.7-1 formats and CLI | PR #94, 2026-11-05 | Checked with `aowconv check --expect <expectation.json>` pinning the census SHA-256 and layout counts |
| 9.7-2 oracle adapter | 2026-11-05 | Resolves own actuals through one strict batch per run directory (5.1). Kept native actuals until 9.7-3 |
| 9.7-3 game switch | PR #111, 2026-11-06, main `fb52e0c` | The production order and diplomatic proposal mappings landed here, in version 1, after 9.6-6 and 9.6-7 merged. Review fixes A to H: the file dialog close order (2.7), the unit validators in `aowconv check`, the CRC forms over the engine image (4.1), the preview cache bound (4.3), the flush before the replacement (4.2), the logged header listing (4.2) and two tests of 2.7 |
| 9.7-4 documents | this revision | The report is section 9 |

## 8. Second opinion disposition

| finding | disposition | reason and applied contract |
| --- | --- | --- |
| F1 | Applied | Driver selects transitional image backend for 9.7. Section 6 states costs and a five-step exit before stable milestone 10 persistence API |
| F2 | Applied | Stable slots, structural/content validation, reference rules and preservation on preflight failure in 2.4 and 2.7 |
| F3 | Applied | Source spans, migration provenance and located valid-JSON diagnostics shared by CLI/game in 2.8 |
| F4 | Applied | Value/container residue, verified fingerprints, nested compressed bytes and edit invalidation without semantic loss in 2.5 |
| F5 | Applied | G1, representable G2, G-own and bounded G3 in 3.3. Both writers emit container metadata. Strict export overrides automatic drops |
| F6 | Applied | Pinned scope/corpus in section 1. PFS stays original until milestone 10. Missing profile fixtures supplement the 556 baseline |
| F7 | Applied | Census includes dynamic/conditional operations, real string codecs, raw layouts and per-engine identity |
| F8 | Applied | Row formatting, total order, exact encodings and honest normalization in section 2. Game reload is separate from codec idempotence |
| F9 | Applied | Damaged own input and unsupported versions never fall back. Section 4 removes automatic legacy bypass |
| F10 | Applied | Native references stay independent, all actual readers adapt, losses checked before export, anchors, negative checks and own resumptions in section 5 |
| F11 | Applied | Historical contracts and mapping behavior pinned. P1b is the one frozen encoder, strict refusal replaces report-only text loss |
| F12 | Applied | User roots/layers retained, atomic replacement, memory measurements and reliable cache invalidation in section 4 |

No finding is rejected. Collected roadmap amendments apply with the stronger
export and text-input rules above. The driver's exit deadline supersedes the
roadmap's later named-persistence deferral. Readiness means contracts and brief
dependencies are specified, not that implementation or gate evidence already exists.

## 9. Result

### 9.1 Verification summary

All 13 verification layers passed on the tree of main `fb52e0c` (tree `89a686b`, 2026-11-06,
1,260 s with 8 jobs):

```text
product: PASS (3646 tests, 2497 platform assertions, 36 headless checks, sort dump 2994 lines, Strings check: 0 findings, zero build warnings)
transpiler: PASS (328 tests)
remaining-todos: PASS (remaining TODO checks: 53 passed, 0 failed, movement checks: 27 passed in 13 groups)
forms: PASS (253 tests, reference diff 81 of 81 files in forms-reference.diff)
localization: PASS (L1/L2: PASS, 6683 entries, 100245 lookup checks, 181410 assertions | Behavior: PASS, 1051 assertions across format variants, malformed files, context fallback, native restoration and language settings | Components: PASS, 66900 assertions for TIvDictionary, generated resource startup, object trees, shared form dictionary and reload)
probes: PASS (46 matched)
persistence: PASS (7200 byte fixtures, 200 resumptions, 12 structural/profile checks | Schema: 0 unclassified sites, 0 registration ambiguities (1152 sites, 980 property rules, 43 dynamic sites naming 7 reviewed rules, 110 conditional property sites with reviewed presence and absence rules) | 766 census pins | 306 oracle readers classified | Product sources: 0 of 638 pinned sources differ and 0 are absent, census base 89a686b | Corpus: 556 original files, 556 G1 equal, 556 imported documents G2 equal, 0 unknown properties | Fixtures: 85 cases, all expected results matched | Own: all eligible documents G-own equal (595 documents), 0 strict export losses | Layout: 3142 parts in 61 original files, 0 unexpected case residues | Validation: 556 imported documents pass the unit validators (unit-content, 4 mapped classes), 0 refused | Expect: layout parts, residue files, categories, per-profile residue, legacy rules and case residues match the pinned expectation file (b89a84c16793))
oracle: PASS (7 scenarios, 177/177 saves equal to original in byte and model modes, export: 177 own documents, 0 strict export losses, 0 native actual states, Own resumptions: 7 scenarios, 7 own inputs loaded, 28/28 following saves equal to native reload evidence, 0 losses, oracle tests: 48 run, 0 skipped)
frames: PASS (100/100 pixel-identical, zero masks, 61 states and 7 dialog saves equal, export: 68 own documents, 0 strict export losses, 0 native actual states)
audio: PASS (P5 audio: PASS, 214 WAV decoded, 24 songs rendered 5 seconds each to memory, song end and loop, Galaxy fades and samples, 4 muted SDL presets, title startup, missing library, 460 assertions)
pacing: PASS (300 frames, 32.895..33.108 ms, no catch-up after 70.218 ms)
language-frames: PASS (L3/L4, 7/7 frames pixel-identical, German complete map state equal, English Undead rendered, German glyphs present, export: 1 own documents, 0 strict export losses, 0 native actual states)
scenarios: PASS (Scenarios: PASS, 23 shipped maps started through menus, shipped titles and descriptions verified, human first player, 3 completed turns each, 92 complete states equal (both), 92 frames equal, zero masks | Scenarios export: 92 of 92 actual states own documents, 92 strict exports, 0 losses, 0 native actuals, 92 expected states and 23 source maps native)
```

The product layer's 3,646 tests are `Rtl.Tests` 338, `Units.Tests` 3,033 and `Formats.Tests` 275.
The persistence layer ran the schema check and passed:

```text
Schema: 0 unclassified sites, 0 registration ambiguities (1152 sites, 980 property rules, 43 dynamic sites naming 7 reviewed rules, 110 conditional property sites with reviewed presence and absence rules)
Pins: 766 of 766 census files present with their pinned size and SHA-256 (556 in scope, 210 inventory only), census 22b21ce4ad56
Oracle readers: 306 call sites in 23 files, 0 unclassified or drifted (native-only 142, not-a-reader 8, original-only 30, pinned-native-product 3, resolved 28, test 95), 9.7-0 census listed 306
Product sources: 0 of 638 pinned sources differ and 0 are absent, census base 89a686b
```

and `aowconv check --expect <expectation.json>`:

```text
Corpus: 556 original files, 556 G1 equal, 556 imported documents G2 equal, 0 unknown properties
Fixtures: 85 cases, all expected results matched
Own: all eligible documents G-own equal (595 documents), 0 strict export losses
Layout: 3142 parts in 61 original files, 0 unexpected case residues
Validation: 556 imported documents pass the unit validators (unit-content, 4 mapped classes), 0 refused
Schema: 0 unclassified sites (census 22b21ce4ad56), 0 registration ambiguities in 3 engine tables (measured at schema load, 970 classes, schema 5ecbbc56c94a)
Pinned: 556 of 556 census files present with their pinned SHA-256
Profile campaign: 2 files, 2 G1, 2 G2, 2 G-own, 0 layout parts in 0 files
Profile hero-list: 2 files, 2 G1, 2 G2, 2 G-own, 0 layout parts in 0 files
Profile scenario-set: 1 files, 1 G1, 1 G2, 1 G-own, 1 layout parts in 1 files
Profile tactical-hsm: 59 files, 59 G1, 59 G2, 59 G-own, 2999 layout parts in 52 files
Profile world-hsm: 492 files, 492 G1, 492 G2, 492 G-own, 142 layout parts in 8 files
Layout parts by category: gaps 5, header-extensions 1, table-form-order 3136
Legacy rules: LEGACY_VALLEY01_SPRITE 1 in 1 file(s) (install:Scenario/Campaign/Valley01.CSM)
G3: unavailable in aowconv. Independent model-reader checks for world-hsm and tactical-hsm payloads run in the external verification suite. Other profiles have no independent reader yet.
Measure: install:Release/Release.hss (scenario-set), 1060096 bytes, 1060096 payload bytes, own JSON 2222594 bytes, import 16 ms, export 33 ms
Measure: oracle:original/large/large-original-a/day-20.asg (world-hsm), 116037 bytes, 908397 payload bytes, own JSON 4127313 bytes, import 404 ms, export 162 ms
Measure: oracle:original/large/large-original-b/day-20.asg (world-hsm), 116037 bytes, 908397 payload bytes, own JSON 4127313 bytes, import 402 ms, export 163 ms
Expect: layout parts, residue files, categories, per-profile residue, legacy rules and case residues match the pinned expectation file (b89a84c16793)
```

The oracle layer's per-scenario lines are `Oracle small: 51/51 saves equal in byte and model modes,
list normalizations [], 51 own documents exported with 0 losses, 0 native actuals` and the same
with 21 of 21 for `large`, `underground`, `large_igor`, `heroes`, `magic` and `water`, then
`Oracle export: 177 of 177 actual saves own documents, 177 strict exports, 0 losses, 0 native
actuals`. The own-resumption runner printed `Own resumption <scenario>: 4 day saves from an own input,
all equal to the native run in byte and model modes` for each of the seven, then `Own
resumptions: 7 scenarios, 7 own inputs loaded, 28/28 following saves equal to native reload
evidence, 0 losses`. The comparator unit tests ran 48 tests, all OK.

What holds. Every in-scope corpus file, 556 of 556, round trips byte for byte under unmasked G1,
and every imported document satisfies G2. The game writes only own documents: 177 oracle saves,
92 scenario states, 68 frame states and dialog saves and 1 language-frames state are own JSON,
and their strict exports lose nothing and equal the native references. The boundary has no
fallback path (4.1), and no layer found a native actual state. The own resumptions are a
separate count: 7 own inputs loaded, 28 following saves equal.

### 9.2 G3 families

| profile | G3 |
| --- | --- |
| `world-hsm` | Supported. `ModelReader` reads the 177 oracle saves and the 92 scenario states in model mode, all equal |
| `tactical-hsm` | `ModelReader` reads tactical payloads, but no gate layer runs G3 over the 59 tactical maps. G1 and G2 cover them |
| `campaign` | Unavailable: no independent reader. G1, G2 and G-own cover the 2 campaign definitions and the campaign save fixtures |
| `scenario-set` | Unavailable: no independent reader. G1, G2 and G-own cover `Release.hss` |
| `hero-list` | Unavailable: no independent reader. G1, G2 and G-own cover the 2 release lists and the fixtures |
| `item-list` | Unavailable: no independent reader. No original exists, the fixtures cover the family |

### 9.3 Measurements

9.7-1 measured `aowconv info` in Release, one process per file, cold JIT:

| file | original | payload | own JSON | import | write | parse | export | peak working set |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `Scenario/Campaign/Valley Highman.csm` (largest map) | 82330 | 781077 | 3037782 | 378 ms | 35 ms | 164 ms | 158 ms | 122.2 MiB |
| `Scenario/Custom/After the Fall.HSM` (largest custom map) | 78016 | 754710 | 2988622 | 381 ms | 36 ms | 193 ms | 131 ms | 134.1 MiB |
| oracle `large-original-a/day-20.asg` (largest save) | 116037 | 908392 | 4126756 | 421 ms | 46 ms | 203 ms | 149 ms | 149.4 MiB |
| `Keepers.CAM` with After the Fall as its map (`.acg` fixture) | 144292 | 144292 | 3355024 | 477 ms | 35 ms | 164 ms | 238 ms | 140.3 MiB |

9.7-3 measured the game's loads and saves through the boundary with the Release scratch tools,
on the same machine while another implementer run was active:

| file | original | image | own JSON | original load | own load | save | peak |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `Valley Highman.csm` (largest map) | 82330 | 781077 | 3037782 | 502 ms | 308 ms | 539 ms | 186.3 MiB |
| `After the Fall.HSM` | 78016 | 754710 | 2988622 | 503 ms | 265 ms | 529 ms | 176.8 MiB |
| `large-original-a/day-20.asg` (largest oracle save) | 116037 | 908392 | 4126756 | 597 ms | 375 ms | 571 ms | 209.0 MiB |
| `Keepers.CAM` with After the Fall (`.acg`) | 146672 | 146672 | 3359784 | 680 ms | 409 ms | 649 ms | 230.3 MiB |
| `Release.hss` | 1060096 | 1060096 | 2222594 | 108 ms | 47 ms | 45 ms | 122.0 MiB |

PE-3-g measured the game's own routines after the switch to the tree (`persistence-tree.md` 12)
with `Aow.Headless --measure-persistence`, one process per file, which the pacing layer of the gate
runs and reports in its summary line. The original load is the game's load of the original file:
`LoadHsm` of a map or save, which also loads the scenario set the map names, `LoadCampaign` and
`LoadHsm` of After the Fall for Keepers, and `LoadHss`. The save writes the own document
(`SaveHsm`, `SaveCampaign` with its embedded map, and `SaveHss` with the nine game set files beside
it), and the own load loads that document back (with `LoadCampaignMap` for the campaign). Each
time holds the engine's work, so it is not the boundary time of the table above. Debug build, as
the pacing layer runs it, on the same machine in use:

| file | own JSON | original load | save | own load | peak |
| --- | ---: | ---: | ---: | ---: | ---: |
| `Valley Highman.csm` | 3026465 | 1458 ms | 512 ms | 1065 ms | 189.1 MiB |
| `After the Fall.HSM` | 3037212 | 1407 ms | 498 ms | 1009 ms | 191.4 MiB |
| `large-original-a/day-20.asg` | 4164393 | 1557 ms | 557 ms | 1210 ms | 204.7 MiB |
| `Keepers.CAM` with After the Fall (`.acg`) | 3260581 | 1483 ms | 762 ms | 1447 ms | 215.1 MiB |
| `Release.hss` | 2680454 | 331 ms | 415 ms | 248 ms | 136.9 MiB |

A Release run right before it measured 539 to 824 ms for the saves of the maps and the campaign
and 1354 to 2087 ms for their loads, slower than the Debug run, which shows the noise of the
machine in use. The own JSON of a map saved by the game holds the state after the game's load, so
its size differs from the converter's document of the original file in the table above.

A world map or save as an own document is 3.9 to 4.5 times the size of its engine image and 36
to 38 times the size of its compressed original. The listing and the preview cache are in 4.3, the live representations in
6.1. Pacing at the gate: 300 frames at 32.895 to 33.108 ms. The last full verification run before
the switch with 13 layers passing (2026-11-05, native actuals) took 1,178 s and
paced at 32.988 to 33.273 ms. The switch gate took 1,260 s. Both gates ran 8 jobs on a machine
in use, so the difference is not attributed.

### 9.4 The Valley01 rule

Sprite 51 of the map field at x 74, y 91 on level 0 of `Scenario/Campaign/Valley01.CSM`
(inflated offset 0x41565) stores class id 132462, `Resource` (Delphi `TFlagMessageEventResource`) in the 1.36 engine
table, with five short entries: id 1 (4 bytes), ids 3 and 4 (one byte each, 74 and 91, the field's
own coordinates) and ids 10 and 12 (one byte each, 0). It is the only resource-class sprite in the
install and oracle files. The shape is a map object image of an earlier build. 1.36 reads it
through `MapObjectResource.ReadWrite` (Delphi `TMapObjectResource`) and never reads ids 10 and 12. Rejecting it makes the first
map of the shipped Valley campaign unloadable through the converter, so 9.7-1 accepted it under one
named rule, `LEGACY_VALLEY01_SPRITE` in `schema.json` `legacyShapes`: only for a
`Resource` stored as a `MapField` (Delphi `TMapField`) sprite, the class decodes with the fixed legacy
shape `ResourceId` (id 1, i32), `LegacyHexX` (id 3, u8), `LegacyHexY` (id 4, u8), `UnknownProperty10`
(id 10, u8) and `UnknownProperty12` (id 12, u8). Any other id in that context is an unknown
property, and the class keeps its 1.36 shape elsewhere. Export writes the legacy shape back byte
for byte, so G1 holds and the engine reads the image the original reads. The check expectation
pins the rule to exactly one occurrence in that file.

### 9.5 What 9.7 leaves

- PFS. The 12 shipped `.pfs` game set files and `EmailIn/egames.pfs` keep the original format and
  their original paths through `ReadFromFileCrc` and `WriteToFileCrc`. They are inventoried by
  the census and excluded from conversion and from every count above. Their conversion, CRC
  semantics included, is milestone 10 work (step 10.1, 6.2).
- The transition cost (6.1). Own loads and saves of the in-scope profiles go through the tree
  and the document backend. Import and export go through the same tree since issue 466
  (`persistence-tree.md` 8), and the packet adapter and the original files use the original
  image. Conversion of an original adds the time and memory of
  section 9.3. Version 3 stores a padded record's fields, the ability bits and a raw primitive
  as names, lists and plain values. Version 4 stores the list payloads of `rwStreamProc` and the
  bit lists as lists and indices. Version 5 stores the resource payloads, the flood terrain and
  the single as layers, pairs, base64, changed hexagons and a number. Only the mapped
  discriminator `DiplomaticAction.Kind` stays exact hex. Version 6 (issue 230) stores every
  member under the name of its C# member and drops the migrations of the earlier versions.
  A persisted array keeps its original size until an adapter of X28 gives its extra entries a
  port-features property.
- The exit (6.3). Step 1, the typed persistence tree and its direct document backend, is
  implemented for the pilot scope in `persistence-tree.md`. Step 2 is implemented.
  Version 2 stores enum bytes, sets and fixed integer arrays. Version 3 stores padded records,
  the ability bit array and raw primitives, and the original backend is the direct tree-to-image
  path. PE-2c-2 put the integer and byte lists and the keyed dynamic members on the tree. Version
  4 (PE-2c-3) stores the list payloads, the bit lists and the enum lists as lists, indices and
  names. PE-2c-4 put the map fields, the sprites and the campaign map on the tree. Version 5
  (PE-2c-5) stores the resource payloads, the flood terrain, the single and the fixed dynamic
  items, and puts them, the grouped lists and a bit list member on the tree. Version 6 (issue 230)
  renames the stored members to their C# names. PE-3-b to PE-3-g implement the own disk path of
  step 3: the game loads and saves the in-scope profiles through the tree, with no engine image
  on that path. Steps 4 and the rest of step 3 are done, and so are port-only state and the
  inventory of step 5. The migration chain of step 5 is dropped. Own formats are not stable yet, so there is no chain to keep. The exit is a
  prerequisite of milestone 10: no persistence interface becomes stable mod API before it. Step 10.4
  itself is not done.

### 9.6 Open items

- The user-facing statement that a save under an original's name writes an own document beside
  it (4.2) is not in the product's `README.md`.
- `aowconv info` prints `Game content validation arrives with 9.7-3.` and runs no unit
  validator. `check` and the game run them.
- Version 1 maps no `rwData` record to named fields, annotates no reference domain in the schema
  and defines no lossy projection (2.2, 2.3, 3.2).
- The file dialog's close order (2.7) is covered by `FileDialogPreviewErrorTests`.
