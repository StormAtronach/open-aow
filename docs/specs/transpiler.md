# Transpiler specification: Delphi 3 to C#

Status: the product hand-over took place on 2026-10-27. This specification records the
reference transpiler. Product source lives in `src/Game` and `src/Engine` and is edited by hand.
The RTL has since dropped members that only emitted code called (`Box`, `FromBox`,
`Unbox(IntOrRef)`, `BytePointer`, `ReferenceFromId`, the implicit `Ptr<T>` to span conversions), so
reference output that uses them no longer builds against `src/Rtl`. The sections below describe the
output as the transpiler emits it.

State: draft, 2026-10-24. Decisions in `../design.md` section 3 apply.

The transpiler reads the recovered Delphi 3 units of the transpile set and writes C# 15 for .NET 11
that compiles against the RTL shim (`rtl-shim.md`). It is regenerable: the same input gives the same
reference output. The product units and former overrides are now edited by hand. This document fixes the pipeline, the mapping
of every construct the source uses, the normalization of the byte-matching idioms, the semantic
traps, the override mechanism, the report and the done measures.

What the output is for. The generated tree is the first stage of the port (`../design.md`, the
preamble and section 9): a mechanical starting point that the oracle proves and that is then
rewritten by hand into idiomatic C#, piece by piece. Three consequences shape every mapping below:

1. The translation is allowed to be a calque. Byte strings, `Ptr<T>`, metaclass objects, split
   constructors and `with` blocks as scoped locals are accepted because they will be rewritten.
   A mapping is judged by whether it is right and whether it is cheap to replace, not by whether
   it reads well.
2. Scaffolding stays out of the logic. Everything the generated code needs that the Delphi did not
   express lives in shim types, base classes, extension methods and generated tables, never as a
   pattern repeated inside method bodies. The test: rewriting one method by hand replaces that
   method's body and touches nothing else. A mapping that fails the test (a bookkeeping call at the
   top of every method, a wrapper around every field access) is wrong even when it works.
3. Nothing is generated that the source does not need. A facility is emitted for the classes and
   members that use it, not for every class, because every unused line is a line a later rewrite
   has to read and delete. Sections 4.3 and 4.4 apply this to records and metaclasses.

Lifecycle. Regeneration ended at the hand-over on 2026-10-27 after the headless oracle passed
(`../milestones.md` 2.4). The C# tree is the source of truth. The transpiler produces reference
diffs outside the product repository for upstream changes that are then ported by hand.

The numbers in this document come from a survey of `src/delphi3` in the `aow` recovery repository
on 2026-10-24 over the units in the transpile set (section 3 of `../design.md`). They size the
work and show which constructs matter. Section 10 lists them.

## 1. Inputs and outputs

Inputs:

- The transpile set: the units listed in `../design.md` section 3, under `src/delphi3` of the
  `aow` recovery repository, with their include files. The set is listed in a TOML unit manifest,
  one entry per unit with its path and its treatment (`transpile`, `skip`).
- The Delphi 3 RTL and VCL sources (`RTL\SYS`, `RTL\WIN`, `VCL`, `TOOLSAPI`) and the third-party
  interface units under `src/delphi3/imports` of the `aow` recovery repository. The transpiler
  parses only their interface sections, to resolve names and types. It never emits code for them.
- Five data files from the `aow` recovery repository under `data/`. Four were generated for the
  port on 2026-10-25 (`aow` commit 8fffb88, generators under `tools/portdata/`, deterministic):
  - `class-layouts.json`: for the 1,349 classes of the transpiled modules (7,433 fields), the unit,
    file and line, parent, instance size and its source, and every field with offset, size, type,
    visibility and whether the offset comes from a source comment, from computation or both.
    6,310 offsets have a comment that agrees with the computation, 1,123 are computed only, none
    disagrees. Sections 4.3, 4.4 and 6 use it as the authority on instance layout.
  - `classes.json`: the original binaries' classes with parent, instance size, virtual method
    table and the fields the recovery named. Every shared class has the same instance size in
    both files. The transpiler uses it for virtual slot resolution (rule N3) and as a cross-check.
  - `layout-views.json`: every raw layout view in the source with its resolution (section 6, N3).
  - `shape-casts.json`: every shape cast, cell view, pointer-view constant, self-assignment and
    `absolute` alias (section 6, N1, N9, N11, N12).
  - `initialization-order.json`: the unit initialization tables of the executables and the 21
    packages they load (section 4.8).
- The three source-derived catalogues (`class-layouts.json`, `layout-views.json`,
  `shape-casts.json`) describe the source at one commit, and the recovery's copies under `data/`
  date from 8fffb88. The port regenerates them at the source commit it transpiles, with the
  recovery's own generators (`tools/portdata/` in the `aow` repository, which take an output path),
  and passes that directory as `--source-catalogues`. `classes.json` and
  `initialization-order.json` come from the original binaries and are read from the recovery's
  `data/` as they are. The first regeneration, at d898ee4 on 2026-10-26, moved 13 views and one
  shape cast to their new lines.
- The reference override manifest (section 8).

Outputs:

- One C# file per unit, `<out>/<Unit>.cs`, in the reference project `<out>/Aow.Units.csproj`.
- The report (section 9), written to `<out>/obj/report.md`, kept outside the product repository
  with the shim demand list, since it is not product code.
- The shim demand list `shim-demand.md` beside the report: every RTL, VCL and third-party symbol the
  generated code references, with its declaring unit and the number of references. It is the work
  list for the RTL shim.

The transpiler is an external C# program on the same .NET 11 SDK as the port (decided 2026-10-26).
Its front end (preprocessor, lexer, parser, resolver, normalizer) is written for Delphi 3 by hand.
Its back end builds the output as Roslyn syntax trees (`Microsoft.CodeAnalysis.CSharp`,
`SyntaxFactory`) and writes them through `NormalizeWhitespace`, so that the emitter targets a typed
object model of C#, every construct it emits is well formed by construction, and one rule formats
every file. Before a file is written the transpiler parses it back with Roslyn, and a syntax
diagnostic is an internal error in the report (section 9), never a file on disk. One command runs
it:

```bash
dotnet Transpiler.dll emit --source <aow>/src/delphi3 --rtl <delphi3-source> --data <aow>/data --source-catalogues <catalogues> --port-data <port-data> --overrides <overrides-manifest> --out <reference-out> --set all
```

Source files are read as Windows code page 1252. String and character literals keep their byte
values (section 5.6).

## 2. Pipeline

1. Preprocess. Expand `{$I file}` includes textually. Evaluate `{$IFDEF}`, `{$IFNDEF}`, `{$ELSE}`,
   `{$ENDIF}` and `{$IFOPT}` with the symbols `WIN32`, `VER100` and `CPU386` defined, and record
   the other directives (`{$O-}`, `{$I-}`, `{$L}`, `{$R}`) without acting on them. Keep a map from
   every output line to its source file and line.
2. Lex. Case-insensitive identifiers, `$` hex literals, `#` character codes, `'` strings with `''`
   escapes, comments in `{ }`, `(* *)` and `//`.
3. Parse each unit to a syntax tree. The grammar is Delphi 3 Object Pascal (the Delphi 3 Object
   Pascal Language Guide). Section 10 lists the constructs the source uses. Constructs that Delphi 3
   does not have are not parsed: dynamic arrays, `Int64`, `LongWord`, `out` parameters, default
   parameters, overloading, `implements`, `WideString` use, `automated` sections.
4. Resolve. Build the symbol table of every unit in the transpile set and of every interface section
   of the RTL, VCL and import units they use. Resolve every identifier to its declaration, with
   Delphi scoping: the current block, the enclosing routines, `with` expressions innermost first,
   the class and its ancestors, the unit, then the units of the `uses` clauses from last to first.
   Type every expression. An unresolved identifier is an error that stops the run, except inside a
   member the manifest overrides.
5. Normalize. Rewrite the tree with the rules of section 6 (byte-matching idioms) and section 7
   (semantic traps). Each rewrite is recorded in the report with its rule number and location.
6. Emit C#. Section 4 and section 5 define the mapping. The emitter produces Roslyn syntax
   nodes, not text, and the generated comments (`TODO`, rule markers) are trivia on those nodes.
7. Apply overrides. Omit the members and units the manifest names and record them in the report.
8. Write the report and the shim demand list.

Every stage is a module with its own tests. The Delphi syntax tree and the typed tree are plain
C# records, so that a test can build one by hand.

## 3. Units, names and visibility

A Delphi unit becomes one C# file with one namespace, `Aow.Units.<Unit>`. The unit's types become
types in that namespace. The unit's routines, variables, typed constants and true constants become
members of `public static partial class <Unit>Unit` in the same namespace, so the namespace and the
class have names of their own (`Aow.Units.AoWE.AoWEUnit`). The RTL's class is `Aow.Rtl.RtlUnit`. One
name collides: the unit `AoWTC` has the class `AoWTCUnit`, which is also the name of the unit
`AoWTCUnit`, whose class is therefore `AoWTCUnitUnit`. Inside `Aow.Units.AoWTC` the bare `AoWTCUnit`
is the class, everywhere else the namespace. The rule stays one rule, and this is its one cost. A
file that uses another unit gets `using Aow.Units.<Other>;` and
`using static Aow.Units.<Other>.<Other>Unit;`.

Name resolution across units. Delphi resolves an unqualified name through the `uses` list from the
last unit to the first. C# reports an ambiguity instead. The resolver knows which declaration Delphi
picks, so when two visible units declare the same name, the emitter writes the fully qualified name
at that use. A name that Delphi qualifies (`AoWE.AoWHSMap`) stays qualified.

Spelling. Every identifier is emitted with the spelling of its declaration, not of the use. C#
keywords and contextual keywords used as identifiers get the `@` prefix. A member whose name equals
its enclosing type's name gets the suffix `_`. Two identifiers in one scope that differ only in
letter case are an error listed in the report.

