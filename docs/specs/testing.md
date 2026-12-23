# Testing specification

State: draft, 2026-10-24. The verification ladder is in `../process.md` section 6. This document
specifies the rungs that need tooling: the probes, the round trip, the headless oracle and the
frame comparison, and how they fit together. External verification tools live outside this
repository, while the xUnit projects under `src/` live with the product. Section 6, the strings
checks of milestone 9.5, was added on 2026-11-05. Section 3.2 gained the comparison through the
converter of milestone 9.7 on 2026-11-06. Section 7, the layout check of issue #192, was added on
2026-11-12. Section 8, the installed game root of issue #557, was added on 2026-12-13.

## 1. Layers

| layer | proves | tool | where specified |
|---|---|---|---|
| unit tests | one C# member behaves as documented | xUnit in `src/*.Tests` | `rtl-shim.md` section 8 |
| probes | the hand-written graphics probes match the Delphi recordings | external probe runner | this document section 2 |
| round trip | the persistence path is byte exact | round-trip runner | `persistence.md` section 4 |
| headless oracle | the rules play the same game as the Delphi build | oracle runner | section 3 |
| frame comparison | the renderer draws the same pixels | frame capture and comparator | section 4 |
| strings checks | text stays one code page 1252 char per byte, no game string is null, and no swallowed error goes unseen | strings rule checker, the strict switch, the exception census, the sort dump | section 6 |
| layout check | only transient I/O types carry a fixed or explicit layout, and every overlay that reads a value as another type is listed | `LayoutRuleTests`, external layout census | section 7 |
| play | a person plays a scenario | none | `../process.md` |

The verification suite runs all 12 layers, the probes first, the others concurrently and pacing
last, prints PASS or FAIL for each and fails unless every layer passes.

## 2. Probes

A probe is a Delphi 3 console program that prints lines, one fact
per line, and nothing that varies between runs (no addresses, no times). The runner:

1. Compiles the probe with the Delphi 3 compiler (`DCC32.EXE -CC -Q -E<tmp> <probe>`) and runs the
   executable. The output is the expected text, stored alongside the probe source. A probe is
   recompiled only when its source changes, by a hash recorded next to the expected text.
2. The verification suite does not translate these programs. Its probes layer runs the hand-written
   probe programs for blitters, libraries and blend tables and compares their output with the
   recordings. Library facts are unit tests in `src/Rtl.Tests` that read copies of the recordings in
   `src/Rtl.Tests/Probes`. The `asm-stubs` recording is product code. `AsmStubsProbeTests` in
   `src/Game.Tests` calls those routines and compares all 24750 fact lines with the copy in
   `src/Game.Tests/Probes/asm-stubs.txt`.
3. A legacy transpiled-probe path compared a frozen-transpiler build with a recording. That path is
   outside the suite and unmaintained: the RTL no longer carries `Box`, `FromBox`, `Unbox(IntOrRef)`,
   `BytePointer` or `ReferenceFromId`, so probes whose emitted C# calls them no longer build. A
   difference the specification accepts is listed per probe, one label or label pattern per line
   with the section that accepts it, and the runner then prints `match (N accepted)`. Two exist:
   the raw byte of a non-canonical Boolean (`integers`, `transpiler.md` section 7 trap 9) and the
   order of the `AnsiCompareText` pairs that `rtl-shim.md` section 3.2 accepts, read from the shim's
   pinned list so that both checks use one set (sign only, equality still compared on every pair).
   Any other difference fails.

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
| `asm-stubs` | GFXE fills, `BitList` (Delphi `TBitList`) get, put, load and save, explored flags, ability bits, razed state, hex coordinates and the hex walk |

The `records-layout` probe is special: its expected output is also the test data of the
transpiler's layout model tests, and the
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

The oracle reference archive (33 MB, captured on 2026-10-25, located through `AOW_ORACLE_ROOT`)
holds the seeded inputs and per-day reference saves, with a `README.md` that documents every run
and the command that made it:

| path | content |
|---|---|
| `inputs\<scenario>.asg` | the seven prepared seeded saves: seed 123456789, play mode turn based, all players CPU. `small`, `large`, `underground` and `large_igor` are prepared with CPU type 1. `heroes`, `magic` and `water` were made with `seed-map --cpu 3` |
| `original\<scenario>\<label>\`, `rebuilt\<scenario>\<label>\` | one directory per run: `run.json` (input and module hashes, flags, saves), `day-NN.asg`, `cdb.log`, the two cdb scripts, `modules.json` |
| `cdb\<variant>\<label>\` | `startup.cdb` and `run-commands.cdb` of each run |
| `comparisons\compare-<left>-<right>\comparison.json` | 16 playtest comparison results, all equal |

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
`--global-spell 46` on `magic`. The port's harness reproduces `--tactical` (section 3.3) and the
other three flags as well.

### 3.2 What the port adds

The port is driven by calls, not by a debugger. The oracle runner does, for one scenario:

1. Take the prepared seeded save `inputs/<scenario>.asg` from `AOW_ORACLE_ROOT`, or prepare one the
   same way (keeping the `--cpu 3` variant that made `heroes`, `magic` and `water`).
2. Take the reference: the original's saves for that scenario under
   `original/<scenario>/<label>/day-NN.asg` in `AOW_ORACLE_ROOT`. The port reruns neither the
   original nor the Delphi build. The reference saves are inputs.
3. Run the port headless: `dotnet run --project src/Headless -- --game-root <install> --load <save>
   --seed 123456789 --turns 20 --out <dir>`. The headless host implements `IRtlHost` with a null display, a null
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
4. Compare with the port's own oracle comparator, started from
   `compare_runs` and `normalized_save`. It never compares compressed bytes. Its normalizations,
   each listed in its output when applied:
   - It inflates both payloads (`persistence.md` 1.1) and compares the five header bytes and the
     inflated bytes.
   - It masks the fields the user accepts as floating point divergence once such fields are known.
   - It takes a list of properties whose children are written in hash table order and compares
     those children as sets. The list is empty in the first stage, where the hash table code is
     transpiled (`../design.md` section 5 says how it grows in the second).
   - In model mode, which the second stage adds (`../milestones.md` 9.1), it reads both files
     into the property tree and compares trees. The reader is an independent Python
     model reader built on the recovery's class schema and never on the
     product's `src/Formats` code, so the comparison does not inherit a mistake of the converter.

The result is one JSON per scenario with the first differing day, the changed fields and the diff,
in the format `compare_runs` writes, so that the same reading habits apply.

Since milestone 9.7 the port writes its own JSON documents (`own-formats.md`), and the
comparison keeps the two sides apart (`own-formats.md` 5.1):

- Native references stay untouched. The original's saves, the scenarios' expected states and
  the shipped scenario maps go straight to the Python readers, which refuse an own document, and
  are never imported and exported again.
- Only the actual side is converted, once per run directory: the oracle runner invokes
  one strict `aowconv to-original --dir` batch over the run's own documents into
  `<run>.export/original`, with a manifest of source and output hashes, kinds, profiles and zero
  losses that later readers reuse only while every hash and the converter's own hashes match.
  Every reader of a day, `raw_equal` and the frame-state readers included, reads the resolved
  file. A loss or a refusal fails the layer. `--require-own` makes a native actual state a failure
  too, and the verification suite passes it in the oracle, frames, language-frames and scenarios layers.
- Two measures stay separate. The persistence layer checks the corpus exactly: `aowconv check`
  requires unmasked G1 for every in-scope original (the five CFS bytes and the inflated payload,
  or the whole file) and G2 for every imported document, with no mask. The behavior comparison
  above keeps its normalization of the root `AoWHSMap` ids `$37` and `$3A`, the turn timer
  fields, and lists it in its output. No mask hides converter loss or port state.
- Own resumptions, with their own count: the resumption check converts each of the
  seven prepared inputs with `aowconv to-own`, loads the own document through the Headless host,
  plays three turns and compares the four day saves with the native run's in byte and model
  modes. At the gate of 2026-11-06 that is 7 own inputs loaded and 28 of 28 saves equal, beside
  the 177 saves of the oracle runs. A mid-run reload of a port-written save has no native
  evidence yet (`own-formats.md` 9.6).
- The persistence layer prints the census lines of the schema check (`Schema:`,
  `Pins:`, `Oracle readers:` and `Product sources:`) and the output of
  `aowconv check --expect <expectation.json>` (`Corpus:`, `Fixtures:`,
  `Own:`, `Layout:`, `Validation:`, the per-profile lines, `G3:` and `Expect:`).
  The verification suite requires the schema check to pass, 0 unknown properties, every fixture result
  matched, 0 strict export losses, 0 refusals by the unit validators, every pinned census file
  present and the matched expectation. `own-formats.md` section 9 quotes the lines.

Token recordings (issue 343, steps 1 to 3). With `--record-tokens` the host attaches a
`TokenRecorder` (`src/Game/Recording`) to the map's token executor and writes minimal JSON lines
into the run directory (`events.jsonl`, `trace.jsonl` and `segments.jsonl`). `events.jsonl` holds each input event, captured at add time on the recorder's isolated thread so
an input that never executes (for example, a queued input cleared by `TacticalBattle.Initialize`
or remaining queued at run end) is still written when the recorder closes with `"executed":false`
and `null` execution counters (`counter`, `round`, `day`). On replay, the injector schedules and
re-injects every recorded input (executed or unexecuted) with token counter `-1` at its recorded
add place. Queue clears before execution drop the re-injected input again in replay, while drop
shapes with no matching replay drop (stale prefetch, `ConnectionMode.None` non-prefetch,
inactive simultaneous seat or teardown) execute instead and fail loudly in the `executed` flag and
trace comparison. Executed inputs write their seat, queue, origin (`ai` for an
add inside the AI executor or for the seat whose turn the tactical battle AI holds, `host` for an
add inside a host action, `human` otherwise), `TokenCounter`, the executor's counter (`addCounter`),
round (`addRound`), day (`addDay`) and frame offset since that place last changed (`addFrames`) at
the add, the 0-based add clock (`addIndex`), the round and day at first execution (`round`, `day`),
the stored class and the event's own-format document node, written through the document backend
with the token counter back at -1, the value of an added event. `addFrames` counts completed
`TokenExecutor.Process` frames at the current `(day, tokenCounter, addIndex, round)` place
(synced on `TokenExecutor.ProcessStarting` and advanced on `TokenExecutor.ProcessCompleted`),
replacing the former PBEM readiness check on replay without changing normal-run behavior or adding
fields to `TokenExecutor`. Recordings written before the `addDay`, `addCounter` and `addFrames`
fields were added fail to parse and do not replay. A marker line in the same order names each host
action, a directed input of the headless host or the PBEM turn's order and end of turn, with
whether it changes state outside the token stream (`outsideStream`), its starting add clock
(`addsAtStart`), its `addFrames` offset and the count of its adds. Marker slots are reserved at
scope start so nested host actions keep their outer marker ahead of their inner marker. `trace.jsonl` holds each executed
event when it completes: its counters, seat, class, whether it was an input, the result, the
attempts, the result of the validation it acted on, `RandSeed`, `DefendersSeed` and the events its
execution added. An event added while `TokenExecutor.Executing` is true is derived from the
executing event. Every other add is an input. `segments.jsonl` records the start-boundary metadata
at each save (`file`, `day`, `boundary`, live `randSeed`, save-carried `defendersSeed`,
`tokenCounter`, `round`, `executeCount`, `addIndex`, `hostActionIndex`, `traceLine`,
`tacticalSelections`, `tacticalExecutions`, optional `campaignVictorySeat`, and the boundary
`state` snapshot of unpersisted lists, AI groups, seated player, view rectangle, and seat
controls), buffered in memory
and written on close so it adds no I/O or identity hashes during play. `--record-sites` adds the adding code to each line,
the evidence for that split. A sites run walks the stack on the game thread, so it is diagnostic
only and never mints a baseline. `--record-hash-samples` (issue 417) samples
`RuntimeHelpers.GetHashCode(new object())` on the game thread at each executed event and writes
`hashSample` into `trace.jsonl`, proving equal game-thread identity-hash consumption between
recording and replay. It is diagnostic only and never mints a baseline. A fault of the recorder
stops the recording and leaves the game state alone, and `run.json` names it. Trace formatting and
trace writes run inside the isolated call per event, so no recorder or trace-writer fault throws on
the game thread. The recorder reads and changes nothing the game saves: the oracle runner records
every scenario, and the saves stay equal to the native ones. The game once read identity hashes as
addresses for animation phases, so a recorder hash on the game thread moved a move sound and the
`RandSeed` draw behind it (issue 417). The game now reads the address stand-in instead (section
3.3), and the recorder still searches lists by reference, while its reflection,
tree writing and trace writing run on a thread of their own, and the document backend maps the
captured trees after the game, when `events.jsonl` is written. That thread can still fill a cache
the game thread later reads. The saves of the fourteen oracle scenarios and the random traces
(`--trace-random`) of the thirteen that take it, at the gate's turn counts, are byte-equal with the
recorder on and off, and the oracle layer keeps one such pass, small for 10 turns. A scenario that
fails names its first event that differs from the trace of a passing baseline run. With
`--replay-tokens <events.jsonl>` (optional `--replay-mode injected|live-ai`, optional
`--replay-step <n>` for a merged PBEM file and optional `--resume-segment <segment-start.json>`
for segment replay), the headless host attaches a `TokenInjector`
(`src/Game/Recording`) that schedules `outsideStream` host actions and input events on the single
add clock (`addsAtStart`/`addIndex`), counts adds through `TokenExecutor.TokenEventAdded`, re-runs
outside-stream host actions while skipping their covered adds, materializes and injects every
consecutive due input (executed or unexecuted) across queues and seats in one `Step` on its
isolated thread at its exact recorded `addIndex`, `addCounter`, `addDay` and `addFrames` (stalling
if the add clock, token counter, day or frame offset passes the recorded place), and writes the
replay's `events.jsonl`, `trace.jsonl` and saves. In
`injected` mode (the default), `HeadlessHooks.SuppressAI` stops `AIExecutor.Process`, simultaneous
AI token locking and `BattleAI` while letting `AIPlayerControl.Activate` run so
`DefenseStrengthMultiplier` stays exact, and every recorded input is injected for human-only
segments. In `live-ai` mode, AI stays on for CPU seats, AI-origin inputs stay in the schedule for
verification (when the live game adds an event at a skipped AI-origin input's `addIndex`, the
injector compares its class, seat and queue with the recorded line and stalls naming both on any
mismatch, while a live AI add at an `addIndex` recorded for a human or host line stalls on the
add-clock gate), and recorded human and host inputs are injected at their recorded places.
`token_replay` in `run.json` also records `ai_inputs_kept` and `ai_inputs_seen`, `IsExhausted`
requires every kept AI line to be observed, and `TokenInjector.VerifyComplete` stalls at run end
if any kept AI line remains unseen. The oracle replay layer also compares both `trace.jsonl` and
the input lines of `events.jsonl` (`class`, `seat`, `queue`, `executed`, `addIndex`, `addCounter`,
`addDay`, `addRound`, `addFrames`, `day`, `counter`, `round` and `event`, leaving out `origin`)
against the replayed file, so edits to any compared
field on AI, human or host inputs and flips to `ai` on any seat are detected (a `human` to `host`
flip or reverse schedules identically because injected host inputs record as `human`). Segment
replay (issue 343, step 3) resumes each recorded multi-day save through `--resume-segment`
(restoring live `RandSeed`, executor counters, the add clock, tactical counts and the view pixel
that the save or load path resets while `DefendersSeed` loads from the save, and
resuming mid-`NewDay` saves through `TurnPlayerControl.ResumeAfterNewDay`), resumes PBEM steps from
each step's handoff save with `--replay-step` and no `--resume-segment`, injects each segment's
recorded slice, compares trace, events (in both `injected` and `live-ai` modes) and next-day saves
in byte and model modes, compares every start-state snapshot field on day segments and at the
PBEM `pbem-loaded` point, verifies the restored values `RandSeed`, `DefendersSeed`, token counter,
round, execute count, add index, tactical selections, tactical executions, campaign victory seat
and the restored view pixel, plus seated player and view rectangle, and classifies every differing
trace stretch, event difference, stall and save difference on two-sided mechanism evidence
(`state-not-in-save`, `outside-token-stream` or `replay-defect`) without masking differences. The
host action index is an input, the schedule start recorded in the segment file, and the check does
not compare it as a restored game value. A
fault in any of the `TokenExecutor` stream events (`TokenEventAdded`, `TokenEventValidated`,
`TokenEventExecuting`, `TokenEventExecuted`, `ProcessStarting`, `ProcessCompleted`) or the execute
callback is logged through `HostLog.FallbackAtCallSite` and the event still executes and is
deleted, so no subscriber stops the game through them. The invariant checker
(`InvariantChecks.BeginTokenEvent` and `EndTokenEvent`) is the one barrier.

### 3.3 Determinism requirements on the port

The headless run must be deterministic by itself before it is compared: two runs of the port with
the same input give identical saves. What the recovery verified about the original (reply of
2026-10-25) and what the port does with it:

- Random numbers. The game logic draws from `AoWHSMap.Random`, which loads `RandSeed` from
  `FDefendersSeed` before every call and stores it back after (`AoWHSMap.PAS:2703-2711`), and
  `ReadWrite` ends with `RandSeed := FDefendersSeed`. Drawing code sets `RandSeed` from frame
  counters and positions (`GlobalEnchantmentSpells.pas:707, 1597`, `Animation.pas:547`, restored at
  571), and other drawing code draws from it. The AI draws without a reseed
  (`AIPlayerControl.GetRandomGroupBehavior`), so its draws depend on every draw before them. The
  headless host draws no pixels, but the frame handlers of the effect sprites run on every frame in
  every host and draw from `RandSeed`: `WorldEffectHexSprite.NewFrame` after a Water Mastery, Earth
  Mastery, Crusade, Spell Ward, Hatred or Harmony cast, and in a tactical battle
  `BattleEffectSprite.NewFrame` and the move indicator of `TacticalBattleUnitHexSprite.NewFrame`.
  No save holds a strategic effect sprite, so while one is active a headless run's AI draws depend
  on resumption and on which moves animate. Issue 457 moves these draws, and the drawing draws and
  writes of a windowed host, onto a generator of their own. A clock-seeded `System.Random` exists
  only in e-mail games (`Diplomacy.pas:2547, 2569`). The shim's `Random` is exact (`rtl-shim.md`), and the harness fixes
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
- Object addresses: the address stand-in replaces them (`ObjectAddress`, `transpiler.md` N7,
  issue 417). An engine object draws it the first time the game reads it, from a sequence of the
  reading thread that `GameEngine.Create` restarts, so the stand-in follows the order of the
  game's first reads since the engine was created: drawing, the move sound and `Integer(obj)`
  reads count, and so does any other reader, a debugger evaluation or a diagnostic included. No
  identity hash enters it, so an unrelated hash moves nothing. A save holds no stand-in, so a game
  resumed from a save numbers its objects afresh. Under port rules no game rule reads it: the move
  sound, which reads it, picks its sample from a generator of its own (`deviations.md` section 10),
  so in the headless host the AI's `RandSeed` draws do not depend on which sounds played. The
  effect sprites' frame handlers still draw from `RandSeed` in every host (random numbers above),
  and drawing code in a windowed host draws from it and sets it (issue 457). Under the emulation
  switch the move sound draws from `RandSeed` as the original's did, and the token traces of the
  oracle record those draws. Every compared layer runs with the switch, so the gate covers the port
  rules through one pass of the oracle layer: the small scenario for 5 turns without the switch,
  three runs in one process (the third after a thousand unrelated identity hashes), one in a fresh
  process and one with a narrow viewport, all with equal token traces. The pass fails when a sample
  pick that a watched move selects draws from `RandSeed`, which today is the move sound through
  `SfxSequence.Play`. It runs no drawing code, and small's 5 turns reach no other sound pick, so
  the six picks outside `SfxSequence.Play` are held by
  `SoundRandomTests.EverySoundPickInTheGameTakesTheSoundGenerator` alone, an IL scan of the product
  assemblies for a method that both draws from a game generator and plays a sound. A control keeps
  the pass able to see the move sound: it runs the first and the narrow run again with the switch,
  where the move sound draws from `RandSeed`, and requires their traces to differ. The emulated
  layers show that the switch keeps the original's draws. Fixture captures pin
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
`WindowsDC.BltSurface` (Delphi `TWindowsDC`) for a list of scripted fixtures (a TOML manifest of saves or
scenes, frame numbers, registry settings, mouse positions and fixed `RandSeed`). The port
renders the same fixtures through its controller with a presenter that writes the frame to a file.
The frame comparator compares pixel for pixel,
with per-fixture masks and a difference image. Done means zero differing pixels per fixture outside
the masks. The blitter and blend table probes of `graphics.md` run first, so that a frame
difference points at layout or logic rather than at a blitter.

## 5. Fixtures from the oracle compiler

Beyond the probes, some tests need data only the Delphi build can produce: the expected inflated
bytes of a save written by the original after a load (for the map round trip), the reference
frames of section 4, and `initialization-order.json`. External fixture directories carry a
`README.md` that names the command that produced each file. No shipped game data enters this
repository. That rule is about these oracle compiler fixtures. Played saves of the original
game live in `testdata/saves` and section 8 describes them.

## 6. The strings checks

Milestone 9.5 (`strings.md` sections 2.2, 3.4 and 4) added these checks to the verification suite,
and they stay after the pass.

| check | what it proves | where |
|---|---|---|
| strings check | no `AnsiString` (the shim type 9.5-1 retired) in the tree, no explicit conversion from `char` to `byte` or to `char` from a non-constant integer or a constant of 128 and above, no `==` or relational operator between a `char` and a `byte`, no sort, search or sorted collection over strings without a comparer, no `Cp1252` call in a `ReadWrite` override, and in `src/Game`, `src/Engine` and the text routines of `src/Rtl` no .NET comparison, case, character class, trim, split, search or encoding call that differs from Delphi (`strings.md` 3.4) | semantic strings checker over `src`, a step of the `product` layer after the build. It prints `Strings check: N findings`, and the layer fails unless N is 0. An allowlist names 31 members by documentation comment id, each group with its reason |
| strict strings | a null game string throws `NullStringException` in every routine that reads the switch, instead of reading as empty (`rtl-shim.md` 1.2) | the verification runner sets `AOW_STRICT_STRINGS=1` for every command it starts. Game, Headless and external test hosts read it at entry through `GateSwitches.Enter`. `Rtl.Tests` and `Aow.Game.Tests` turn the switch on in a module initializer |
| exception census | a null or range error swallowed by a broad catch, `Rtl.Wrap` or `AoWE.Format` still moves a number | `ExceptionCensus` in `src/Rtl`. When `AOW_EXCEPTION_CENSUS` names a file, a host counts first-chance exceptions of six kinds, `NullReferenceException`, `IndexOutOfRangeException`, `ERangeError`, `EAccessViolation`, `EConvertError` and `NullStringException`, each under the first kind among its type and its bases, and appends one JSON line per run with the host, its arguments and the counts. Game, Headless and external test hosts start it. The verification runner points the variable at one file per layer and copies the files to `census/` in the log folder |
| sort dump | the order of the Units comparisons and of a sorted `StringList` over the English and German names of units, items, abilities, spells and texts (`CompareItemNames`, `CompareAbilityNames`, `CompareSpellNames`, `CompareSpellLevels`, `CompareTextControlItems`) | external host check `--sort-dump <file>`, one child process per language, in the `product` layer. The suite copies the dump to `sorts.txt` in the log folder, and two dumps compare with a plain file comparison |
| glyph index | for every byte `b` of every installed font, `TextWidth` and the glyph `ShowText` draws for the one-char string of `b` equal glyph `b`, so bytes 128 to 159 reach the font as their letters | `GlyphIndexTests` in `Aow.Game.Tests`, skipped when `AOW_GAME_ROOT` is unset or fonts are absent |
| typed-name round trip | a leader name typed through `InputMapper.Text` with €, „, ä and ß keeps the bytes 0x80, 0x84, 0xE4 and 0xDF through save and load | byte mode: `TypedNameRoundTripTests` in `Aow.Game.Tests`. Model mode: external oracle check where the Headless host saves a game with that leader name and the oracle's independent model reader finds the bytes |
| dictionary order | the sorted entries of each of the eight dictionaries are in `Cp1252.Compare` order | localization test suite in the `localization` layer |
| host paths, static tables | names outside the table are found, opened, cased and told apart (`HostPathTests`), and no static string table element is null after unit initialization (`StaticStringTableTests`) | `Rtl.Tests`, `Aow.Game.Tests` |
| culture guard | text comparisons and number formats follow the invariant culture only | Game and Headless stop at start when `System.Globalization.Invariant` is off (`GateSwitches.CultureError`), and `GateSwitchesTests` asserts the switch in the test process |

Base recordings. Step 9.5-P5 recorded two full verification runs on the base of the pass (`b6a1c3d`):
an exception census of 143 runs with every count 0, and a sort dump of 2,994 lines. After the 9.5-1
pass the census holds every count at 0, and `sorts.txt` equals the base dump byte for byte
(`strings.md` section 8).

## 7. The layout check

Issue #192 holds the layout rule: only a transient type that reads or writes a format (a file
record, a native interop record, a wire message) has a fixed or explicit layout, and it carries
`[StoredLayout]` (`src/Rtl/Delphi/StoredLayoutAttribute.cs`). Game data uses natural layout and is
mapped to such a type at the I/O boundary. Two checks hold it.

| check | what it proves | where |
|---|---|---|
| layout rule test | every struct of the product assemblies with explicit layout, field offsets, a pack or a size carries `[StoredLayout]`, and no class and no unmarked struct holds a `[StoredLayout]` type in a field. Inline arrays are natural layout. Two allowlists name today's offenders, and a listed type that no longer offends fails the test, so the lists only shrink | `LayoutRuleTests` in `Aow.Game.Tests` |
| layout check | the same rule for the layout types, and every overlay call site (`Unsafe.As`, `Unsafe.BitCast`, `MemoryMarshal`, `Bytes.Of`, `BitConverter`, the `Ptr<T>` views) outside a `[StoredLayout]` type is listed in the allowlist with its count per member | external layout census checker, a step of the `product` layer after the strings check. It prints a `Layout census:` line with the counts and `Layout check: N findings`, and the layer fails unless N is 0 |

## 8. The installed game root

Tests that read the installed game take its directory from `AOW_GAME_ROOT`. When the
variable is unset, a test that reads the game root says that it is unset. A test that reads
only a played save does not read the game root.

A gate is one of two kinds. An exact list names the files of one load whose open set is
fixed, and a log of that load shape proves the list. The manifest names the game content
of the GOG v1.36 reference install. Install-time files of the installer stay out of it,
and so do the files of the GOG store package: the launcher, the compatibility copy of
the game executable and the Visual C runtime folder (named as GOG additions in the
recovery project's binary inventory), the `goggame` store metadata files, the GOG
installer's registry script (`regs.cmd`, written for Vista and later `reg.exe`) and the
2010 quick-start PDF (`QuickStart.pdf`). An install made by extracting the GOG installer
passes the gate, and so does an install that lacks the store package. An engine load of
a save, a scenario, a campaign or a tactical map, a child process that runs such a load,
and a main-form start whose settings or frames go past a logged run, all gate on the
manifest. The opens of those loads depend on the data, so one run does not close the
list. A test on the manifest does not also name a shorter file list.

A skip names the missing file or directory. A manifest skip lists every missing shipped
file, or the first ten and the count when more are missing, and it names the root. An
install from another source or version can skip a manifest-gated test, and the skip names
the files that install lacks.

A theory whose rows read different files skips inside the row, and the reason names the
file that row reads. The method names only a file every row reads.

Dictionary tests name the `Dict` files they open, or the `Dict` directory when the case opens
whichever dictionary the host needs. A test that loads a played save names that save under
`testdata/saves`. The play-by-email tests read `testdata/saves/pbem.asg`, a play-by-email start
with two human email seats on day 1 and the other players CPU, written from an original-game save.
`PersistCorpusTests` walks the shipped patterns and the four played saves.
The gate names `Release/Release.hss`, the directory `Scenario/Custom`,
`Release/Unitres.pfs` and each of the four saves. The direct unit-resource
read is `Release/Unitres.pfs`. A missing member of the game-set loop is
skipped inside the walk and is not on the gate.

`CorpusTests` counts a GOG v1.36 install by pattern. `Scenario/Custom/*.hsm` is at least 23,
`Scenario/Campaign/*.csm` at least 41, `Scenario/Campaign/*.cam` at least 2, `Release/*.ahl`
at least 2, `Release/*.hss` at least 1 and `TCMaps/*.hsm` at least 59. A short pattern fails
the test by name. The count runs when the game root directory exists, including when
`Release/Release.hss` is absent.

No installer ships the four played saves `After the Fall.asg`, `After the Fall 1.asg`,
`After the Fall 2.asg` and `autosave.asg`. They live in `testdata/saves` and the tests read
them from there. `testdata/saves/pbem.asg` is a play-by-email start: two human email seats on
day 1, the other players CPU. It was written from an original-game save. The play-by-email
tests read it from there on every platform. Saves and custom maps of the original game are
allowed as test data. The game's graphics, sound and music and the original scenario,
campaign and tutorial map files come only from the installed game.

The spell sweep (`SpellCastSweepTests`) opens `Scenario/Custom/Mountain Clash.hsm` from
the installed game. Before the map activates, the host sets every seat except the
independent player to CPU type 1 and sets the play mode to turn based. The seed is
123456789. Mountain Clash already stores turn based play. Its two playing seats are human
in the file, and the host changes those seats to CPU type 1. Those settings are what the
prepared `small` input stores on this map. The sweep then casts every registered spell
through the player path. A world spell uses the cast and the target click. A combat spell
uses the ranged token a target click queues. The host advances that effect with the
combat map frame and, for an effect that reports done from its draw, with that draw,
until the effect reports done. Each combat spell has its own battle. The host closes
that battle before the next spell, and the next spell opens another. A spell that rolls
is cast again in a fresh battle, at most eight times, until an effect is seen. The host
prepares terrain, razes a city and moves armies inside synchronized play, so a run logs
no invalid random use.
The test skips when the installed game is
absent, and it skips when that scenario is absent. Each skip names its own reason. An
engine load of the
scenario also skips when the shipped manifest is incomplete. The sweep does not read
`AOW_ORACLE_ROOT`.

No installer ships the sixteen published custom maps in `testdata/maps`. The owner added
them to the game folder on 2026-12-16. The tests read them from `testdata/maps`. `census.md` beside
them records what each map uses that the shipped maps do not. A test that loads one names
that map. An engine load of one also gates on the shipped manifest, because the load opens
the installed game. The play test drives every seat with the AI for a fixed number of turns
from a fixed seed, with the invariant checks on. The draw test calls the static and dynamic
scene draws for every tile of every level and fails when a draw throws. A missing image that
does not throw is not detected.
