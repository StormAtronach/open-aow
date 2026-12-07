# Rules for this repository

This is the product repository of OpenAoW, a C# port of Age of Wonders (1999). It holds `docs/`
(the design, the process, the milestones and the specifications) and `src/` (the .NET solution).
The port derives its rules from the recovered Delphi 3 source of the `aow` recovery project.
`docs/process.md` describes how work flows.

- Work from the brief you were given. It names the specification, the files to change and the
  done measure. Read `docs/design.md` and the named specification before writing code.
- Do not commit, do not switch branches, do not push, do not change git configuration.
- The game library under `src/Game/` and `src/Engine/` is source and is edited by hand. Every edit
  keeps the build, the tests and the verification checks passing.
- Never modify the recovered Delphi 3 source of the `aow` recovery project.
- Every delete names each file or directory as a literal absolute path, written out in the
  command after you have listed what is there. Never pass a glob, a wildcard or a variable
  expansion to `rm`, `rm -f`, `rm -rf`, `del`, `rmdir`, `Remove-Item` or any other delete, and
  never delete through `find -exec`, `find -delete`, `xargs`, `git clean`, a loop or a script. A command that
  would need one of those is not run. Leave the files and say so in your report.
- Text files are UTF-8 without a byte order mark and end lines with LF (`.gitattributes`). The
  Delphi sources are read as Windows code page 1252 and never written.
- The build is `dotnet build` with warnings as errors (`Directory.Build.props`), the tests are
  `dotnet test`. The brief's done measure is checked by a command, not by reading.
- The user works on this PC while runs go on. Every executable you build and run (tests, tools,
  probes in C#) calls `SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX |
  SEM_NOOPENFILEERRORBOX)` first thing, so a crash ends the process instead of opening a dialog,
  and nothing opens a window on the desktop (use the headless host's null display, or a hidden
  window). Never play sound.
- Native runs of the original game (`AoW.exe`, `AoWEd.exe`) are allowed again (user, 2026-10-26,
  after a pause because they disturbed full-screen applications). They run with sound and music
  volume 0, through the harness's per-run registry setup, and the registry is verified restored.
- Report what was done, what was not done and why, and anything the brief did not anticipate. A
  report that claims completion carries the done measure's command output.
- Prose in documents and comments is plain English: no "should", "may", "could", "would",
  "might", no semicolons, no em-dashes.
- The game and its tests run on Windows, Linux and macOS. Product code builds paths with the
  `Path` APIs and never with a hard-coded separator or drive letter, and it does not rely on
  Windows file system behavior such as case-insensitive names, mandatory file locks or
  directory listing order. A test that checks behavior of one platform says which one in its
  name or summary and checks the matching behavior on the others. A change that touches
  platform code passes the tests on Linux as well as on Windows.

## How new code is written

These rules apply to code written from now on. Existing code moves to them over time through
tooling and reviews, so a change does not rewrite old code to them unless its brief says so. A
tool that generates C# emits code that follows them.

- Use the modern C# features the toolchain supports, up to C# 15.
- Data is immutable by default. Mutable state needs a reason.
- An immutable type is `readonly`: a `record class` or `record struct` as fits, with a primary
  constructor where possible. Members use `required` and `readonly` where they apply.
- A class is sealed until something derives from it. `sealed` is a default, not a design
  decision. New work that needs a hierarchy removes `sealed` from the class that becomes the
  base, and `sealed` is never a reason to avoid the right design. The kind families that stay
  open for mods (`docs/design.md` section 6) keep their leaf classes unsealed.
- A property is an auto-property where possible. Otherwise its backing store is the `field`
  keyword when nothing outside the accessors needs it. A property set only during
  initialization has `init`, not `set`.
- All fields are private. Anything visible outside its type is a property, get-only when
  nothing writes it after construction.
- Names follow the .NET identifier-names guide
  (https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names):
  PascalCase for types, members and constants, camelCase for parameters and locals, `_camelCase`
  for private instance fields, `s_camelCase` for private static fields. Whole words, no
  abbreviations except widely known ones, judged in this project's context (`Aow`, `Hex`,
  `Info`, `Id`, `IO`, `UI`, `AI`, `Tcp`, `Cpu` and the file format names). Two-letter acronyms
  are uppercase, longer ones Pascal-cased.
- Parameters and locals are named for what they hold:
  - `i`, `j`, `k` are fine in a `for` loop when the variable is only an index into a collection.
    `x` and `y` are fine as coordinates. Every other single-letter name needs a clear
    justification.
  - A variable of a primitive type, strings included, says what it does: `distance`,
    `playerName`, `heroesCount`. A quantity is a `count`, not a `number` or a `size`, as in .NET.
    The same word choice applies to members.
  - A variable of a struct or class type takes its type's name, shortened to the suffix that is
    just long enough to tell it from the others in scope: `GameEngine engine`,
    `ArmyHexSprite sprite`. With a `FastBattle` and a `TacticalBattle` in one method they are
    `fastBattle` and `tacticalBattle`. Where the shortest suffix is a C# keyword, take the next
    longer one (`ArenaTokenEvent tokenEvent`).
  - Several variables of the same type take a prefix that says what each is for:
    `attackingUnit` and `defendingUnit`.
- Nullable reference types are on in every project. A new file is nullable-checked. An
  existing file that is not nullable-clean carries a file-level `#nullable disable` as its
  first directive until conversion removes it.
- The decided code style lives in `.editorconfig`. `Directory.Build.props` sets
  `EnforceCodeStyleInBuild`, so a rule at warning fails the build. A rule at suggestion has
  remaining sites and names its fix group in the `.editorconfig` comment next to it.
- Code that works with data uses pattern matching and deconstruction where they make it clearer.
- Numeric literals group their digits with `_`: decimal by thousands (`1_000`, `16_000_000`),
  hex and binary by the unit that fits the context, a byte, a word or a double word (`0xFF_FF_FF`
  for a color, `0xFFFF_0000` for a word mask, `0b0110_1000`). A mask is written in hex when every
  group of four bits is all ones or all zeros, so that only `F` and `0` appear (`0xFF`, `0xFFFF`,
  `0x0F_F0`), and in binary otherwise (`0b0110`). A named constant still names a mask with a meaning.
- Calls use named arguments. A call with one argument needs none. From the second argument on,
  name the arguments, except where a strong positional convention carries the meaning (`x, y`,
  `x, y, z`, `width, height` and the like). A boolean argument is always named unless it is the
  first argument.