Visibility. Delphi `private` and `protected` members are visible to the whole declaring unit, which
the source uses freely (unit routines read private fields of the unit's classes). The mapping is:

| Delphi | C# |
|---|---|
| private | internal |
| protected | protected internal |
| public | public |
| published | public, plus the attribute `[Published]` |

The generated project is one assembly, so `internal` gives the unit-level access that Delphi gives.

Reference output header. Scratch emission records the source unit, transpiler version and date.
Product source carries a one-line translation note naming its Delphi unit. It is edited by hand.
Every method gets a comment `// <file>.pas:<line>` with the location of its Delphi declaration.
Delphi comments are kept at their statements, including the recovery project's notes in braces.

## 4. Declarations

### 4.1 Simple types

| Delphi | C# | note |
|---|---|---|
| Byte | byte | |
| ShortInt | sbyte | |
| Word | ushort | |
| SmallInt | short | |
| Integer, LongInt | int | |
| Cardinal | uint | Delphi 3 limits it to 0..2147483647. 9 uses, each reviewed |
| Comp | long | 7 uses, all in method pointer comparisons, removed by rule N5 |
| Single | float | |
| Double, Real, Extended | double | Real is the 6-byte legacy type. `../design.md` accepts the precision change |
| Boolean, ByteBool, WordBool, LongBool | bool | a cast from an integer, section 7 trap 9 |
| Char | byte | Delphi 3 `Char` is one byte. The alias `AnsiChar` names it in generated code |
| string, AnsiString | string | one code page 1252 char per byte, section 5.6 |
| ShortString, string[n] | string | 4 uses. The length limit is lost and reported |
| PChar | Ptr<byte> | section 5.8 |
| Pointer | object | section 5.8 |
| TClass, class of T | T.Meta | section 4.4 |

A subrange type (`0..7`, `Low..High`) becomes its base integer type. The range is lost. A named
subrange becomes a `using` alias of that type.

### 4.2 Enumerations and sets

An enumeration becomes `public enum Name : byte` with the members numbered from 0 in declaration
order. Delphi 3 stores an enumeration of up to 256 values in one byte (`{$Z1}` is the default and
the source sets nothing else). `Ord(e)` becomes `(int)e`, `TEnum(i)` becomes `(TEnum)i`, `Succ`,
`Pred`, `Inc` and `Dec` become casts around integer arithmetic, and `Low` and `High` become the
first and last member.

A set type becomes `Set<E>` where `E` is the element enumeration, or `Set<byte>` for a set over an
integer subrange. `Set<E>` is a `readonly struct` of the shim with a `ulong` mask. The survey
found no set over a base type with more than 64 values (the largest is `set of 0..31`), so one
`ulong` is enough and a larger base is an error. Set operations map to the struct's operators:

| Delphi | C# |
|---|---|
| `[a, b, c..d]` | `Set<E>.Of(a, b).Range(c, d)` |
| `x in S` | `S.Contains(x)` |
| `A + B`, `A - B`, `A * B` | `A + B`, `A - B`, `A & B` (operators of the struct) |
| `A = B`, `A <> B` | `A == B`, `A != B` |
| `A <= B`, `A >= B` | `A.IsSubsetOf(B)`, `B.IsSubsetOf(A)` |
| `Include(S, x)`, `Exclude(S, x)` | `S = S.With(x)`, `S = S.Without(x)` |
| `Byte(S)`, `Word(S)`, `Integer(S)` | `(byte)S.Image` and so on, see below |

Storage size. Delphi 3 stores a set in the bytes `Low div 8` to `High div 8` of a 32-byte bit
field, and a result of 3 bytes becomes 4, so sets of 1, 2, 4, 5, 6, 7, 8 and more bytes occur and
never 3: `set of 7..8` is 2 bytes, `set of 20..40` is 4, `set of Char` is 32. Enumerations take 1
byte up to 256 values and 2 bytes at 257 (`{$Z1}`, the default, and the source sets nothing else).
The recovery verified both with DCC32 probes on 2026-10-25. `Set<E>` keeps bit `i` for the element
of ordinal `i`; its stored image, used by `Byte(S)`, `rwData`, `Move` and record layout, is
`Mask >> ((Low div 8) * 8)` in the set's storage size, and the layout model uses that size. An
enumeration of more than 256 values would become `: ushort`; the transpile set has none.

### 4.3 Records and arrays

A record becomes a `public struct` with public fields. Assignment copies, as in Delphi. A `const`
record parameter becomes an `in` parameter. A `var` record parameter becomes `ref`. A record field
of a class or of another record is a struct field, an array of records is a struct array, and
`A[i].X := 1` or `Obj.FRect.Left := 1` write in place as they did in Delphi. A record returned by a
function or a property is a copy, as in Delphi.

Why a struct and not a class. The alternative, a reference type with explicit copies, was weighed
on 2026-10-25 against a survey of all record types: 155 record types in
the set, 53 pure values, 15 reached only through arrays or allocated blocks, 15 whose address is
taken as a local or parameter, 3 alias views over those, 49 recovery layout views of class
instances (rule N3), 4 value reinterpretations, 16 with a declared pointer type that nothing uses.
No record is address-taken as a class field or as a scalar global. The 51 `@` sites on 20 types
split into 17 synchronous dispatch aliases on 10 types, 4 buffer views for a checksum, 7 identity
or record views, and 23 addresses of array elements or whole arrays. A struct gives value semantics
for free and leaves those forms to map (below). A class needs a copy at every assignment, value
parameter, result and aggregate copy, and a missed copy is a silent aliasing bug that only the
oracle finds. The user's other suggestion, treating a pointer to a record member as a
translation error that forces a hand translation, is the rule for every address form the list
below does not name.

Layout. Every struct whose C# fields are all unmanaged gets `[StructLayout(LayoutKind.Explicit)]`
with a `[FieldOffset]` per field, at the offsets Delphi 3 gives the record. Unmanaged is judged on
the emitted fields, not the Delphi ones: a record with an `IntOrRef` slot or an `object` field
(`HashItem` (Delphi `THashItem`), `TBltTest`) is managed and gets no explicit layout. Two Delphi field kinds have a C#
representation wider than their storage, and inside an explicit-layout record they get physical
backing fields with accessor properties, so that `rwData`, `Move`, `Stream.Read` and `CompareMem`
see the Delphi bytes: a set field is stored as the `byte`, `ushort` or `uint` of its Delphi size
(`StormDamageInfo` (Delphi `TStormDamageInfo`) has two 1-byte sets before its integers, `AbilityDamageValues` (Delphi `TAbilityDamageValues`) a 2-byte set at
offset 16) and exposed as a `Set<E>` property, and a `string[N]` field is stored as an inline array of
`N + 1` bytes with the Pascal length byte (`SecurityData.ID` (Delphi `TSecurityData`) is `string[50]` in a 106-byte packed
record) and exposed as a `string` property through `Rtl.ReadShortString` and
`Rtl.WriteShortString`. The accessors are scaffolding inside the type, not in the methods that use
it. The layout model implements
the rules verified with DCC32 layout and enumeration probes on 2026-10-25
(matching the rules that head `data/class-layouts.json` in the `aow` repository):

- A field is aligned to the smaller of its natural alignment and 4. `Double`, `Comp`, `Currency`
  and method pointers align to 4, so one of them comes at offset 4 after a `Byte`, not 8.
- `Extended` (10 bytes) and `Real` (6 bytes) align to 2.
- Sets, `ShortString`, `string[N]` and arrays of `Char` or `Boolean` align to 1: a 2-byte or
  4-byte set comes at offset 1 after a `Byte`. A nested record aligns to its largest field
  alignment, and an array to its element alignment.
- The record size is padded to the record's alignment, which is the largest field alignment and at
  most 4: `(Integer, Byte)` is 8, `(Word, Byte)` is 4, `(Double, Byte)` is 12, `(Extended, Byte)`
  is 12. A record of bytes only is not padded. A variant part `(Byte; case Integer | Double)` is
  12.
- `packed` records, and records under `{$A-}`, place fields back to back with no padding
  (`packed (Byte, Integer, Double)` is 13).
- Sizes: `Boolean` 1, `Char` 1, `WordBool` 2, `LongBool` 4, `Real` 6, `Single` 4, `Double` 8,
  `Comp` 8, `Currency` 8, `Extended` 10, method pointer 8, `ShortString` 256, `AnsiString` 4 (a
  pointer), `Variant` 16, enumerations and sets as in section 4.2.
- A class instance has the VMT pointer at offset 0, then the parent's fields, then its own fields
  placed by the record rules from the parent's instance size, and the instance size rounded up to
  4. A class with one `Byte` field has instance size 8.

The source sets no `$A`, `$Z` or `$M` switch, so the defaults apply everywhere. The probe
`records-layout` (section 11) prints `SizeOf` and field offsets for a battery of records compiled
with the oracle compiler, and the model must reproduce every one: the rules above are the
specification, the probe is their regression test. With the layout fixed, `rwData(Rec,
SizeOf(Rec), id)` and `Move` on records can use the struct's bytes directly. `SizeOf(T)` is a
compile-time constant from the same model.

Variant records. The set has eight: `MapCoordinate` (Delphi `TXYL`), `Palette.Entry` (Delphi `TPaletteEntry`),
`TDefenseRequirements` and the three anonymous `TAbilityCombatInfo` buffers of `AoWTC.pas` are
unmanaged and become explicit-layout structs whose arms are overlapping `[FieldOffset]` fields,
which the C# 15 toolchain probe compiles. `EngineMessage` (Delphi `TEMsg`) (Engine) and `ShowInfo` (Delphi `TShowInfo`)
(ImageLib) overlay a reference with an integer at one offset, which the runtime forbids, and the
survey shows `EngineMessage` is a real pun, not a tagged union: `PlayerControl.NewTurn` (Delphi `TPlayerControl`) writes `Value` and
`AIGroup.MessageProc` (Delphi `TAIGroup`) reads `Integer(Msg.Engine)` for the same message, and `ValidateMap` stores a
`StringCollection` (Delphi `TStrings`) reference in `Value`. The rule for such an overlay is the shim's `IntOrRef`
(`rtl-shim.md` 1.5): the overlapping arms become one `IntOrRef` field, and each arm name is an
accessor on it. `Msg.Engine` reads `Payload.As<Engine>()`, `Integer(Msg.Engine)` reads
`Payload.Value`, `Msg.Value := Integer(Messages)` writes `Payload = Messages`, `StringCollection(Msg.Value)`
reads `Payload.As<StringCollection>()`. `Data` and `Result` do not overlap the slot and stay separate
fields. `ShowInfo.BlendPercentage` and `BlendTable` are the same slot the same way. The same rule
covers the one non-variant overlay, `TStringHashItem` over `THashItem` in `inc/HashTab.PAS` and
`HashTabU.pas`, where a string lives in the integer `Key` slot: `Key` is an `IntOrRef`, and a
reference's `Value` is its address as in rule N7. Any other variant record that mixes
references and values is an error unless an override provides it. The emitter still writes these
shapes, and milestone 9.6 replaced them in the product (the end of this section).

Addresses of records. The 51 `@` sites on census records and the 437 record casts fall into four
forms, and the transpiler maps each mechanically:

1. A same-type identity view, `MapFieldMessage(Pointer(@Msg)^)` or `HexNumberWalkData(Pointer(@Walk)^)`:
   folded to the variable (rule N9).
2. A record view over a record, `PP1DamageValues(@A4)^.Field`, `PSurfaceDesc(@SD.Width)^`,
   `PCrystalAIInfo(Msg.Param[0])^`, `DropMessage(Msg)`, `SpellLocation(Loc)` (108 casts),
   `Location(X)` (9): resolved by offset and width with the layout model to the field of the real
   record at that offset, as rule N3 does for views over class instances. The view type is
   replaced by the real type at every declaration that uses it (a `var Info: CrystalAIInfo`
   parameter, the `var Msg: DropMessage` parameter of `EditDropMsg`, the local
   `Values: TP1DamageValues` and the virtual method signature it feeds in `Ability.PAS:1326`), and
   its members by the real fields at every use, so that nothing of the view survives. A view field
   that straddles two real fields or padding is an error when accessed. One view field covers
   `DamageTypes` and two bytes of padding, and the product leaves that field unread. The damage
   path writes `AbilityDamageValues.SourceDamage`, `SourceCost`, `TargetDamage` and `TargetCost`.
   The `SpellLocation` and `Location` casts read `MapCoordinate.X`, `MapCoordinate.Y` and `MapCoordinate.MapLevel`. `XYLRec`
   (Delphi `TXYLRec`) is a view over an `Integer`, not a record, and its three uses in
   `HSEngine.pas:3231-3232` become `Unsafe.BitCast<int, TXYL>(XYL).X` and so on.
3. An address that escapes the expression (17 sites, 10 types): passed as `TObject(@Info)` to a
   synchronous notification (`ExecuteEventLogInfo` (Delphi `TExecuteEventLogInfo`), `MapChangedInfo` (Delphi `TMapChangedInfo`), `ShowMessageInfo` (Delphi `TShowMessageInfo`),
   `DebugInfo` (Delphi `TEngineDebugInfo`), `TerrainChangedInfo` (Delphi `TTerrainChangedInfo`)), or stored as `Integer(@Info)` in a message
   parameter and read back and written through by the receivers during one `SendMapFieldMsg`
   loop (`StormDamageInfo`, `AITargetInfo` (Delphi `TAITargetInfo`), `BattleFieldInfo` (Delphi `TBattleFieldInfo`), `DefenseRequirements` (Delphi `TDefenseRequirements`),
   `AITargetData` (Delphi `TAITargetData`)). The variable becomes a cell: a local or value parameter whose address escapes
   is declared as `var Info__cell = new T[1]; ref var Info = ref Info__cell[0];`, a `var` parameter
   is copied into a cell on entry and copied back on every exit (`try/finally`), a `const`
   parameter is copied in only. `@Info` is `Ptr<T>.To(Info__cell, 0)`. `TObject(@Info)` is
   `Ptr<T>.To(...).Box()`, a `PtrBox<T>` that derives from `TObject`, and `Integer(@Info)` is the
   `IntOrRef` of that box. The receiver's `PRec(X)^` (5 sites) or `TRec(Pointer(X)^)` (14 sites),
   with `X` an object or an `IntOrRef`, is `Ptr<T>.Unbox(X).Value`, a `ref` into the cell, so that
   writes reach the caller's variable. A receiver that views only the first field,
   `PInteger(Msg.Param[1])^` for `TAITargetData.Priority` (4 sites in `Gems.pas` and
   `ManaCrystals.pas`), unboxes the record and takes `ref .Priority`. The type to unbox comes from
   the producer of the same message id or event, which the resolver pairs and the report lists,
   and the pairing is cross-checked against the records catalogue. The copy-back for `var` parameters is
   exact because the design check followed every one of these 17 aliases through its receivers
   and their overrides and found none kept past the dispatching call. The delayed event log keeps
   a heap copy (`New(Item); Item^ := Info`), which is form 5 below. The event handlers that take
   the record as a `var` parameter where the event passes it as `Sender` (`aowMapEvents.pas:36-40`)
   are bound through the handler adapter of `ui-layout.md` 5.3, which unboxes and passes by `ref`.
4. A record passed to an untyped buffer routine with a size, `GetCRC32(@Data, Footer.Size)` (3
   sites) and `GetCRC32(@Data, SizeOf(SecurityData))` (1): the `Span<byte>` overload over the
   struct's physical bytes (`rtl-shim.md` 1.4, `Bytes.Of`), sliced to the size, exact because the
   struct has the Delphi layout. A size above `SizeOf` raises `ERangeError`.
5. A pointer to an allocated record kept in an untyped list, `New(P); P^ := Info; FList.Add(P)`
   and `PCallBackEvent(FList.List^[Index])` (`EventLog.pas:302-318`, `Engine.pas:5871-5887`): the
   `Ptr<T>` from `Alloc(1)` is stored as `P.Box()` and recovered with `Ptr<T>.Unbox(obj)`, so the
   same backing storage is reached, and `Dispose(P)` is `P = default`.

Every other `@` on a record (a class field, a scalar global, a field inside a record) and every
pointer to a record whose provenance the resolver cannot see is an error that an override resolves.
The survey found none in the set, so the rule is there for upstream changes.

Pointers to records in arrays and allocated blocks (the 15 types: the engine's item lists with
`ReallocMem`, `MeleeRound._strikes` (Delphi `TMeleeRound`), palette entries, hash items, `CallBackEvent` (Delphi `TCallBackEvent`) through
`New`) are `Ptr<T>` over the backing array (section 5.8). `@FItems^[I]` is `Ptr<T>.To(FItems.Array,
I)`, and `GetEntry` returning `@Entries[Index]` returns a `Ptr<Entry>` into the `T[]` that
the addressable static array became. A pointer into one of these outlives a call by design and
needs no cell.

Scalar reinterpretations of a record (93 `Integer(XYL)`, 19 `XYL(i)`, 8 `Comp(Item)` on
`DoubleItem` (Delphi `TDoubleItem`), `Integer(FTargetXYL) := X`): when the record has an arm or a field of that size at
offset 0 the expression becomes that field (`MapCoordinate.Packed`, Delphi `XYL.XYL`), otherwise `Unsafe.BitCast<TRec, long>(x)`
for an unmanaged struct of the same size, in both directions. These are numeric reinterpretations
and rule N5 keeps its method-pointer guard. `CompareMem(A, B, n * SizeOf(T))` on two `Ptr<T>` is
`Ptr<T>.CompareMem(a, b, n)`, a byte comparison of the explicit layouts.

`ShowInfo` has two consequences of its own. `Stream.Read(FShowInfo, 8)` and `Write` at
`ImageLib.pas:1724, 1744` persist the record, so a record with an `IntOrRef` slot that meets a
stream gets a generated codec that writes the Delphi image (mode bytes at 0 and 1, padding, the
slot's `Value` at 4) and reads it back into `Value`. And `TLibraryImage.ShowEx` (`ImageLib.pas:2026`)
switches on the image's own `FShowInfo.BlendMode` while reading the caller's `ShowInfo`, so an
image in `bmUser` mode shown with a percentage tests that integer as a table pointer in the
original. The emitted `As<BlendTable>()` returns null for an integer and skips the call, an
accepted divergence that the report names, since the original's behavior there is undefined. The
product's `BlendValue` keeps both consequences: the codec writes the percentage case at 4 and 0
for a table, and the `bmUser` arm draws only for the table case (`unions-and-kinds.md` 3.3).

Static arrays. `array[L..H] of T` becomes a generated struct `FixedArray_<T>_<n>` with the
attribute `[InlineArray(n)]` (C# 12), a one-field struct that the runtime lays out as `n` elements
of `T`. Element access `A[i]` becomes `A[i - L]`. Multi-dimensional arrays become nested inline
arrays. Array constants become static fields initialized by a collection expression. `Low(A)`,
`High(A)` and `Length(A)` are constants. A static array whose elements or whole are address-taken
(`Palette.Entries` (Delphi `TGFXEPalette`), whose `GetEntry` returns `@Entries[Index]` and whose `CompareMem` takes
`@Entries`) is instead a `T[]` field allocated with its owner, because `Ptr<T>` needs array backing
and an inline array has none. An assignment of such an array copies with `Array.Copy`, so value
semantics hold. The report lists these arrays. The one address-taken global array,
`RaceTerrainTable = @AoWE.RaceTerrain`, is a pointer-view constant and folds under rule N1.

Open array parameters. `array of T` becomes `ReadOnlySpan<T>` for value and `const` parameters and
`Span<T>` for `var` parameters. `High(A)` becomes `A.Length - 1`. A call passes an array or an
open array constructor `[a, b]` as a collection expression. `array of const` becomes
`params TVarRec[]`, where `TVarRec` was the shim's tagged value of the first stage (section 5.6,
`Format`).

The product since milestone 9.6. The emitter is a reference emitter (`../design.md` section 3), and
the second stage changed the product's types after the hand-over, so its output keeps the first
stage's shapes where the product moved on (`unions-and-kinds.md` section 7, risk 8). For the
records and kinds of milestone 9.6:

| the emitter writes | the product holds |
|---|---|
| `array of const` as `params TVarRec[]` | `params ReadOnlySpan<FormatArg>`, the union of `rtl-shim.md` 1.6. `TVarRec` is deleted from the shim |
| `EngineMessage.Param` and `MapFieldMessage.Param` (Delphi `TMapFieldMsg`) as `FixedArray_IntOrRef_3` and `FixedArray_IntOrRef_4`, `MapFieldMessage.Result` as `IntOrRef` | `EngineMessageParameters` (Delphi `TEMsgParams`) and `MapFieldMessageParameters` (Delphi `TMapFieldMsgParams`), inline arrays of the union `MsgArg` with the protocol arity as a named constant, and `Result` as `MsgArg` (`rtl-shim.md` 1.5). Issue 349 deleted these records and `MsgArg`: the product holds typed calls of the engine walk |
| `EngineMessage` and `ShowInfo` with one `IntOrRef Payload` and an accessor property per arm (`Engine`, `Obj`, `Value`, `BlendPercentage`, `BlendTable`) | `EngineMessage.Payload` as `MsgArg` with no arm accessors until issue 349 deleted the message, `ShowInfo.Blend` as the union `BlendValue` (`unions-and-kinds.md` 3.3) |
| the three combat-info buffers of `AoWTC.pas` as explicit-layout structs | plain `TAbilityCombatInfo` locals |
| the type cascades over structures and event logs and the class id `case` of the tactical map generator | the virtual methods of `Structure.Views.cs` and `EventLog.Views.cs` (`unions-and-kinds.md` 3.4 and 3.5) |
| `ProductionItem` (Delphi `TProductionItem`) with `FProductionID`, `FParameter` and `FGroupID`, and the `case` statements over the production id | `ProductionItem.Order`, a `ProductionOrder` record (`unions-and-kinds.md` 3.6) |
| `DiplomaticAction` (Delphi `TDiplomaticAction`) with `FActionType` of the enumeration `TDiplomaticActionType`, `FGold`, `FMana` and `FMessage`, and the `case` statements over the action type | `DiplomaticAction.Proposal`, a `DiplomaticProposal` record (`unions-and-kinds.md` 3.7). The enumeration is deleted |

`HashItem.Key` is an `IntOrRef` in both. A reference diff of an upstream change to one of these
records or kinds is ported by hand into the product's form.

### 4.4 Classes and metaclasses

CF-3 retires the product metaclass shim. The external reference transpiler continues to emit the historical
`Meta` reference tree described below. Its output is a reference diff, not compilable replacement
product source. Product creation and class-side dispatch use `EngineClass`, family descriptors and
`Catalog<TKey, TValue>`, registered in the hand-maintained `src/Game/ClassRegistry.cs`.

A class becomes `public partial class Name : Parent`. A class with no parent derives from the
shim's `TObject`. Fields keep their names and become fields. Methods become methods. The partial
keyword lets an override file add or replace members (section 8).

Metaclass. Delphi has two things C# splits: the run-time class as a thing to ask questions of
(`is`, `ClassName`, `ClassParent`, `InheritsFrom`, equality), and the run-time class as a receiver
of virtual class methods and virtual constructors. The first is `System.Type` in the port. The
second is a metaclass object, `Meta`, and it exists only where the source dispatches on a class.
A survey on 2026-10-25 sizes both: 15 `class of` types, 702 class method declarations of which 39 introduce a virtual
class method, 10 virtual constructors, 31 constructor calls through a class reference, 222 calls of
a virtual class method on an instance's run-time class, 384 `is` tests, 23 `ClassName` uses, no
`as` and no TypInfo use. The closure of classes that need a `Meta` under the rule below is 1,014 of
1,307 (973 of them through `EngineObject.ClassId` (Delphi `TEObject`) alone, then `HexSprite.ControlMode` (Delphi `THexagonSprite`) 150,
`EngineResource.ResourceEditName` (Delphi `TEResource`) 110, `Ability.AbilityDataClass` (Delphi `TAbility`) 84). 293 classes need none.

The rule. A class is in the metaclass closure when it, or an ancestor, introduces a virtual class
method, is the target of a project `class of` type that is used as a value, or has a virtual
constructor called through a class reference. The RTL's `TClass` and `TObject.NewInstance` do not
put a class in the closure, since every class descends from `TObject`. The transpiler computes the
closure and the report lists it. The survey's list is the cross-check.

What is emitted, and only where the source has the corresponding thing (the counts are from the
metaclass design check, which read the rule against every site):

- A class that declares or overrides a class method, or is the target of a `class of` type, gets a
  nested class `Meta` deriving from the nearest ancestor's `Meta`, holding its class methods as
  instance methods of `Meta`. `Self` in a class method is the `Meta` instance, and an unqualified
  `ClassName` inside one is `this.ClassName`, the represented class's name. 537 classes get a
  `Meta` type (531 by class methods, 6 class-of targets that declare none: `AIGroupControl` (Delphi `TAIGroupControl`),
  `AIMoveExecutorControl` (Delphi `TAIMoveExecuterControl`), `ListObject` (Delphi `TListObject`), `GrabInfo` (Delphi `TGrabInfo`), `Sample` (Delphi `Sample`), `SampleData` (Delphi `TSampleData`)), and the other
  477 classes of the closure reuse an ancestor's. For the common case, a persisted class
  overriding `ClassID`, this is three lines:

  ```csharp
  public partial class TFoo : TBar
  {
      public new class Meta : TBar.Meta { public override int ClassID() => 131089; }
      ...
  }
  ```

- An abstract class method (11 declarations in 6 classes) becomes a `virtual` method of `Meta`
  whose body raises `AbstractErrorException` (Delphi `EAbstractError`), as a Delphi abstract call does, so that every `Meta` type is
  concrete and registrable. Abstract instance methods follow the same rule (below, Methods).
- A class that introduces a virtual class method also gets a typed accessor,
  `public new Meta ClassType => (Meta)base.ClassType;`, so that calls on descendants resolve
  against the `Meta` type that declares the method. 26 classes.
- A class of the closure that introduces a virtual constructor gets, on its `Meta`, a factory
  with the constructor's signature: `public TFoo Create(args) { var o = (TFoo)NewInstance(); try
  { o.Create__init(args); } catch { o.Destroy(); throw; } return o; }`. The factory is not
  virtual: `Create__init` is, and `NewInstance` makes the right class. 7 of the 10 virtual
  constructors are in the closure. The 3 outside it (`GroupDefenseSelector` (Delphi `TGroupDefenseSelector`),
  `TokenPackageDistributor` (Delphi `TTokenPackageDistributer`), `TokenControl` (Delphi `TTokenControl`)) are never called through a class reference and get
  no factory. A `class of` target below the introducing class gets a forwarding factory with its
  own type, `public new AIPlayerAction Create(EngineObject owner) => (AIPlayerAction)base.Create(owner);`,
  so that the 7 assignments of a factory result to the target type need no cast at the call site.
- The `Meta` of a `class of` target gets `public static new Meta Of<T>() where T : TFoo =>
  (Meta)MetaRegistry.Of(typeof(T))`, the spelling of a class used as a value of that type. 15 of
  them, one per `class of` type, which is why every target needs its own `Meta` type: generic
  constraints do not overload.
- One generated file, `src/Units/MetaRegistry.cs`, registers every class of the closure in
  inheritance order: `MetaRegistry.Register(typeof(TFoo), new TFoo.Meta(), () => new TFoo(),
  instanceSize)`, with the nearest ancestor's `Meta` type when `TFoo` has none of its own, and the
  instance size from the layout model (`FieldClass.InstanceSize` in `HSEngine` (Delphi `THSEngine`) reads it through a
  `TEObjectClass`, so it is a base `Meta` property). The registry is filled by a module initializer
  before any generated static field runs, because the 11 `TEObjectClass` typed constants of
  `inc/Combat.pas` evaluate `Of<T>()` during type initialization, and it keeps one instance per
  type, so that list identity and event removal hold.
- A class outside the closure that declares class methods (4, the `BehaviorRegistrar` (Delphi `TRegistrator`) classes of
  `BehaviorAG`, `City`, `IndependentAG` and `MainAG`, whose `MapLoaded` is only used as an event
  handler) gets plain C# static methods, and a reference to one is a static method group.

Nothing else is emitted per class: no per-class `Class` static, no per-class `ClassType`
override. The shim's `TObject.ClassType` is one implementation, `MetaRegistry.Of(GetType())`
(`rtl-shim.md` 1.1), and `Meta` carries `Type`, `ClassName`, `ClassParent`, `InheritsFrom`,
`NewInstance` (virtual, for the `MapField` (Delphi `TMapField`) pool of rule A3) and the factory.

The mappings:

| Delphi | C# |
|---|---|
| a variable, field, parameter or result of type `TFooClass` | `TFoo.Meta` |
| `TFoo` as a value of type `TFooClass` (registrations, lists, assignments, results, typed constants: 691 of the 774 class-value sites) | `TFoo.Meta.Of<TBar>()` where `TBar` is the class named |
| `TFoo` as a value of type `TClass` or as a filter argument (`FindNoneTransparentHS`, `FindOwnedHS`, `FindHS`, `FindClass`, 83 sites) | `typeof(TFoo)` |
| `TFoo` passed to `Application.CreateForm` (77) and the VCL `RegisterClass` (1) | the module loader of `ui-layout.md`, by `Type` |
| a `TClass` variable, result or parameter | `Type`, except where its value is cast to a project class reference or constructed (the `Editor` result family of `TEObject`, `Pad`, `PrdPlace`, `Bridge`, `Road` consumed by `ItemGrid.pas:262`, and `VerifyEObjectClass`), which is typed as the `Meta` of the target it is cast to; the report lists each |
| `C = nil`, `C <> nil` on a class reference (24 sites) | `C == null`, `C != null` |
| `Obj.Bar(...)`, `Bar(...)` inside an instance method, `with Obj do Bar(...)`, `Bar` a virtual class method (222 sites) | `Obj.ClassType.Bar(...)`, `ClassType.Bar(...)`, through the typed accessor of the introducing class |
| `C.Bar(...)` on a class reference (30 sites) | `C.Bar(...)` |
| `TFoo.Bar(...)` by class name (none in the set) | `TFoo.Meta.Of<TFoo>().Bar(...)` |
| `C.Create(args)` with a virtual constructor (30 sites), `TEObjectClass(ClassType).Create(nil)` | `C.Create(args)`, `ClassType.Create(null)`, the `Meta` factory |
| `C.Create(args)` with a static constructor (1 site) | `((TFoo)C.NewInstance())` followed by the static body method |
| `TFooClass(X)` between class references | a cast between `Meta` types |
| `obj is TFoo` (380) | `obj is TFoo`, except where the static class of `obj` is `TFoo` or a descendant: Delphi 3 compiles that test to the constant True without testing `obj`, so `nil is TBase` is True for a `TBase` variable (probe `classes`, 2026-10-26), and the emitter writes `true` after evaluating `obj` if it has a side effect. The report lists the folded sites |
| `obj.ClassType = TFoo`, `C = TFoo`, `C <> EngineObject` | `obj.GetType() == typeof(TFoo)`, `C.Type == typeof(TFoo)` |
| `C.InheritsFrom(AClass)` (1, `GetDescendantClasses`, `AClass: TClass`) | `C.InheritsFrom(AClass)` with `AClass` a `Type` |
| `ClassName` (23), `C.ClassName` | `TObject.ClassNameOf(GetType())`, `C.ClassName`: the Delphi spelling, which the shim recovers from the C# name (section 3, spelling) |
| `C.ClassParent` (1, the editor walk in `EngineObject.Editor`) | `C.ClassParent`, a `Meta` |
| `InstanceSize` (1, `FieldClass.InstanceSize` in `HSEngine`, through a `TEObjectClass`) | `C.InstanceSize`, the base `Meta` property filled from the layout model at registration |
| `is` against a class held in a variable (4) | `type.IsInstanceOfType(obj)` |

Two dependencies on rule N3. Three calls `TP2AbilityCalls(Group).GroupBehavior` (`Unit.PAS:1840,
1854, 1881`) go through a synthetic view class over a `Group` declared `UnitUserList` (Delphi `TUnitUserList`) and assigned
from `FGroup: AIGroup`, and the slot resolves to `AIGroup.Behavior`, a class method introduced
below the local's static type: N3 narrows the receiver by its assignment provenance and the call
becomes `((AIGroup)Group).ClassType.Behavior()`. One call `P2LegacyBehaviorCalls(Legacy).Behavior`
(`Unit.PAS:1776`) resolves by slot to `TGroupControl.Behavior`, an instance method, and becomes an
instance call. N3 runs before the metaclass closure is computed, so the two synthetic view classes
are not in it. `ClassParent` on `Meta` is defined for the registered classes and their parents
down to the closure root (the one use, the editor walk, stops at `EngineObject`), not for `TObject`.

The separation matters for the second stage: `Type` uses need no rewrite, and the `Meta` objects
are retired in one pass (`../milestones.md` 9.4) by moving the few class-side behaviors to generics
with static abstract interface members or to the engine's class registry.

Constructors. A Delphi constructor is a method that runs on a fresh zeroed instance, with virtual
dispatch when declared `virtual` (10 in the set), and it destroys the instance when it raises. The
mapping splits each constructor `Create(args)` into an instance method `Create__init(args)` with the
body, and a factory:

- The body method is `public virtual void Create__init(args)` for a virtual constructor and
  `public void Create__init_TFoo(args)` for a static one, so that a descendant's static constructor
  of the same name hides nothing. `inherited Create(args)` in a body becomes the parent's body
  method. A constructor overridden with `override` overrides the body method.
- The static factory `public static TFoo Create(args)` does `var o = new TFoo(); try {
  o.Create__init(args); } catch { o.Destroy(); throw; } return o;`. It is emitted on every class
  that a constructor call names, not only on the classes that declare a constructor: a call
  `TNewCombatRoundCA.Create` (`Combat.pas:6172`) on a class that inherits its constructor must
  allocate `NewCombatRoundCombatAction` (Delphi `TNewCombatRoundCA`), where an inherited C# static allocates the ancestor. The report
  lists the classes that get a factory this way.
- A virtual constructor of a class in the metaclass closure also gets the `Meta` factory of the
  emission list above, and `TEObjectClass(ClassType).Create(nil)` becomes
  `ClassType.Create(null)`, which creates the dynamic class, as Delphi does.
- A static constructor called through a class reference (`AClass.Create`, Delphi allocates the
  referenced class and runs the static body) becomes `(TFoo)C.NewInstance()` followed by the body
  method.
- Delphi 3 has no `AfterConstruction`. Nothing else runs.

The C# constructor of every generated class is parameterless and empty. Field initializers are not
used, because Delphi zeroes the instance and C# does the same.

Destructors. `destructor Destroy; override` becomes `public override void Destroy()`. `inherited
Destroy` becomes `base.Destroy()`. `obj.Free` becomes the shim's null-safe `obj.Free()` extension,
which calls `Destroy()` on a non-null reference. Nothing reclaims memory. The garbage collector does,
once no reference remains. Code that reads an object after `Free` behaves as if the object were
alive, where Delphi gives undefined behavior. The report lists every class whose destructor does
anything other than free owned objects and call `inherited`, for review.

Methods. `virtual` and `override` map one to one. `abstract` (450 declarations) becomes a
`virtual` method whose body raises the shim's `AbstractErrorException`, because Delphi instantiates a class
with abstract methods and raises only when one is called, and the engine's class registry
constructs through class references, which a C# `abstract` class refuses.
`dynamic` (9 uses, in units outside the set except zlib) maps to `virtual`. A `message` method (none outside the rewritten units and
the design-time units) is an error. `inherited;` without a name calls the parent's method of the
same name with the same arguments, and emits nothing when no parent implements it, as in Delphi.
A method body that is only inline assembly is an error that an override must resolve. The 25 such
methods in the set are listed in `../design.md` section 3.

Accessor classes. `ENodeAccess = class(ENode);` and `TDrawPanelAccess` exist to reach protected
members through a cast. Rule N4 removes them.

### 4.5 Properties

| Delphi | C# |
|---|---|
| `property P: T read FP write FP` | `public T P { get => FP; set => FP = value; }` |
| `property P: T read GetP write SetP` | `public T P { get => GetP(); set => SetP(value); }` |
| `property P: T read FP` | getter only |
| `property P: T read GetP index 3` | `get => GetP(3)` |
| `property Items[I: Integer]: T read Get write Put; default;` | a C# indexer |
| `property Items[I: Integer]: T read Get write Put;` (not default) | a readonly property `Items` returning a generated sealed class `ItemsAccessor` with an indexer that calls `Get` and `Put` (a struct accessor makes an assignment through the property error CS1612) |
| `default 0`, `nodefault` | `[DefaultValue(0)]` on the property, for the layout loader |
| `published` | `[Published]` |

Event properties (`property OnX: NotifyEvent read FOnX write FOnX`) are plain properties of a
delegate type, not C# events, because the source assigns and compares them.

The field and the property both exist in C#, because the source uses both.

### 4.6 Procedural types and events

`NotifyEvent = procedure(Sender: TObject) of object` becomes `public delegate void NotifyEvent(TObject Sender)` (Delphi `TNotifyEvent`). A plain procedural type without `of object` becomes the same kind of
delegate. `@Routine` and `Method` as a value become method groups. `Assigned(F)` becomes `F !=
null`. A call `F(args)` stays a call. `TMethod(F).Code` and `.Data` become `F.Method` and `F.Target`.
A `nil` assignment becomes `null`.

### 4.7 Variables, constants and resource strings

A unit variable becomes a `public static` field of the unit class. A typed constant (583 in the set)
is writable in Delphi 3 and becomes a `public static` field with an initializer. A true constant
becomes `public const` for integer, floating point, character and Boolean values and `public static
readonly` for strings, sets, records and arrays. Constant expressions are folded by the transpiler.

`absolute` (67 declarations, 51 of them in AoW.exe aliasing one global under another name) becomes
a static property that reads and writes the aliased variable. An `absolute` over a variable of a
different type is an error.

A `resourcestring` (60) becomes a `public static readonly string` field and an entry in a
generated table `ResourceStrings` keyed by `Unit.Name`, so that the localization layer can replace
the value at startup (`localization.md`).

### 4.8 Initialization and finalization

The `initialization` section becomes `public static void Initialize()` and `finalization` becomes
`public static void Finalize()` on the unit class. The emitter writes `Aow.Units.Startup` with
`InitializeAll()` and `FinalizeAll()` that call them in order.

Order. The Delphi compiler writes a unit initialization table into every executable and package,
and the runtime runs it in table order, each unit once, with a counter per unit. A package's table
starts with calls into the packages it requires and continues with its own units. The original
binaries therefore hold the exact order, and the recovery read it into
`data/initialization-order.json` (`aow` commit 8fffb88, `tools/portdata/make_init_order.py` over the
table readers of `tools/buildgame.py`). The file lists, for `AoW.exe`, `AoWEd.exe` and the 21
packages they load, every table entry with its `position`, `unit`, `via_package` (the package whose
unit the entry calls into, null for the module's own units), the resolution `method` and its
evidence: 2,085 entries in all, 1,328 of them calls into required packages. The table layout, the
per-unit counter guard and the import thunks are verified in the binaries; that the runtime walks
the table from 0 upward, finalizes in reverse and does not run a statically loaded package's own
table is verified in the Delphi 3 RTL source only.

The transpiler reads the `AoW.exe` module's `entries` (327) and emits `InitializeAll` in position
order, mapping each `unit` to its unit class and skipping units outside the transpile set, whose
initialization is the shim's. `FinalizeAll` is the reverse. Four `AoW.exe` entries have `unit`
null (positions 3, 35, 42 and 325, candidates Messages, MMSystem, RichEdit and AoWRegistrationDlg,
none with an initialization section in the transpile set), so they are skipped and reported. A
transpiled unit with an `initialization` section that the table does not name was never
initialized by the game, because the runtime does not run a statically loaded package's own table:
it is left out of `InitializeAll`, reported as information when the section is empty, and an error
for review when it is not. The 15 such units of the transpile set (editor grids and boxes of
AoWEPACK, found on 2026-10-26) all have empty sections.

Two findings of the recovery to keep in mind. The table is not in strict dependency order by the
recovered uses clauses (`AoWReg` at position 65 runs before `Sound` at 68 and `HSEngine` at 71,
which its uses clause names; the file's `dependency_check.order_violations` lists them): the table
is what ran, so the table wins over the uses clauses. And the PACKAGEINFO contains list is not the
table order, so it is never used for ordering.

## 5. Statements and expressions

### 5.1 Blocks and control flow

| Delphi | C# |
|---|---|
| `begin ... end` | `{ ... }` |
| `if c then a else b` | `if (c) a else b` |
| `case x of 1, 3: a; 5..9: b; else c end` | `switch (x) { case 1: case 3: a; break; case >= 5 and <= 9: b; break; default: c; break; }` |
| `for I := A to B do S` | `for (int I = A, I__end = B; I <= I__end; I++) S` when `I` is `int`. For a narrower type or an enumeration, the counter is an `int` and the loop body starts with `var I = (T)I__;` |
| `for I := A downto B do S` | the same with `>=` and `I--` |
| `while c do S` | `while (c) S` |
| `repeat S until c` | `do { S } while (!c);` |
| `Exit` | `return;` or `return Result;` |
| `Break`, `Continue` | the same |
| `goto L`, `L:` | the same (2 uses, in AoWTC) |
| `with E do S` | section 5.2 |
| `try S finally F end` | `try { S } finally { F }` |
| `try S except H end` | section 5.5 |
| `raise E` | `throw E;` |
| `raise` | `throw;` |
| `inherited` | section 4.4 |
| `asm ... end` | section 8.2: three stub patterns are generated, everything else is an override |

For loops evaluate both bounds once before the loop, as Delphi does. The loop variable is not
read after the loop by any correct Delphi program, and the emitter does not preserve its value.

Every local variable is declared with `= default` at the top of the method, because Delphi locals
are uninitialized and C# requires definite assignment. A function's `Result` is a local named
`Result`, initialized to `default`, and every exit returns it.

Nested routines (122) become C# local functions. Both capture the enclosing locals by reference.

### 5.2 With statements

`with E do S` (672 uses) binds a scope, not a variable. The resolver resolves every identifier in
`S`, so the emitter knows which names refer to members of `E`. The emitter writes a block with a
local for `E` and qualifies those names:

- `E` of class type: `{ var w__1 = E; ... w__1.Member ... }`.
- `E` a record that is an assignable location (a variable, a field, an array element, a
  dereference): `{ ref var w__1 = ref E; ... }`, so that writes reach the original.
- `E` a record from a function or a property: `{ var w__1 = E; ... }`. Writes go to the copy, as
  in Delphi.
- `with A, B do` nests two blocks.

### 5.3 Operators and arithmetic

| Delphi | C# | note |
|---|---|---|
| `+ - *` on integers | `+ - *` | 32-bit wrap, and a unit compiled with `{$Q+}` checks the operations the binary checks (issue 496). The project sets `CheckForOverflowUnderflow` false |
| `/` | `(double)a / b` | always floating point in Delphi |
| `div`, `mod` | `/`, `%` on integers | both truncate toward zero and `%` takes the dividend's sign in both languages |
| `shl` | `<<` | both mask the count to 5 bits on 32-bit operands |
| `shr` | `(int)((uint)a >> n)` | Delphi `shr` is a logical shift on signed types. This is the one shift that differs |
| `and or xor not` on integers | `& \| ^ ~` | |
| `and or xor not` on Booleans | `&& \|\| ^ !` | Delphi 3 defaults to `{$B-}`, short circuit, as C# |
| `= <>` | `== !=` | |
| `< > <= >=` | the same | |
| `in` | `Set.Contains` (Delphi `TSet`) | section 4.2 |
| `is` | `is` | |
| `as` | `Rtl.As<T>(x)` | returns `null` for `null` and raises `EInvalidCast` otherwise, as Delphi |
| `TFoo(x)` on a class | `(TFoo)x` | section 5.7 |
| `Integer(x)`, `Byte(x)`, `Word(x)` on integers | `(int)x`, `(byte)x`, `(ushort)x` | unchecked truncation |
| `Round(x)` | `Rtl.Round(x)` | rounds half to even, as the x87 default. Returns `int` |
| `Trunc(x)` | `(int)x` | |
| `Int(x)`, `Frac(x)` | `Math.Truncate`, `x - Math.Truncate(x)` | |
| `Sqr Sqrt Sin Cos ArcTan Ln Exp` | `Math.*` | `Sqr(x)` is `x * x` |
| `Abs` | `Math.Abs` for a float. An `Integer` stays unchecked | Delphi `Abs` on an `Integer` returns the minimum value. `Math.Abs` throws on that value |
| `Random` | `Rtl.Random()`, `Rtl.Random(n)` | the shim's Delphi generator, `rtl-shim.md` |
| `Inc(x)`, `Dec(x)`, `Inc(x, n)` | `x++`, `x--`, `x += n` | 32-bit wrap, and a unit compiled with `{$Q+}` checks the increment or decrement the binary checks (issue 496). On a pointer, section 5.8 |
| `Ord(x)` | `(int)x` | |
| `Chr(x)`, `#65` | `(byte)x`, `(byte)65` | |
| `High(T)`, `Low(T)` | constants | |
| `SizeOf(T)` | a constant from the layout model | |

A unit compiled with `{$Q+}` checks each add, subtract, multiply, increment, decrement and negation that the binary checks. `Abs` on an `Integer` is not checked. It returns the minimum value unchanged, where `Math.Abs` throws. A site whose operands stay inside a range taken from the data the game loads stays an ordinary operator. The range proof traces the computation that builds each operand, not only the table that feeds it, and takes the largest value the loader accepts for each field, not the largest value in the shipped files. A running total counts every iteration of every loop between the reset or the source and the operation. It also covers the wrapped values that earlier caught sites leave behind: a message-only handler ends the raise but keeps the wrapped store, and later arithmetic reads that value. Any other site is a checked operation. A propagating site lets the overflow exception leave the method. A message-only handler catches an overflow at the same try, skips the rest of the try, and writes one warning through the host logger naming the procedure, the operation and the operands. That warning replaces the original dialog only for an overflow exception. Every other exception in that try calls MessageBox with the original dialog text and caption. A recompute handler catches at the same try and computes the value again in another order, dividing before it multiplies. A checked operation in that second computation propagates when the handler body has no catch of its own, as EvalPath does. MultDEV keeps an inner try around that second multiply, and the inner catch writes the clamp value (AoWTC.pas:963 and AoWTC.pas:973). A destination the original stores before the raise receives the wrapped value first. A finally handler runs its cleanup and then the exception continues. An increment of an unsigned 16-bit field raises on the carry out of 65535 and not on a signed overflow, so the port checks it as an unsigned 16-bit add and never as a checked `int` add. That increment stays an ordinary operator when the field is not loaded and every writer leaves it inside a range that cannot carry, and when no call that can throw sits between the increment and the store that keeps the field in that range. A bound taken from a later store in the same call counts only when that call completed. When a call that can throw sits between the increment and that store, the port stores the wrapped word and then checks the unsigned 16-bit add. A signed 16-bit field stored in a word raises on the signed overflow of that word. The add of 1 raises when the field is 32767. The add of 2 raises when the field is 32766 or 32767. When that value can reach the add, the port stores the wrapped value and then checks the signed 16-bit add. It does not use a checked `int` add. When the guard and every writer keep the field inside a range the add cannot leave, the add stays an ordinary operator.

Integer promotion. Delphi evaluates arithmetic on `Byte`, `ShortInt`, `Word` and `SmallInt`
operands as `Integer` and C# does the same, so no cast is needed inside an expression. A result
assigned to a narrower variable gets an unchecked cast. Mixed signed and unsigned operands follow
Delphi's rule that `Cardinal` with `Integer` is evaluated as `Integer` in Delphi 3, because
`Cardinal` is a 31-bit range there. The resolver types every expression and emits a cast wherever
the C# type of the expression differs from the Delphi type.

### 5.4 Calls and evaluation order

Arguments. `var` parameters become `ref`. `const` parameters of record type become `in`. `const`
parameters of other types are plain parameters. An untyped `var` or `const` parameter (`var Buf`)
is an error unless the callee is a shim routine with a known mapping (`Move`, `FillChar`, `rwData`,
`Stream.Read`, `Stream.Write`), section 5.8.

Evaluation order. Delphi 3 does not evaluate the operands of an expression left to right. The
recovery measured the order with DCC32 evaluation-order probes on 2026-10-25 (35
routines, the same order with and without optimization),
and these are the rules. The weight of a subtree is the number of calls in it.

1. The subtree with the greater weight is evaluated first. Subtrees of equal weight take the
   default order of their construct, below.
2. Operands without calls (variables, fields, dereferences) are read after every call of the
   expression: `Cnt - Tick(2)` reads `Cnt` after `Tick` has changed it.
3. Call arguments under the register convention, the default and the only one the game's own
   routines use: with one to three arguments, right to left. With four or more, the stack
   arguments (the fourth onward) first, left to right, then the three register arguments right to
   left: 4, 5, 3, 2, 1. A heavier register argument comes before lighter ones:
   `P3(Tick(1) + Tick(9), Tick(2), Tick(3))` gives 1, 9, 3, 2. Weight reorders the register
   arguments only: the stack arguments always come first, so a heavy first argument of a
   five-argument call gives 4, 5, 1, 9, 3, 2, and a heavy fourth argument stays in its stack
   position, 4, 9, 5, 3, 2, 1 (probe `evalorder`, 2026-10-26).
4. `stdcall` and `cdecl` calls: last argument first. `pascal` calls: first argument first. Weight
   does not reorder the arguments of these conventions: a heavy first `stdcall` argument stays
   last, 5, 4, 3, 2, 1, 9.
5. A method call evaluates its receiver last, after all arguments.
6. Binary operators: left operand first when the weights are equal, for every operator. A heavier
   right operand comes first: `T1 - (T2 - T3)` gives 2, 3, 1.
7. Array indexing: the index before a call-valued base. With several indices, the last index
   first.
8. Assignment: the right side first, unless the target is strictly heavier: `GA[Tick(1)] :=
   Tick(2)` gives 2, 1. A pointer-valued base does not change this: `TickP(1)^[3] := Tick(2)`
   gives 2, 1, and `TickP(1)^[Tick(2)] := Tick(3) + Tick(4)` gives 3, 4, 2, 1. When the target is
   heavier, rule 7 orders it: `TickP(1)^[Tick(2)] := Tick(3)` gives 2, 1, 3.
9. Boolean `and` and `or` under the default `{$B-}` evaluate left first and skip the right
   operand when the left decides. Under `{$B+}` rule 1 applies: a heavier right operand runs
   first.

The `evalorder` probe of 2026-10-26 measures every rule above with
optimization on and off, and the order is the same in both. The emitter reports every expression
of the transpile set whose order a rule decides and that the probe has no case of the same shape
for, so that the probe grows a case before the emitted order is trusted.

The emitter applies the rules as a hoisting pass per statement. It lists every call to a routine
not known to be pure in the order the rules give, recursively (a call's own arguments are ordered
by the same rules and come before the call). When a statement holds two or more such calls, or one
such call and a read of anything that is not a constant or a local variable, the calls are
evaluated into temporaries in that order before the statement and the temporaries are substituted.
What remains has no calls, so C#'s left-to-right evaluation reads it after the calls, which is
rule 2. Hoisting never crosses a short-circuit `and` or `or`: a call in the right operand is
evaluated only when the left operand allows it, so it is hoisted into a conditional block, not
before the statement. `Random` (511 calls, some in argument lists) is the side effect that matters
for the oracle, and the probe `evalorder` (section 11) is the proof of the emitter's table.

Pure routines for this rule: the shim's string functions, `Ord`, `Chr`, `Length`, `High`, `Low`,
`SizeOf`, `Abs`, `Round`, `Trunc`, field reads and property getters that the resolver can see
return a field.

### 5.5 Exceptions

The shim's `Exception` class derives from `System.Exception`, and every Delphi exception class
derives from it. Generated files alias `Exception` to the shim class.

| Delphi | C# |
|---|---|
| `try S except on E: EFoo do H1; on E: EBar do H2; else H3; end` | `try { S } catch (EFoo E) { H1 } catch (EBar E) { H2 } catch (System.Exception e__) { H3 }` |
| `try S except H end` | `try { S } catch (System.Exception) { H }` |
| `on E: Exception do H` | `catch (System.Exception e__) { var E = Rtl.Wrap(e__); H }` |
| `raise EFoo.Create(msg)` | `throw EFoo.Create(msg);` |
| `raise;` inside a handler | `throw;` |
| `Abort` | `throw AbortException.Create()` |

`Rtl.Wrap` returns a shim exception as it is, and wraps a .NET runtime exception in the matching
Delphi class: `NullReferenceException` as `EAccessViolation`, `DivideByZeroException` as
`EDivByZero`, `IndexOutOfRangeException` as `ERangeError`, `InvalidCastException` as
`EInvalidCast`, anything else as `Exception`. The catch-all forms catch .NET exceptions too,
because the original code relies on `except` to swallow access violations in a few places.

`Assert(cond, msg)` becomes `Rtl.Assert(cond, msg, file, line)` and raises `AssertionFailedException` (Delphi `EAssertionFailed`).
The shipped game kept assertions on (the recovery matched their line numbers), so the port keeps
them on.

### 5.6 Strings and characters

Delphi 3 strings are byte strings with 1-based indexing, value semantics and copy on write. The
game depends on the bytes: file formats store them, and the bitmap fonts index glyphs by byte.
Since step 9.5-P4 (landed with 9.5-1 on 2026-11-05) the emitter maps a
Delphi string to the .NET `string` with one code page 1252 char per byte (`strings.md` 2.1,
`rtl-shim.md` 1.2). Before it, the emitter targeted the shim's byte string struct, which 9.5-1
deleted. The emitter writes:

| Delphi | C# |
|---|---|
| `'text'`, `#13#10`, `'a'#0` | one string literal. Bytes 32 to 126 stay, except the backslash and the quote, which become `\\` and `\"`. Bytes 0, 9, 10 and 13 become `\0`, `\t`, `\n` and `\r`, and every other byte becomes the `\uNNNN` escape of its code page 1252 char |
| `S + T` | `S + T`. A Delphi `Char` operand becomes its one-char string (a literal, or `Cp1252.Text(c)`) |
| `S = T`, `S <> T` | `==`, `!=`. A test against `''` becomes `IsEmpty(S)` or its negation |
| `S < T` and the other orderings | `Cp1252.Compare(S, T) < 0` and so on |
| `S[i]` read | `S[i - 1]`, with a constant index or a `+ k` or `- k` offset folded. Where the element meets an integral value it goes through `Cp1252.Byte`, except in a comparison with a constant below 128 |
| `S[i] := c` | `S = WithChar(S, i, c)`, 1-based |
| `Length(S)` | `S.Length` |
| `SetLength(S, n)` | `S = Resized(S, n)` |
| `Copy`, `Pos`, `Delete`, `Insert`, `UpperCase`, `LowerCase`, `Trim`, `CompareText`, `IntToStr`, `StrToInt`, `Format`, `StrPas`, `StrLComp` | the `Rtl` functions with Delphi semantics |
| `PChar(S)` | `Ptr<byte>.Unbox(S)`, a pointer to a zero-terminated encoded copy |
| `string(P)` from `PChar` | `StrPas(P)`, which decodes up to the first zero byte |
| a new array of `n` strings | `Strings(n)`, every element `""` |
| `Char` comparisons and ranges | byte comparisons |

The `Rtl` names come out unqualified where they bind and as `RtlUnit.X` where a member of the
same name shadows them. The report (section 9) states the string mapping in one line.

A `Format` call passes its `array of const` as `params TVarRec[]` in the emitter's output, and as
`params ReadOnlySpan<FormatArg>` in the product since milestone 9.6 (4.3). The shim's `Format`
follows the Delphi 3 format string grammar (`rtl-shim.md` 3.3).

`Str`, `Val`, `Write` and `WriteLn` (console only, in test hosts) are errors in generated code.

### 5.7 Casts between classes

A Delphi hard cast `TFoo(x)` checks nothing. The emitter writes a checked C# cast `(TFoo)x`. When
the oracle run throws `InvalidCastException` at a generated cast, that cast either hides a type
confusion the port must understand or is a layout-compatible cast the original relied on. The
manifest can mark a cast location `unchecked`, and the emitter then writes
`Unsafe.As<TFoo>(x)`. Every such mark is a reviewed decision with a comment.

`TObject(P)` from a `Pointer` and `Pointer(obj)` to a `Pointer` are reference conversions to and
from `object`. `Integer(obj)` and `Integer(Self)` are section 6, rule N7.

Shape casts. The recovery catalogued every cast that exists for the code shape rather than the
program in `data/shape-casts.json` (`tools/portdata/shape_casts.py`): over the whole tree, 9
`T(Pointer(X))` class casts, 22 `T(Pointer(@G)^)` cell views, 14 self-assignments, 143
pointer-view constants and 68 `absolute` aliases, each with file, line, expression, routine, `kind`
and `subkind`. Section 6 maps each kind. The transpiler finds these forms itself and checks the
catalogue: a form in the catalogue is normalized by its rule, a form the catalogue does not list is
normalized the same way and reported as new, and a catalogue entry the transpiler did not find is
reported as stale.

### 5.8 Pointers, memory and untyped parameters

The graphics code adds a set of pixel addressing idioms to this section; `graphics.md` 3.5 lists
them with their mapping, and the probe `pointers` covers them.

Pointer code is concentrated in the units that are rewritten. The transpile set still has pointer
code in Engine (lists and streams), ImageLib (the format core), HSEngine (`PHNList`, 20 fields),
AoWEPACK (`PIntegerArray`, `PRect`, `PByteArray`) and a few others. The mapping covers the forms the
set uses and reports everything else:

- A pointer to an element type, `^T` or `PT`, becomes the shim struct `Ptr<T>`: an array reference
  and an index. `P^` is `P.Value` (a `ref T` property), `P^.F` is `P.Value.F`, `Inc(P)` and
  `Inc(P, n)` advance the index, `P + n` and `P - n` return new pointers, `P1 - P2` is the index
  difference, `P = nil` is `P.IsNull`, and `P^[i]` on a pointer to an array type is `P[i]`.
- `GetMem(P, n * SizeOf(T))`, `AllocMem` and `ReallocMem(P, n * SizeOf(T))` on a `Ptr<T>` become
  `P = Ptr<T>.Alloc(n)` and `P = P.Realloc(n)`. The size expression must be a constant or a product
  with `SizeOf(T)`, else the construct is an error. `FreeMem(P)` becomes `P = default`.
- `New(P)` and `Dispose(P)` (14 and 10 uses) become `P = Ptr<T>.Alloc(1)` and `P = default`.
- `@V` where `V` is an array element becomes `Ptr<T>.To(array, index)`. `@V` where `V` is a
  local or parameter record whose address escapes makes `V` a cell (section 4.3, addresses of
  records). `@V` for a `var` argument to a shim routine with a known mapping is handled by that
  mapping. Other `@V` uses are errors.
- `Move(Src, Dst, n * SizeOf(T))` where both are elements of `Ptr<T>` or arrays of `T` becomes
  `Ptr<T>.Copy(src, dst, n)`, a typed copy that is right for managed element types too (the hash
  item moves of `HashTab.PAS:33` and `HashTabU.pas:133`). `Move` on two records of the same type
  with `SizeOf` becomes an assignment. `FillChar(X, SizeOf(X), 0)` becomes `X = default` for a
  record or `Array.Fill` for an array. A literal size equal to the type's `SizeOf` counts as
  `SizeOf` (`FillChar(Values, 20, 0)` on `AbilityDamageValues`, 3 sites), and the range forms
  `FillChar(P^[i], (n - i) * SizeOf(T), 0)` and `Move(P^[i], P^[j], k * SizeOf(T))` become
  `Ptr<T>.Fill(P + i, n - i, default)` and `Ptr<T>.Copy(P + i, P + j, k)` (the `Strike` (Delphi `TMeleeStrike`)
  suffix reset and the `SortItem` (Delphi `TSortItem`) shifts). Other `Move` and `FillChar` forms are errors, and no
  form ever copies a managed record as bytes.
- `DelphiList.List^[I]` (224 uses) becomes `List.List[I]`, the shim's raw array of the list.
- `PChar` becomes `Ptr<byte>` as above.
- `Pointer` (untyped) becomes `object`. A `Ptr<T>` stored where the source stored a pointer as
  `Pointer`, `TObject` or `Integer` is boxed (`P.Box()`), and the cast back, `PRec(X)` or
  `TRec(Pointer(X)^)`, is `Ptr<T>.Unbox(X)`, which throws when `X` holds anything else (section
  4.3, addresses of records, forms 3 and 5). A cast from `object` to `Ptr<T>` with no pairing
  producer is an error.

The `rwData(var Buf; Size; id)` call of the storage stream takes `ref T` overloads for unmanaged
`T` and a `Ptr<byte>` overload. The emitter picks the overload from the argument's type. The 146
`rwData` calls in the set are listed in the report with the overload chosen.

## 6. Normalization of byte-matching idioms

The recovered source was written to reproduce the original machine code byte for byte. Where the
original code reached a field through a pointer in a register, or where a recovered declaration had
no name for a field, the recovery wrote constructs that express the machine code rather than the
program. They concentrate in AoWEPACK. The transpiler folds them into plain code. Every fold is
recorded in the report with its rule number, so that the folds can be compared against a later
cleanup of the recovery source, if the user asks the recovery session for one.

| rule | pattern (count in the tree, AoWEPACK in brackets, from `data/shape-casts.json` and `data/layout-views.json`) | result |
|---|---|---|
| N1 | A pointer-view constant, `Name: PType = @Target` (143 [139]: 53 object cells such as `WorldMap: PAoWHSMap = @AoWE.AoWHSMap`, 18 value cells, 7 data tables, 65 resource strings; 727 dereferences) | every `Name^` becomes `Target`. For a resource string, `Name^` is the resource string. A use of `Name` as a pointer value is an error |
| N2 | A pointer variable assigned the address of one global in one place and dereferenced elsewhere, `RandomSeed: ^Integer` pointing at `RandSeed` | the same fold. The assignment is removed |
| N3 | A layout view (378 uses: 357 AoWEPACK, 14 SoundP, 6 Network, 1 Engine), in three forms. `TRawObject(Pointer(Obj)^).Fields[n div 4]` (162). A view record cast, `TRec(Pointer(Obj)^).Field` or `PRec(Pointer(Obj))^.Field`, where `TRec` is a record of padding and named fields (87). A view class, a class declaration that copies part of a real class's layout, such as `TP2*Fields` or `TENodeView`, cast over a real object (129, of which 47 are method calls through the view's virtual method table). 97 view types are declared, 30 unused | compute the byte offset of the member in the view with the layout model, take the run-time class of `Obj`, find the field at that offset in `data/class-layouts.json`, and emit `Obj.<FieldName>`, with the field made `internal` when it is private or in another unit. A method call through a view class resolves by virtual slot: the slot index of the view's method maps to the same slot of the run-time class in `classes.json`, and the call becomes a plain virtual call. Resolution is by offset, never by the view's member name: 84 views name a member differently from the source field, and one is a real swap (`TLeaderSetupView`, `AoWSetup.pas:214`: its `OriginalLeader` is `FLeader` at `$C` and its `Leader` is `FOriginalLeader` at `$14`). The run-time class is the static type of `Obj`, except where the catalogue marks the use `unresolved` and gives a `recommended` class, which is then used, and except for a method view whose slot the static type does not have, where the resolver narrows the receiver by the assignment that fed it (the three `TP2AbilityCalls(Group)` calls of `Unit.PAS`, section 4.4) and a slot that resolves to an instance method makes the call an instance call (`TP2LegacyBehaviorCalls(Legacy).Behavior`): 13 untyped bases (10 `GetPlayersABI(..)` results and 2 reads nested in them are `TPlayer`, one `Control: TObject` is `TPlayerMagicControl`), 3 `TArmyHS(X).FArmy` reads (`MapCtrl.pas:315, 329, 342`), and 18 record views, 10 of them `Info.MapField` at `$18`, past the end of `TMapField`, which are `TAoWMapField.FFieldFlags`. The weakest recommendation is `TUnitSpell` for spells 17 and 56. A view member can start inside
a field rather than at its start, and the original then reads the field shifted: `CaveMoveData` (Delphi `TCaveMoveData`)
(`Cave.pas:269`) places `Costs` at `$31`, one byte into `TMoveControl.FMovePointTable` at `$30`, so
`Costs[t, o]` is byte `1 + 16 t + o` of that table. The resolution keeps the field, the byte offset
within it and the flattened element index, and the emitter reads that element, so the shift
survives. The transpiler computes every resolution itself and compares it with the catalogue entry at the same file and line; a disagreement is an error |
| N4 | An accessor class `TXAccess = class(TX);` used only in casts | the casts become plain references to the `TX` object, and the members reached become `internal`. An empty class used anywhere else than a cast stays a class |
| N5 | `Comp(FList^[I]) <> Comp(Item)` and `TMethod(X).Code = TMethod(Y).Code` on method pointers | delegate equality, `X == Y`, where the source compares the whole method pointer. Where it compares the two halves under separate conditions (`EventList.Pack` (Delphi `TEventList`) tests code and data with `and`), the halves become the shim's `MethodCode` and `MethodTarget` and the condition stays as written, because whole-delegate inequality deletes other items |
| N6 | `Integer(Pointer(@FX)^)` and other reinterpretations of a field group as one integer (11 uses) | error, override required. The report lists them |
| N7 | `Integer(Self)`, `Integer(Owner)`, `Integer(obj)` as a value | `ObjectAddress.Of(obj)`, the address stand-in of an `IAddressed` object (issue 417): an engine object draws a non-negative number from a sequence of the reading thread the first time the game reads it, and `GameEngine.Create` restarts the sequence. An object that is not `IAddressed` has no address, and the emitted call does not compile. In `Msg.Param[i] := Integer(obj)` and `TFoo(Msg.Param[i])` the emitted parameter type is the shim's `IntOrRef` and the conversions use its `Ref` and `Value` members. The product's slot is the union `MsgArg` since milestone 9.6 (4.3), which gives a reference no integer view. Address arithmetic such as `(Integer(Self) shr 8) and 3` (shore and animation variants) uses that stand-in and is deterministic in the port where the original depended on the heap. An integer stored in an object slot (`StringCollection.Objects[i] := TObject(n)`, editor ids and section offsets in Engine) is not an object: the shim keeps it as a canonical integer box (`IntToObject`, `ObjectToInt`), and `ObjectToInt` returns the stored integer for a box, the address stand-in for an `IAddressed` object, and throws for any other object. Since brief C12 of milestone 9.8 no product code calls `ObjectToInt` with a real object or calls `ReferenceFromId`: an object stored in a record list column (`Integer(obj)` in a `DoubleItemList` (Delphi `TDoubleItemList`) or `QuadItemList` (Delphi `TQuadItemList`)) is held by `DoubleItemList<T>` or `QuadItemList<T>`. `ObjectToInt` returns the address stand-in for an engine object and does not retain it. `ReferenceFromId` is deleted, because no product code calls it. Fixture captures pin animation and water through `address_animation_phase` and `water_variant_phase`. |
| N8 | `with PRec(P)^ do` and `with TRec(Pointer(P)^) do` | the `with` is resolved after N3 |
| N9 | A shape cast through `Pointer`: `TFoo(Pointer(x))` on a class reference (9 [1]), and the cell view `T(Pointer(@G)^)` of a global (16), parameter (3), local (2) or field of `Self` (1) (22 [6]) | the class cast is the reference conversion of section 5.7. The cell view becomes `G` when `T` is the declared type of `G`, `(T)G` when `T` is a class related to it, and an error otherwise |
| N10 | A unit-qualified name `Unit.Name` | kept |
| N11 | A K58 self-assignment, `Self := TFoo(Pointer(Self))` or `Sender := TObject(Pointer(Sender))` (14 [7]: 10 of `Self`, 4 of parameters) | the statement is dropped. The cast type must be the variable's type, otherwise an error |
| N12 | An `absolute` alias, `var X: T absolute Y` (68 [3]) | when `T` is `Y`'s type, every `X` becomes `Y`. When `T` differs, the alias is a reinterpretation and an error unless an override provides it |

