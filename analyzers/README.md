# OpenAoW analyzers

Six Roslyn analyzers check rules of AGENTS.md and of the design that the .editorconfig style
rules do not cover. The first two come with code fixes. `Aow.Analyzers.csproj` builds them. `Tests/` holds their
tests, which run with the product's `dotnet test OpenAow.slnx`.

| Id | Rule | Severity | Fix |
| --- | --- | --- | --- |
| AOW0001 | Named arguments (issue 325) | warning | names the arguments of the call |
| AOW0002 | Integer-to-enum conversions only in read and write code (issues 333 and 357) | warning | a constant cast becomes the enum member of that value |
| AOW0003 | Engine code refers only to the engine, Aow.Rtl and Aow.Formats (issue 311) | warning | none |
| AOW0004 | No identity hash outside the sites the allow list names (issue 417) | warning | none |
| AOW0005 | SDL starts in test code stay in SdlWindowTestHost, and an SDL native entry is refused (issue 572) | error | none |
| AOW0006 | A raised count is given back in a finally block or by a holder (issue 623) | warning | none |

## Where the analyzers live and how builds load them

The analyzers are part of the product build, so they live in this repository, beside `src/` and
outside it. `Directory.Build.props` imports `Aow.Analyzers.props`, which gives every product
project a project reference to `Aow.Analyzers.csproj` as an analyzer. A clone of this repository
alone builds and enforces the rules. The folder stays outside `src/` because Roslyn analysis tools
load every project under `src/` as game code.

External projects that build against this tree load the same analyzers by importing
`analyzers/Aow.Analyzers.props`. A code generator that writes calls without a semantic model
references `Aow.Analyzers.csproj` and asks `NamedArgumentRules.NeedsNames` which arguments to name.

The project compiles against the Roslyn assemblies of the SDK that `global.json` pins (the
compiler's `bincore` and the workspace layer of its `dotnet-format`), so the analyzers bind to the
compiler that runs them and need no package feed. The command line build and `dotnet format`
enforce them. An IDE that runs analyzers on .NET Framework skips them with a load warning, since
they target the product's .NET.

A project sets `UseAowAnalyzers` to `false` to leave the import out. The analyzer project does,
since it cannot load its own output, and so do its tests, which reference the analyzers as an
assembly and as an analyzer in one reference.

## AOW0001: named arguments

AGENTS.md "How new code is written": a call with one argument needs no name. From the second
argument on, arguments are named, except where a strong positional convention carries the
meaning. A boolean argument is always named unless it is the first argument.

`NamedArgumentRules.Classify` gives each argument of a call one verdict, in this order:

1. The first argument of the list needs no name. A call with one argument has nothing to check.
2. An argument that carries a name passes.
3. An element of a `params` list in expanded form cannot take a name and passes.
4. A call inside an expression tree (a lambda converted to `Expression<T>`) passes, since an
   expression tree takes no named argument.
5. An argument that is a name equal to the parameter name passes: a local, a parameter, a field
   (`_count` and `s_count` for `count`), the last name of a member access (`other.Width` for
   `width`, `a?.Width` too), an `out var value` declaration, each with `ref`, `in`, `out`, `!` and
   parentheses looked through. The comparison ignores case. A boolean argument passes this way
   too: `Frob(x, reportProgress)` reads as `Frob(x, reportProgress: reportProgress)`.
6. A lambda or an anonymous method in the last place passes.
7. A boolean argument (a `bool` or `bool?` parameter) needs a name. Rules 8 and 9 do not apply to
   it.
8. A convention group passes: a run of consecutive parameters whose names are one of the groups
   below, in that order, with every argument of the run present, positional and in order. A name
   matches a word of the group when the name is the word after a prefix and a suffix common to the
   run are taken off (`sourceX, sourceY`, `x1, y1`), when it starts with the word followed by an
   upper case letter (`expectedSubstring`, `actualString`), or when it ends with the word after a
   lower case letter (`mapLevel`, `hexLevel`). Case is ignored. A longer group is tried first.
9. A parameter of a numbered series passes: a name that ends in digits, where another parameter
   of the method has the same stem with other digits (`val1, val2`, `path1, path2`, `arg1, arg2`).
10. Every other argument needs a name.

The convention groups, from the parameter names of the code base's calls (the census of issue 325
counted the arguments each group keeps positional on 2026-11-19):

