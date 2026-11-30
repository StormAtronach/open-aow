# Testing specification

State: draft, 2026-10-24. The verification ladder is in `../process.md` section 6. This document
specifies the rungs that need tooling: the probes, the round trip, the headless oracle and the
frame comparison, and how they fit together in one command. The tooling under `tools/` and
`tests/` lives in the private repository (`../design.md` section 8). The xUnit projects under
`src/` live with the product. Section 6, the strings checks of milestone 9.5, was added on
2026-11-05 (brief 9.5-2). Section 3.2 gained the comparison through the converter of milestone
9.7 on 2026-11-06 (brief 9.7-4). Section 7, the layout check of issue #192, was added on
2026-11-12.

## 1. Layers

| layer | proves | tool | where specified |
|---|---|---|---|
| unit tests | one C# member behaves as documented | xUnit in `src/*.Tests` | `rtl-shim.md` section 8 |
| probes | the hand-written graphics probes match the Delphi recordings | `tools/forms/verify_probes.py` | this document section 2 |
| round trip | the persistence path is byte exact | `tests/roundtrip/` | `persistence.md` section 4 |
| headless oracle | the rules play the same game as the Delphi build | `tools/oracle/` | section 3 |
| frame comparison | the renderer draws the same pixels | `tools/oracle/frames.py` | section 4 |
| strings checks | text stays one code page 1252 char per byte, no game string is null, and no swallowed error goes unseen | `StringsRewrite --check`, the strict switch, the exception census, the sort dump | section 6 |
| layout check | only transient I/O types carry a fixed or explicit layout, and every overlay that reads a value as another type is listed | `LayoutRuleTests`, `LayoutCensus --check` | section 7 |
| play | a person plays a scenario | none | `../process.md` |

`python tools/check.py` runs all 12 layers of the gate (`check_support.LAYERS` in the private
repository), the probes first, the others concurrently and pacing last, prints PASS or FAIL for
each and fails unless every layer passes.
It is the command the implementer runs before reporting, and the command the design session runs
before committing.

## 2. Probes

A probe is a Delphi 3 console program under `tests/probes/<name>.pas` that prints lines, one fact
per line, and nothing that varies between runs (no addresses, no times). The runner:

1. Compiles the probe with `C:\Tools\Delphi3\BIN\DCC32.EXE -CC -Q -E<tmp> <probe>` and runs the
   executable. The output is the expected text, stored in `tests/probes/expected/<name>.txt` and
   committed, with the probe source. A probe is recompiled only when its source changes, by a
   hash recorded next to the expected text.
2. The gate does not translate these programs. Its probes layer runs the hand-written programs
   `blitters.cs`, `libraries.cs` and `blendtables.cs` and compares their output with the recordings.
   Library facts are unit tests in `src/Rtl.Tests` that read copies of the recordings in
   `src/Rtl.Tests/Probes`. The `asm-stubs` recording is product code. `AsmStubsProbeTests` in
   `src/Game.Tests` calls those routines and compares all 28222 fact lines with the copy in
   `src/Game.Tests/Probes/asm-stubs.txt`.
3. `run.py --transpiled` compared a frozen-transpiler build with a recording. That path is
   outside the gate and unmaintained: the RTL no longer carries `Box`, `FromBox`, `Unbox(IntOrRef)`,
   `BytePointer` or `ReferenceFromId`, so probes whose emitted C# calls them no longer build. A difference the specification accepts is listed in `tests/probes/accepted/<name>.txt`, one
   label or label pattern per line with the section that accepts it, and the runner then prints
   `match (N accepted)`. Two exist: the raw byte of a non-canonical Boolean (`integers`,
   `transpiler.md` section 7 trap 9) and the order of the `AnsiCompareText` pairs that
   `rtl-shim.md` section 3.2 accepts, read from the shim's pinned list so that both checks use one
   set (sign only, equality still compared on every pair). Any other difference fails.

The probe set and what each one covers:

| probe | covers |
|---|---|
| `integers` | wrap on `+ - *`, `div` and `mod` with negative operands, `shl`, `shr` on negative values, `Byte`/`Word` promotion, `Ord(True)`, `Boolean(n)` |
| `floats` | `Round` at halves, `Trunc`, `Int`, `Frac`, `/` on integers |
| `random` | 1,000 values of `Random(n)` for several `n` and of `Random` after `RandSeed := 123456789`, and `RandSeed` after each |
| `strings` | `Copy`, `Delete`, `Insert`, `Pos` at the edges, comparison operators on prefixes and bytes above 127, `S[i] := c` aliasing, `UpperCase`, `CompareText`, `Trim`, `StrToInt` on accepted and rejected inputs, `IntToStr`, `IntToHex`, `StringCollection.Text` (Delphi `TStrings`) round trips, `AnsiCompareText` equality over all byte pairs (65,536 lines) |
| `format` | `%s`, `%d`, `%x`, width, precision, `-`, `*`, index, `%%`, errors |
| `sets` | construction, `in`, union, difference, intersection, subset, `Byte(S)` masks, `Include`, `Exclude` |
| `enums` | `Ord`, casts, `Succ`, `Pred`, `Inc`, `Low`, `High`, `for` over a range, `SizeOf` |
| `records-layout` | `SizeOf` and field offsets of 40 records: packed and unpacked, every field size, nested records, arrays, variant parts |
| `arrays` | static arrays with non-zero low bounds, two dimensions, open array parameters, `High`, `Low`, `Length`, array constants |
| `pointers` | `^T` dereference, `@` on variables, fields and elements, `Inc` and `Dec` on typed pointers and `PChar`, `PChar` indexing, `GetMem` and `FreeMem`, `Move` and `FillChar`, `nil` and `Assigned`, `SizeOf(Pointer)`, a record viewed through a pointer to another type, all printed as address differences and contents, never addresses |
| `with` | nested `with`, `with` on a record field, on an array element and on a function result, name shadowing |
| `case` | ranges, lists, `else`, `Char` and enumeration selectors |
| `loops` | bounds evaluated once, `downto`, a `Byte` variable to 255, `repeat`, `Break`, `Continue`, `Exit` from nested loops |
| `exceptions` | `finally` order, nested handlers, `on E:` selection, re-raise, exception in a constructor, `except` catching an access violation and a division by zero |
| `classes` | virtual constructors through class references, class methods from instances, `inherited` chains, `inherited;` with no parent method, destructors through `Free`, `is`, `as`, `ClassName`, `ClassType`, `InheritsFrom`, method pointer equality, `Assigned` |
| `properties` | indexed, default array, `index` specifier, read-only, event properties |
| `evalorder` | a tracing function in argument positions (1 to 5 arguments), as operands of `+`, `*`, `and`, `or`, as array indices, on both sides of `:=`, in `with`, in `for` bounds, in `case` selectors |
| `lists` | `DelphiList.Sort` (Delphi `TList`) on arrays with many equal keys, `Grow`, `Insert`, `Delete`, `IndexOf`, `StringList` (Delphi `TStringList`) sorted insertion with each `Duplicates` value, `Find`, `IndexOf` on sorted and unsorted lists |
| `streams` | `TMemoryStream` writes past the end, `Position` and `Size` after each operation, `CopyFrom`, `Seek` with each origin |
| `typed-constants` | mutation of typed constants, record and array constants |
| `init-order` | a program with three units whose `initialization` sections print, in two `uses` orders |
| `files` | `FindFirst` order over a prepared directory, attribute filtering, `ExtractFileName` and the other path functions |
| `asm-stubs` | engine and GFXE fills, `BitList` (Delphi `TBitList`) get, put, load and save, explored flags, ability bits, razed state, hex coordinates and the hex walk |

The `records-layout` probe is special: its expected output is also the test data of the
transpiler's layout model (the layout tests in `tools/transpile/Transpiler.Tests/`), and the
transpiler must pass it before it emits any explicit layout.

## 3. Headless oracle

The headless host has a map viewport, because the engine reads it while saving (`persistence.md`
section 4, M1b). It is display state, as in the original: 0x0 until the game first shows the map
view, then the configured size, 1600x940 by default, the size of the oracle runs' playtest window.
The two states explain the stored view center of all 417 oracle autosaves (the day-01 save is
written during initialization, before the map view has a size).

Run settings of the native harness and the host (2026-10-26). Native runs play with the game's
sound and music volume at 0 and the enable flags unchanged, so that no sound code path changes.
Both sides take `--movement-speed normal|fast|turbo` (`General\Movement Speed`, read by
`GameSettings.GetMovementSpeed` (Delphi `TAoWRegistry`)). Comparisons with the reference runs use normal, as those runs
did. Turbo is safe for new traces: a native and a port run at turbo equal each other for 20 turns,
and the port at turbo equals the normal-speed reference on all days, so the speed changes the
animation steps and nothing that is saved. The host's frame rate (`FFPS`, which shortens moves
below 25) is fixed at 30, while the native readings ranged 0 to 37, and turbo moves take two
steps whatever the frame rate.

### 3.1 What the recovery already does