The recovery session established on 2026-10-24 which folds are safe at the source level. The raw
layout views (N3) and accessor classes (N4) exist because a field had no recovered name, the wrong
type or private visibility in another unit, and replacing them with plain field access compiles
to identical code. The pointer views to globals (N1, N2) are different: with `{$G+}` Delphi reads
another unit's variable through an import cell before every use, and the typed pointer constant
keeps the cell in a register, so the view reproduces the original code and removing it costs
matches. The same holds for the shape casts, the self-assignments and the `absolute` aliases
(N9, N11, N12), so those stay transpiler rules for good. The source cleanup of N3 and N4 was not
done (reply of 2026-10-25): it needs a byte-matching worker run with the full match and address
checks, and the user decides whether it ever happens. The port does not wait for it. The
catalogue in `data/layout-views.json` is the resolution of every view, regenerated by
`tools/portdata/layout_views.py` with `pasdecl.py` and the 12 typing rules of `hints.py` when
the source changes, and two runs give identical output.

Limits of the catalogue, which the transpiler's own resolution covers: it types base expressions
without overload resolution, does not expand `with` blocks over a view, and parses both branches
of every `IFDEF`. A view the catalogue could not type and the transpiler can is a resolution, not
an error, and the report lists it.

## 7. Semantic traps