| Group | Arguments | Where |
| --- | --- | --- |
| `expected, actual` | 3524 | xUnit `Assert` and the test helpers |
| `x, y` | 3070 | screen, pixel and hex positions |
| `x, y, level` | 951 | map positions (`MapCoordinate`, `GetField`) |
| `left, top, right, bottom` | 668 | `Rect` |
| `left, top, width, height` | 442 | bounds |
| `width, height` | 316 | sizes |
| `a, b` | 259 | symmetric comparisons (`string.Equals`) |
| `key, value` | 209 | dictionaries |
| `low, high` and `lo, hi` | 209 | ranges |
| `name, value` | 148 | members of documents and settings |
| `year, month, day, hour, minute, second`, `year, month, day`, `hour, minute, second` | 127 | dates and times |
| `x, y, z`, `x, y, width, height`, `left, top`, `right, bottom` | 34 | positions and bounds |
| `min, max`, `minimum, maximum`, `row, column`, `column, row`, `left, right`, `old, new`, `sender, e` | under 20 each | ranges, cells, pairs, replacements, events |

Edge cases, decided:

- `params`: the expanded elements take no name. An array passed in normal form is an ordinary
  argument.
- Lambdas: only the last argument is exempt. A lambda before other arguments is named.
- Operators have no argument list. Indexers and element access (`grid[x, y]`, `{ [key] = value }`)
  are exempt: their arguments are subscripts.
- Attribute arguments are exempt. An attribute is a declaration, its positional arguments follow
  the attribute's constructor, and `InlineData` and its kind are `params` lists.
- .NET and third-party methods follow the rule like product methods. Their parameter names are
  part of their documented API, and the numbered-series and convention rules keep the calls whose
  names say nothing (`Math.Max(val1, val2)`, `Path.Combine(path1, path2)`) positional.
- `nameof` is an operator, not a call, and is not checked.
- Object and collection initializers: member initializers carry names by syntax, and the implicit
  `Add` calls of a collection initializer take no names.
- `base(...)`, `this(...)` and a primary constructor's base call (`class A(int x) : B(x, 1)`) are
  calls and follow the rule, as do `new T(...)`, `new(...)`, local functions and delegate
  invocations.
- Deconstruction (`var (a, b) = value`) and tuples have no argument list to check.
- A call through `dynamic` and a function pointer call are not checked. An argument that binds to
  no parameter (a compile error) is not reported.
- An extension method called on its receiver counts from its argument list: the receiver is not
  an argument.
- A parameter name that is a keyword is written with `@` (`@event: 2`).

The fix inserts `name: ` before each argument the rule asks to name, after the argument's leading
trivia, so a line break before the argument stays where it is. It names every reported argument of
a call at once. It never reorders arguments, so a positional argument after a named one stays in
its place, which C# 7.2 and later accept.

## AOW0002: integer-to-enum conversions

An integer becomes an enum value only in read and write code or in a member the allow list
names (issues 333 and 357). The analyzer reports these conversions elsewhere:

- a cast of an integer (`(TerrainType)index`), and of a constant (`(TerrainType)6`), apart from
  the implicit conversion of constant zero,
- a cast of one enum type to another, which goes through the integer,
- an unboxing cast of a boxed integer (`(TerrainType)(object)index`),
- a pointer cast to a pointer to an enum,
- `Enum.ToObject`, and `Enum.Parse` and `Enum.TryParse`, which accept a number as well as a name,
- a reinterpretation through `Unsafe` or `MemoryMarshal`, where the result holds an enum that no
  parameter holds (`Unsafe.As<byte, TerrainType>`, `MemoryMarshal.Cast<byte, TerrainType>`).

Read and write code is, walking out from the conversion through local functions, lambdas, members,
types and namespaces:

1. a member of a type that carries `[StoredLayout]` or `[StoredRecord]` (the transient I/O images
   of design.md section 3),
2. a member that takes a persister (`IPersister` or a type that implements it) and a member of a
   persister type,
3. a member that takes a `System.IO.Stream`, a `BinaryReader` or a `BinaryWriter` (or a derived
   type),
4. a namespace that the `aow_read_write_namespaces` option of .editorconfig names, with every
   namespace inside it. The product names `Aow.Formats` (the codecs of the original and own
   formats) and `Aow.Platform` (the SDL host, which reads native records).

Conversions in the `src` test projects are opted out in .editorconfig: a test builds enum
values from numbers on purpose. The analyzer tests under `analyzers/Tests` sit outside that
glob and follow the rule like any other code.

