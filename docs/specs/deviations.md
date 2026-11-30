# Deliberate deviations from the original

The port fixes bugs of the original where the user decides so. Bug-for-bug compatibility is not a
goal in itself (decision of 2026-11-26, issue 396). This file lists each deliberate deviation:
the issue, what differs, and how each test layer that compares the port with the original
handles it. A deviation is one of three kinds of handling in a layer:

- **unaffected**: the layer's inputs never reach the difference, or both sides agree on them.
- **emulated**: the layer's hosts run with the test-only switch `AOW_EMULATE_ORIGINAL_BUGS=1`.
  The hosts read it at entry (`GateSwitches.EmulateOriginalBugs`), and the engine's loads take
  it as the default of their load context (`IEnginePersistableFactory.EmulateOriginalBugs`).
  Only the drivers that compare the port with the original set it, each in the one place that
  starts its host process. The game's own loads, the playtest builds and the crash checks run
  without it. Emulation serves a difference that later game state depends on, where a comparer
  rule on one save cannot hold the following days equal.
- **comparer rule**: the comparison ignores or maps the difference. It serves a difference that
  stays inside the compared output and changes no later state.
- **recaptured**: the reference of a fixture is a new capture of the original in a setup where
  both rules give the same result.

## 1. Bit lists read past their stored bits (issue 396)

**Original.** `TBitList.LoadFromStream` raises a stored count to its capacity, a multiple of 32,
and then reads the bit bytes of the raised count (`Engine.pas` 4743 to 4789). A list whose count
does not fill 32 bits, as a first `Put` on an empty list leaves it, takes up to 3 bytes of the data
that follows it in the stream as bits. That is the data of the next member of the owner, or data
outside the owner. The three stored bit lists are `Sign.TextSeen`, `PlayerStructure.VictoryLocations`
and `Player.AIValidAttackPlayers`. A spurious attack bit changes later AI decisions. A spurious
seen bit changes the sign animation of the seated player.

**Port.** A load takes the stored bits. The count is raised to the capacity as `SetCapacity`
raises it on every growth, and the bits past the stored ones keep the default
(`persistence-tree.md`, `BitList`). The own format stores the count and the bits a list holds
(`own-formats.md`). Under the switch the load takes the bytes the original takes: from the image
on an image load (`BitListNode.ReadPast`), and from the owner's following members for
`Player.AIValidAttackPlayers` on a document load (`PersistSupport.BitListOverRead`).

**Census (2026-11-26).** Short lists are in 3 saves of the installed game (13 attack lists in
`Save/After the Fall.asg`, one sign in each of `Save/After the Fall 1.asg` and `2.asg`), in the
oracle starts `campaign_transfer.acg` (one sign), `pbem.asg` and `pbem_source.asg` (one attack
list each), and in 59 of the 171 own saves of the user's 2026-11-26 playtest snapshot (103 signs
in 54 files, 50 attack lists in 15 files). No `VictoryLocations` has a short count.

| layer | handling |
|---|---|
| product tests | The tests pin the game's load (stored bits only) for all three lists and the emulated load with a factory that sets the switch (`PersistEquivalenceTests`, `ListShapeTests`). The persistence equivalence and corpus tests compare two port paths that share `PersistSupport.BitList`, so they run without the switch and prove the game's load |
| persistence | unaffected: G1, G2, the own round trip and the converter check move the stored count and bits, never a load's raised list |
| oracle | emulated: `tools/oracle/run.py` starts each headless host with the switch, so the scenario runs and the own resumptions (which run through `run.py`) load as the original does. The play-by-email and campaign transfer starts hold short lists, and their later days depend on the attack bits. The campaign victory start stores the sign at count 32 (`prepare_campaign_victory.py`) and the campaign heroes start does the same (`prepare_campaign_heroes.py`), so those two load alike with or without the switch |
| scenarios, frames | emulated: `tools/oracle/verify_frames.py` starts each game host with the switch, because the fixtures compare state with the original's |

## 2. The battle camera follows the seated player's units (issue 346)

**Original.** After the battle AI moves a unit, the camera centres on it when the unit's combat
slot equals the seated player's game player number (`AoWTC.pas` 2073 to 2132). The two numbers are
of different kinds, so the camera follows a unit only when they happen to be equal.