Each entry names the rule and the probe (section 11) that proves it.

1. `shr` is a logical shift on `Integer`. Probe `integers`.
2. `Random` and `RandSeed` reproduce the Delphi 3 generator bit for bit: `RandSeed := RandSeed *
   $08088405 + 1`, `Random(n) = (UInt64(Cardinal(RandSeed)) * n) shr 32`, and the floating point
   `Random` is `Cardinal(RandSeed) * 2^-32`. The algorithm is in `rtl-shim.md`. Probe `random`.
3. `Round` rounds half to even. `Trunc` truncates toward zero. Probe `floats`.
4. Integer arithmetic wraps at 32 bits, and a unit compiled with `{$Q+}` checks the operations the binary checks (issue 496). Section 5.3 gives the rule that decides which of those checks stay ordinary operators and which become checked operations. `div` and `mod` truncate toward zero. Probe `integers`.
5. Strings compare byte-wise and a shorter prefix sorts first. `CompareText` and `UpperCase`
   handle only the ASCII letters. `AnsiCompareText` (4 uses) uses the Windows locale, which the
   shim replaces with the invariant comparison of code page 1252 and the report flags. Probe
   `strings`.
6. `S[i] := c` copies on write, so a second variable that referred to the same string keeps the old
   value. Probe `strings`.