`tools/playtest.py` in the `aow` repository runs the original and the rebuilt game under a debugger
on a hidden desktop. It prepares a scenario as a save with every player set to computer and the
map's two seed properties (`AoWHSMap` (Delphi `TAoWHSMap`) ids `$1C DefendersSeed` and `$24 InitialRandomSeed`) set to
the seed, forces `System.RandSeed` to the seed through a breakpoint that returns from
`System.Randomize` without running it, starts `AoW.exe <save>` with the registry's root and startup
directory pointed at a copy of the game, lets the game play, and collects one save per day. The
game's own `AutoSave` runs only for human players (`PlayerC.PAS:643-644`), so the harness breaks on
`TurnPlayerControl.NewDay` (Delphi `TTurnPlayerControl`), steps out of it and calls `AutoSave` itself. Day 01 is the initialized
state and day 21 follows twenty completed turns. `compare_runs` inflates each pair of saves,
normalizes them (it ignores `AoWHSMap.TurnTimeElapsed`, id `$37`, and `TurnTimeBeep`, id `$3A`,
the two fields fed by the turn timer's `timeGetTime` reads), compares the bytes, dumps both with
`asg_dump.py` and writes the first difference as a unified diff and as a list of changed fields.
The rebuilt game equals the original on all seven scenarios for 20 turns, and on Mountain Clash
for 50.

The reference data is kept under `D:\Build\oracle\` (33 MB, copied from the worker build
directories on 2026-10-25, nothing rerun), with a `README.md` that documents every run and the
command that made it:

| path | content |
|---|---|
| `inputs\<scenario>.asg` | the seven prepared seeded saves: seed 123456789, play mode turn based, all players CPU. `small`, `large`, `underground` and `large_igor` are what `playtest.py prepare` makes with CPU type 1; `heroes`, `magic` and `water` were made with `seed-map --cpu 3`, and today's `prepare` does not reproduce them |
| `original\<scenario>\<label>\`, `rebuilt\<scenario>\<label>\` | one directory per run: `run.json` (input and module hashes, flags, saves), `day-NN.asg`, `cdb.log`, the two cdb scripts, `modules.json` |
| `cdb\<variant>\<label>\` | `startup.cdb` and `run-commands.cdb` of each run |
| `comparisons\compare-<left>-<right>\comparison.json` | 16 results of `playtest.py compare`, all equal |

| scenario | map | size, levels | CPU players | turns |
|---|---|---|---|---:|
| `small` | Mountain Clash | 48 by 48, 1 | 2 | 50 |
| `large` | After the Fall | 127 by 127, 2 | 12 | 20 |
| `underground` | Mine All Mine | 48 by 48, 3 | 3 | 20 |
| `large_igor` | Igor's Folly | 96 by 96, 2 | 2 | 20 |
| `heroes` | Love thy Neighbor | 96 by 96, 2 | 4 | 20 |
| `magic` | Rocky Hollow | 96 by 96, 2 | 5 | 20 |
| `water` | Blood Isles | 64 by 64, 1 | 4 | 20 |

The original's runs are the port's reference, not the rebuilt ones. Gaps the README records: no
rebuilt run for plain `magic`, the plain `heroes` rebuilt run predates the transporter fix, no
20-turn `small` run in the final build, and no run reached the end of a game. Two run families
used debugger-forced variants: `--tactical --tactical-battles 3 --exercise-items` on `heroes`, and
`--global-spell 46` on `magic`. The port's harness reproduces `--tactical` (section 3.3); the
other three flags are read from `playtest.py` when the harness is written, and until then those
runs are compared only from day 01 to the first day a flag acts.

### 3.2 What the port adds

The port is driven by calls, not by a debugger. `tools/oracle/run.py` does, for one scenario:

1. Take the prepared seeded save `D:\Build\oracle\inputs\<scenario>.asg`, or prepare one the same
   way (`seed_map` is copied into `tools/oracle/asg.py` with the table reader it needs, so the
   port's tools do not import from the `aow` repository at run time; the copy keeps the `--cpu 3`
   variant that made `heroes`, `magic` and `water`).
2. Take the reference: the original's saves for that scenario under
   `D:\Build\oracle\original\<scenario>\<label>\day-NN.asg`. The port reruns neither the original
   nor the Delphi build. The reference saves are inputs.
3. Run the port headless: `dotnet run --project src/Headless -- --load <save> --seed 123456789
   --turns 20 --out <dir>`. The headless host implements `IRtlHost` with a null display, a null
   sound system, a scripted dialog service that answers every dialog with its default button and
   logs it, and a fixed clock. Diagnostic output goes to the console and `openaow.log` in the run
   directory. Console lines use `<UTC timestamp> <level>: <category>[<event id>] <message>`.
   Exception details follow on the next lines. Console and file timestamps are both UTC. Debug
   entries stay in the file unless another logger raises the console floor. The first-chance
   handler retains its TODO, runtime-error and exception collections and forwards each new detail
   to the file at Debug. It drives the game the way the original's frame loop does, with the
   display left out. The original's path, verified by the recovery in the source on 2026-10-25:
   - `AoW.exe` reads only `ParamStr(1)`. A `.asg` or `.acg` path shows the title scene and is
     loaded on the first frame (`AoWUnit.pas:403-417`) from `TMainForm.DisplayUpdateFrame` through
     `OpenSelectedGame`, `FileDialogWindow.LoadSelectedGame` (Delphi `TFileDlgWindow`), `LoadGame`, `StartGame` and
     `AoWHSMap.Activate`. The frame loop is synchronous: the main form sets `UpdateFrameMode =
     umSynchrone` and `FrameRate` 30, so `CustomDisplay.StartUpdateFrameLoop` (Delphi `TCustomDisplay`) calls `UpdateFrame`
     and `Application.ProcessMessages` in the main thread. No thread or timer is involved. The
     port has no `UpdateFrameThread` (Delphi `TUpdateFrameThread`), which served only the editor's
     asynchronous mode.
   - `AoWHSMap.Activate` with `Day = 0` runs `StartNewMap`, `TurnPlayerControl.StartNewMap`,
     `NewDay` (day 1, which calls `Randomize` and stores `RandSeed` in `InitialRandomSeed` for
     local games), `NewTurn` of the first player and `FAIExecuter.ActivatePlayer` for a CPU player.
   - Every frame, `AoWHSMap.NewFrame` calls `FPlayerControl.NewFrame`,
     `FPlayerCommunicator.Process`, `FAIExecuter.Process` and `FTokenManager.Process`, in that
     order. `AIExecutor.Process` (Delphi `TAIExecuter`) runs `AIPlayerControl.Process` (Delphi `TAIPlayerControl`) until the counter budget is used,
     and `EndTurnAIPlayerAction.Process` (Delphi `TEndTurnAIPA`) queues a `EndTurnTokenEvent` (Delphi `TEndTurnTE`). `TokenManager.Process` (Delphi `TTokenManager`) executes it:
     `TurnPlayerControl.EndTurn`, and after the last player `NewDay`, then `NewTurn` of the next
     player and `ActivatePlayer`.
   The harness loads the save through the game's load path, sets `RandSeed` to the seed and makes
   `Randomize` a no-op (the same two interventions as the debugger), calls `Activate`, then calls
   `AoWHSMap.NewFrame` in a loop. It hooks `TurnPlayerControl.NewDay`: when the day changes it
   calls `AutoSave` into `<out>/day-<n>.asg`, and it repeats until the requested turns or until
   `AoWHSMap.TriggerGameTerminatedEvent` fires. Dialog and display calls reached from this path
   go to the null services.
4. Compare with `tools/oracle/compare.py`, the port's own comparator, started as a copy of
   `compare_runs` and `normalized_save`. It never compares compressed bytes. Its normalizations,
   each listed in its output when applied:
   - It inflates both payloads (`persistence.md` 1.1) and compares the five header bytes and the
     inflated bytes.
   - It masks the fields the user accepts as floating point divergence once such fields are known.
   - It takes a list of properties whose children are written in hash table order and compares
     those children as sets. The list is empty in the first stage, where the hash table code is
     transpiled (`../design.md` section 5 says how it grows in the second).
   - In model mode, which the second stage adds (`../milestones.md` 9.1), it reads both files
     into the property tree and compares trees. The reader is the independent Python
     `ModelReader` of `tools/oracle/asg.py`, built on the recovery's class schema and never on the
     product's `src/Formats` code, so the comparison does not inherit a mistake of the converter.

The result is one JSON per scenario with the first differing day, the changed fields and the diff,
in the format `compare_runs` writes, so that the same reading habits apply.

Since milestone 9.7 the port writes its own JSON documents (`own-formats.md`), and the
comparison keeps the two sides apart (`own-formats.md` 5.1):

- Native references stay untouched. The original's saves, the scenarios' expected states and
  the shipped scenario maps go straight to the Python readers, which refuse an own document, and
  are never imported and exported again.
- Only the actual side is converted, once per run directory: `tools/oracle/artifacts.py` runs
  one strict `aowconv to-original --dir` batch over the run's own documents into
  `<run>.export/original`, with a manifest of source and output hashes, kinds, profiles and zero
  losses that later readers reuse only while every hash and the converter's own hashes match.
  Every reader of a day, `raw_equal` and the frame-state readers included, reads the resolved
  file. A loss or a refusal fails the layer. `--require-own` makes a native actual state a failure
  too, and the gate passes it in the oracle, frames, language-frames and scenarios layers.
- Two measures stay separate. The persistence layer checks the corpus exactly: `aowconv check`
  requires unmasked G1 for every in-scope original (the five CFS bytes and the inflated payload,
  or the whole file) and G2 for every imported document, with no mask. The behavior comparison
  above keeps its normalization of the root `AoWHSMap` ids `$37` and `$3A`, the turn timer
  fields, and lists it in its output. No mask hides converter loss or port state.
- Own resumptions, with their own count: `tools/oracle/own_resumption.py` converts each of the
  seven prepared inputs with `aowconv to-own`, loads the own document through the Headless host,
  plays three turns and compares the four day saves with the native run's in byte and model
  modes. At the gate of 2026-11-06 that is 7 own inputs loaded and 28 of 28 saves equal, beside
  the 177 saves of the oracle runs. A mid-run reload of a port-written save has no native
  evidence yet (`own-formats.md` 9.6).
- The persistence layer prints the census lines of `tools/formats/schema_check.py` (`Schema:`,
  `Pins:`, `Oracle readers:`, `Product sources:` and `schema_check: PASS`) and the output of
  `aowconv check --expect data/rewrite/9.7-1/check-expect.9.7-3.json` (`Corpus:`, `Fixtures:`,
  `Own:`, `Layout:`, `Validation:`, the per-profile lines, `G3:` and `Expect:`).
  `tools/check.py` requires `schema_check: PASS`, 0 unknown properties, every fixture result
  matched, 0 strict export losses, 0 refusals by the unit validators, every pinned census file
  present and the matched expectation. `own-formats.md` section 9 quotes the lines.

Token recordings (issue 343, step 1 and step 2). With `--record-tokens` the host attaches a
`TokenRecorder` (`src/Game/Recording`) to the map's token executor and writes two files of minimal
JSON lines into the run directory. `events.jsonl` holds each input event in the order it first
executed: its seat, queue, origin (`ai` for an add inside the AI executor or for the seat whose
turn the tactical battle AI holds, `host` for an add inside a host action, `human` otherwise),
`TokenCounter`, the executor's counter (`addCounter`), round (`addRound`) and day (`addDay`) at
the add, the 0-based add clock (`addIndex`), the round and day at first execution (`round`,
`day`), the stored class and the event's own-format document node, written through the document
backend with the token counter back at -1, the value of an added event. Recordings written before
the `addDay` and `addCounter` fields were added fail to parse and do not replay. A marker line in
the same order names each host action, a directed input of the headless host or the PBEM turn's
order and end of turn, with whether it changes state outside the token stream (`outsideStream`),
its starting add clock (`addsAtStart`) and the count of its adds. Marker slots are reserved at
scope start so nested host actions keep their outer marker ahead of their inner marker. `trace.jsonl` holds each executed
event when it completes: its counters, seat, class, whether it was an input, the result, the
attempts, the result of the validation it acted on, `RandSeed`, `DefendersSeed` and the events its
execution added. An event added while `TokenExecutor.Executing` is true is derived from the
executing event. Every other add is an input. `--record-sites` adds the adding code to each line,
the evidence for that split. A sites run walks the stack on the game thread, so it is diagnostic
only and never mints a baseline. `--record-hash-samples` (issue 417) samples
`RuntimeHelpers.GetHashCode(new object())` on the game thread at each executed event and writes
`hashSample` into `trace.jsonl`, proving equal game-thread identity-hash consumption between
recording and replay. It is diagnostic only and never mints a baseline. A fault of the recorder
stops the recording and leaves the game state alone, and `run.json` names it. Trace formatting and
trace writes run inside the isolated call per event, so no recorder or trace-writer fault throws on
the game thread or shifts its identity hashes. The recorder reads and changes nothing the game
saves: the oracle runner records every scenario, and the saves stay equal to the native ones. The
recorder adds no identity hash to the game thread, which the game reads as addresses for animation
phases (`FrameFixtureInputs`): an animation phase moves a move sound, and the sound draws from the
global `RandSeed` that the AI also draws from. So it searches lists by reference, its reflection,
tree writing and trace writing run on a thread of their own, and the document backend maps the
captured trees after the game, when `events.jsonl` is written. That thread can still fill a cache
the game thread later reads. The saves of the fourteen oracle scenarios and the random traces
(`--trace-random`) of the thirteen that take it, at the gate's turn counts, are byte-equal with the
recorder on and off, and the oracle layer keeps one such pass, small for 10 turns. A scenario that
fails names its first event that differs from the trace of a passing run
(`tools/oracle/trace_diff.py` and `tests/oracle/traces` in the private repository). With
`--replay-tokens <events.jsonl>` (optional `--replay-mode injected|live-ai` and optional
`--replay-step <n>` for a merged PBEM file), the headless host attaches a `TokenInjector`
(`src/Game/Recording`) that schedules `outsideStream` host actions and input events on the single
add clock (`addsAtStart`/`addIndex`), counts adds through `TokenExecutor.TokenEventAdded`, re-runs
outside-stream host actions while skipping their covered adds, materializes and injects every
consecutive due input across queues and seats in one `Step` on its isolated thread at its exact
recorded `addIndex`, `addCounter` and `addDay` (stalling if the add clock, token counter or day
passes the recorded place), and writes the replay's `events.jsonl`, `trace.jsonl` and saves. In
`injected` mode (the default), `HeadlessHooks.SuppressAI` stops `AIExecutor.Process`, simultaneous
AI token locking and `BattleAI` while letting `AIPlayerControl.Activate` run so
`DefenseStrengthMultiplier` stays exact, and every recorded input is injected for human-only
segments. In `live-ai` mode, AI stays on for CPU seats, AI-origin inputs stay in the schedule for
verification (when the live game adds an event at a skipped AI-origin input's `addIndex`, the
injector compares its class, seat and queue with the recorded line and stalls naming both on any
mismatch, while a live AI add at an `addIndex` recorded for a human or host line stalls on the
add-clock gate), and recorded human and host inputs are injected at their recorded places. The
oracle replay layer also compares both `trace.jsonl` and the input lines of `events.jsonl`
(`class`, `seat`, `queue`, `addIndex`, `addCounter`, `addDay`, `addRound`, `day`, `counter`,
`round` and `event`, leaving out `origin`) against the replayed file, so edits to any compared
field on AI, human or host inputs and flips to `ai` on any seat are detected (a `human` to `host`
flip or reverse schedules identically because injected host inputs record as `human`). A fault in any of the four
`TokenExecutor` stream events (`TokenEventAdded`, `TokenEventValidated`, `TokenEventExecuting`,
`TokenEventExecuted`) or the execute callback is logged through `HostLog.FallbackAtCallSite` and
the event still executes and is deleted, so no subscriber stops the game through them. The
invariant checker (`InvariantChecks.BeginTokenEvent` and `EndTokenEvent`) is the one barrier.

### 3.3 Determinism requirements on the port

The headless run must be deterministic by itself before it is compared: two runs of the port with
the same input give identical saves. What the recovery verified about the original (reply of
2026-10-25) and what the port does with it:

- Random numbers. The game logic draws from `AoWHSMap.Random`, which loads `RandSeed` from
  `FDefendersSeed` before every call and stores it back after (`AoWHSMap.PAS:2703-2711`), and
  `ReadWrite` ends with `RandSeed := FDefendersSeed`. Drawing code sets `RandSeed` from frame
  counters and positions (`GlobalEnchantmentSpells.pas:707, 1597`, `Animation.pas:547`, restored at
  571) without reaching the logic, and a clock-seeded `System.Random` exists only in e-mail games
  (`Diplomacy.pas:2547, 2569`). The shim's `Random` is exact (`rtl-shim.md`), and the harness fixes
  the seed as above.
- The clock. There is no `GetTickCount` in the source. `timeGetTime` is read only in
  `GetElapsedMilliSeconds` (`GFXE.pas:12857`), in editor profiling and in the DirectPlay ping. The
  turn timer (`AoWHSMap.PAS:3093-3120`) feeds it into the two ignored fields, and `DisableTurnTimer`
  subtracts the start time even when it is -1, so those fields are garbage by design. `IClock` in
  the harness returns a fixed value, and the comparison still masks `$37` and `$3A`.
- The AI budget is a counter, not wall clock. `AIExecutor.Create` sets `ptmStatic` and
  `FProcessTime` 5000 (`AI.pas:564-565`), nothing else assigns the mode, and `RequestProcessTime`
  and `GetProcessTimeLeft` compare against `FProcessTimeUsed`, which only `UseProcessTime` raises by
  fixed costs. The wall-clock branch (`AI.pas:598, 962`) is dead code and stays so in the port.
- Combat. With no human in a battle, `SetupCombat` falls back to `ctFast` (`MoveT.PAS:2692,
  2710-2711`), so all-CPU runs exercise fast combat only. The recovery's `--tactical` runs forced
  `ArmyCombatMoveTokenEvent._combatType` (Delphi `TArmyCombatMoveTE`) to `ctTactical` when `ExecuteCombat` starts and set
  `TacticalCombat.HostPlayer` (Delphi `TTacticalCombat`) to 0 in `Execute`, because without a human it stays -1
  (`AoWTC.pas:5103-5107`). The harness has the same option (`--tactical`), applied at the same two
  points, so the tactical resolver is covered by the `heroes` tactical runs.
- Object addresses: `IdentityHash.Of` replaces them (`transpiler.md` N7). Fixture captures pin
  animation and water through `address_animation_phase` and `water_variant_phase`. Saves hold no
  paths or addresses: the original gave equal saves from runs in different directories.
- Uninitialized reads. The recovered source marks six (`AoWReg.pas:268, 295`, `Ability.PAS:352`,
  `AoWHSMap.PAS:2379`, `Army.PAS:1443`, `GlobalSpells.pas:269`). None produced a difference between
  two runs of the original. The port reads zero there (C# default initialization), a defined value
  the original did not promise. If the oracle first diverges at one of these, the original's value
  is read with the debugger and the port matches it.
- Directory enumeration: sorted (`rtl-shim.md` 3.5).
- Hash iteration: the engine's hash lists are transpiled code with deterministic order.
- Dialogs: the scripted service answers deterministically.
- Floating point: `double` everywhere, deterministic on one platform. Cross-platform differences
  in `Math.Sin` and `Math.Pow` are possible and accepted.

Functions the oracle cannot vouch for. The recovery's equivalence review of the functions that do
not byte-match leaves six `UNSURE`: `ChatWindow.ChatEditReturn` (Delphi `TChatWindow`) in `AoW.exe`, and in AoWEPACK
`AIGroupTargetSelector.Process` (Delphi `TAIGroupTargetSelector`), `AoWEngine.Create` (Delphi `TAoWEngine`), `DiplomacyAIPlayerAction.ExecuteDiplomacy` (Delphi `TDiplomacyAIPA`),
`ShowMovePaths` and `TransportMoveExecutorControl.CalculateMoves` (Delphi `TTransportMEC`). The seven scenarios ran equal through them, so
they are right on those paths, but a divergence of the port that traces into one of them is settled
against the original binary, not the rebuilt one. Everything else either byte-matches (97 percent
of functions) or was reviewed equivalent, and the 22 functions once marked different carry their
fixes in the current source.

### 3.4 Done measures

- O1: the port's headless run is self-deterministic on Mountain Clash for 20 turns.
- O2: the port equals the Delphi build on Mountain Clash for 20 turns, with the masks listed.
- O3: the same on all seven scenarios, and Mountain Clash for 50 turns.
- O4: the port equals the original on the `heroes` tactical run, with the harness reproducing the
  run's flags.

## 4. Frame comparison

For the graphics layer. `graphics.md` section 9 specifies it: the reference frames come from the
rebuilt game in windowed mode, which renders in `pfRGB555`, captured by a debugger breakpoint on
`WindowsDC.BltSurface` (Delphi `TWindowsDC`) for a list of scripted fixtures (`tests/frames/fixtures.toml`: a save or
scene, a frame number, the registry settings, the mouse position, the fixed `RandSeed`); the port
renders the same fixtures through its controller with a presenter that writes the frame to a file;
`tools/oracle/frames.py` captures and `tools/oracle/compare_frames.py` compares pixel for pixel,
with per-fixture masks and a difference image. Done means zero differing pixels per fixture outside
the masks. The blitter and blend table probes of `graphics.md` run first, so that a frame
difference points at layout or logic rather than at a blitter.

## 5. Fixtures from the oracle compiler

Beyond the probes, some tests need data only the Delphi build can produce: the expected inflated
bytes of a save written by the original after a load (for the map round trip), the reference
frames of section 4, and `initialization-order.json`. These live under `tests/fixtures/` with a
`README.md` that names the tool and the command that produced each file. Nothing under
`tests/fixtures/` is game data: a save of a shipped scenario is derived data and is checked with
the user before it is committed, because the repository ships no game files.

## 6. The strings checks

Milestone 9.5 (`strings.md` sections 2.2, 3.4 and 4) added these checks to the gate, and they stay
after the pass. `python tools/check.py` in the private repository runs them.

| check | what it proves | where |
|---|---|---|
| strings check | no `AnsiString` (the shim type 9.5-1 retired) in the tree, no explicit conversion from `char` to `byte` or to `char` from a non-constant integer or a constant of 128 and above, no `==` or relational operator between a `char` and a `byte`, no sort, search or sorted collection over strings without a comparer, no `Cp1252` call in a `ReadWrite` override, and in `src/Game`, `src/Engine` and the text routines of `src/Rtl` no .NET comparison, case, character class, trim, split, search or encoding call that differs from Delphi (`strings.md` 3.4) | `StringsRewrite --check <product>/src --allow tools/rewrite/strings/allow.txt`, a step of the `product` layer after the build. It prints `Strings check: N findings`, and the layer fails unless N is 0. The allowlist names 31 members by documentation comment id, each group with its reason |
| strict strings | a null game string throws `NullStringException` in every routine that reads the switch, instead of reading as empty (`rtl-shim.md` 1.2) | `check.py` sets `AOW_STRICT_STRINGS=1` for every command it starts. Game, Headless, HostChecks and Localization.Tests read it at entry through `GateSwitches.Enter`. `Rtl.Tests` and `Aow.Game.Tests` turn the switch on in a module initializer |
| exception census | a null or range error swallowed by a broad catch, `Rtl.Wrap` or `AoWE.Format` still moves a number | `ExceptionCensus` in `src/Rtl`. When `AOW_EXCEPTION_CENSUS` names a file, a host counts first-chance exceptions of six kinds, `NullReferenceException`, `IndexOutOfRangeException`, `ERangeError`, `EAccessViolation`, `EConvertError` and `NullStringException`, each under the first kind among its type and its bases, and appends one JSON line per run with the host, its arguments and the counts. Game, Headless, HostChecks, Localization.Tests and RoundTrip.Tests start it. `check.py` points the variable at one file per layer and copies the files to `census/` in the log folder |
| sort dump | the order of the Units comparisons and of a sorted `StringList` over the English and German names of units, items, abilities, spells and texts (`CompareItemNames`, `CompareAbilityNames`, `CompareSpellNames`, `CompareSpellLevels`, `CompareTextControlItems`) | HostChecks `--sort-dump <file>`, one child process per language, in the `product` layer. The gate copies the dump to `sorts.txt` in the log folder, and two dumps compare with a plain file comparison |
| glyph index | for every byte `b` of every installed font, `TextWidth` and the glyph `ShowText` draws for the one-char string of `b` equal glyph `b`, so bytes 128 to 159 reach the font as their letters | `GlyphIndexTests` in `Aow.Game.Tests`, skipped with the path when the installed fonts are absent |
| typed-name round trip | a leader name typed through `InputMapper.Text` with €, „, ä and ß keeps the bytes 0x80, 0x84, 0xE4 and 0xDF through save and load | byte mode: `TypedNameRoundTripTests` in `Aow.Game.Tests`. Model mode: `tools/oracle/typed_name.py` in the private repository, where the Headless host saves a game with that leader name and the oracle's independent model reader finds the bytes |
| dictionary order | the sorted entries of each of the eight dictionaries are in `Cp1252.Compare` order | `tests/localization` in the `localization` layer |
| host paths, static tables | names outside the table are found, opened, cased and told apart (`HostPathTests`), and no static string table element is null after unit initialization (`StaticStringTableTests`) | `Rtl.Tests`, `Aow.Game.Tests` |
| culture guard | text comparisons and number formats follow the invariant culture only | Game and Headless stop at start when `System.Globalization.Invariant` is off (`GateSwitches.CultureError`), and `GateSwitchesTests` asserts the switch in the test process |

Base recordings. Brief 9.5-P5 recorded two gate runs on the base of the pass (`b6a1c3d`) in the
private repository: `data/rewrite/9.5-exceptions-base.json` holds the census of 143 runs, every
count 0, and `data/rewrite/9.5-sorts-base.txt` the sort dump, 2,994 lines. The gate does not compare
with them itself. After the 9.5-1 pass the gate's census holds every count at 0, and its
`sorts.txt` equals the base dump byte for byte (`strings.md` section 8).

## 7. The layout check

Issue #192 holds the layout rule: only a transient type that reads or writes a format (a file
record, a native interop record, a wire message) has a fixed or explicit layout, and it carries
`[StoredLayout]` (`src/Rtl/Delphi/StoredLayoutAttribute.cs`). Game data uses natural layout and is
mapped to such a type at the I/O boundary. Two checks hold it.

| check | what it proves | where |
|---|---|---|
| layout rule test | every struct of the product assemblies with explicit layout, field offsets, a pack or a size carries `[StoredLayout]`, and no class and no unmarked struct holds a `[StoredLayout]` type in a field. Inline arrays are natural layout. Two allowlists name today's offenders, and a listed type that no longer offends fails the test, so the lists only shrink | `LayoutRuleTests` in `Aow.Game.Tests` |
| layout check | the same rule for the layout types, and every overlay call site (`Unsafe.As`, `Unsafe.BitCast`, `MemoryMarshal`, `Bytes.Of`, `BitConverter`, the `Ptr<T>` views) outside a `[StoredLayout]` type is listed in the allowlist with its count per member | `LayoutCensus --check <product> --allow tools/rewrite/layout-census/allow.txt` in the private repository, a step of the `product` layer after the strings check. It prints a `Layout census:` line with the counts and `Layout check: N findings`, and the layer fails unless N is 0 |