The allow list is `EnumCastAllowList.txt` beside the analyzer project. The product build passes
it to the analyzer as an additional file (see `Aow.Analyzers.props`). Each line names one member
that keeps a conversion, as a documentation id
(`M:Aow.Game.Units.Army.GetPartyMoves(System.Int32)~Aow.Game.World.Movement.MoveTypes`),
with blank lines and `#` comments left out. One entry allows every conversion of every kind in
that member, including conversions in lambdas and local functions inside it and in both
accessors of a property. The census of issue 357 lists the members the file names today: the
out-of-place conversions the enum work has not removed yet, one member per line. A new kept
conversion adds its member to the file. A removed conversion deletes its line with the
conversion.

The diagnostic message carries the documentation id of the reported member, from
`DocumentationCommentId.CreateDeclarationId`: the id names the exact allow list line to add.
A signature change to a listed member (a parameter, the return type, the containing type)
changes its id, so the same change updates its line. Review of diffs inside listed members is
the only guard there, since the gate stays silent for every conversion those members hold.

The rule is at warning, so a new conversion outside read and write code fails the build until
its member enters the allow list or the conversion goes. The fix replaces a cast of a constant
with the one member of that value. A value that no member or several members have keeps its
cast.

## AOW0003: the engine boundary

`src/Engine` compiles into `Aow.Game`, and the compiler does not keep it apart from the game
(issue 311, decision of 2026-11-19). The analyzer does. The `aow_engine_boundary` option of
.editorconfig marks the engine files: the section for `src/Engine` sets it, and its value names
the product assemblies engine code refers to besides the engine files (`Aow.Rtl, Aow.Formats`).
In a file that carries the option, every name is bound, and the analyzer reports a name that
refers to a type outside the boundary, or to a member of such a type:

- an engine type is a type of the compilation whose declarations all stand in engine files,
- a type of an assembly the option names passes,
- a type of an assembly outside the product passes. A product assembly is one named `Aow` or
  starting with `Aow.`, so the BCL and the packages pass and `Aow.Graphics` does not.

The analyzer binds written names: type names in declarations, base lists, casts and `typeof`,
member names in calls and accesses, `var` (which binds to the type it stands for) and target-typed
`new()`. A reference no name spells, such as the type of an expression passed on, is not one.
Operators, indexers and implicit conversions a game type defines are not checked either: no name
spells them at the use. Runtime type flow (`GetType`, `Activator`, the class registry) is outside
the rule too. AOW0003 bounds named type references, not run-time reachability.
Documentation comments are not checked.

The allow list is `EngineBoundaryAllowList.csv` beside the analyzer project, passed to every
product project as an additional file. Its header is `member,target`. Each line names one allowed
reference by symbol: the documentation id of the engine member that holds it (as AOW0002 finds
it: the method, property, field or type around the name, with lambdas and local functions
belonging to their member) and the documentation id of the symbol the name refers to (a type, or
a member of a type, as its definition). A field that holds a comma is quoted, CSV style. One line
allows every occurrence of that reference in that member. A reference outside any member (a
`using static` directive) has an empty member field. The diagnostic message carries the exact
line to add.

The list only shrinks. An entry that matches no reference of the compilation is reported at its
line in the file, as stale, and the build fails until the line goes. A line that holds anything
but the header or two fields is reported at its line too, as malformed. Only a compilation with
engine files reports stale entries, so the other product projects stay silent. A new reference
across the boundary adds its line only by a decision recorded in its issue.

The list starts at the references that stay after the cuts of issue 311: the references to
`GameEngine` itself, which the `IEngine` interface of issue 335's design takes over.

## AOW0004: identity hashes

The runtime takes an object's first identity hash from a sequence of the thread that asks for
it, so the value depends on the runtime version, the thread and every hash taken before, and on
nothing in the game. The game once read identity hashes as object addresses: an address picked an
animation phase, the phase picked a move sound, and the sound drew from the global `RandSeed`, so
an unrelated hash moved later random draws (issue 417). The game now reads the address stand-in
of `ObjectAddress`, a number each engine object takes at construction, and this rule keeps
identity hashes out of product code, so no game value can come to depend on one again.

The analyzer reports each operation that can take one, or that hashes a key whose hash throws:

- the creation of a hashed collection whose key hashes by identity: `Dictionary`, `HashSet`,
  `OrderedDictionary`, `ConcurrentDictionary`, the frozen and immutable sets and dictionaries and
  their builders, `KeyedCollection`, a lookup, `Hashtable`, `HybridDictionary` and the non-generic
  `OrderedDictionary`, by `new`, a target-typed `new()`, a collection expression, a derived class,
  `Activator.CreateInstance` or a library call that returns one, and every `ConditionalWeakTable`,
  which hashes its keys by identity whatever their type,
- a member call or an indexer on such a collection wherever it was created, so a table that
  arrives as a parameter, a field value or the result of another assembly is reported where it is
  used,