7. For loop bounds are evaluated once. A loop over a `Byte` variable to 255 terminates. Probe
   `loops`.
8. Argument evaluation order, section 5.4. Probe `evalorder`.
9. A Delphi `Boolean` is a byte, and a cast keeps the low byte only: `Boolean(256)` is false.
   A value other than 0 and 1 branches true but compares unequal to `True`, and `not` flips only
   bit 0 (probe `integers`, 2026-10-26). `ByteBool`, `WordBool` and `LongBool` test their whole
   width for zero. The mapping: `Boolean(n)` becomes `(byte)(n) != 0`, `LongBool(n)` becomes
   `(n) != 0`, and `Ord(True)` is 1. Where the value a cast produces can reach a comparison with
   `True` or `False` or a `not`, the C# `bool` loses the byte: the source has 4 integer casts to a
   Boolean type in the transpile set, and two of them carry a byte the `bool` loses. `Boolean(6)`
   passed to `CreateDamageCA` (`AoWAb.PAS:2089`) is the damage byte 6 under a mislabeled recovered
   parameter. The port declares that parameter `int Damage`, and the
   `WallCrushingAbility.FastBattleExecuteCombatCommand` (Delphi `TWallCrushingAbility`) override passes 6 directly to `CreateDamageCombatAction`.
   `Boolean(PChar(Self)[$158]) = True` (`AoWMemo.pas:546`) gets an override that keeps Delphi's
   comparison (`== 1` on the byte). The report lists every cast to a Boolean type with the uses of
   its value.