**Port.** The fix compares the combat slot with the seated player's combat slot. View only: no
game state or save changes.

| layer | handling |
|---|---|
| frames | recaptured: the `actions-tactical-auto` fixture is a new native capture of a battle where the seated side's combat slot equals its game player number, so both rules centre the camera on the same units (decision of 2026-11-25). The old fixture differed only in the order edge hexes were first drawn, which picks a decoration variant |
| oracle, scenarios | unaffected: the camera changes no save and no state the comparisons read |

## 3. The item library checks library ids for duplicates (issue 346)

**Original.** `TItemLibrary.AddChild` renumbers an added item when `FindItem(FLibraryID)` finds a
match (`Army.PAS` 4909 to 4913). `FindItem` searches world item ids, so two library items can share
one library id, and an item whose library id equals an unrelated world item id is renumbered for
no reason.

**Port.** `ItemLibrary.AddChild` searches the library's own ids (`FindLibraryId`) and renumbers
only a real duplicate (`ItemLibraryIdTests`).

| layer | handling |
|---|---|
| oracle, scenarios, frames, persistence | unaffected: no compared run adds an item to a library whose library id matches a world item id or another library item (the gate of issue 346 passed with no rule) |

## 4. Unit loads clamp stale hit points and move points (issue 404)

**Original.** `TUnit.ReadWrite` reads `FMovePoints` and `FHitPoints` straight into their fields
without clamping against the unit resource (`Unit.PAS` 2139 to 2140). Every runtime write clamps
both fields (`TUnit.SetMovePoints` at `Unit.PAS:1937` and `TUnit.SetHitPoints` at
`Unit.PAS:1945`). Shipped scenarios saved before patch 1.36 lowered unit stats in `Unitres.pfs`
keep their pre-patch hit points until the unit takes damage or heals, and keep their pre-patch
move points until the first turn refresh calls `SetMovePoints(Moves)`. Those extra hit points
enter `TUnit.GetDefensiveStrength`, which shifts day-1 AI evaluation on affected maps.

**Port.** On a normal load (`!persister.EmulatesOriginalBugs()`), `Unit.PersistFields` clamps
`_hitPoints` to `GetHits()` and `_movePoints` to `Moves` right after `UnitResource` loads. Under
`AOW_EMULATE_ORIGINAL_BUGS=1`, the load keeps the raw stored values so the oracle runs stay
aligned with `AoW.exe`. The `hit-points` and `move-points` invariant rules waive only their upper
bounds while `InvariantWorld.EmulateOriginalBugs` (defaulting to
`GateSwitches.EmulateOriginalBugs`) is true, and keep their lower bounds active everywhere.

**Census (2026-11-27).** Across the 23 shipped custom maps (`Scenario/Custom/*.hsm`), 89 units
across 11 maps store `FHitPoints > Hits` (`After the Fall.HSM` 7, `Blood Isles.hsm` 2,
`Cold Fusion.hsm` 2, `First Conflict.hsm` 4, `Heartwood Forest.HSM` 18, `Icedale.hsm` 38,
`Kin Slayers.hsm` 4, `Mine All Mine.hsm` 6, `Mountain Clash.hsm` 3, `Reign of Chaos.hsm` 3,
`Tutorial.hsm` 2). Three units across 2 maps store `FMovePoints > Moves` (`Cold Fusion.hsm` 2,
`Reign of Chaos.hsm` 1). Among the 14 oracle scenarios, `large` (`After the Fall.HSM`) carries 2
such units and `underground` (`Mine All Mine.hsm`) carries 6.

| layer | handling |
|---|---|
| product tests | `PersistEquivalenceTests` pins both sides of the switch (normal load clamps `HitPoints` and `MovePoints`, emulated load keeps the raw stored values). `InvariantRuleTests` pins the upper-bound waiver and active lower bounds of `HitPointsRule` and `MovePointsRule` |
| persistence | unaffected: G1, G2, the converter check and the own-format round trips move stored fields without running `Unit.PersistFields`, and `PersistCorpusTests` compares two port paths that share `Unit.PersistFields` |
| oracle | emulated: `tools/oracle/run.py` runs each headless host with `AOW_EMULATE_ORIGINAL_BUGS=1`, so `large` and `underground` load the raw values and match `AoW.exe` saves and day-1 AI evaluation, while the invariant checker waives only the upper bounds |
| scenarios, frames | emulated: `tools/oracle/verify_frames.py` runs each game host with `AOW_EMULATE_ORIGINAL_BUGS=1` so state and frame comparisons match the original, and the invariant checker waives only the upper bounds |