- a LINQ operator that hashes its elements or keys (`Distinct`, `Union`, `Intersect`, `Except`
  and their `By` forms, `GroupBy`, `GroupJoin`, `Join`, `LeftJoin`, `RightJoin`, `ToLookup`,
  `ToDictionary`, `ToHashSet`, `CountBy`, `AggregateBy`, and the frozen and immutable `To`
  operators), query syntax included,
- a hash call: `GetHashCode` on a value whose hash is an identity hash (`base.GetHashCode()` of
  a class over `object` too), `HashCode.Combine` and `HashCode.Add` of such a value,
  `EqualityComparer<T>.Default.GetHashCode`, `ReferenceEqualityComparer.GetHashCode` and every
  `RuntimeHelpers.GetHashCode`.

A key hashes by identity when its default hash reaches `RuntimeHelpers.GetHashCode`: a class
without a hash of its own, `object`, an interface, an array, a delegate, a `Type` or another
reflection object, a record class (its synthesized hash takes the `Type` of its
`EqualityContract`), a type parameter, and a struct, a tuple, a `KeyValuePair`, a `Nullable` or a
record struct that holds one of these in a field. A type parameter constrained to `Enum` hashes
its value. A hand-written `GetHashCode` counts as a hash of its own, and the analyzer checks the
calls it makes where it is written. A hand-written `GetHashCode` whose body only throws (the
carriers of issue 417) is reported like an identity hash, so a table keyed by a carrier fails the
build rather than the run.

A comparer argument decides the hash. `ReferenceEqualityComparer` hashes by identity. The default
comparer, a null comparer and a `StringComparer` leave the key's hash. A comparer of a concrete
type is its own hash, checked where that type is written. A comparer whose static type is an
interface or an abstract class (an `IEqualityComparer<T>` parameter, say) can be any comparer at
run time, so it counts as an identity hash.

Limits, each because no exact rule is possible from the source alone:

- A collection reached only through an interface other than a lookup (`IDictionary<TKey, TValue>`,
  `IReadOnlySet<T>`) is reported where it is created, not where it is used, since a sorted table
  implements the same interfaces and hashes nothing.
- A `GetHashCode` declared in another assembly is read from metadata, which holds no body, so its
  throw is not seen. The carrier test of the game tests covers those types at run time.
- A comparer passed inside a collection expression (`[with(comparer)]`) is not read: the
  collection counts as one with the default comparer.
- Reflection other than `Activator.CreateInstance` (`MakeGenericType`, `Invoke`) is not followed.

A generic type or method that hashes a key of its type parameter marks the parameter with
`[HashKey]` (`Aow.Rtl.HashKeyAttribute`). The site in the generic code then passes, and the
analyzer checks each type argument given for the parameter where the type or a type derived
from it is created, where the method is called and where an indexer of the type is read. A parameter without the attribute is reported at the hashed site.

The allow list is `IdentityHashAllowList.csv` beside the analyzer project, passed to every
product project as an additional file. Its header is `member,key,reason`. Each line names one
kept site: the documentation id of the member that holds it (as AOW0002 finds it), the key type
as the diagnostic message writes it, and the reason the site stays. The list holds one site
today, the diagnostic hash sampler of the token recorder, which runs only when a run asks for it
and never in a run that mints a baseline. One line allows every site of that key in that member. The
diagnostic message carries the start of the line to add. An entry that matches no site of the
compilation that declares its member is reported at its line as stale, and a line without the
three fields as malformed.

The tests of `src` are opted out in .editorconfig: they run on threads of their own, never on
the game thread of a run.

## AOW0005: SDL starts in test code

A test project refuses a listed SDL video or audio start on the SDL3 binding outside
`SdlWindowTestHost` (issue 572). The starts are `SDL_Init`, `SDL_InitSubSystem`, `SDL_VideoInit`,
`SDL_AudioInit`, `SDL_CreateWindow`, `SDL_CreateWindowWithProperties`, `SDL_CreatePopupWindow`,
`SDL_CreateWindowAndRenderer`, `SDL_CreateRenderer`, `SDL_CreateRendererWithProperties`,
`SDL_CreateGPURenderer`, `SDL_ShowMessageBox`, `SDL_ShowSimpleMessageBox`, `SDL_OpenAudioDevice`,
`SDL_OpenAudioDeviceStream`, `SDL_LoadObject`, `SDL_LoadFunction` and `SDL_UnloadObject` on
SDL.SDL3 in the assembly SDL3-CS. Those calls stay only in the type `Aow.Game.Tests.SdlWindowTestHost`
in the assembly `Aow.Game.Tests`. A window-test attribute does not allow a call.