10. A hard cast between classes checks nothing in Delphi. Section 5.7.
11. Enumerations are one byte, and a set is a bit per ordinal. `Byte(Set)` reads the mask. Probe
    `sets`.
12. Record layout, section 4.3. Probe `records-layout`.
13. Object addresses as values, rule N7. The port is deterministic where the original was not.
14. Floating point precision: the port uses `double` where Delphi used x87 extended intermediates.
    Accepted in `../design.md`.
15. `Assert` is active. Section 5.5.
16. Unit initialization order, section 4.8. Probe `init-order` with three units.
17. `DelphiList` (Delphi `TList`) growth, `StringList` (Delphi `TStringList`) sorting and duplicate handling, and `IndexOf` semantics follow
    the Delphi 3 `CLASSES.PAS` source. `rtl-shim.md`. Probe `lists`.
18. Exceptions raised in a constructor destroy the instance. Probe `classes`.
19. `inherited;` with no parent implementation is a no-op. Probe `classes`.
20. Virtual class methods called from an instance method dispatch on the dynamic class. Probe
    `classes`.
21. A class with abstract methods can be instantiated, and calling one raises `AbstractErrorException`.
    Probe `classes`.

## 8. Overrides

Retired for the product on 2026-10-27. The replacements now live beside their types in
`src/Game` and `src/Engine`, with no product manifest or skip mechanism. The specification below records the
first-stage mechanism. The external reference transpiler retains its override manifest for upstream
reference diffs and probe translation. Every product edit is a hand edit checked by the verification
suite.

