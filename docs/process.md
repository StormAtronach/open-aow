# How OpenAoW is built

This document describes where the specifications live, how changes move from a specification to
verified code, and how code in this repository is formatted and checked. Read `docs/design.md`
first for the design itself.

## 1. Roles

- Design and coordination: owns the architecture, the design document, the specifications in
  `docs/specs/`, and review and merge of changes.
- Implementation: writes code and tests for one task from a specification and reports what changed
  and what checks ran.
- Upstream recovery: the `aow` recovery project maintains the recovered Delphi 3 source that serves
  as the behavioral reference.

The maintainer decides scope, settles open questions and approves irreversible or outward-facing
changes.

## 2. Where the truth lives

- `docs/design.md`: the decisions. When a decision changes, this file changes first.
- `docs/specs/`: one specification per subsystem, with the algorithms, formats and mappings an
  implementer needs, and a done measure. `docs/specs/README.md` lists them and their state.
- `docs/milestones.md`: the order in which the specifications are implemented, what each step
  depends on and which done measure closes it.
- The `aow` recovery project: the recovered Delphi 3 source (`src/delphi3/`), recovery documents
  (`doc/`), data files (`data/`) and tools (`tools/`). OpenAoW reads from it as a reference and
  never writes to it.
- The oracle: the original Age of Wonders 1.36 game and the game rebuilt from the recovered Delphi
  3 source. Behavior questions are answered by running it, not by guessing.

## 3. Repository workflow

This repository (`github.com/int19h/open-aow`, default branch `main`) holds the C# product source,
analyzers, unit tests and specifications. Changes land through pull requests once the build, unit
tests, code format and verification suite pass.

## 4. From specification to code

1. Write or update the specification in `docs/specs/` with inputs, outputs, algorithms, edge cases
   and a done measure.
2. Implement the change and its tests against the specification.
3. Verify the build with zero warnings, run the test suite and check behavior against the oracle
   where the task touches game logic or rendering.
4. Review the diff and merge on `main` when the done measure holds.

## 5. Standing rules

- The game library under `src/Game/` and `src/Engine/` is hand-owned source. Every edit keeps the
  build, the tests and the verification checks passing.
- Never modify the recovered Delphi 3 source of the `aow` recovery project.
- Done measures are verified by running commands, not by reading code alone.
- `AGENTS.md` holds the repository rules and coding conventions.

## 6. Verification ladder

In order of cost. A task uses the cheapest rung that proves its claim.

1. The .NET build compiles with no warnings in the changed projects.
2. Unit tests pass. Recordings of Delphi library behavior ship in `src/Rtl.Tests/Probes` and the
   tests read them there. Graphics probes check blitters, image libraries and blend tables against
   their recorded Delphi outputs.
3. The persistence round trip: a save read and written back is byte-identical in the first stage,
   and equal under the comparator in the second (`docs/design.md` sections 5 and 9).
4. The headless oracle: a seeded computer-only game produces the same saves as the Delphi build,
   turn for turn, with the floating point allowance described in `docs/design.md`.
5. Frame comparison: a scene rendered by the port equals the Delphi build's frame.
6. A person plays it.

## 7. Code format

The C# sources under `src/` follow one format, and the verification suite checks it.

- `.editorconfig` at the repository root sets the whitespace (four spaces, braces on their own
  lines, the spacing around operators and commas), LF line endings, UTF-8 without a byte order
  mark, and the order of using directives (plain directives with the System namespaces first,
  then static directives, then aliases). `dotnet format` applies these.
- The same file sets the decided language rules of issue 256. `Directory.Build.props` sets
  `EnforceCodeStyleInBuild`, so the build enforces every rule at warning and
  `dotnet format --verify-no-changes` checks the same rules. A rule at suggestion has remaining
  sites. The comment next to it in `.editorconfig` names the fix group that fixes the sites and
  raises the rule to warning.
- Nullable reference types are on in every project. A new file is nullable-checked. An existing
  file that is not nullable-clean carries a file-level `#nullable disable` as its first
  directive until conversion removes it.
- Blank lines between members follow one rule: every member of a type, a namespace or a file is
  separated from the next by exactly one blank line. Consecutive single-line members of one kind
  (fields, properties, expression-bodied or bodiless methods, enum members, delegates) keep zero or
  one blank line as written. The blank line goes above the comments and attributes of the member
  below. Everywhere else a run of blank lines collapses to one. Lines inside string literals,
  multi-line comments and inactive preprocessor regions never change.
- The reformat that introduced this format is listed in `.git-blame-ignore-revs`. Run
  `git config blame.ignoreRevsFile .git-blame-ignore-revs` once in a clone to have `git blame`
  skip it.

Before a pull request, format and verify the tree from the repository root:

```bash
dotnet format OpenAow.slnx
dotnet format OpenAow.slnx --verify-no-changes
```