In test code outside SdlWindowTestHost, every authored DllImport and every authored LibraryImport on any declaration (methods, local functions, operators, conversion operators, and any other member) is refused unless its library and its entry point are in the allow set. The entry point is the EntryPoint argument, or else the declared method symbol name. A DllImport whose ExactSpelling is not true also matches the A and W forms of an allow-set entry. A LibraryImport matches the exact entry point. The allow set is GetCurrentThreadId and SetErrorMode on kernel32.dll, gettid and getpid and pthread_main_np on libc, GetSystemMetrics on user32.dll, and CGGetOnlineDisplayList on /System/Library/Frameworks/CoreGraphics.framework/CoreGraphics. An entry that differs in any way, including a leading underscore, an ordinal, or another library spelling, is outside the set and is refused. That underscore refusal closes the macOS binder spelling with no Mac run. A library whose text contains SDL is refused in every test, including inside SdlWindowTestHost. A ComImport attribute in System.Runtime.InteropServices on any type declaration is refused outside SdlWindowTestHost. A call to any NativeLibrary member, a call or a method reference to Marshal.GetDelegateForFunctionPointer or Marshal.GetFunctionPointerForDelegate, an invocation of an unmanaged function pointer, and an override or a call of AssemblyLoadContext.LoadUnmanagedDll or a call of LoadUnmanagedDllFromPath, are refused outside SdlWindowTestHost. Those three framework names match every carrier of that metadata name in the compilation and its reference set, so an ambiguous metadata name refuses a call on any carrier. The accepted limits are code a source generator emits, an authored file under a generated name (.g.cs, .generated.cs, .designer.cs, or an auto-generated header), an UnsafeAccessor onto a binding entry, reflection, dynamic code (Reflection.Emit, compiled expressions, a dynamically loaded assembly), and a native file renamed so that its name lacks SDL (or planted under an allow-set library name).

A managed function pointer is allowed. A library or entry name that is not a compile-time constant is not a separate limit. Every attribute argument is a compile-time constant. Test code has the SDL3 binding and needs no SDL P/Invoke of its own. A call on the binding that is not a listed start stays. The diagnostic states the host for a listed SDL name and the native import refusal. Its severity is error. The analyzer reads `IsTestProject` and reports nothing in product code.

## AOW0006: counts that stay raised

The game holds events back with counts: a method raises a count, does its steps and lowers the count.
A step that throws in between leaves the count raised, and the events of that kind never come again
(issue 623). A method that raises a count and lowers the same count after it lowers it in a `finally`
block, or holds it in a `using` scope. `HeldLock` (`src/Game/HeldLock.cs`) is the holder. It gives the
count back once, and it does not hide the exception that ended the scope.

The rule follows the control flow from each raise to its own lower. It reports the raise when a call on
the way has no `finally` block around it that lowers the count. So the `try` starts right after the raise,
and a step between the two is reported. The raise of another count is no such step, so two counts can go
up in front of one `try`. A way that leaves the method before the lower is no pair.

A raise and its lower are one of these:

- A field or a property that goes up by one and down by one (`+= 1`, `++`, `x = (byte)(x + 1)`). Its name
  contains `Lock` or ends in `Count`, `Counter` or `Depth`, which tells it from a position in a text.
- Two methods without parameters of one type whose names are a pair: `Lock` and `Unlock`, `Begin` and
  `End`, `Disable` and `Enable`, at the start or at the end of the name.
- A call that gives a holder, and the `Dispose` of the local that keeps it. A holder is a `HeldLock`, or the
  `IDisposable` that a raise of the second kind returns.

The rule also reports a holder that nothing keeps: a call whose result is dropped or discarded, and a local
that is never disposed, returned, stored or passed on. A count that stays raised on purpose says so with
`BeginUpdate().KeepRaised()`.

A raise and a lower in two branches of one `if` or two cases of one `switch` are no pair. The rule
compares the members and not the objects, so two objects of one class count as one. A lower in a `catch`
block does not pass, because a `return` or a step after the `try` leaves the count raised. A lambda and a
local function are bodies of their own.

These stay outside the rule: a flag, a value that a method takes away and puts back, a count that one method
raises and another one lowers, a lock with arguments, such as the lock of a surface, a holder that the method
passes on, and a throw that no call makes, such as a read of a property or a cast. The lambda of a field
initializer is not read either.

A site that hands its count to a later step carries a `SuppressMessage` attribute with the reason, on the
method or in `src/Game/HeldCountSuppressions.cs`. The tests of `src` are opted out in .editorconfig.