### 8.1 The manifest

The override manifest lists what the transpiler must not emit:

```toml
[[skip]]
member = "Engine.TBitList.Get"        # Unit.Class.Member, or Unit.Routine, or Unit.Class
reason = "inline assembly"
file = "src/Units/Engine.TBitList.cs"
```

The generated class is `partial`, so the override file declares `partial class BitList` in the
same namespace and supplies the member. For a whole class the generated file omits the class and
the override supplies it with the same public shape. For a whole unit the entry is `Unit.*`. A
skipped member that the generated code calls must exist in the override, or the build fails, which
is the intended check. The report lists every skip and whether its file exists.

Overrides never change generated files. A fix to a mapping goes into the transpiler.

### 8.2 Assembler routines

The transpile set has 317 routines whose body is `asm` at `aow` d898ee4 (326 at 8fffb88, before
the recovery removed nine unreferenced adapter thunks; 16 `asm` blocks inside Pascal bodies, four
statements and twelve `Assert` helpers, are not routines). An assembler-routine catalogue rebuilt on
2026-10-26 from the source, the recovery's Ghidra decompiles (`data/decomp/<Package>-typed-all/`)
and its per-function match results classifies every one: by unit, AoWE 137, GFXE 27, GlobalTargetSpells 19, Cave 15, Engine 14, ImageLib 11, the
five hero and item grid units 10 each, HSEngine 8, and smaller groups; by kind:

| kind | count | what it is | treatment |
|---|---:|---|---|
| thunk | 165 | a `JMP` to another routine of the same package. 162 have no counterpart in the original binary: the recovery added them so that callers type-check against draft declarations, and the originals call the targets directly. The ten with a broken frame that the catalogue of 2026-10-25 found are fixed upstream (nine removed, `CaveArmyMovePoints` given its `POP EBP`) | rule A2: the call goes to the target directly, with the catalogue's `args_passthrough` and parameter order checked |
| constant | 35 | `XOR EAX,EAX`, `MOV EAX,n`, `MOV AL,n` bodies | rule A1 |
| allocator | 1 | `MapField.NewInstance` from the pool `MapFieldMemory` | rule A3 |
| blitter | 32 | GFXE and ImageLib pixel routines | `graphics.md` section 5 |
| bitop | 9 | `BitList.Get` (Delphi `TBitList`) and `Put`, `AoWMapField.GetExplored` (Delphi `TAoWMapField`) and `SetExplored`, `CustomAbilityList.GetAbilitySetAt` (Delphi `TCustomAbilityList`) and `SetAbilitySet`, `Troop.GetAbilitySet` (Delphi `TAbstractUnit`), `Mine.GetRazed` (Delphi `TMine`), `Teleport.GetRazed` (Delphi `TTeleport`): `BT`, `RCR`, `SBB` style bit tests, the original authors' assembler | overrides from the catalogue's Pascal equivalents, with their edge cases (`GetExplored` masks the rotate count to 5 bits, so player 0 and player 32 read as explored and player 33 tests bit 0; `SetExplored(0, ...)` touches bit 31 and tests all of `ECX`; `BitList.Put` with a negative index corrupts memory before the array) |
| fill | 7 | the Engine `Fill*` routines and GFXE's `FillInt`, `FillWord`, `FillTrippleByte` (no zero-count guard) | overrides |
| hex-coords | 6 | `HXtoV`, `HXtoH` (a floor division by 2 except at one overflow value), `HVtoHX`, `HPtoHX`, `HPtoHXs` (writes 4 bytes into each `Shortint` target), `WalkToNextHN` | overrides |
| list-error | 10 | the nested `ReturnAddr` helpers of the typed lists' `Error` methods | the shim's exception raise |
| other | 52 | AoWEPACK routines that reproduce compiled Delphi code in assembler (prologues, short jumps, a hand-built `try..finally` in `SpellTokenEvent.Validate` (Delphi `TSpellTE`)), written because drafts of shared virtual methods had wrong signatures; all that exist in the original are `MATCH` | overrides transcribed from the catalogue's Pascal equivalents. The original behaviors they carry are kept: `MultiLevelAbility.GetSkillPoints` (Delphi `TMultiLevelAbility`) charges the current level's cost once per level, `MultiLevelAbility.Expand` tests `FLevel = FMaxLevel`, `RaceList.ReadWrite` (Delphi `TRaceList`) skips its immediate ancestor's `ReadWrite`, `Spell.CreateCastSpellAction` (Delphi `TSpell`) runs only `EngineObject.Create` on its new object |

The transpiler recognizes the three generated shapes and reports each:

| rule | body | result |
|---|---|---|
| A1 | `XOR EAX,EAX` alone, `MOV EAX,<const>` alone, or `MOV AL,<const>` | `return 0` or the constant, converted to the declared result type |
| A2 | `JMP <Routine>` alone, or preceded by parameter moves | a call of the target with the arguments the catalogue's `args_passthrough` and parameter mapping say, returning its result. A thunk the catalogue marks as reordering its parameters is mapped as the catalogue says, never by position |
| A3 | `MOV EDX,<Var>; JMP TObject.InitInstance` in a `class function NewInstance` | an allocator override: the class's `NewInstance` returns an instance from the shim's pool named `<Var>`; the pool is a plain allocation in the port and the generated method notes the original's pooling |

Every other `asm` body is an error that an override resolves, and the catalogue's `pascal_equivalent`
is the override's source. The report lists every `asm` routine with its rule or its override and
checks the catalogue the same way as the other catalogues (section 9, item 10): a routine the
catalogue does not list, or a body shape that disagrees with the catalogue's kind, is an error.
The semantic probe for the hand-written ones is `asm-stubs`: it calls each bitop,
fill and hex-coords routine on a battery of inputs under DCC32 (including the edge cases above) and
prints the results, and the C# override must print the same. The `other` routines are covered by
the oracle runs, since they are game logic.

## 9. Report

The report has these sections, each with counts and locations (`file:line`):

1. Units processed, with lines in and lines out.
2. Errors: constructs the transpiler does not map, by rule, with the Delphi source line. Each error
   leaves a `/* TODO(T-<rule>) <reason> */ throw new NotImplementedException();` in the output
   where a statement was expected, so that the project still compiles. The count of TODOs is the
   first number of the report.
3. Normalizations applied, by rule of section 6, with before and after text.
4. Overrides applied.
5. Casts marked unchecked.
6. `rwData` calls and the overload chosen.
7. Destructors with logic beyond freeing, for review.
8. Identifiers that collide across units and were qualified.
9. The shim demand list, written to its own file as well.
10. Catalogue checks. A failure is a value disagreement for the same occurrence (another field,
    byte offset, virtual slot, class or size than the catalogue gives, where a view's byte offset
    is compared with the catalogue's field offset plus its `sub_offset`), or a catalogue entry the
    transpiler does not find at its location. An occurrence the transpiler finds and resolves that
    the catalogue does not list is a resolution, listed as found by the transpiler only, and a
    class the class catalogue does not cover (GFXE and DisplayC have no entries) is listed as not
    covered: the layout model is the authority, the catalogues are cross-checks where they speak.
    Also listed: initialization sections outside the table (section 4.8) and evaluation orders
    that fall into a case the `evalorder` probe has no case for (section 5.4).

## 10. Survey of the source

Counts over the transpile set on 2026-10-24, to size the mapping work. Counts are of source lines
that contain the construct, so they are approximate.

| construct | count | mapping |
|---|---|---|
| classes | 1,409 declarations | 4.4 |
| `override` | 5,267 | 4.4 |
| `virtual` | 1,668 | 4.4 |
| `abstract` | 450 | 4.4 |
| `inherited` | 2,766 | 4.4 |
| class methods | 702 declarations, 39 virtual introductions | 4.4, metaclass |
| `class of` types | 15, all used as values | 4.4 |
| virtual constructors | 10, 31 constructor calls through class references | 4.4 |
| virtual class method calls on an instance's run-time class | 222 | 4.4 |
| `is` | 384 | 4.4 |
| properties | 1,300, 46 indexed, 16 default array | 4.5 |
| `published` | 1,114 | 3 |
| method pointer types | 89 | 4.6 |
| enumerations | about 900 | 4.2 |
| set types | 140, largest base 0..31 | 4.2 |
| records | 155, 54 packed, 8 variant, 51 address sites on 15 types, 437 record casts | 4.3 |
| static array types | 40 | 4.3 |
| open array parameters | 33, 7 `array of const` | 4.3 |
| pointer types | 169 | 5.8 |
| `with` | 672 | 5.2 |
| `case` | 640 | 5.1 |
| `try` | 392, 103 `finally`, 286 `except`, 10 `on E:` | 5.5 |
| `raise` | 220 | 5.5 |
| `goto` | 2 | 5.1 |
| nested routines | 122 | 5.1 |
| typed constants | 583 | 4.7 |
| `absolute` | 67 | 4.7 |
| `resourcestring` | 60 | 4.7 |
| `initialization` sections | 138 | 4.8 |
| `shr` | 527 | 5.3 |
| `div`, `mod` | 669, 93 | 5.3 |
| `Random` | 511 | 7 |
| `Round` | 284 | 5.3 |
| `Format` | 279 | 5.6 |
| `Inc`, `Dec` | 1,543, 730 | 5.3 |
| `GetMem`, `FreeMem`, `ReallocMem` | 123 | 5.8 |
| `Move`, `FillChar` | 132, 103 | 5.8 |
| `DelphiList.List^` | 224 | 5.8 |
| `rwData` | 146 | 5.8 |
| inline assembly | 25 routines in the set | 4.4, override |
| byte-match idioms | about 1,000 | 6 |
| `Variant`, `WideString`, interfaces, `message` methods, `dynamic`, `automated`, `object` types | none in the set, except interfaces in rewritten units | rejected |

RTL and VCL units the set imports most: Classes, SysUtils, Windows, Messages, Graphics, Controls,
Forms, Dialogs, StdCtrls, ExtCtrls, Menus, Grids, ComCtrls, Registry. The shim demand list
replaces this guess with the exact symbol list on the first run. The most used routines are
`IntToStr` (586), `Format` (311), `Delete` (289), `Copy` (194), `Pos` (147), `Insert` (70),
`CompareText` (47), `UpperCase` (46), and the classes `DelphiList` (329), `TStream` (262),
`StringList` (224), `Component` (Delphi `TComponent`) (200), `StringCollection` (175), `TMemoryStream` (101),
`TFileStream` (44). The `Component` members used are `Owner` (820), `Name` (459), `Tag` (226),
`Assign` (136), `Loaded` (64), `ComponentState` (33), `Notification` (3), `GetChildren` (2),
`Components` (1).

## 11. Testing

Three layers, cheapest first.

1. Unit tests of the transpiler (xUnit): the lexer, the
   parser on every construct of section 10, the resolver on scoping cases (`with`, unit order,
   class scope), the layout model against the `records-layout` probe output, and golden tests that
   map a Delphi snippet to the expected C# text, compared after `NormalizeWhitespace` on both
   sides.
2. Delphi 3 probes. A probe is a Delphi 3 console program that prints lines.
   The probe runner compiles each probe with `DCC32.EXE -CC`, runs it
   and records its expected output, then transpiles the
   probe with the transpiler, builds it against the shim and runs it, and compares the outputs
   line by line. The probe set covers section 7: `integers`, `floats`, `random`, `strings`,
   `format`, `sets`, `enums`, `records-layout`, `arrays`, `with`, `case`, `loops`, `exceptions`,
   `classes`, `properties`, `evalorder`, `lists`, `streams`, `typed-constants`, `init-order`.
   A probe fails when a line differs. A probe is the proof of a rule, so a rule without a probe is
   a rule under suspicion. The DCC32 layout, enumeration and evaluation-order probes of 2026-10-25
   serve as inputs for `records-layout`, `enums` and
   `evalorder`.
3. The transpile set itself: the transpiler runs on all units and the generated project builds.

Done measures, in order:

1. T1, parse: every unit of the transpile set and every needed RTL, VCL and import interface
   section parses with no error. Measured by the transpiler's exit code and the report's unit
   count.
2. T2, resolve: the report lists zero unresolved identifiers outside overridden members.
3. T3, emit for Engine: `Engine`, `EList`, `FMemStr`, `PlugInM` and `inc/HashTab` emit, and the
   generated project builds with zero errors against the shim. The TODO count is reported.
4. T4, probes: every probe passes.
5. T5, emit for the set: the whole transpile set builds with zero errors. The TODO count is the
   measure of what the overrides still owe, and it goes down to zero as overrides land.

The persistence round trip and the headless oracle are the done measures of `persistence.md` and
`testing.md`, not of this document.

## 12. Open points of this specification

1. Whether the recovery source gets a cleanup pass for the raw layout views and accessor classes
   (rules N3 and N4). The recovery confirmed it is match-neutral and did not do it, because it
   needs a byte-matching worker run; the user decides. The port does not depend on it.
2. The evaluation order cases the recovery's probes did not cover (section 5.4): a heavy register
   argument against stack arguments, and weight reordering under `stdcall` and `cdecl`. The
   `evalorder` probe grows a case for each when the emitter first reports one in the transpile set.