## 5. Restored windows refresh cached game-object lists (issue 334)

**Original.** `TGeneral.ShowWindows` (`AoWWinMan.pas` 436 to 451) restores `MagicWin.Dlg.Visible`
and `AoWRealm.RealmWin.Dlg.Visible` directly without refreshing their list boxes. The change
handlers for both windows are visibility-gated: `GlobalMagicChanged` and `MagicPlayerChanged` in
`E3Globals.pas` (lines 194 to 197) skip refresh when `MagicWin.Dlg.Visible` is false, and the
handlers in `aowMapEvents.pas` skip `RealmWin.UpdateOverview` when `RealmWin.Dlg.Visible` is false.
A global enchantment disposed while the magic window is hidden stays as a dangling pointer in the
restored global list. On the seat-change path the original called `ShowWindows` and then rebuilt
the realm overview when visible (`aowMapEvents.pas` 433) and the player enchantment and power
source lists (`aowMapEvents.pas` 435), so the player lists and the realm overview were never stale
after a restore on that path. At battle end the original refreshed the player magic lists but
neither the realm overview nor the global list.

**Port.** `General.ShowWindows` restores the two windows through `MagicWindow.RestoreMagic` and
`RealmWindow.RestoreOverview`. `General.RestoreGameWindows` uses the same two helpers but has no
caller in the product today. `RestoreMagic` refreshes the player enchantment list, the power source
list and the global enchantment list before showing the window when a strategic map is active. The
extra rebuild of the player lists and the realm overview on the seat-change path (`MapEvents.cs:508`)
is harmless because those lists were already rebuilt there. The battle-end path
(`CombatMapEvents.cs:89`) is where the realm half of the fix matters. `RestoreOverview` shows the
window first and then refreshes the selected overview tab, and the other tabs rebuild on a tab
change. In hotseat play the global enchantment list is now rebuilt for the newly seated player.
Before the fix that player saw the previous player's list.

| layer | handling |
|---|---|
| product tests | `GlobalEnchantmentLifetimeTests` pins the refresh on `MagicWindow` (both restore paths) and `RealmWindow` when an object is disposed while hidden |
| oracle, persistence | unaffected: UI list refreshes change no game state and no save |
| scenarios, frames | unaffected: no compared fixture restores a window over a stale list, and live lists match when nothing changed while hidden |

## 6. CombatUnit translate pass visits its troop in place (issue 439)

**Original.** `TCombatUnit.ReadWrite` tests `Stream.StorageMode * [smRead, smCompare] = [smRead]`
(`AoWEPACK/inc/Combat.pas:1386`, binary mask `0x41` at `AoWEPACK.dpl 0x5572527C`).
`TTranslateStorageStream` sets `[smRead, smText, smTranslate]`, so it enters the load branch,
passes the uninitialized local `U: TAbstractUnit` (declared at `Combat.pas:1383`) to
`rwCreateEObject` (which visits whatever the stack holds), calls `SetUnit(U)`, and replaces `FUnit`.

**Port.** `CombatUnit.PersistFields` tests `if (persister.Loading)` (`src/Game/Combat/CombatUnit.cs:54`).
`TranslatePersister` reports `Loading` as `false`, so a translate visit takes the `else` branch
and visits `Troop` in place through `persister.Created` without replacing it. No translate pass in
the port reaches a `Battle` today (only `GamePack`, `Campaign`, and day-0 `StrategicMap` run
translation).

| layer | handling |
|---|---|
| product tests | `RecoveredConstantCorrectionsTests.CombatUnitPersistFieldsKeepsTroopDuringTranslateVisit` pins that a `TranslateVisit` over `CombatUnit` visits `Troop` in place and keeps it |
| oracle, scenarios, frames, persistence | unaffected: no translate pass in the port visits a `Battle` or `CombatUnit`, and no compared run takes the translate branch on `CombatUnit` |
