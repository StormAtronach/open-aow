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

**Port.** A load takes the stored bits and keeps the stored count. `BitList.LoadImage` takes a
flag that defaults to the capacity raise a direct call still does, so a caller that omits it
keeps that raise. The game's load passes the emulation flag from `PersistSupport.BitList`. With
the switch off, the count stays the stored count. The bytes after the stored bits stay the next
member's data. They are not bits and they are not part of the count. `SetCapacity` and `Put`
still raise the count on a growth in play. With the switch on, the load raises the count to the
capacity and takes the bytes the original takes: from the image on an image load
(`BitListNode.ReadPast`), and from the owner's following members for
`Player.AIValidAttackPlayers` on a document load (`PersistSupport.BitListOverRead`). The three
lists share this load. The own format stores the count and the bits a list holds
(`own-formats.md`, `persistence-tree.md`).

**Census (2026-11-26).** Short lists are in 3 saves of the installed game (13 attack lists in
`Save/After the Fall.asg`, one sign in each of `Save/After the Fall 1.asg` and `2.asg`), in the
oracle starts `campaign_transfer.acg` (one sign), `pbem.asg` and `pbem_source.asg` (one attack
list each), and in 59 of the 171 own saves of the user's 2026-11-26 playtest snapshot (103 signs
in 54 files, 50 attack lists in 15 files). No `VictoryLocations` has a short count.

| layer | handling |
|---|---|
| product tests | `PersistEquivalenceTests` pins the stored count on the game's load for all three lists, and the raised count and the stolen bytes on the emulated load. `ListShapeTests` pins the document's stored count and the image bytes past a short list. The persistence equivalence and corpus tests compare two port paths that share `PersistSupport.BitList`, so they run without the switch and prove the game's load |
| persistence | unaffected: G1, G2, the own round trip and the converter check move the stored count and bits, never a load's raised list |
| oracle | emulated: the oracle runner starts each headless host with the switch, so the scenario runs and the own resumptions load as the original does. The play-by-email and campaign transfer starts hold short lists, and their later days depend on the attack bits. The campaign victory and campaign heroes starts store the sign at count 32, so those two load alike with or without the switch |
| scenarios, frames | emulated: the frame verification harness starts each game host with the switch, because the fixtures compare state with the original's |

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
| oracle | emulated: the oracle runner runs each headless host with `AOW_EMULATE_ORIGINAL_BUGS=1`, so `large` and `underground` load the raw values and match `AoW.exe` saves and day-1 AI evaluation, while the invariant checker waives only the upper bounds |
| scenarios, frames | emulated: the frame verification harness runs each game host with `AOW_EMULATE_ORIGINAL_BUGS=1` so state and frame comparisons match the original, and the invariant checker waives only the upper bounds |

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

## 7. A tactical attack on a walled city runs without a wall breaker (issue 415)

**Original.** `TTacticalCombat.Execute` refuses a battle at a walled city with `crCannotBreachWall`
unless an attacking object has wall breaching or wall passing (`TTacticalCombat.ValidateWallCombat`,
`AoWTC.pas` 5145 to 5155 and 5162 to 5167). The features come from abilities 1, 165, 36 and 66
(passing) and 117, 24, 65 and 44 (breaching) (`Unit.PAS` 179 to 187), and from a hero who can
cast a combat spell with wall damage (`Combat.pas` 1164 to 1175). Once a battle runs, the battle
AI sets a flee flag for an attacker that faces a standing wall (`AoWTC.pas` 1689 to 1690). The
flag clears only for a unit that passes or crushes the wall (abilities 1, 36, 66 and 117,
`AoWTC.pas` 1750 and 1859), that has an ability or a castable spell with wall damage
(`AoWTC.pas` 1868 and 1877), or that finds a damaging move against the wall (`AoWTC.pas` 1186,
1242, 1464 and 1515). While the flag is set, phase 4 gives every attacking unit with move points
a move to a flee location valued above every other move (`AoWTC.pas` 1993 to 2003).

**Port.** The owner's ruling of 2026-11-27: the attack is legal, because ranged attacks and spells
reach the defenders over the wall, and a battle's goal is not always full victory.
`TacticalBattle.Execute` no longer refuses the battle. The rules inside the battle are the
original's: a shot or a spell over a wall is allowed, and a standing wall hex on its path is an
obstacle with a chance to stop it (`MakeRangedPath`, `AoWTC.pas` 553, `TacticalTables.cs`).
The flee flag keeps the original's rules. While it stands, the battle AI takes the flee move from
one kind of unit only: a unit that plans a shot or a spell at a defending unit whose value stays
positive after `EvalPath` has weighed the walls and units on the path, from where the unit stands
in any round, or after a walk into range in rounds 1 to 3 (`BattleAI.NoteSiegeShooter`). A spell
needs a caster that can cast it now (`CanCastSpellInstantly` in the hero loop of `CheckUnit`). Every
other attacking unit gets the original's flee move: a melee unit, a ranged unit out of range after
round 3, and a unit whose damage evaluation found a defender it cannot reach. An army with nothing
that reaches a defender retreats as a whole, as in the original.

The rule applies to every attacker that faces a standing wall while the flag stands. One class of
army changes beyond the ruling's own case: an army that holds a breaching or passing feature which
fails the original's clear conditions in the turn at hand (`AoWTC.pas` 1750, 1859, 1868 and 1877
read the current player's own unlocked units, with an enabled ability or a castable spell). Examples
are a breaker that died, a locked Flying unit, a breaker in an allied army, and a hero whose wall
spell is not castable this turn. The original sent that whole army away. The port keeps its
shooters and sends the rest away.

**Termination.** Neither the original nor the port has a round limit (`CombatMap.Round` has no cap,
and a battle ends when a side has no undestroyed conquer object or a leader falls). The port adds a
guard: after the approach rounds 1 to 3, 3 consecutive attacker rounds without damage to a defending
unit end every stay (`BattleAI.CountSiegeRound`), and the whole army takes the original's flee
moves. A round counts as damage when any enabled defending combat unit in the battle data has fewer
hit points than at the start of the previous attacker round, or when a defending unit of that start
is gone from the battle. The count reads the battle data, not the battle AI's visible enemies, so a
defender that leaves the battle AI's explored fields is no damage. The count looks at each unit, not
at the side's sum, because a defending side heals within a battle: Remedy (+5 hit points) and
Healing Water (to full) are combat spells, High Prayer heals its target by 5 in a tactical battle,
and Life Stealing gives 1 hit point for each strike that does damage. A heal on one defender
therefore does not hide the damage on another. A heal that restores the same unit to its value at
the last count reads as no damage for that unit. The guard has a cost: an army with a positive shot
value and a low damage rate, whose shots miss, are stopped by the wall, or are undone by heals on
the units they hit for 3 rounds in a row, leaves although it still reaches a defender. The number
is the approach window's. It mirrors the original's fast battle, which ends after an idle round
(`FastBattle.ExecuteCombatRound`), where a tactical battle has no such end. Every heal is paid from
mana or casting points, which a battle does not restore, or from the attackers' hit points, so the
heals add a bounded amount to the hit points a staying army has to take away (a human defender with
the spell cheat is the exception, and that human chooses a longer battle). A staying army either
keeps hurting a defender or leaves 3 rounds after its last damage (after round 6 when it deals
none), and the battle ends by flight, by the death of the last defender (the wall is not a conquer
object), or by the death of the shooters. Every unit without a stay leaves through a flee location
in its own turn, because the flee move outranks every other move (`AoWTC.pas` 1993 to 2003).

**Auto-resolve** (issue 415 item 4, the owner's ruling of 2026-12-02). The original's fast battle
refuses a walled city with `crCannotBreachWall` while no attacking unit is a siege object, that is a
unit with wall breaching, wall passing or a castable wall spell (`TFastCombat.ValidateWallBreaching`,
`AIGroup.pas` 7256 to 7265, and `UpdateWallSiegeObjectRegistration`, 6809 to 6814). It asks again
before each round (`AIGroup.pas` 7326). The port's `FastBattle.ValidateWallBreaching` also lets the
battle go on while an enabled, unlocked attacking unit has a combat ability that damages an enabled
defending unit across the wall situation between them (a ranged attack of medium or long range, or a
flier), or a combat spell that does so and that the fast battle can cast now: the spell cheat, or a
known spell the caster can cast instantly (casting points and mana), and no human caster with a
strategic cast in progress (`SpellCastingAbility.FastBattlePrefetchCombatCommands`, `AoWAb.PAS` 4588).
Melee and touch attacks give no damage across a wall (the wall situation in
`StrikeAbility.FastBattleGetDamageValues`, and `TouchAbility.CanTouch`), so a melee-only army still
gets `CannotBreachWall`. The fast round already resolves shots over a wall (`RangedAttackAbility`, with
defense +2 for a target behind it), and the battle ends as any fast battle ends: a side with no
undestroyed conquer object, or an idle round past the round distance (`FastBattle.ExecuteCombatRound`).
The strategic AI's predictor still refuses a walled target it scores `CannotBreachWall` (section 8).

**Emulation.** Under the gate's emulation switch (`AOW_EMULATE_ORIGINAL_BUGS=1`,
`GateSwitches.EmulateOriginalBugs`) every rule of this section keeps the original's: the tactical entry
refuses with `CannotBreachWall` (`TacticalBattle.ValidateWallCombat`), no unit stays in a siege, and
the fast battle keeps the siege-object rule.

| layer | handling |
|---|---|
| product tests | `ForcedTacticalCityTests` starts the battle for a ranged-only, a melee-only and a hero-only attacker, and `UnderEmulationARangedOnlyAttackOnAWalledCityCannotBreachTheWall` pins the original's refusal under the switch. `SiegeBattleTests.AnAutoResolvedRangedAttackAtAnUnbreachableWallIsFought` runs the game's fast battle on the installed game with the emulation switch off (the shooter hurts the defender) and on (no battle, as in the original), `AnAutoResolvedSpellOnlyHeroAtAnUnbreachableWallIsFought` does the same for a hero whose only damage over the wall is a castable spell, `AnAutoResolvedSpellOnlyHeroWithNoManaCannotBreachTheWall` refuses the same hero without mana, and `AnAutoResolvedMeleeAttackAtAnUnbreachableWallCannotBreachIt` pins the melee case. `SiegeBattleTests` also runs whole tactical battles on a map generated from the installed game: a ranged attacker shoots and the battle ends, and in a mixed army the melee unit, whose own damage evaluation found the defender behind the wall, gets the flee move and flees, the shooter shoots and the battle ends. `SiegeAttackTests` pins the unit rule: a shot at a defender with a positive value keeps the shooter in any round, a walk into range keeps it in rounds 1 to 3, a shot with no value after the path or at the wall or an own unit keeps no unit, 3 rounds without damage after the approach rounds end every stay, a defender that leaves the visible enemies is no damage, a heal on another defender does not hide the damage, and under the switch no unit stays |
| oracle, scenarios, frames | emulated. The `magic` oracle scenario reaches the auto-resolve rule. On day 16 the AI army of seat 5 attacks a walled city whose only siege object is a summoned Wall Climbing unit (token line 667, `ArmyCombatMoveTokenEvent`). The original fights 3 rounds, the wall climber dies, the siege-object test fails before round 4, and the battle ends with `CannotInflictDamage`. The port fights on, because the army's hero can still shoot over the wall, so the random stream and the later days differ (the gate of issue 415 bisected it: with the original's rule the trace equals the baseline). This is not issue 409's pattern: the army held a siege object when the AI chose the target. No compared run starts a tactical battle at a walled city today: the stock game runs a battle between two AI players as a fast battle (`MoveT.PAS` 2696 to 2712), and the forced-tactical modes start a battle only where the game finds a defender (issue 413). The emulation keeps a later recording of such a battle comparable |
| persistence | unaffected: the change adds no stored state |

## 8. Wall passing is one rule, the wall's own, and the predictor counts living attackers (issue 409)

**Original.** Wind Walking gives a unit the flying move type (`TAbilityOwner.GetAbMoveTypesAll`,
`Ability.PAS` 1882 to 1886, for abilities 1, 165 and 59). A standing city wall answers a move onto
its hex by name for Flying, Pass Wall and Wall Climbing (the no-overlay column of the move point
table), refuses Floating (59) by name, and otherwise reads the wall column (overlay 8) of the unit's
table at the wall hex's terrain (`TCityWall.CanMoveOn`, `CityWall.pas` 155 to 176). Only the flying
template fills that column, and only on terrains 0 to 5 (water to wasteland). It is -1 on Ice, Lava,
UndergroundWater, Dirt, UndergroundIce and Coast. Dirt is the underground floor, and the battle map
copies the city hex's terrain to the city. So a Wind Walking unit crosses a standing wall of a city
on grass, as a flier does, and does not cross one underground. The battle AI does not know Wind
Walking at all. Its list of units that clear the flee flag names abilities 1, 36, 66 and 117 only
(`AoWTC.pas` 1750 and 1859), and its path checks name Flying, Wall Climbing and Pass Wall only
(`AoWTC.pas` 926 to 928, 1382 and 1546). The strategic predictor and the fast battle read wall passing
from `GetWallCombatFeatures` (`Unit.PAS` 181 to 184), which takes abilities 1, 165, 36 and 66 on any
terrain. So a Wind Walking army that the strategic AI sent against a walled city on the surface fled
in round 1 of a tactical battle although its unit flies over that wall. A tactical battle with an AI
attacker comes about when a human defends, so the original showed this only in games with a human,
and rarely. This is the cause of issue 409 that the code shows. The stall26 record of cmp96 does not
show it: that battle is the empty walled city of issue 413, with a breaker.

A second defect sits in the predictor. `TCombatPredictor.CanPassWall` asks every troop in its list
(`CombatPredictor.pas` 398 to 412), so a Flying defender and a Flying attacker that the wall phase
killed both count as an attacker over the wall, and `FinishCombat` scores a victory that no living
attacker can take (`CombatPredictor.pas` 430 to 432).

**Port.** `CityWall.StandingWallMoveCost` states the wall's rule once, with the troop, its move point
table and the wall hex's terrain, and `CityWall.CanMoveOn` uses it. `CityWall.CanCross` asks it with
the troop's own table, and every reader of wall passing asks `CanCross`: the battle AI's flee clears
in phases 1 and 2 (at the battle location's terrain), its three path checks (`BattleAI.MakeTerrainPath`
and the two detour searches of `CheckUnit`, at the path hex's terrain), the strategic predictor's
`CanPassWall` and `CombatPredictorUnit.UpdateWallTargets` (at the city hex's terrain), and the combat
unit's wall features (`CombatUnit.UpdateWallCombatFeatures`, at the battle location's terrain), which
the fast battle's siege registration and its strike, touch and self-destruct wall checks read.
`CanPassWall` also counts only a living attacker (side 0, hit points above zero). The predictor prices
combat abilities only: spell casting is an enhancement in the original and in the port (`AoWAb.PAS`
4444), so a hero's spell adds no predictor damage, as in the original. Under the gate's emulation
switch (`AOW_EMULATE_ORIGINAL_BUGS=1`, `GateSwitches.EmulateOriginalBugs`) every reader keeps the
original's: the battle AI's names, every troop in the predictor's list, and `GetWallCombatFeatures`.

| layer | handling |
|---|---|
| product tests | `SiegeBattleTests.AWindWalkingMeleeArmyCrossesAWallOnlyWhereTheWallLetsItOn` runs whole battles on a generated map: a melee unit enchanted with Wind Walking crosses the wall of a city on grass and wins, flees from a city on Dirt, and flees from the city on grass under the emulation switch, as in the original. `SiegeAttackTests.ThePredictorCountsTheWallPassingOfATacticalBattle` scores a wall-only target for Wind Walking, Flying, Wall Climbing, Pass Wall, Floating and a plain melee unit, and `TheWallTerrainDecidesWhetherAFlyingMoveTypeCrosses` scores Wind Walking on grass and Dirt and Flying on Dirt. `FloatingRefusesTheWallUnlessANamedAbilityCrossesIt` pins the order of the wall's tests: Floating refuses a Wind Walking unit, and Flying wins over Floating. `AFlyingDefenderLetsNoAttackerOverTheWall` and `AFlyingAttackerThatDiesInTheWallPhaseLetsNoAttackerOverTheWall` pin the living-attacker filter with the emulation switch off, and the original's victory with it on |
| oracle, scenarios, frames | emulated. The `kin-slayers` scenario reaches the predictor filter: with it, its third-turn state and frame differ from the original (AI armies on fields 1823, 2152, 2209 and 2277 take other moves), and with the original's reading they match (the gate of issue 415 bisected it). The battle AI and the fast battle's wall features keep the original's reading under the switch as well |
| persistence | unaffected: the change adds no stored state |

## 9. A leftover item whose library is gone ends before placement (issue 334)

**Original.** `TItem.UpdateFromLibrary` calls `Free` when the library source is missing and the item has no owner (`Army.PAS` 4381). `TItemControl.RegisterItem` (`Diplomacy.pas` 2186) calls `TItem.Activate`, which runs `UpdateFromLibrary` and then writes the activated flag into the freed item (`Army.PAS` 4335). `PlaceOnMap` at `Diplomacy.pas` 2187 calls virtual `SetOwner` on it, and `Item.Release` at `Diplomacy.pas` 2188 runs on it again. That is a use after free. The old port left the freed item in a bag that `FindItem` cannot see, so no hero picks it up until a later load registers it.

**Port.** `Item.Activate` returns once `UpdateFromLibrary` has ended the item, and it does not mark that item activated. `ItemControl.RegisterItem` returns once activation has ended the item. The leftover loop in `ExecuteSelection` skips `PlaceOnMap` when the copy has ended. `DisposeIfUnheld` on the next line then does nothing. Scenario start finishes, the copy is gone, and no bag is created. `ExecuteSelectionMissingLibraryLeftoverEndsAndCreatesNoBag` pins that path.

| layer | handling |
|---|---|
| product tests | `ItemLifetimeTests.ExecuteSelectionMissingLibraryLeftoverEndsAndCreatesNoBag` runs `ExecuteSelection` on an activated day-0 map with one leftover whose library is missing, and pins that the copy ends and no bag is created |
| oracle, scenarios, frames, persistence | unaffected: no compared run transfers a leftover whose library source is missing |

## 10. Sound effects pick their sample from a generator of their own (issue 417)

**Original.** `TFID.Play` picks one of a sound effect's samples with `Random(Count)`, a draw from
the global `RandSeed` (`Sound.pas` 1063 to 1076). The AI draws from the same seed. A move sound
plays only on the animation frames that map to a sound slot, while the moving army is watched, so
the number of draws depends on the frame and speed counters of the unit's image sequences, on the
address that offsets the frame and on the view, none of which a save holds. A game resumed from a
save therefore drew a different number of times than continuous play, and the AI's next draw
changed. Draw-time sounds, such as the selected unit's sound in `UnitHexSprite.Show`, draw at the
rate of the screen.

**Port.** Every sound pick takes `SoundRandom.Pick`: Delphi's algorithm on a seed of its own,
which `GameEngine.Create` sets to 0 on its thread and which only sound picks advance. The picks
are the two `SfxSequence.Play` overloads and six picks outside them: the explosion sample of Fire
Storm (`FireStorm.UpdateStorm`, which runs in the game path of every host), of a razed structure,
of Anarchy and of Animate Ruins, the delay of the prisoners' join sound, and the song a windowed
host picks when a tactical battle opens (`CombatMapEvents.CombatMapActivateMap`). A sound changes no
game state and no save. In the headless host the AI's draws therefore no longer depend on which
sounds played. Other draws from `RandSeed` remain, and some of them run in every host. The frame
handlers of the effect sprites draw from it on every frame in every host, the headless host
included: `WorldEffectHexSprite.NewFrame` after a Water Mastery, Earth Mastery, Crusade, Spell
Ward, Hatred or Harmony cast, and in a tactical battle `BattleEffectSprite.NewFrame` and the move
indicator of `TacticalBattleUnitHexSprite.NewFrame`. No save holds a strategic effect sprite
(`StrategicMap.Effects`), so while one is active a headless run's AI draws depend on resumption and
on how many frames the watched moves take. A windowed host also draws from `RandSeed` and sets it
while it draws: the water animation (`WaterHex.ShowDynamic`), the random modes of
`ImageSequence.GetFrameIndex`, `City.Show` and the spell animations draw from it, and
`BirdsViewHexSprite`, `ConcealAreaHexSprite`, `WatcherHexSprite`, the Air, Death and Fire Mastery
spells and Fountain of Life set it without restoring it. The AI draws without a reseed
(`AIPlayerControl.GetRandomGroupBehavior`), so its draws still depend on what was drawn. Issue 457
moves those draws and writes onto a presentation generator, the frame handlers included. Under the
switch every pick draws from `RandSeed`, as the original does.

| layer | handling |
|---|---|
| product tests | `SoundRandomTests` pins both sides of the switch: the port pick leaves `RandSeed` alone and repeats after a restart, and the emulated pick draws from `RandSeed`. `EverySoundPickInTheGameTakesTheSoundGenerator` reads the IL of every product assembly and fails on a method that both draws from a game generator (`Random` on any receiver, a `RandSeed` write, `System.Random`) and plays a sound (an audio type's `Play` members and the product's `Play` wrappers such as `PlaySfx`), unless an allow list names the method and why it stays (the draw chooses and times no sound, or issue 457 moves it). `TheSoundDrawScanFlagsEveryShapeOfASoundDraw` keeps the scan flagging one fixture method per shape of a sound draw. The scan is the only guard of the six picks outside `SfxSequence.Play`. It does not see a draw inside a callee that returns a sample or a delay |
| oracle, scenarios, frames | emulated: the oracle runner and the frame verification harness start each host with the switch, because the scenario runs and the native references drew the move sounds from `RandSeed`. The token trace baselines record those draws |
| port rules in the oracle layer | not emulated: the oracle layer also plays one scenario without the switch, five times, and requires equal token traces from runs in one process and in two, after unrelated identity hashes, and with a viewport that watches and sounds other moves (`testing.md` section 3.3). It fails when a sample pick that a watched move selects draws from `RandSeed`, today the move sound through `SfxSequence.Play`. It runs no drawing code and reaches no other sound pick. A control runs the first and the narrow run again with the switch and requires their traces to differ, so the pass fails once the scenario no longer has such a move |
| segment replay of a recording (issue 343) | not in the gate yet. When it joins the gate, it runs without the switch, because it compares continuous and resumed play of the port. With the switch the move sound draws from `RandSeed` again, on frames that unsaved sequence counters select |

## 11. A lower player's spell page forgets the higher pages (issue 456)

**Original.** The spell book keeps the page each seated player last opened in `FPlayerPages`, a
`TDoubleItemList` (`AoWSpellBook.pas` 151). `SpellBookCreate` sets the list default to spell type 2
and page 0 (`AoWSpellBook.pas` 201 to 203), the Global page. While the book is not in combat,
`UpdateSpellPages` sets the count to the seated player index plus one and writes that slot
(`AoWSpellBook.pas` 626 to 628). A shorter count drops every higher index. The next read of a
missing slot is the default (`AoWSpellBook.pas` 536 to 537). Storing a lower player's page forgets
every higher player's page. The list is UI memory and is not in a save.

**Port.** `PlayerSpellPages.Remember` writes only that player's slot. A gap grows as the Global page
0. `Recall` of a player who has no stored page returns the Global page 0. Under the gate's emulation
switch (`AOW_EMULATE_ORIGINAL_BUGS=1`, `GateSwitches.EmulateOriginalBugs`) a remember of a lower
player drops every higher player's page, as the original count did.

| layer | handling |
|---|---|
| product tests | `PlayerSpellPageTests.RememberKeepsAHigherPlayersPage` stores player 0, then player 2, then player 0 again, and player 2's page remains. `EmulationForgetsHigherPagesWhenALowerPlayerIsStored` drops that page under the switch. `EmulationRefillsAForgottenPage` remembers player 2, then player 0 under the switch, then player 2 again, and the gap stays the Global page 0 until that later remember stores page 7. `ANeverStoredPlayerRecallsTheGlobalPage` returns the Global page 0 with the switch off and on |
| oracle, scenarios, frames | emulated. The hosts start with the switch, and a spell book opened in a compared run keeps the original's forgetting. The page list is not part of a save |
| persistence | unaffected. The change adds no stored state |

## 12. Sort keys compare by wrapping subtraction (issue 456)

**Original.** `CompareDoubleItemBAscending` returns `Item1.B - Item2.B` and
`CompareDoubleItemBDescending` returns `Item2.B - Item1.B` (`Engine.pas` 5292 to 5305). Delphi
integer subtraction wraps. `int.MaxValue - int.MinValue` wraps to -1, so that pair sorts the
opposite way from a non-wrapping comparison. `DiplomaticAction.Day` is a persisted `Int32` with
no range check on load, and `ListIdealPeaceWarPlayers` subtracts it from the map day before the
sort. A save can present the overflowing pair.

**Port.** `SortDelphiAscending` and `SortDelphiDescending` compare with `int.CompareTo` when the
emulation switch is off. Under the switch (`AOW_EMULATE_ORIGINAL_BUGS=1`,
`GateSwitches.EmulateOriginalBugs`) they use the same unchecked subtraction, `key(left) - key(right)`
ascending and `key(right) - key(left)` descending. The two wrappers cover every key sort that
replaced `DoubleItemList` and `QuadItemList`, present and future. `RecordList` keeps its own
compares. The quicksort itself is unchanged.

| layer | handling |
|---|---|
| product tests | `WrappedSortExtremeKeysFollowTheSwitch` sorts `int.MaxValue` then `int.MinValue` ascending and descending with the switch off and on. `WrappedSortDeclareWarDaysSplitPeaceAndWar` builds the three-player save input: map day 0, declare-war days 2147483619 and 2147483618, and checks the peace and war lists under both switch states |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a save whose action day overflows sorts as the original does. The gate scenarios hold no such day, and the switch still keeps the order |
| persistence | unaffected. The stored day is the same integer. The comparison runs during play, not during a load |

## 13. A troop retires where it leaves play, also while a predictor names it (issue 334)

**Original.** A combat predictor holds a troop by count. `Setup` calls `AddRef` (`CombatPredictor.pas:22`) and the destructor calls `Release` (`CombatPredictor.pas:13`). `DeleteUnit` then adds that troop's strength. An AI group keeps a dead transporter the same way (`AIGroup.pas:6393`). `TProductionSettings.Clear` (`Structur.PAS:135`) releases the settings hold and nulls `FUnit`. A unit an army already holds stays alive, because the army's count is still above zero.

**Port.** Package 5 retires a troop where it leaves play, through `Troop.RetireForLeavePlay`, also when a combat predictor still names it. The predictor and the other AI caches treat a retired troop as gone. `PruneDepartedUnits` drops the slot and reads no strength. This is the same correction package 3 made for those caches. A dead unit kept in a prediction is a bug of the original. The method is the whole rule, so a later switch to a predictor holder pin replaces that body. The covered oracle is equal. The window is a reader that uses a stale predictor between the death and the next reset, on seeds the oracle does not cover.

`ProductionSettings.Clear` is a separate correction, not that window. `ProduceUnit.Complete` places the unit, and `GroupProductionProduced` adds it to an AI group when the leader is within two hexes, before `Clear`. The first package 5 `Clear` retired that placed unit, so scenario `small` lost a live `TUnit` (army 53, resource index 180) on day 3. `Clear` now drops the field and calls `RetireForLeavePlay` only when `Owner` is null. A placed unit stays in the army and in its group.

When the last unit leaves a live map army, `ArmyHexSprite.ArmyUpdated` disposes the sprite and that disposes the army, re-entering `Army.Clear`. The original destructor calls `BeginUpdate` first, so the re-entered clear does not fire the update again. The last unit is already gone, so the re-entered loop body does not run, and the destructor then frees the child list. The outer clear's trailing child clear reads that nil list. The port skips that trailing `ClearChildren` once `IsDisposed` is set. The units were already detached from the end down to the last one. The guard does not change that order.

A disband retires only when `Owner` is null after the place branch. The `SetPlayer(Independent)` branch keeps a single-unit army that has no hex sprite. `HeroList.Clear` retires a hero or leader with no live holder, and the list being cleared is not that holder. It drops a disposed child and removes a child that retire left on the list. Animate and Resurrect lists hold registered heroes and take no new dispose. `CampaignTransferSettings` owns the leader it is handed. The join dialog's default button hands its leader to the settings and takes a fresh leader, so each leader has one owner. `Clear` and a replacing `SetLeader` retire a non-scope leader when no live holder remains, and an open operation pin defers that dispose. A scope leader still ends through `DiscardScope`. `CampaignJoinDialog` retires a leader it still holds and leaves a leader it handed to the transfer settings. `HeroLibrary.Clear` uses that same holder test and retire, then drops a disposed child and removes a child that retire left on the library. `HasLiveHolder` also counts a hero listed in an engine pack hero library other than the node being cleared. An exploration defender the site army refuses retires. A possessed replacement `Army.Validate` cannot add retires too. The original leaks that replacement (`Army.PAS:801`). A combat-move merge into an activated army retires a troop the destination refuses, because `SetOwner` has already cleared the old owner. `AddUnitSelection` and `AddUnits` retire a troop when an inner add returns false. The transporter branch of each pre-check tests capacity only, so an activated army can still refuse a boat on terrain or on count after that pre-check returns Ok. `SetOwner` has already cleared the old owner. The original leaves that boat alive and out of both armies (`Army.PAS` `AddUnitSelection`). The port ends it. Saves stay equal because the boat is absent from army state in both builds. The join dialog stores its fresh leader before it calls `SetLeader`, so a throw while the settings end the previous leader leaves the two fields on different leaders. `Troop.EndCreationHold` is the end of the creator's hold. It retires a troop that has no owner, no battle pin, and no holder pin. `Troop.Place` detaches the troop from a sprite army that failed to add or place it before that sprite is disposed, so a later hex of a scan can still place the troop. `Leader.Activate`'s missing-player catch retires a leader with no live holder, and an open operation pin defers the dispose until the pin releases. `CombatUnit.SetUnit` is the one caller that passes `heldBattlePin: true` to `RetireForLeavePlay`.

| layer | handling |
|---|---|
| product tests | `FiveSiteTroopDisposalTests` pins the leave-play ends, a placed production unit that stays in its army and group, an ownerless production unit that retires, a single-unit disband that stays in its army, an ownerless hero that a load clear disposes once, and a leader the activate catch leaves in play when an owner, a battle, or a list still holds it. The same class pins a scan that places on the next hex after the first hex fails, a dropped unit and a mastery cast and a campaign copy that end when no hex accepts them, a non-scope campaign leader that `Clear` and a replacing `SetLeader` retire, a join dialog that retires a leader it kept, a second default hand-over that leaves a live leader in the settings and a live leader in the dialog, an exploration defender the site army refuses, a library-listed leader the activate catch leaves in play, a holder that defers dispose while a pin is open, a transporter an activated army refuses inside `AddUnitSelection`, and a possessed replacement `Army.Validate` cannot add |
| oracle | equal: 239/239 saves and 14/14 traces (`check-ypsgobuo`, hash `99c81ffac3362175`, and earlier `check-mud9o_4t`, `check-kv5b751p`, `check-f5oz03ki` and `check-9x5jx_3x`). The stale-predictor window sits outside the covered seeds |
| persistence, scenarios, frames | unaffected: `check-ypsgobuo`. Persistence passed. Scenarios kept 92 states and 92 frames equal. Frames kept 102/102 pixel-identical, with 61 states and 7 dialog saves equal |

## 14. A ready unit spell credits one current per-target cost (issue 470)

**Original.** `TUnitSpellCaster.CanCast` (`Spells.PAS` 947 to 980) takes `GetRequiredMana` and, when the hero's prepared spell is ready and is this spell, subtracts `FBaseManaCost`. `GetRequiredMana` is `CastingMana` times the selected targets. `CastingMana` (`Hero.PAS` 2098 to 2101) is the base cost, doubled while the spell's sphere is doubled. Earth Mastery doubles Air (`GlobalEnchantmentSpells.pas` 1851). Wind Walking is Air and its shipped base cost is 44, so the doubled cost is 88. `ExecuteStartCasting` (`Hero.PAS` 1876 to 1896) stores that doubled figure in `FCastingProgress` and takes it from the player at the start. On the ready turn the check subtracts only 44. With Spell Casting V the hero has 12 points left, and 44 is above 12, so the cast is refused with the channeling-points message. The dialog still prints the full required mana and colours it from `CanCast`.

**Port.** `UnitSpellCaster.CanCast` credits one current per-target cost, `CastingMana` of the spell being cast, when the prepared spell is ready and is that spell. The queued token stores that same current cost. The first successful target charges nothing. Each later successful target charges that stored cost. The gate asks for the current cost times one less than the selected count. That is what the token charges when every selected target succeeds.

The owner's ready turn is Wind Walking under Earth Mastery, Spell Casting V, progress 88, 12 points left, and player mana 412. One target asks for 0 and the token charges 0. Two targets ask for 88. Three targets ask for 176. Spell Casting V stores at most 50 points, so the two-target and three-target casts stay refused. An undoubled spell whose current cost is also 88 asks for 0, 88, and 176 the same way.

A sphere that becomes doubled after the start does not leave an increase due. Preparation stored the undoubled cost. One target on the ready turn still asks for 0 and the token charges 0. A sphere that stops being doubled is not covered by the larger stored charge. One target still asks for 0 and the token charges 0. Two targets ask for one current cost. On the owner's ready turn that cost is 44, and 44 is above the 12 points left, so the cast is refused with the channeling-points message. The next turn restores 50 points. 44 is within 50, the cast passes, and the token charges exactly 44.

The dialog still prints the full required mana. Its colour and the cast button follow `CanCast`. Readiness is still the progress stored at the start. The emulation switch stays off. No compared driver reaches this check. The dispel trace uses `DisjunctionSpellCaster`, which already adds `CastingProgress` to the player's mana.

When the listed spell is the hero's prepared spell and the preparation is ready, `CastingTurns` returns 0, so the spell book entry reads instant where the original formula returns 1 for the owner's ready Wind Walking and for a ready spell whose live cost rose after the start.

| layer | handling |
|---|---|
| product tests | `PreparedUnitSpellCastTests` processes the queued token. Unchanged doubled and undoubled one-target casts ask for 0 and charge 0 (mana 412, points 12). Two targets at an unchanged cost of 20 ask for 20 and charge 20. Doubling gained after the start still casts on the ready turn and charges 0. Doubling lost with one target charges 0. Doubling lost with two targets refuses at 12 points and, at 50 points, passes and charges 44. The dialog keeps the full required-mana label, and its colour follows `CanCast`, including that refusal |
| oracle, scenarios, frames | unaffected. No compared driver reaches this check. The dispel trace uses `DisjunctionSpellCaster` |
| persistence | unaffected. The stored progress, the prepared spell id and the player's mana are written the same way |

## 15. Pictures draw from a generator of their own (issue 457)

**Original.** A picture draws with `Random` on the global `RandSeed`, the same seed the AI draws from. The draws are frame handlers, water and transition frames, spell and effect pictures, blood and decay, and the two city and production previews of a battle map. A preview calls `RandomBattleMapGenerator.RandomMap` with a null battle and leaves the seed unrestored. `GetRandomGroupBehavior` draws `Random(10)` and does not reseed, so a picture that ran first changes the next group behavior. A load sets `RandSeed` from `DefendersSeed` at the end of `StrategicMap.PersistFields`. The hex sprite set is read earlier in that method. The hexes are built in `PersistChildren` after the assignment. The network sync value is `DefendersSeed`. During play only `StrategicMap.Random` writes it.

**Port.** `PresentationRandom` is Delphi's algorithm on a seed of its own. `GameEngine.Create` sets that seed to 0 on its thread, after `SoundRandom.Restart`. Only picture draws advance it. Draw is the verb for a picture and Pick stays the verb for a sound. Under the emulation switch a picture draw and a picture seed write use `RandSeed`, as the original does, and a preview leaves both seeds unrestored.

In port mode a presentation draw reads the picture seed. `CityScreen.ShowCity` and `ProductionScreen.ShowPlace` build the preview through `PresentationSeedGuard.ProtectGameSeed`, which saves `RandSeed` and `DefendersSeed` and writes those saved values back. The write of `RandSeed` stores the value the guard read. The real battle call of `RandomMap` stays unrestored. Blood, the decay comet horizontal speed and angle, and corpse pictures in `TacticalBattleUnit.ExecuteDamageCore` and `MakeHitBlood`, and the direction draw and the horizontal speed in `TacticalBattleCorpseHexSprite.EndResurrection`, draw from the picture generator. The decay comet vertical speed draws from `RandSeed`, because it sets the arc point count. The GeyserWater spawn count and each particle vertical speed in `EndResurrection` draw from `RandSeed`, because they set the arc point count. The two resurrection reseeds and the combat actions stay on the game seed.

The windowed host creates the form and runs it on the thread of `Program.Main`. `SdlDisplayHost.OnThread` throws when a display call is off that thread. `SdlDisplayHost.Present` expands each 555 row on that same thread and does not call `NewFrame`. The headless host creates the engine and calls `map.NewFrame` on the thread of `Program.Main`. `FrameFixture.Run` builds the form and calls `form.Run` on that same thread. `GameEngine.Create` restarts the picture seed. A world-map load restarts it again at the start of `StrategicMap.PersistFields`, before the hex sprite set is read, and once more beside `RandSeed = DefendersSeed`, before `PersistChildren` builds the hexes. Two loads of one save in one process therefore build the same pictures. Emulation draws from `RandSeed`, so those restarts leave emulation unchanged. The converter does not call `GameEngine.Create` and does not load a world map through `StrategicMap.PersistFields`, so its draws stay on the picture seed with no load restart. Draws before `GameEngine.Create` are the registry prototype hexes in the module initializer and resource loads. They advance the picture seed from 0 in a fresh process, and the create restart sets it back to 0. Only pictures change. A test that compares two load paths sets the picture seed at the start of each path.

Two picture bytes differ from emulation by design. `ImageSequence._imageIndex` in a resource payload, and `Animation.FrameCounter` when `CityTargetSpell.PlayDefaultCityEffects` set it, follow the picture seed in port mode. Game saves do not store that seed.

A draw whose value sets an effect path point count, a spawn count, an effect `Done` or `Frame`, the emptying of an effect list that gates a token, an action or a rule draw, or the count of a later game-seed draw, stays on the game seed. That list is the combat effect list. The original call is `Random` on `RandSeed`. An angle, a horizontal speed, an offset or a colour that sets no count stays on the picture seed. Path geometry sets `Done` and token release for every ranged strike. The `ActionDone` pulse fires once per completed strike animation. The spell delay draw runs once per delay cycle of four to six executions during the tail wait after the last strike, and path geometry sets that draw count only in the spell tail. In port mode that draw ends with the last strike (section 230). The speed and the angle of the comets of Mind Decay set the length of their paths, so they are drawn from the game seed too (section 230). The effect frame handler runs once per game frame, on the same thread as `Present`. Token order stays the queue order. The strategic effect list is the exception. Its readers are the disposal sweep in `StrategicMap.UpdateEffects`, `Dispose` and `AddEffect`. No token, action or rule draw waits on that list, so a world-effect spawn count or vertical speed stays on the picture seed.

The AI does not follow drawing, frame rate or effect sprites. In port mode a pick that writes a stored field draws through `StrategicMap.Random`, and `GetRandomGroupBehavior` does the same, so the draw consumes `DefendersSeed`. The emulation switch keeps the direct `RandSeed` draw.

A terrain resource pick splits on the step that runs it. `TerrainMapObject.TerrainResourcePick` draws through `PortRandom` inside a synchronized step, so a stored terrain change in play consumes `DefendersSeed` in port mode. A pick outside a synchronized step draws `RandSeed`, as the original does in `Terrain.pas:89`, `Terrain.pas:114` and `Terrain.pas:154`, and the preview guard in `PresentationSeedGuard.ProtectGameSeed` restores that seed after the picture. The city and production previews build terrain outside a synchronized step, so their picks take the `RandSeed` branch and leave both seeds in place.

`GameEngine.CreatePreviewHsm` runs through `PresentationSeedGuard.ProtectPreview`. Port mode restores `RandSeed` and the picture seed after every preview read, including the file dialog, campaign setup, faction selection, map setup and e-mail validation callers. Emulation leaves the original writes in place. `Structure.CanRaze` generates its prediction defenders through `ProtectGameSeed`, so a raze query leaves `RandSeed` alone in port mode.

`CombatViewer` owns one private replay seed from `Initialize` until `Finalize`. Every viewer entry that executes or shows recorded actions swaps the current replay seed into `RandSeed` and `DefendersSeed` and opens a synchronized span. During that span `StrategicMap.Random` continues from the current `RandSeed` instead of restarting from `DefendersSeed`, then writes the result back to `DefendersSeed`. Direct and map draws therefore share one stream across actions and viewer calls. Each exit saves the replay seed and restores both live seeds, including an exception exit. A `SetPosition` jump or an `Update` tick continues the same stream. A new `Initialize` starts a new replay stream from the live `RandSeed`. The null-map branch guards direct draws without opening a span. Emulation runs the viewer code directly.

| layer | handling |
|---|---|
| product tests | `PresentationRandomTests` pins the port draw, the emulated draw, the tremors frames, the view-sprite and mastery writes, the guarded city preview, the damage pictures, the hatred frames followed by `GetRandomGroupBehavior`, and two loads of one save. `PreviewsOutsideSynchronizationShowNoInvalidRandomMessage` builds a guarded preview at every structure, production place and bridge of the played save in both modes, places the overview units of each city and production place after the guard as the city and production screens do, and asserts no invalid message, and in port mode asserts that each preview leaves `RandSeed` and `DefendersSeed` in place. `FindTerrainResourceOutsideASynchronizedStepDrawsTheGameSeed` and `FindCompatibleResourceOutsideASynchronizedStepDrawsTheGameSeed` pin the unsynchronized terrain pick. The reverse IL scan fails on a seed site missing from the rule list, on a stale entry, and on a listed method whose game-seed operation count moved. The forward walk starts at Show methods, every delegate constructed in presentation code, toolkit and map input overrides, and every public `MainForm` method. It fails when one of those roots reaches a rule draw without a presentation guard, and it fails when a root reaches a synchronized-stream draw that its allow entry does not cover. `SelectingAnotherSaveLeavesBothSeedsToTheSwitch` drives the file-dialog preview in both modes. `RazePredictionLeavesRandSeedToTheSwitch` checks the prediction guard. `CombatReplayLeavesTheLiveRuleSeedsToTheSwitch` replays two random actions through `SetPosition` and `Update`, checks their sequence, and checks the live seeds and invalid-random messages. `SlowCombatActionsAcrossTicksDrawOneSequenceAndLeaveLiveSeeds`, `MixedDirectAndMapDrawsUseOneReplaySequence`, and `SetPositionFollowedByUpdateContinuesOneReplaySequence` pin the continuing stream across ticks, draw forms, and viewer calls. `ReplayExceptionRestoresLiveSeeds` checks the exception exit. `PersistEquivalenceTests`, `ResourcePayloadTests` and `PersistCorpusTests` set the picture seed per load path. `SweepConstructionTests` sets it around construction, beside the game seed |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a compared run draws these timing calls and the other pictures from `RandSeed` in the original order |
| port rules in the oracle layer | not emulated. Timing draws call `Random` on `RandSeed` in port mode, the same call the original makes. A stored port-rules trace that includes those effects moves when the recorded seed changes, and a rebaseline goes through the tools' own path |
| persistence | qualified. The game seed in a save is unchanged. `ImageSequence._imageIndex` and the city-effect `Animation.FrameCounter` are picture bytes and differ from emulation in port mode. The load tests set the picture seed per path |

## 16. The predictor's stale target scan subtracts the removed row's value (issue 493)

**Original.** `TCombatPredictorUnit.UpdateTargets` and `UpdateWallTargets` walk the cached target
list from the last row down. A row whose cpu id no opponent has any more is stale. The scan deletes
it and then subtracts the combat value it reads at the same index (`CombatPredictor.pas` 54 to 56
and 99 to 101). `TQuadItemList.Delete` moves the tail down one slot and leaves the vacated last slot
as it was (`Engine.pas` 5496 to 5503). When the removed row was not the last one, the read finds
the row that slid down, and the total loses that row's value instead of the removed one. When the
removed row was the last one, the slot still holds the removed row, and the total loses the right
value. The shipped binary has the same reads (`UpdateTargets` at 5572a6a9 to 5572a6b8,
`UpdateWallTargets` at 5572a7e1 to 5572a7f0).

**Port.** `CombatPredictorUnit.RemoveStaleTarget` reads the removed row's own value before
`RemoveAt` and returns it. Under the gate's emulation switch (`AOW_EMULATE_ORIGINAL_BUGS=1`,
`GateSwitches.EmulateOriginalBugs`) it returns the value at the index after the removal when a row
slid into it, and the removed row's value when it was the last row, as the original does.

The totals `CombatValue` and `WallCombatValue` have one reader, `CombatPredictor.Usefullness`, and
it reads them on a unit it creates for the call, whose target lists start empty. No stale scan runs
before that read. Before section 89, the wall rows all stored cpu id 0, so the wall scan removed
every row or none, and an empty list reset the total and rebuilt it. Emulation retains that behavior.
Neither difference reached a result in the oracle census. The fix keeps the cached totals right for
a later reader.

| layer | handling |
|---|---|
| product tests | `PredictorStaleTargetTests.TheStaleScanSubtractsTheRemovedRowOrUnderEmulationTheSlotAfterTheDelete` runs `UpdateTargets` over cached rows with stale rows first, last, two first, two last, and mixed, with the switch off and on. `AStaleScanThatRemovesEveryRowRebuildsTheTotal` removes every row, and the total is reset and rebuilt under both switch states. `TheWallScanKeepsRowsOrRebuildsThemUnderEmulation` pins the wall scan's corrected cache and its emulated rebuild |
| oracle, scenarios, frames | emulated. The hosts start with the switch. A census of the oracle layer (`check-k69eoq_9`, 14/14 traces equal) counted 286,750 stale target removals and 408,370 stale wall removals over its 58 host processes. Every one removed the last row, where both rules subtract the same value. Twelve of the fourteen scenarios reach that case, and `campaign_victory` and `campaign_heroes` remove no stale row. No compared run removes a row that another row slides into |
| persistence | unaffected. The predictor is not saved |

## 17. A multi-level ability holds the cost of each level once (issue 507)

**Original.** `TMultiLevelAbility.GetSkillPoints` (`AoWAb.PAS` 429) loops from the inherent level
down to 1 and reads `FLevelCosts` at the level on every pass, not at the loop counter. The sum is
the current level's cost times the level. `ExpandCost` charges the cost of the next level for each
step, so a hero that paid 5, 10 and 20 for three levels holds 60 points in the original count.

**Port.** `MultiLevelAbility.GetSkillPoints` adds the cost of each level from 1 to the current
one, 35 in that example. The shipped abilities cost the same at every level: Leadership 10 at its
one level, Spell Casting 20 at levels 1 to 5, Marksmanship and Vision 5 at levels 1 to 4, and
Transport nothing. The costs come from the constructors only. Both sums agree on every shipped
ability at every level, so only an ability with costs that differ by level reads a new total.

| layer | handling |
|---|---|
| product tests | `MultiLevelSkillPointsTests.RisingCostsAddEachLevelOnce` holds level 3 of costs 5, 10, 20 and reads 35. `ALevelWithoutAStoredCostAddsZero` and `LevelZeroHoldsNoPoints` pin the default and the empty sum. `ShippedAbilitiesGiveTheOriginalSumAtEveryLevel` checks that the two sums agree on the five shipped abilities at every level |
| oracle, scenarios, frames | unaffected. The compared runs use the shipped abilities, where both sums agree |
| persistence | unaffected. The points are computed, not stored |

## 18. A hunt group hunts a player when any target belongs to that player (issue 507)

**Original.** `THuntAG.HuntingPlayer` (`AIGroup.pas` 1457 to 1471) walks its target ids from the
last to the first and assigns the result on every pass, so the target at index 0 alone decides.
`TAbstractUnit.CanJoin` (`Unit.PAS` 1796) asks it whether a unit of a hunt group hunts the
player the unit asks to join. A later target of that player does not stop the join.

**Port.** `HuntAIGroup.HuntingPlayer` is true when any target is in play and belongs to the
player. Two writers fill the list. The Tornado spell (`GlobalTargetSpells.pas` 1776) creates a
new hunt group with one target. A raze defender group (`Structur.PAS` 1755 to 1763, port
`Structure.SetupRazeDefenderAIGroup`) adds every attacker that is not independent, from the last
unit of the attacking army to the first, so all its targets belong to one player. The hunt
control only deletes targets, and only when it passes through its state 0. The rules differ in
one case: the target at index 0 is gone, dead or independent, while a later target of that
player still lives. The original then lets a raze defender join the razing player, and the port
refuses. No compared run reaches a `CanJoin` on such a group: the oracle run with the fix in
(`check-2stt99k9`) keeps 14 of 14 traces and 239 of 239 saves equal, and scenarios and frames
pass. The emulation switch stays off.

| layer | handling |
|---|---|
| product tests | `HuntingPlayerTests.ALaterTargetOfThePlayerCounts` hunts targets of players 1 and 2 and answers true for both. `AGoneFirstTargetLeavesALaterMatch` puts a missing id at index 0. `OneTargetAnswersAsTheOriginal` pins the one-target and empty cases both rules share |
| oracle, scenarios, frames | unaffected. No compared run reaches a `CanJoin` on a group whose first target is gone while a later one lives (`check-2stt99k9`: 14 of 14 traces, 239 of 239 saves equal) |
| persistence | unaffected. The stored target ids are the same. A save can hold a raze defender list whose first target is gone, and it resumes under the port rule |

## 19. A join dialog lists only the units still in play (issue 507)

**Original.** `TJoinEventLog.ListJoinUnits` (`Diplomacy.pas` 80 to 91) passes `FindUnit` of each
stored id to `TUnitUserList.AddUnit` with no nil test. `AddUnit` calls `CanAddUnit`, which calls
the virtual `CanAddToList` on the unit, and a nil unit faults on its method table. `Validate`
keeps a missing unit valid on purpose, and the hero join and prisoners join logs wait in the event
queue (`TriggerExecuteEventLog`, `AoWHSMap.PAS` 1996) while earlier dialogs are open. A listed unit
that leaves play in that wait reaches `AddUnit` as nil. `THeroJoinDlg` reads the level, the name
and the face of the offering hero with no nil test (`aowMapEvents.pas` 676 to 686,
`AoWHeroJoinDlg.pas` 175), and faults the same way on a hero that left play.

**Port.** `JoinEventLog.ListJoinUnits` skips a unit that is no longer in play and drops its bit
from the returned selection mask. The higher bits move down one place, so each listed unit keeps
its own selected state. With every unit in play the mask is the stored selection. The hero join
dialog's `ValidateJoin` also needs the offering hero in play. A log whose hero left play hides the
dialog, as any invalid log does, and Accept no longer reads the gone hero's location. A hidden first
entry still makes the window visible, and the dialog closes on its first draw, as any invalid log's
does. A replacement entry whose validation fails does not re-show a visible dialog after the hidden
handler has cleared the join event. The differences are only where the original faults.

| layer | handling |
|---|---|
| product tests | `JoinUnitListTests.AGoneUnitIsSkippedWithItsSelectionBit` lists ids 21 to 24 with 22 gone and selection 0b0110, and reads units 21, 23, 24 with mask 0b010. `WithEveryUnitInPlayTheSelectionIsTheStoredOne` keeps mask 0xFF. `AHeroJoinWithItsHeroGoneHidesTheDialog` updates a hero join dialog whose hero is not in play and the window hides. `AHeroJoinWithItsHeroInPlayIsValid` keeps it valid with the hero registered. `OriginalDialogBugTests.HeroJoinDoesNotShowAClearedEventAfterAFailedReplacementLookup` starts with a visible dialog and checks that a failed replacement lookup leaves it hidden |
| oracle, scenarios, frames | unaffected. A compared run that reached the difference faults in the original |
| persistence | unaffected. The stored ids and selection are the same |

## 20. Auto in the campaign transfer clears the right-hand selection (issue 507)

**Original.** `TCampaignTransferDlg.AutoBtnClick` (`AoWCampaignTransferDlg.pas` 674 to 679)
calls `AutoSelect`, which clears the selected heroes, items and units and refills them by points
(`Diplomacy.pas` 1944 and 2065). The right-hand selection stays. `RemoveBtnClick` (line 569)
then reads the old slot in the refilled list. `TIntegerList.Get` returns the default 0 past the
count, so on a shorter list Remove deletes hero, item or unit 0, which the player did not choose,
or does nothing when 0 is not selected. On a list as long or longer it removes what now sits in
the old slot. The update handlers keep the old slot checked.

**Port.** `CampaignTransferDialog.AutoBtnClick` clears the right-hand selection after the
refill. Remove after Auto does nothing until the player selects again. The left-hand selection
indexes the available lists, which Auto does not change, and Add refuses an entry already
selected, so it stays.

| layer | handling |
|---|---|
| product tests | `CampaignTransferAutoTests.RemoveAfterAutoLeavesTheRefilledSelection` selects items 0 and 1, selects item 1 on the right, refills with points for item 0 alone, and Remove keeps item 0 |
| oracle, scenarios, frames | unaffected. The drivers and the headless host call `AutoSelect` on the transfer settings and never press the dialog's buttons |
| persistence | unaffected. The dialog selection is not stored |

## 21. A unit answers invalid for a field with no terrain (issue 501)

**Original.** `TAbstractUnit.ValidTerrain` (`Unit.PAS` 993 to 1003) reads
`MovePointTables[mask][TerrainType, OverlayType]` with no range check. A field with no terrain
stores -1, and the read then takes the byte one row before the selected movement table. The
movement init fills every table with -1 and writes a cost only where a template has one, and the
last terrain row of every template is -1. For every non-empty move set the byte is therefore the
last row of the table before it, -1, and the unit is invalid. For the empty move set the byte lies
before the table array, in unrelated memory, and its answer depends on that memory. The callers that
this change reaches are the army gate of a terrain change (`Army.PAS` 3065) and the army's terrain
notice (`Army.PAS` 730). A crushed hero drops its items, and `TItem.PlaceOnMap` compares the stored
terrain number with the border number (`Army.PAS` 4479), so -1 passes and the field takes the items.

**Port.** `Troop.ValidTerrain` answers invalid for terrain -1 before the table read, for every move
set. A non-empty move set gets the original's answer. The empty move set gets the same answer in
place of the read of unrelated memory. The clear-terrain brush over an army with a walking unit
fails the army gate and keeps the field's terrain. A removal that leaves no terrain under an
activated army marks its units, as the original does for a non-empty move set. The game
crushes them (`Army.PAS` 737 to 781), and the editor keeps them. `Item.PlaceOnMap` compares the
stored terrain number with the border number as the original does, so the items of a crushed hero
land on the empty field.

| layer | handling |
|---|---|
| product tests | `EmptyTerrainNoticeTests.TheClearTerrainBrushWithALandUnitOnTheFieldKeepsTheFieldAndTheUnit` runs the brush with -1 over an army with one walking unit, and the brush keeps grass and the unit. `ARemovalNoticeInTheEditorWithALandUnitOnTheFieldKeepsTheUnit` removes the terrain object under the same army in the editor, the notice carries -1, and the unit stays at its hit points because the editor skips the crush. `FiveSiteTroopDisposalTests.ATerrainLossInPlayCrushesTheWalkingUnitOfTheArmy` re-reads a grass field with no terrain sprite under a play army, and the unit is killed and retired with one crushed event at icon 2. `ATerrainLossInPlayDropsTheItemOfACrushedHeroOnTheField` crushes a hero with an item, and an item sprite on the field holds the item |
| oracle, scenarios, frames | unaffected. No compared run clears the terrain of a field that holds an army |
| persistence | unaffected. The change adds no stored state |

## 22. A panel draw marks children with the owner offset once (issue 532)

**Original.** `TAOWPanel.Draw` adds `FAOWWindow.FWinLeft` and `FWinTop` before it draws children (`AoWPanel.pas` 429 to 431). While that temporary position is in force, the hit test at line 478 calls `InvalidateRect` with the child's draw rectangle. `InvalidateRect` adds `FAOWOwner.FWinLeft` and `FWinTop` again (lines 107 to 109) and tests children against that sum (lines 114 to 118). A child of a panel whose window is not at the screen origin is tested one owner left too far right and one owner top too far down. The later call (lines 486 to 492) restores the stored position first and builds an absolute rectangle, so that call adds the owner once.

**Port.** `Panel.InvalidateRectangle` reads `AbsoluteLeft` and `AbsoluteTop` once and does not change `WinLeft` or `WinTop` (`Panel.cs`). `Panel.Draw` blits with the same absolute origin. Both calls add the owner once. The port does not put the double add back.

| layer | handling |
|---|---|
| product tests | `PanelCoordinatesTests.APanelInvalidateMarksTheChildAtTheSingleAbsoluteOrigin` invalidates a rectangle in a panel whose window is not at the origin. The child under the single-add rectangle is marked for redraw, the child the double add would test there stays drawn, and the panel's stored position stays. `PanelCoordinatesStayFixedAcrossInputWheelAndDrawWhileChildrenSeeAbsoluteOrigin` checks that the child clip in `Panel.Draw` is the single absolute origin |
| oracle, scenarios, frames | unaffected. The choice of which sibling is marked dirty changes no stored state. The frame and oracle comparisons already run against the port after this refactor, and this fix does not move those results |
| persistence | unaffected. A panel position is layout, not a stored field |

## 23. A handler write to a panel position during dispatch is kept (issue 532)

**Original.** `CheckMouseDown`, `CheckMouseUp`, `CheckMouseMove` and `Draw` add the owner position, call the children, then write `FOrgLeft` and `FOrgTop` back (`AoWPanel.pas` 513 to 554, 558 to 597, 600 to 640, and 502 to 503). A child handler that assigns the panel's `WinLeft` or `WinTop` assigns the temporary field, and the restore discards it. The panel's own mouse handler runs after the restore, so a write there is kept. `Setup` and `Update` add the owner only when the owner is itself a panel (lines 314 to 318 and 342 to 346).

**Port.** The panel keeps its stored `WinLeft` and `WinTop` through dispatch. A handler that assigns them assigns the stored position, and the assignment remains. The census of issue 532 found no handler that assigns a panel position from inside that child call. `MultiWinUpdate` assigns `GamePanel.WinTop` and `BottomPanel.WinTop` from the multi window's own update (`AOWMultiWin.pas` 112 to 119), outside the temporary add, and both sides keep that write.

| layer | handling |
|---|---|
| product tests | `PanelCoordinatesTests.AChildHandlerWriteToThePanelPositionDuringDispatchIsKept` moves the panel from a child mouse handler during dispatch, and the new position stays after the call. `PanelCoordinatesStayFixedAcrossInputWheelAndDrawWhileChildrenSeeAbsoluteOrigin` reads the panel position from child mouse and draw handlers, and it stays the stored position |
| oracle, scenarios, frames | unaffected. No handler assigns a panel position during the child call, so the kept write has no compared input |
| persistence | unaffected. The dialog layout is not stored |

## 24. A queued event log callback receives its own log (issue 520)

**Original.** `TAoWHSMap.ClearExecuteEventLogBuffer` (`AoWHSMap.PAS` 1926 to 1935) calls `Done(GetItem(1)^.Log)` for record 0. `GetItem` reads `FList.List[Index]` with no count test (`EventLog.pas` 300 to 303). `TList.Delete` moves the tail down and leaves the old last slot. A queue of two logs calls the first callback with the second log, then the second callback with its own log. A queue that never held two items reads an unset slot.

**Port.** `ClearExecuteEventLogBuffer` calls each callback with that callback's own log, then deletes the record. A typed callback casts the log it was registered for, and the cast holds.

| layer | handling |
|---|---|
| product tests | `UncheckedBoundTests` queues one log, two logs of one class, and two logs of different classes. Each callback receives its own log and the queue is empty. On main the one-item queue and the second round of two logs throw `IndexOutOfRangeException`, and the two classes throw `InvalidCastException` |
| oracle, scenarios, frames | `check-n8ntt3t8` compared 14 of 14 token traces and 239 of 239 saves. Scenarios kept 92 of 92 states and 92 frames. Frames kept 102 of 102. No trace moved |
| persistence | unaffected. The queue is not stored |

## 25. An area-spell overlay and a flood skip a hex off the level (issue 518)

**Original.** `TGlobalTargetSpell.ShowTargetSelection` (`GlobalTargetSpells.pas` 452 to 455) accepts `X <= Width` and `Y <= Height` and then reads `Level.Field[X, Y]`. `Y = Height`, and the last column of the last row, are past the field array. `X = Width` on an earlier row is the first field of the next row. `TFloodControl.Flood` (`GlobalEnchantmentSpells.pas` 1098 to 1158) walks the neighbours of a water field with no bounds test. From the last row that walk reads `Y = Height`.

**Port.** `ShowTargetSelection` reads a field only when `X` and `Y` are inside the level. `Flood` skips a neighbour that is off the level. A bordered map keeps border on the last row, so a shipped flood does not start there. An unbordered last-row water field no longer reads past the array. The neighbours that are on the level are unchanged.

| layer | handling |
|---|---|
| product tests | `UncheckedBoundTests` calls `HealingShowers.ShowTargetSelection` for every hex number within radius 2 of the last playable row that the inclusive test accepts and that is past the field array. A second test sends the hex numbers at `X = Width` on rows above the last, and a field read there fails the test. `Flood` runs on a level whose last row holds water next to one grass field, with border everywhere else. The grass field gets the one flood record and no border field gets one |
| oracle, scenarios, frames | `check-n8ntt3t8` compared 14 of 14 token traces and 239 of 239 saves. Scenarios kept 92 of 92 states and 92 frames. Frames kept 102 of 102. No trace moved |
| persistence | unaffected |

## 26. Terrain number -1 is impassable at the global move table (issue 518)

**Original.** `TMovePointTable` is `array[0..15, -1..14] of Shortint` (`intf_P1_01.inc` 470). The tables are contiguous. Terrain -1 of a mask above 0 is terrain 15 of the previous mask, at the same overlay. `P2InitializeMovePoints` fills every table with -1. For each entry it then writes the least template cost among the set move bits that is not -1, and it writes nothing when no such cost exists. Terrain 15 of every movement template is -1, so terrain 15 of every filled mask stays -1. `ValidTerrain` and `ExecuteStormDamage` index the global array (`Unit.PAS` 1000 and 1175). `MovePointCost` copies one table onto a local and indexes the local (`Unit.PAS` 1198 to 1203). Terrain -1 of that local is the stack in front of it, not the previous mask. `TArmy.MoveOnMovePoints` does the same with its own local (`Army.PAS` 1450 to 1466). Mask 0 has no previous table. The bytes in front of the global array are not derived.

**Port.** The rule for terrain -1 at the global array lives in two places. `Troop.ValidTerrain` answers terrain -1 through the early return of section 21, for every move set, before it indexes the table. `MovementTables.Cost` returns -1 for terrain -1 when the mask is above 0, and otherwise indexes the table. `Cost` has one caller, `ExecuteStormDamage`. There a unit that keeps a move type after the flying bit is cleared gets the previous mask's border row, impassable, and single damage. A unit whose only move type is flying reaches mask 0, and `Cost` still indexes and throws `IndexOutOfRangeException`. That case is an accepted residual. The original reads the bytes in front of the global array there, and those bytes are not derived. Issue 505, in work elsewhere, lists the sites that read terrain -1 on a field with no terrain and stops on them. `MovePointCost` and `MoveOnMovePoints` still index their local copy. The terrain read that produces -1 is unchanged.

| layer | handling |
|---|---|
| product tests | `UncheckedBoundTests` pins terrain 15 of every mask at -1. A flying and walking unit on a field with no terrain takes single storm damage through `Cost`, where main throws `IndexOutOfRangeException`. A walking unit on a field with no terrain gets `CanPlace` false and no throw. `ValidTerrain_NoMoveTypesAndTerrainMinusOne_ReturnsFalse` answers false for a unit with no move types. `MovePointCost` still throws on terrain -1 |
| oracle, scenarios, frames | The census run `check-uemteb2u` counted terrain -1 at this lookup as 0 across 207 host processes. `check-n8ntt3t8` compared 14 of 14 token traces and 239 of 239 saves. Scenarios kept 92 of 92 states and 92 frames. Frames kept 102 of 102. No trace moved |
| persistence | unaffected. The tables are computed, not stored |

## 27. A throwing AI action is dropped and the turn still ends (issue 516)

**Original.** `TAIExecuter.Process` catches every exception and shows `AI ERROR` (`AI.pas` 1006 to 1008). After the `except` it runs `SynchroniseEnd` and clears `aesExecuting`. The active action stays in place. The next cycle runs it again. A throw that repeats never reaches `EndTurnAIPlayerAction`, and the player's turn does not end.

**Port.** One cycle splits into action code and executor code. Action code is every call from the cycle into an action: `Activate`, `Process`, `Deactivate` and `Dispose` in the Main phase and the Loop phase, and `Process` and `Dispose` of the fallback end turn action below. `AIPlayerControl` catches a throw from each of these calls, and the throw counts as a false return of that call. The current action is cleared in a `finally` wherever an action leaves the control, so a throw never leaves a stale current action.

Everything else in the cycle is executor code, and a throw there propagates. That covers the headless hooks, `GetBusy`, `TokenManager.PlayerReady`, `MoveExecutor.Process` outside its own catches, `SetupProcessPhase` with the action calls inside it (`CreateInstance`, `Setup`, and the `Dispose` of an action that `Setup` refuses), and the executor bookkeeping. Two bookkeeping throws are real. In the simultaneous loop, `GetPlayers(Player).AIControl` raises a null reference when the cycle deactivated the last AI player and the player's `Process` still returned true, because `DeactivatePlayer` then sets `Player` to null. `TokenCyclesCaptured` asserts that the executor still holds the token lock, and an action of that cycle that calls the public `TokenCyclesCaptured` itself makes the executor's own call raise the assertion failure. The executor makes that call only when the cycle drove every player or reached its token cycle count. A cycle that ends on process time makes no second call, and the next capture passes its own assertion. The player-list read after the last driven player does not throw. It wraps to the first driven player. Under the switch it returns player 0, as `TByteList.Get` does (section 30). A propagating throw does not end the turn. `AIExecutor.Process` still runs `SynchronizeEnd` and clears `Executing` in a `finally`, as the original does after its `except`, so the map's synchronize count and the token recorder's origin stay in step. A throw that propagates out of the simultaneous branch skips that cycle's `TokenCyclesCaptured`, so `TokenLocked` and the token executor lock stay held after the frame. The original's `except` skips the same call. The next cycle enters the branch on the held lock and can release it.

A throw in a Main-phase action is a false return. The action is deactivated and disposed on the path `Process` uses when an action returns false (`AI.pas` 505 to 511). Later actions of that phase still run. AutoProduce still runs. EndTurn still runs. The turn ends through `EndTurnAIPlayerAction` when that action runs. A throw in `Activate` drops the action the same way, and a throw in `Deactivate` or `Dispose` still takes the action out of the list. The direct end-turn fallback runs only after a throw in one of these calls, and only when the dropped action was the EndTurn action, or when the action list is empty after the drop. The fallback queues one `EndTurnTokenEvent` the way `EndTurnAIPlayerAction.Process` does. Outside a single process cycle that queues the event. Inside a single process cycle it queues nothing.

A throw in a Loop-phase action is deactivated and left in the list, the path a false return takes (`AI.pas` 538). A throw in its `Activate` leaves it inactive and in the list, and a throw in its `Deactivate` leaves it in the list with no current action. Later loop actions of that cycle still run. The same instance runs again on a later cycle.

The first throw of an action instance shows `AI ERROR` and writes an error log entry. The entry names the player and the location, and it carries the exception object. A later throw of that same instance logs at debug level and shows no dialog. Turn mode builds a new action list at the player's next activation, so the next turn has a new instance and reports again. Simultaneous mode keeps the instances until the day ends. A Loop-phase action that throws on every frame of that day reports once, and the later frames log at debug level and show no dialog. A fault while the report is built or while the dialog shows is caught and logged at error level with both exceptions, and the cycle goes on. The instance counts as reported once the report is attempted.

In Turn mode the later Main-phase actions run in the same activation, and the disposed action does not run again. In simultaneous mode the same drop applies. The other players keep their day, and the dropped Main-phase action does not run on later frames.

The level-0 read in `ValidUpgradeCity` returns false and does not throw. This rule covers any later throw, including the production-level write above 4 that still uses the direct index.

| layer | handling |
|---|---|
| product tests | `AIUncheckedIndexTests`. `AThrowingActionLogsTheExceptionAndEndsTheTurn` pins a Main-phase throw: the action leaves the list, a later action still runs, the turn ends through EndTurn, one error entry carries the exception and one dialog is shown. `AThrowingEndTurnActionAloneEndsTheTurnThroughTheFallback` and `AThrowingActionAloneEndsTheTurnThroughTheFallback` each read one end turn token from the fallback. `ALoopActionThrowLogsOnceAndStaysInTheList` is the pin of the once-per-instance report: the same instance throws on two cycles, stays in the list, and logs one error and one debug entry with one dialog. `ALaterLoopActionRunsAfterAThrowingOne` runs the next Loop action in the same cycle. `AnActionWhoseActivateThrowsIsDroppedAndTheCycleCleansUp` and `AnActionWhoseDeactivateThrowsIsDroppedAndTheCycleCleansUp` drop the action, run the later actions, end the turn, and read `Executing` clear and the synchronize count back. `AFaultingDialogStaysInTheCycle` logs the dialog fault with both exceptions and ends the turn. `AMainActionWhoseDisposeThrowsAloneEndsTheTurnThroughTheFallback` takes an action out of the list after its `Dispose` throws and reads the fallback token. `ALoopActionWhoseActivateThrowsStaysAndALaterActionRuns` and `ALoopActionWhoseDeactivateThrowsStaysAndALaterActionRuns` keep the throwing Loop action in the list and run the next one |
| oracle, scenarios, frames | unaffected. The compared starts do not throw from an AI action |
| persistence | unaffected. The catches write no save field |

## 29. A throwing combat token ends instead of retrying (issue 534)

**Original.** The ranged token `TCAbRangedTE.Execute` starts at `Result := erRetry`
(`CombatTE.pas` 943). The three move tokens start at `Result := msMoving`
(`TCombatMoveTE.DefaultMove` line 338, `TCMeleeMoveTE.LastMove` line 460,
`TCAbTouchMoveTE.LastMove` line 640). The move executor maps `msMoving` to a retry. The states
from line 351 to 1369 catch every exception, call `MessageBox` with "Error during Token ...",
and leave that starting result in place. The executor keeps the event and runs it again. A
throw before the state increment repeats the same state, and each pass opens the dialog again.

**Port.** Each of the four tokens has one failure end. Every failing path takes it, the inner
catches and the outer catch alike, and that end runs exactly once. An arithmetic overflow
keeps the pass C warning and the caller retries, and that path skips the failure end. The
failure end logs the original exception at error, shows the original dialog once for that
call, and sets `Done`. The three move tokens set `MoveStatus.Done`, and the move executor
maps that to `ExecuteResult.Done`. The caption and the dialog text are built inside the
failure end, so a throw while formatting them leaves the original exception on the error log.
A later catch in the same call logs at debug and shows no second dialog.

The failure end runs the same cleanup the normal `Done` end runs, through one shared local
function. The result is set to `Done` before the log, the dialog and the cleanup, so a throw
in the failure end still ends the token. Each cleanup step runs on its own. A throw in one
step is logged at debug and the later steps still run. A failed token spends the unit's
activation in all four files before that cleanup. Move points go to 0, as a strike that
finished does. The combat move failure end also cancels the sprite move, so `Moving()` is
false afterwards.

Issue 559 splits the enabled read from the cleanup. The selection step reads `GetEnabled` apart from the writes that follow it. When the read
answers, the failure end keeps the original normal-end gate. Melee (`CombatTE.pas` 563 to 572)
sets move points to 0, unselects, and stores the last hex when the unit is the current combat
player. A disabled unit skips that block. The original melee gate does not clear the selected
ability or the selected spell. Touch (902 to 913) sets the action to move, clears the selected
ability, sets move points to 0, unselects, and stores the last hex for the current combat
player. A disabled unit skips that block. The original touch gate does not clear the selected
spell. Ranged (1356 to 1366) frees the sound outside the gate. An enabled unit clears both
selection fields, unselects, and stores the last hex for the current combat player. A disabled
unit or a nil unit skips that block. The original ranged gate does not zero move points. Combat
move (442 to 447) stores the last hex only when the unit is enabled and is the current combat
player. A disabled unit, and an enabled unit of another player, skip the store. The original
combat-move gate does not unselect and does not clear the two selection fields. The port spends
the activation in a separate step in all four files.

A throw from `GetEnabled` on the normal end leaves. A throw from `GetEnabled` on the failure
end clears both selection fields, stores the last hex when this unit is the current combat
player, and then unselects. The store runs before `Unselect`. A throw from the store, including
an empty player list, leaves `Unselect` uncalled. A throw from `Unselect` leaves the last hex
already stored and both selection fields already clear, and that `Unselect` exception is the
one `RunStep` logs. The caller then skips the original gate. A null unit skips the step. The
throw path writes the two selection clears even where the original gate does not.

Assigning the hex sprite map does not clear the per-game failure log. A game load
(`LoadHsm` after activation, and `InstallReadMap`) and a new map (`NewHsm`) call
`NoteInstalledGame`, and that call clears the log. The next failure of a site logs at error
again. `NewHsm` has no caller in the product. It still counts as a game start. A detached
read restores the installed map and leaves the log in place. The file dialog's campaign
preview is one such read. Production code does not install a map through the `GameEngine`
`HexSpriteMap` setter. That setter is `internal` and forwards to `SetHexSpriteMap`.
`SetHexSpriteMap` stays public and does not clear the failure log. Tests assign a map through
the internal setter without clearing the log.

The failure end releases what the token created in this call and has not executed. Each held
combat action and each held strike is released once, by the code that owns that hold, and the
hold is cleared at the release. The owner is the only release of that hold. Effects the ranged
token created in this call that have not run are removed. `ReleaseCreated` also clears
`CombatAction` on every effect the state 1 walk touched whose action this call is releasing.
An effect walked by an earlier call keeps its action when this call is not the one releasing
it. A state 1 failure leaves effects from earlier calls to finish their flight. Damage and mana
that already applied stay applied.
A ranged state 1 throw in the middle of the walk keeps the strikes already applied and loses
the rest. A touch round attack keeps a neighbour strike that already applied. A combat move
free strike keeps the visuals already shown, and damage that `EndStrike` left unapplied is lost.

Two residuals stay. A touch possess that succeeds and then throws on a bad graphics index
leaves the possessed unit's sprite on the hex. A step that ends after `StepUp`, when
`StepBack` never runs, leaves the step offset on the sprite, and the logical hex stays
right. The emulation switch stays off. The endless dialog is the bug this change fixes.

| layer | handling |
|---|---|
| product tests | `TokenEventFailureTests.ASpellPastTheTableLeavesTheQueueAfterOneDialog` builds a ranged token with spell id 10000, runs the executor at most four times, and reads an empty queue, one dialog "Error during Token Start", one error log 35521 whose exception is `IndexOutOfRangeException`, move points 0, and an empty effect list. `AMeleeOuterCatchSpendsTheActivationAndReleasesTheStrike` throws from `ExecuteStrike` through the outer catch and reads move points 0, a released strike, and a disposed melee round. `ACombatMoveThrowMidStepClearsMoving` throws on the second step and reads `Moving()` false and move points 0. `ACleanupThrowLogsOnceAndSpendsTheActivation` throws again inside the cleanup and reads one dialog, one error 35521, one debug 35522, and move points 0. `ARepeatedDialogSiteLogsTheFirstErrorAndTheRepeatAtDebug` enters one dialog site twice and reads error 35521 then debug 35522. `AnExecutedMeleeStrikeStaysInTheLogbookWhenALaterCallThrows` and `AnExecutedMeleeStrikeStaysInTheLogbookWhenUnselectThrows` read refcount 1 on a logged strike. `ATouchFailureAfterTheActionIsCreatedReleasesIt` reads a released touch action. `TwoFailedTokensEachLogAtError` records at debug and reads two error logs 35521 and zero debug logs 35522. `AGameLoadLogsTheFirstFailureOfASiteAtErrorAgain` reads error, debug, debug after the map is assigned, then error after a game load. `ARunningGameKeepsTheSiteGuardAcrossADetachedRead` reads error, debug, then debug after a detached read restores the running map. `AMeleeGetEnabledThrowClearsTheSelection`, `ATouchGetEnabledThrowClearsTheSelection`, `ARangedGetEnabledThrowClearsTheSelection` and `ACombatMoveGetEnabledThrowClearsTheSelection` each throw from `GetEnabled` on the failure end and read both selection fields at -1, the last hex stored, and one debug 35522 whose exception is `InvalidOperationException`. `BattleAIOverflowShapeTests.RangedExecuteOverflowWritesTheWarningAndANullUnitReachesTheDialog` reads `Done` for the null unit, an error log for that dialog, and `Retry` for the overflow |
| oracle, scenarios, frames | unaffected. A compared run does not throw inside a combat token. A throw in the original repeats the dialog, so a compared run that threw does not finish |
| persistence | unaffected. The change adds no stored state. The live queue drops an event only when that event throws |

## 30. The AI executor wraps its driven player list (issue 510)

**Original.** `TAIExecuter.Process` steps to the next driven player in simultaneous mode and wraps with `if Index > FPlayers.Count then Index := 0` (`AI.pas` 997 to 999). After the last driven player the index equals the count. The test does not wrap. `TByteList.Get` returns the default 0, so player 0 takes the next cycle when that player is not in the list. The next step finds `IndexOf(0)` equal to -1 and returns to index 0. The read does not throw.

**Port.** The same step wraps when the index has passed the last driven player, and the next cycle runs the first player in the list. An empty list keeps the player `DeactivatePlayer` already cleared. A player that removes itself during its cycle is absent from the driven list, and the next step starts again at the first driven player. The original does the same, and both switch states keep that step. Under the switch the index that equals the count stays unwrapped and the read returns player 0.

The loop runs only in simultaneous mode, and only while the driven list is not empty at the start of the cycle. Turn mode does not enter it. The two rules pick different players when the list is not empty and its first entry is not 0. A new day activates the non-human players from index 0 upward. Player 0 is the independent player and is playing, so the list starts at 0 and both rules pick player 0. The rules differ once the independent player is not the first driven player.

The oracle scenario starts are turn-mode games. The campaign starts `campaign_transfer`, `campaign_victory` and `campaign_heroes` store Turn on the map and on the campaign. A campaign that already has a completed scenario keeps that stored mode. None of these starts enter the simultaneous loop.

| layer | handling |
|---|---|
| product tests | `AIUncheckedIndexTests.TheSimultaneousLoopWrapsToTheFirstDrivenPlayer` drives players 1 and 2, both busy, so the second advance is the step after the last driven player. With the switch off the next player is 1. With the switch on the next player is 0, and 0 is not in the driven list. `Issue510PathTests` adds one driven player, the cycle after that player 0 read, a player removed during the cycle, a player added during the cycle, an emptied list, and a player that removes itself. Each row runs with the switch off and on |
| oracle, scenarios, frames | unaffected. The compared starts are turn mode, so the simultaneous loop does not run |
| persistence | unaffected. The change adds no stored field |

## 31. An empty local human list does not seat the independent player (issue 510)

**Original.** The turn start and the simultaneous start read `LocalHumanPlayers[0]` with no range test (`PlayerC.PAS` 773, 813, 1376, 1610, 1641 and 1642). `TByteList.Get` on an empty list returns 0. The game seats the independent player. The simultaneous new-map path then asserts that the seated player is not independent (`PlayerC.PAS` 1584). The password check on a simultaneous loaded map reads the same slot twice (1641 and 1642). The setup screen refuses a game with no human (`AoWSetup.pas`, `GetPlayerSetupValid`). A loaded map with no human, and a campaign scenario whose only human was turned into a CPU, still take the read. The token log reads the same slot for the local player line and the race line (`AoWHSMap.PAS` 1458 and 1460) when token logging is on.

**Port.** An empty list leaves the seated player as it stands, and the simultaneous assert does not run. The password check does not read the independent player's settings. The token log omits the local player line and the race line. Under the switch the empty read still seats player 0, the assert still runs, and the password check still reads player 0. The token log names player 0 on the local player line, and the race line faults into the catch, as it did before this change.

A hot-seat start has more than one local human, so activation forces turn mode and the turn start sets the combat-request flag. That branch seats nobody from this read. A played play-by-email start has human players and is email, so it takes the same branch. Driving human seats from the headless host keeps the human type, so the list stays non-empty. The compared runs that do take the read are the all-CPU turn starts. Every prepared oracle scenario is one. `campaign_transfer` turns the only human seat into a CPU after setup and then starts the next scenario in the campaign's stored Turn mode, so that start takes the read too.

| layer | handling |
|---|---|
| product tests | `EmptyLocalHumanTests`. `AnEmptyLocalHumanListLeavesTheSeat` leaves player 1 seated in turn mode and in simultaneous mode when the switch is off, and seats the independent player when the switch is on. `ALocalHumanIsSeated` seats the one local human in both modes, and the simultaneous assert passes. `TheSimultaneousAssertRunsOnlyForASeatedLocalHuman` leaves an empty list seated on the independent player. The assert throws under the switch and does not throw with the switch off. `Issue510PathTests` drives the same seat through an all-CPU single-computer map start, the simultaneous password check and the token log, in both switch states |
| oracle, scenarios, frames | emulated. The comparing hosts set the switch, so an all-CPU turn start still seats player 0. The game and the playtests run without the switch and leave the seat |
| persistence | emulated. The seated player is a runtime field set in the `GameMap` constructor to player 1 (`GameMap.cs` 62) and in the original constructor to 1 (`AoWHSMap.PAS` 379). It is not saved. Compared runs re-derive it at each load, and under the switch the derived seat is player 0 |

## 33. AI research checks research prices and mana returns use mana weights (issue 517)

**Original.** `TAutoProduceAIPA.ExecuteResearch` checks the production gold and mana prices before
starting research, then charges the research prices (`AI.pas:1278-1284`). A research whose production
price exceeds the pool is refused even when its research price fits. `TAIBudgetManager.ReturnFromBudgets`
weights each budget's mana return by its reserved gold and divides by total reserved mana
(`AI.pas:1906-1911`). A budget with mana but no gold can retain its mana while gold in another budget
drives the distribution.

**Port.** `AutoProduceAIPlayerAction.ExecuteResearch` checks and charges the research prices.
`AIBudgetManager.ReturnFromBudgets` weights the mana return by reserved mana. Under the gate's emulation
switch (`AOW_EMULATE_ORIGINAL_BUGS=1`, `GateSwitches.EmulateOriginalBugs`) both original rules remain.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.ResearchAffordabilityUsesResearchPrices` refuses the original's production-price check and accepts the research-price check under the two switch states. `ManaReturnsAreWeightedByReservedMana` pins a mana-only budget beside a gold-only budget under both states |
| oracle, scenarios, frames | emulated. Transporter research and reservation validation are live AI paths whose expenses affect later choices and the random stream |
| persistence | unaffected. The change adds no stored state |

## 34. Transport continuation uses the next gap and a discarded move fails its units (issue 517)

**Original.** After the fast transport-path search succeeds, `TAIMoveControl.ProcessTransporterCanMove`
sets the next destination to `FTransportSource`, repeating the first gap. The exact-path branch uses
`FTransportDestination` (`AIGroup.pas:4092-4097` and 4115 to 4119).
`TAIMoveControlSettings.Clear` clears Y of `FTransportDestination` while the other transport locations
clear X (`AIGroup.pas:3860-3864`). `TAIMoveExecuter.ProcessExecuteMoves` skips the unit-status update
when `RetrieveArmy` finds no source army, then discards the move in both the single-move and
simultaneous-move branches (`AIGroup.pas:6198-6227`). Its units stay Queued.

**Port.** The fast continuation selects `TransportDestination`, and reset clears its X. A missing source
army marks the queued unit entries Failed. The single-move branch also sets the executor status to
Failed, matching a move-start failure. Under the gate's emulation switch the first source is repeated,
reset clears Y, and discarded entries stay Queued.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.TheNextTransportGapUsesItsOwnDestination` drives `ProcessTransporterCanMove` and reads the next path destination under both switch states. `MoveSettingsClearTheTransportDestinationX` pins reset under both states. `AMissingSourceArmyFailsItsQueuedUnits` covers one move and a simultaneous pair under both states |
| oracle, scenarios, frames | emulated. Transport path costs, stale move settings and discarded queued moves can change later AI state |
| persistence | unaffected. These move controls are runtime state and add no stored state |

## 35. Production priority, upkeep and candidate draw count their own values (issue 517)

**Original.** `TAIGroupProductionControl.UnitProductionPriority` exits with its initial -1 when a unit
covers a needed damage type (`AIGroup.pas:2494-2499`). `AddProduction` first adds the production's gold
and mana prices to their totals, then assigns upkeep as that total price plus the new upkeep
(`AIGroup.pas:2586-2590`). `Process` passes the last eligible zero-based candidate index to `Random`,
excluding the last candidate (`AIGroup.pas:2791-2798`).

**Port.** A per-type match continues to the roster priority. Upkeep accumulates only upkeep. The random
draw receives the eligible candidate count, the last index plus one. Under the gate's emulation switch
the original early return, price-based upkeep and excluded last candidate remain.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.AUsefulPerTypeProductionCandidateGetsItsPriority` pins a Fire-strength candidate under both switch states. `ProductionUpkeepAccumulatesOnlyUpkeep` adds two productions and pins both upkeep totals under both states. `ProductionRandomDrawIncludesTheLastCandidate` drives the production `Process` loop with three candidates and a seed that selects the last eligible candidate under the fix and the middle candidate under emulation |
| oracle, scenarios, frames | emulated. Candidate priority, upkeep reservations and the random draw change production and later game state |
| persistence | unaffected. The change adds no stored state |

## 36. Cooperation includes the first group and compares both advantages (issue 517)

**Original.** `TAIGroupCooperationControl.GetCooperateMoveDays` starts its loop at slot 1 and skips the
first group (`AIGroup.pas:2856-2864`). `ValidCooperationGroup` compares `Advantage1` with itself and
therefore always selects `Advantage2` (`AIGroup.pas:2981-2984`).

**Port.** Move days include every cooperating group. The validity test takes the greater of the two
advantages. Under the gate's emulation switch the first group is skipped and the second advantage is
selected.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.CooperationMoveDaysIncludeTheFirstGroup` pins one group's move days under both switch states. `CooperationUsesTheStrongerAdvantage` drives `ValidCooperationGroup` with each advantage greater in turn under both states |
| oracle, scenarios, frames | emulated. Cooperation time and acceptance change target priority, group membership and later state |
| persistence | unaffected. The change adds no stored state |

## 37. Per-type strength requirements reach all three AI controls (issue 517)

**Original.** Recruitment, production and cooperation each copy only their scalar strength request to
the remaining scalar on activation (`AIGroup.pas:2268-2274`, 2654 to 2660 and 2932 to 2938). Their
per-type remaining arrays never receive the requested values. Recruitment reset clears its scalar a
second time instead of the requested array (`AIGroup.pas:2254-2255`). Production and cooperation clear
the requested array, but all three leave the remaining array untouched across reset.

**Port.** Each reset clears the requested and remaining arrays. Each activation copies the requested
array to the remaining array. This covers recruitment, production and cooperation, the complete sibling
family. Under the gate's emulation switch the original reset and activation state remains.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.PerTypeRecruitmentRequirementsResetAndReachActivation`, `PerTypeProductionRequirementsReachActivation` and `PerTypeCooperationRequirementsReachActivation` pin reset carryover, activation and completion under both switch states |
| oracle, scenarios, frames | emulated. Per-type requirements change recruitment, production, cooperation and target readiness |
| persistence | unaffected. These controls are runtime state and add no stored state |

## 38. Zero-move groups no longer fault target evaluation (issue 517)

**Original.** `TAIGroupTargetSelector.ValidateTargetOverlap` divides by the other group's and the
current group's `GetMovesMin` without a zero guard (`AIGroup.pas:3107-3117`).
`GetTargetSetupPriority` also divides by `GetMovesMin` without a guard (`AIGroup.pas:3195-3197`). A
group whose every unit has zero moves faults the original.

**Port.** Target setup reads the raw target move points. A positive distance at zero moves produces an
unreachable day count, and target priority returns `int.MinValue`. A non-positive distance produces zero.
Overlap reads the remaining distance after subtracting the current group's remaining move points. It uses
`days < otherDays`, equivalent to the original `days + 1 <= otherDays` without overflowing the unreachable
count. A zero-move other group does not block a target, and a zero-move current group does not claim a
distant overlapping target. Every later priority adjustment preserves the unreachable rank. No penalty or
bonus applies to it, so it sorts below every reachable target at every sort and is chosen only when no
reachable target is valid. Target sorting compares priorities without subtraction. Distance zero stays
reachable and takes the normal computation, including transport, existing-target and overlap adjustments.
For every nonzero move count, priority uses the original truncating division with no ceiling adjustment.
The emulation switch stays off because the original faults where the behavior differs.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.TargetPriorityWithZeroMovesIsUnreachableAtAPositiveDistance` covers the unreachable priority at positive distance and the normal priority at distance zero. `ZeroMoveTargetSetupSortsTheUnreachableTargetLast` drives activation with a reachable target beside an unreachable one. `ZeroMoveTargetProcessKeepsTheUnreachableRank` drives completed cooperation, complete recruitment and a production day penalty with and without a reachable target, and checks both the preserved rank and the selected target. `TargetPriorityTruncatesDaysWithoutRoundingThemUp` pins negative moves and points. `TargetOverlapTreatsAZeroMoveGroupAsUnreachable` covers a zero-move other group, a zero-move current group and the original result for non-positive current points |
| oracle, scenarios, frames | unaffected. The port differs only where the original faults on a zero-move group |
| persistence | unaffected. The change adds no stored state |

## 39. Target trimming keeps exactly the configured limit (issue 517)

**Original.** `TAIGroupTargetSelector.Activate` deletes targets down to index `FTargetLimit + 1`
(`AIGroup.pas:3257-3259`). Indices zero through `FTargetLimit` remain, so the list holds limit plus one
targets.

**Port.** `TrimTargetsToLimit` deletes from the last index down to the limit index, leaving exactly the
configured number. Under the gate's emulation switch it leaves limit plus one.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.TargetTrimmingKeepsExactlyTheLimit` drives target `Activate` with four targets and a limit of two under both switch states |
| oracle, scenarios, frames | emulated. The extra target can change later target selection |
| persistence | unaffected. The change adds no stored state |

## 40. Wander resume accepts a target in column zero (issue 517)

**Original.** `TAIGroupWanderControl.Process` resumes a mode-1 target only when its X is above zero
(`AGCPlugins.pas:358-364`). A reachable target in column zero is redrawn every turn.

**Port.** The resume test accepts X equal to zero. Under the gate's emulation switch column zero is
redrawn as in the original. `StrategicMap.CenterOnLeader` (`AoWHSMap.PAS` 3103) uses the same test,
so a leader in column zero centers the view (`OriginalBugs521Tests.ALeaderInColumnZeroCentersTheView`).

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.WanderResumeAcceptsColumnZero` drives the wander `Process` state selection for columns zero and one under both switch states. `OriginalBugs521Tests.ALeaderInColumnZeroCentersTheView` pins the view for columns zero and one under both switch states |
| oracle, scenarios, frames | emulated. Redrawing a target consumes the random stream and changes independent-group movement |
| persistence | unaffected. The change adds no stored state |

## 41. A postmortem save and a fault border after an ignored input exception (issue 528)

**Original.** `TApplication.HandleException` catches an exception that leaves an event handler, shows a message, and the application keeps running. It writes no save for that exception and it draws no border.

**Port.** The playable SDL host catches at `SdlDisplayHost.PumpEvents`, one level above the combat token catch and the AI action catch. One drain writes one postmortem and shows one message. A second throwing event in that same drain logs at error, keeps the fault mark, and writes no second file and shows no second message. A throw inside the save, the message or the logger is logged and does not leave the handler. The file sits under the user directory in `Postmortem`, in the own save format. It is never a player's save and never the autosave. A campaign postmortem writes the campaign and leaves the live campaign stream bytes, the stream position and the modified flag as they were, on success and on a throw. The map image is built in another stream. With no strategic map, the file gets the bytes already in the stream. A save of the map or the campaign through `SaveHsm` or `SaveCampaign` that then fails puts the modified flag back to the value it had before that save. A successful player save and a successful autosave still end with the flag clear. The synthetic move that `CustomDisplay.UpdateFrame` sends when the pointer leaves the surface goes through the same handler call. `InputMapper.Leave` clears the inside mark before the sink call, as `Motion` does. The frame step `MainForm.DisplayUpdateFrame` marks the fault before it shows its existing frame message when `NewFrame` throws, and it writes no postmortem. From the first ignored exception until the process ends, the host draws a 2-pixel flashing red border on the presenter, over the frame and outside the game surfaces. A later player save in that process logs one warning that the game state is not known to be valid. A nested library save inside that action does not log the warning again. A stored file name on the exit prompt and on the save dialog, when expansion refuses it, stays the unexpanded name, with no postmortem and no fault mark. A stored map or campaign name on the load dialog, when expansion refuses it, stays the unexpanded name. The compare reads it as a different file and the load goes on, with no postmortem and no fault mark. A PBEM exit that cannot save its stored name shows the same save warning as its dialog twin and does not exit. A direct exit save records whether the game exited inside the try, shows that warning in the catch, and invokes the exit callback once after the try. The exit completions take that callback into a local and clear the field before the invoke, so a throwing continuation leaves no callback set. The test hosts and the headless host leave the exception uncaught.

| layer | handling |
|---|---|
| product tests | `RefusedNameTests` checks the query failure values and the read and write exceptions on the layered service and on `PhysicalFileSystem`, and it names the platform. A write of a drive other than the virtual drive throws `UnauthorizedAccessException`. A refused link returns the failure value on Linux. `ExtractRelativePath` returns the destination for a refused name. An extended path to a real file is found on Windows. `FileDialogPreviewErrorTests` types `ab:c` and a foreign drive into the three save branches and keeps the dialog. A failed exit save shows the save warning, keeps the modified flag, and a second exit still prompts. A campaign postmortem leaves the live stream bytes and position, including a writer that throws and a campaign with no strategic map, and it leaves the modified flag set. A refused stored name stays in the exit prompt and in the save dialog. A refused stored map or campaign name on the load dialog compares as a different file and the load goes on. A failed PBEM exit shows the save warning and does not exit. A throwing exit continuation after a successful save runs once, shows no warning, and leaves the callback clear. A throwing leave notice keeps the pointer outside. A throwing frame message still marks the fault. `InputExceptionTests` raises from a click, checks the log, the postmortem file, the message and the next frame, including a save that throws, two queued throws in one drain, a synthetic leave, and a captured frame with no border before the fault. A read of the presented pixels finds no red edge before the fault and a red edge after it. `InputFaultHostTests` treats a refused command line as a missing file and marks a frame exception without a postmortem. A throwing mouse release clears the selection rectangle. `InputBookkeepingTests` keeps the pointer, the double-click mark and the press after a throwing handler. `InputDispatchFailFastTests.AHeadlessWheelLeavesAThrowingHandlerUncaught` and `InputExceptionTests.ATestHostLeavesAThrowingClickUncaught` pin the fail-fast hosts. `AtomicReplacementTests.ASaveAfterAnIgnoredExceptionLogsAWarning` reads the later-save warning and the quiet postmortem write. `APlayerSaveLogsTheLaterSaveWarningOnce` logs that warning once when a player save also writes a library |
| oracle, scenarios, frames | unaffected. The compared hosts stay fail-fast. A frame capture reads the back surface, and the border is drawn after that copy |
| persistence | The postmortem file is an extra own document in its own folder. It is not a stored field of a player save. A later save writes the same bytes and adds one log line. A campaign postmortem leaves the live campaign stream bytes, the stream position and the modified flag unchanged. A failed save of the map or the campaign through `SaveHsm` or `SaveCampaign` restores the modified flag. A successful player save still clears it |

## 42. The realm hero scroll moves all three hero columns (issue 538)

**Original.** `TRealmWin.HeroVSBChange` writes the place-name list's offset beside the health and
level offsets (`AoWRealm.pas` 841 to 847). The hero names stay while their values move, and the
place names move without their actions.

**Port.** `RealmWindow.HeroScrollBarChange` writes `HeroNameList.ListOffset` and leaves
`PlaceNameList.ListOffset` alone. This changes presentation only.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.HeroScrollMovesTheThreeHeroColumnsAndLeavesThePlaceColumn` fills six single-hero armies and checks all four offsets |
| oracle, scenarios, frames, persistence | unaffected: no compared result reads a dialog list offset |

## 43. A list translation drops every carriage return beside a line feed (issue 526)

**Original.** `TTranslateTextStream.TranslateStrings` (`Army.PAS` 5614 to 5644) splits a translation on `<eol>` or a line feed. After it copies the line in front of a line feed it runs `if (Length(S) < LineFeed + 1) and (S[LineFeed + 1] = #13) then Inc(LineFeed)`. `Pos` never returns a line feed past `Length(S)`, so the comparison is true only when the line feed is the last character. A Delphi string is 1-based and null-terminated. With range checks off, `S[Length(S) + 1]` reads the terminating zero. That byte is not a carriage return, so the increment never runs. A carriage return before the line feed stays inside the copied line. A carriage return after the line feed is not consumed, because the comparison is false whenever another character follows and the `and` then skips the index.

`IvCustomTranslator.Split` splits a form list on `<eol>` or a line feed. The copy stops at the character before the line feed, so a carriage return before it stays in the line. The next copy starts at the character after the line feed, so a carriage return there stays at the start of the next line. The `<eol>` copy does not drop a carriage return.

**Port.** Both splitters use one rule. A line feed together with every carriage return directly before it and directly after it is one break. A lone carriage return that touches no line feed stays in the text. The `<eol>` branch is unchanged. The read stays inside the string.

The German language-frames host loads `Release.mld` entry 313. That fixture sets registry `Language` to 2 and starts a new game, and `InitializeHexSpriteSet` loads `Release.hss`. Entry 313 in the German column holds four carriage-return line-feed pairs in the middle of the help text. No fixture opens the Help window. The map save does not hold those lines. No compared result reads the loaded text.

Italian entry 778 of `Release.mld` ends with a carriage return and a line feed. On main the indexer throws there. `TreeReader.ReadObject` goes on when the load has no error handler, so `LoadHss` returns. The line in front of that line feed is already in the list, with the carriage return still on it, and the visit stops on that item.

The installed dictionaries that reach the line-feed branch are `Release.mld` entry 313 (German and Spanish, carriage return in the middle), entry 763 (Spanish, carriage return in the middle) and entry 778 (Italian, carriage return at the end). `ResStr.mld` entry 239 in French is the single string `Caverne` followed by a carriage return and a line feed. Resource strings go through `TranslateString`, which does not split. No list translation in the English or French columns of the game dictionaries contains a line feed. `AoW.mld`, `Campaign.mld`, `CampMaps.mld`, `CustMaps.mld` and `AoWSetup.mld` have no carriage return or line feed in any column. `AoWEd.mld` entries 597 and 598 carry carriage-return line-feed pairs in the native memo text and empty translations, so `Split` does not run. The game does not load that dictionary.

| layer | handling |
|---|---|
| product tests | `TranslateTextStreamTests` pins the break on both splitters, including every carriage return directly beside a line feed, a lone carriage return, and an unchanged `<eol>` branch. `InstalledDictionaryLineFeedsDropTheAdjacentCarriageReturn` pins each installed column's line count and the absence of carriage returns. `ItalianGamePackLoadSplitsEntry778WithoutATrailingCarriageReturn` loads the installed scenario set in Italian, reads entry 778, and checks that a `TextControl` item after that entry is translated. `AFailedPackLoadRestoresTheHostGlobals` checks that a thrown load restores the globals the fixture changed |
| language-frames | unaffected. The German host loads entry 313 and no compared result reads those lines |
| frames, oracle, scenarios | unaffected. Those fixtures leave the language at English, and no English list translation contains a line feed |
| persistence | unaffected. The help lines are filled in at load and are not a field of the map save |

## 44. A field with no terrain is not a warp destination (issue 548)

**Original.** `TTornado.CalculateWarpLocation` reads `Cost[TerrainType, OverlayType]` one byte into the army move table (`GlobalTargetSpells.pas` 1823 to 1844). Terrain -1 with overlay -1 is byte offset -16, in front of that local table. `TWarpParty.CalculateWarpLocation` indexes the army table at the field terrain (`GlobalSpells.pas` 660). A blank field is also the row of a move point table in path finding (`MoveT.PAS` 299 and 1443) and in the combat and strategic callers that take a field's terrain as the row. The original reads memory in front of those tables. That byte is not derived.

**Port.** `Tornado.SpellTableCost` returns -1 when the terrain is below 0, and the warp walk does not add that field. An offset at or above 256 still returns 0. `WarpParty.CalculateWarpLocation` treats a terrain below 0 as impassable and does not add the field. `MovePointTable.CostOf` returns -1 for a terrain outside 0 to 15, including the byte value 255 that a store of -1 keeps, and reads the same entry as the indexer for a terrain of 0 to 15. The field-terrain reads of a move point table use it, so a blank field is impassable. A caller that adds a penalty keeps a negative cost and does not add to it.

| layer | handling |
|---|---|
| product tests | `BlankTerrainIndexTests.TornadoSpellTableCostRejectsABlankField` reads the spell cost of terrain -1 and overlay -1 and gets -1. On main that read throws `IndexOutOfRangeException` at `MovePointTable.AtOffset`. `TornadoWarpFindsNoLocationOnABlankMap` walks from an army whose first in-bounds hex has no terrain, and the location is none. `WarpPartyFindsNoLocationOnABlankMap` does the same for Warp Party. `MoveControlTreatsABlankFieldAsImpassable` reads the path cost of a blank field and gets -1. `CostOfRejectsByte255` returns -1 for terrain 255. `CostOfMatchesTheIndexer` reads the same entry as the indexer for every terrain 0 to 15 and every overlay. `TornadoKeepsAGrassFieldBesideBlankFields` and `WarpPartyKeepsAGrassFieldBesideBlankFields` still take a grass field that sits next to blank fields. `CombatFireOnABlankHexStaysImpassable` does not enter a blank hex that holds combat fire |
| oracle, scenarios, frames | unaffected. No shipped map has a blank field. A terrain of 0 to 15 keeps the indexed cost |
| persistence | unaffected. The tables are computed, not stored |

## 45. A field with no terrain is not a cave destination (issue 548)

**Original.** `TCave.MoveExclusive` reads the destination cost one byte into the move table (`Cave.pas` 257 to 269). `EnterMovePoints` calls `TArmy.MoveOnMovePoints` on the destination terrain (`Cave.pas` 292). `CanEnterSelection` calls `MovePointCost` and keeps a unit when that cost is within its points (`Cave.pas` 300 to 315). A destination with no terrain is terrain -1. Those reads take the bytes in front of a local table. A bridge exit indexes the far field the same way (`HxBridge.pas` 160). An idle entrance has no destination and the original dereferences it.

**Port.** A destination terrain below 0 is not a candidate. `MoveExclusive` does not call `ExecuteExternalMove`. `EnterMovePoints` returns -1. `CanEnterSelection` returns 0. A bridge exit skips a far field whose terrain is below 0. An idle entrance still dereferences the missing destination. A terrain of 0 to 15 keeps the one-byte cost read and the bridge's own cost.

| layer | handling |
|---|---|
| product tests | `BlankTerrainIndexTests.CaveMoveExclusiveSkipsABlankDestination` steps a cave whose other level is blank. The move control starts at (2, 2, 1) and stays there, so the external move does not run. `CaveEnterMovePointsRejectsABlankDestination` returns -1. `CaveCanEnterSelectionRejectsABlankDestination` returns 0. On main each read throws `IndexOutOfRangeException` |
| oracle, scenarios, frames | unaffected. No shipped map has a blank field. A destination of terrain 0 to 15 keeps its cost |
| persistence | unaffected. The change adds no stored state |

## 46. A random battle next to a blank field uses the battle field's terrain (issue 548)

**Original.** `TRndTacHsm.RandomMap` stores each neighbour terrain (`AoWTC.pas` 4192 to 4196) and replaces water, border, underground water and lava with the battle field (`AoWTC.pas` 4197 to 4201). Terrain -1 is not in that set. The weight loops then read `FTerrainWeights[TerrainType * 19 + I]` (`AoWTC.pas` 4361 and 4432). `FNeighborWeights` sits immediately before `FTerrainWeights`, so the indexes -19 to -1 read `FNeighborWeights[1]` through `FNeighborWeights[19]`. The resource placement then reads `FResources[FTerrain[I - 1] * 19 + J]` and calls `PlaceResourceUser` on that list (`AoWTC.pas` 4496 to 4506). A negative resource index takes a pointer from the bytes in front of `FResources`. That pointer is not deterministic.

**Port.** In the branch that keeps a land battle field, a neighbour whose terrain is below 0 takes the battle field's terrain before the weights and the resources are read. A sample that is still below 0, which is a battle field that itself has no terrain, is skipped. The weight read, the random draw, the resource list and `SetTerrain` do not run for that cell, and the loaded map terrain stays. A terrain of 0 to 15 keeps the original replacement and the original indexes. The port does not copy the neighbour-weight bytes into the terrain weights.

| layer | handling |
|---|---|
| product tests | `BlankTerrainIndexTests.RandomBattleNextToABlankFieldUsesTheBattleTerrain` starts a random battle on grass whose neighbours have no terrain. The seven samples are grass. On main the weight read throws `IndexOutOfRangeException` at `RandomBattleMapGenerator.RandomMap`. `RandomBattleOnABlankCentreKeepsTheLoadedMap` leaves every sample at -1 and the loaded map terrain unchanged, and it draws no weight. `RandomBattleWithEveryNeighbourBlankCopiesTheCentre` copies the grass centre onto every blank neighbour |
| oracle, scenarios, frames | unaffected. No shipped map has a blank field. A neighbour of terrain 0 to 15 keeps the original replacement |
| persistence | unaffected. The samples are computed for one battle and are not stored |

## 47. Global enchantments sort by owner and upkeep (issue 538)

**Original.** The owner and upkeep header buttons both toggle the enchantment-name sort
(`AoWMagic.pas` 390 to 407). The owner and upkeep cases of `SortGlobalEnchantments` are dead.

**Port.** The owner button toggles cases 2 and 3, and the upkeep button toggles cases 4 and 5.
Each header sorts its own column and carries the other two lists with it.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.GlobalEnchantmentOwnerAndUpkeepButtonsSortTheirOwnColumns` checks both directions with three rows whose name, owner and upkeep orders differ |
| oracle, scenarios, frames, persistence | unaffected: the drivers do not press these dialog sort buttons |

## 48. The strength graph labels the strength maximum (issue 538)

**Original.** `TResultsWin.DrawStrength` draws with `FMaxStrength` and writes `FMaxStructures`
into the axis label (`AoWResultsWin.pas` 235 to 248).

**Port.** `ResultsWindow.DrawStrength` writes `_maxStrength` into `KeyMaximumLabel`.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.StrengthGraphLabelsTheStrengthMaximum` selects the strength graph with different strength and structures maxima |
| oracle, scenarios, frames, persistence | unaffected: no compared fixture opens this graph with different maxima |

## 49. Campaign start requires a human player in the first scenario (issue 538)

**Original.** `StartCampaignJoin` scans players with the preview map's child count as the bound
(`E2GameFlow.pas` 73 to 76). A first scenario with no human player reads past the player list
and throws.

**Port.** The scan uses `Players.Count`. If no human player is present, the port records a load
failure that names the scenario and the missing human player, presents it through
`PresentLoadFailure`, disposes the preview, and starts nothing.

| layer | handling |
|---|---|
| product tests | `FileDialogPreviewErrorTests.AFactionStartWithoutAHumanPlayerReportsTheScenarioAndStartsNothing` loads a campaign whose first preview has only computer players |
| oracle, scenarios, frames, persistence | unaffected: no compared campaign start has a first scenario without a human player |

## 50. A unit spell dialog closes when its hero lookup fails (issue 538)

**Original.** `ShowUnitSpellCaster` guards two labels after `FindUnit`, then uses the hero for
casting cost and player mana (`aowMapEvents.pas` 919 to 934). A missing unit faults. The port's
typed lookup also returns null when the id names a non-hero unit.

**Port.** `MapEvents.ShowUnitSpellCaster` hides the dialog, releases its retained caster, clears
it, and returns when the hero lookup fails. `CastUnitSpellDialog.ClearCaster` accepts an already
clear caster, so the hidden handler and the explicit clear release it exactly once whether the
window was visible or hidden. The dialog shows no content.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.UnitSpellDialogClosesWithoutACasterWhenTheHeroLookupFails` covers a missing id and an id held by a non-hero unit, with the loaded layout and its hidden handler, once visible and once hidden. It counts one release before the caller releases its own reference |
| oracle, scenarios, frames, persistence | unaffected: a compared run that reaches the original difference faults |

## 51. End turn ignores input with no seated player and leaves the button unchecked (issue 538)

**Original.** `TTBWindow.TurnButtonChange` reads the seated player without a check
(`AoWTBWindow.pas` 188 to 193). The port's Ctrl+E and Ctrl+Enter shortcut presses that button
while no player is seated during a classic computer turn or after a play-by-email handover.

**Port.** `TaskBar.TurnButtonChange` returns when `SeatedPlayer` is null after resetting the
button to unchecked. A shortcut or mouse press queues no turn event and leaves the button
unchecked.

| layer | handling |
|---|---|
| product tests | `EndTurnShortcutTests.ShortcutDoesNothingWithoutASeatedPlayer` presses one shortcut key with no seat. `MouseClickDoesNothingWithoutASeatedPlayer` clicks the same button once. Both check the unchecked state and empty token queue |
| oracle, scenarios, frames, persistence | unaffected: compared drivers call the rules' end-turn methods rather than this UI shortcut |

## 52. Songs sort by title and equal titles keep file-name order (issue 538)

**Original.** `TSoundDlg.FindFiles` takes directory order before it sorts song titles
(`AoWSoundDlg.pas` 179 to 203). The title quicksort also exchanges equal rows, so two equal
titles reverse their initial file order.

**Port.** `SoundDialog.FindFiles` orders by title with the original text comparison and uses the
file name only to break ties. Songs with equal titles keep file-name order on every host.

| layer | handling |
|---|---|
| product tests | `SoundDialogSortTests.UnequalTitlesSortByTitleBeforeFileName` reverses title and file-name order between two rows. `EqualTitlesKeepFileNameOrder` checks both the equal visible titles and the linked file list |
| oracle, scenarios, frames, persistence | unaffected: no compared run lists dialog songs |

## 53. The selected-unit background guard reads the sorted unit (issue 538)

**Original.** `TControlWin.DrawUnit` checks the alignment at the unsorted slot and draws the unit
at the sorted slot (`AOWControlWin.pas` 294 to 304).

**Port.** `ControlWindow.DrawUnit` checks the alignment of the same sorted unit it draws.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.SelectedUnitBackgroundGuardReadsTheSortedUnit` constructs unsorted and sorted alignments on opposite sides of the background library count in both directions. It checks which unit draws and whether a background draws |
| oracle, scenarios, frames, persistence | unaffected: no compared selection reaches an out-of-range unsorted alignment with a different sorted alignment |

## 54. Combat exploration debug text names the disabled state (issue 538)

**Original.** The combat-map debug toggle writes `ExplorationEnabled` when it disables
exploration (`AOWMWindow.pas` 247 to 249).

**Port.** Both combat and strategic maps write `Exploration Disabled` in that state.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.CombatExplorationDebugTextNamesTheDisabledState` presses the debug key on a combat map and checks the disabled state and message |
| oracle, scenarios, frames, persistence | unaffected: no compared fixture toggles this debug message |

## 55. The construct dialog closes when its unit is gone (issue 538)

**Original.** `TConstructDlg.UpdateConstructions` and `ConstructBtnClick` pass the result of
`FindUnit` to construction controls without a nil test (`AoWConstructDlg.pas` 77 to 94 and 142
to 167). A unit that leaves play while the dialog is open faults the info refresh or Construct.

**Port.** `Execute` checks the unit before it shows the dialog. A missing unit hides the window and
runs the guarded `Finish`, so the visible and hidden paths each release the new request once. The
info refresh and Construct read also hide the dialog and return. No construction info or command
runs, and no path re-shows a dialog whose request was cleared.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.ConstructDialogExecuteClosesWhenTheConstructingUnitIsGone` calls `Execute` with a missing unit from both visibility states and checks one release. `ConstructDialogClosesWhenTheConstructingUnitIsGone` covers the info refresh and Construct click after a live unit leaves play |
| oracle, scenarios, frames, persistence | unaffected: a compared run that reaches the original difference faults |

## 56. A terrain notice with no terrain changes nothing (issue 548, issue 578)

**Original.** `GetRndResource` reads `FResources[TerrainType]` (`HSEngine.pas` 4541 and 4546). `FResources` is a `TList` (`HSEngine.pas` 701). Terrain -1 reaches `TList.Get` with -1, and that raises a list error. `TMORTerrainControl.CreateMO`, `Place` and `PlaceClass` read `FResources[TerrainType]` in the same way and raise `EListError` on terrain -1 (`HSEngine.pas` 4592, 4612 and 4645). `TAbstractHexagon.ChangeTerrain` (`MAPOBJ.PAS` 709), `TAoWHexagon.ChangeTerrain` (`AoWHex.pas` 123) and `TAbstractRoad.ChangeTerrain` (`MAPOBJ.PAS` 852) enter `GetRndResource` when the sprite's own cell holds a terrain and the notice has none. `Place` is reachable through `StrategicMap.PlaceTerrain` and `FloodControl.Restore` only on a blank field that holds a road with no terrain hexagon under it: when Flood destroys the road, the field stores -1, and Restore then calls `Place` with terrain -1. Poison Plants, Holy Ground, Unholy Ground and Raised Mountain take the same route through `PlaceTerrain`. An error out of a terrain change or terrain placement is a clear bug of the original, so the port does not raise. This answer replaces the behavior that issue 501's fact pinned (`AValueAnswerAgainstAnEmptyNoticeReachesTheResourceLookup`, commit `85aa3694f`).

**Port.** A terrain notice with no terrain changes nothing on the field. The sprite stays, a road stays, and no resource is picked. `MapObjectResourceTerrainControl.GetRandomResource`, `CreateMapObject`, `Place` and `PlaceClass` return null when the terrain is below 0. Every caller of `Place` either discards the result or handles null (`AbstractRoad.ChangeTerrain`), and `PlaceClass` and `CreateMapObject` have no callers. `Hex.ChangeTerrain`, `AbstractHexagon.ChangeTerrain` and `AbstractRoad.ChangeTerrain` do not enter the body. A terrain-bound structure stores -1, and a recompute of that stored terrain keeps the image the structure already has. No draw path indexes an image list or a library with -1.

The editor clear brush does not reach the body. Edit mode makes `GetTerrain` return Keep, and the guard stays idle. A play-mode sender does reach it. `GameMap.ChangeTerrain` with -1 stores no terrain and sends the notice to every sprite. A proc change that hands back the stored -1 does the same. Freeze Water's callback tests the stored number (`FreezeWaterTokenEvent.TerrainChanged`, `GlobalTargetSpells.pas` 661), and -1 falls outside the ice terrains. Ice Storm answers snow, the border refuses at hex 0 (`BorderHx.pas` 95), the field returns to -1, and `IceStorm.StormTerrainChanged` tests the stored number (`Storms.pas` 373). Path of Frost tests the stored number the same way (`Troop.PathOfFrostTerrainChanged`, `Unit.PAS` 1066).

| layer | handling |
|---|---|
| product tests | `EmptyTerrainNoticeTests.AValueAnswerAgainstAnEmptyNoticeLeavesTheResource` sends the empty notice to a hexagon and a road whose own cell is grass. Both resources stay. `AProcChangeOverAClearedFieldRunsAProductTerrainChangedCallback` runs Freeze Water over a cleared field and places no ice. `AnIceStormGateFailureOverAClearedFieldEndsTheTerrainChangedCallback` ends with the field still clear and the border still in place. `BlankTerrainIndexTests` keeps the stored image through `SetRazed` on a farm, a mine, an altar, a tower, a teleport, a power node, a production place and a city, through `ExplorationSite.Update`, through `BuildingDone`, `ExecuteRebuild` and `ExecuteBuild`, and through `Activate` when no terrain validates. `PortReview578Tests.FloodRestoreOverRoadOnBlankFieldReturnsNullWithoutFault` floods and restores a road on a field with no hexagon under it |
| oracle, scenarios, frames | unaffected. No shipped map has a blank field. A notice of terrain 0 to 15 keeps the original replacement |
| persistence | unaffected. The change adds no stored state |

## 57. Cosmagic surgery releases each caster once (issue 538)

**Original.** `TDeformFaceDlg.Execute` overwrites its retained caster without releasing it
(`AoWDeformFaceDlg.pas` 127 to 140). A failed target lookup calls `Finish` and leaves a visible
window in place. Its later hide calls `Finish` again and releases the cleared caster.

**Port.** `CosmagicSurgeryDialog.Execute` releases the previous caster before retaining the new
one. A failed lookup hides the window and runs the guarded `Finish`, so the visible and hidden paths
each release the new caster exactly once. A later face draw or Cast press has no visible window and
runs no caster read.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.CosmagicSurgeryReleasesEachCasterOnceAcrossReplacementAndHide` replaces a caster with one whose target is gone from both visibility states. It dispatches a face draw and Cast press after the failure and counts one dialog release for each caster |
| oracle, scenarios, frames, persistence | unaffected: no compared run replaces this dialog's caster and then hides it after a failed lookup |

## 58. The wizards tower releases a replaced event (issue 538)

**Original.** `ShowTower` overwrites its retained event without releasing it (`aowMapEvents.pas`
611 to 620). A second entry before a hide loses the dialog reference to the first event.

**Port.** `WizardsTowerDialog.ShowTower` releases the held event before retaining the new one. The
replacement also completes the first event (section 168), except with
`GateSwitches.EmulateOriginalBugs`. A later hide completes and releases only the new event.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.WizardsTowerReleasesTheReplacedEvent` calls `ShowTower` twice before a hide. It checks one release of the first event, one first completion (none with the emulation), and one completion and release of the second event on hide |
| oracle, scenarios, frames, persistence | unaffected: no compared run replaces this dialog's event before a hide |

## 59. The spell book closes when its casting hero is gone (issue 538)

**Original.** `TSpellBook.ShowCasting` and `ShowCombatCasting` call `Reset` when the hero lookup
fails but do not hide an already visible book (`AoWSpellBook.pas` 531 to 579). `Reset` clears the
activation and hero. `ValidateHero` then answers true with no activation, and the face draw reads
the cleared hero.

**Port.** Both entries hide the book before `Reset` on a failed lookup. The book stays hidden, and
`Reset` releases the new activation once. No face draw or casting command reads a cleared hero.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.SpellBookClosesWhenTheCastingHeroIsGone` covers both entries from visible and hidden states. It checks the hidden book and one release of the activation |
| oracle, scenarios, frames, persistence | unaffected: a compared run that reaches the original difference faults on a later draw or command |

## 60. A failed hero upgrade lookup completes and releases its event (issue 538)

**Original.** `ShowHeroUpgrade` retains the event and its completion callback before `ValidateHero`
(`aowMapEvents.pas` 789 to 809). A failed lookup hides the dialog. The Hidden handler completes and
releases the event when the dialog was visible. An already hidden dialog raises no Hidden event, so
its callback never runs and its event reference stays held. The queued event-log renderer waits for
that callback before it pops the next record and unlocks the queue.

**Port.** The failure branch calls guarded `ClearHero` after the hide. The visible path completes
and releases in the Hidden handler, and the explicit clear is inert. The hidden path completes and
releases in the explicit clear. Both paths release exactly once and let the event queue advance.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.HeroUpgradeCompletesAndReleasesWhenTheHeroIsGone` calls the entry with a missing hero from both visibility states. It checks the hidden window, one completion and one dialog release before the caller releases its own reference |
| oracle, scenarios, frames, persistence | unaffected: a compared run that reaches the original difference stalls its event queue |

## 61. City negotiation closes when its city is gone (issue 538)

**Original.** `ShowCityNegotiation` retains the negotiation event and then reads `Town.FRace` and
the city action images without a nil test (`aowMapEvents.pas` 975 to 996). A hex with no city faults
after the event is retained, leaving its completion callback uncalled.

**Port.** A missing city hides the dialog and runs guarded `FinishDialog` before returning. The
visible path completes and releases in the Hidden handler, and the hidden path does so in the
explicit finish. Both paths release exactly once and show no city negotiation content.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.CityNegotiationCompletesAndReleasesWhenTheCityIsGone` calls the entry for an empty hex from both visibility states. It checks the hidden window, one completion and one dialog release before the caller releases its own reference |
| oracle, scenarios, frames, persistence | unaffected: a compared run that reaches the original difference faults |

## 62. A unit level, a spell level and a city size stay inside 1 to 4, and breath skips the attacker's hex (issue 564)

**Original.** `TUnitResource.FLevel` is a byte at id 20 (`UnitRes.PAS` 171). `TSpell.FSpellLevel` is a byte at id 17 (`Spells.PAS` 41). `TCityResource.FSize` is the count of terrain cells whose terrain is at least 0 (`City.pas` 2664 to 2666). None of the three stores checks the range. The production counts (`City.pas` 309), the research counts (`Spells.PAS` 2178) and the city price tables (`City.pas` 375 to 377) are `array[1..4]`. A level or a size outside 1 to 4 reads past that array. `BreathDirection` is `array[1..60]` (`AoWTC.pas` 607). Hex number 0 is the attacker's own hex and is not a legal index. `EvalBreath` (`AoWTC.pas` 1139), the ranged strike (`CombatTE.pas` 1466 and 1486) and `CalculateRangedPath` (`AoWTC.pas` 2906) read `BreathDirection` with the hex number. The path marker (`AoWTC.pas` 4890) indexes `BreathHN` as hex number times 12, which stays inside the 72 entries only for hex numbers 1 to 6. Hero level is a different field. `THero.FLevel` is stored at id 22 (`Hero.PAS` 1650) and `GetUnitLevel` returns it (`Hero.PAS` 680). `TLeader` uses that same field.

**Port.** A load refuses a unit level, a spell level or a city size outside 1 to 4. The message names the value and the field. A named unit, spell or city is named in the message. A spell slot in a document names its `Spell` number. A unit or a city with no name names its list position when the document path is an array item. An object load through `PersistFields` does not receive that position, so a nameless unit or city names the class. That is the limit of this check. The refusal is `ConversionException` with `Codes.Range`, the loader's existing error. An absent own-format member installs 0, the reader fallback, and 0 is refused. A game-set file does not run the content rules, so the same check runs in `PersistFields` while the object loads. Spell slots in a document carry no `$class`, so the `GamePack` rule reads `RegisteredSpells`. A session saves only after the game set loaded the spell levels. An unloaded slot stays at `SpellLevel` 0, and the save boundary refuses it by slot id. The check stays, so every own file stays loadable. Hero level is not capped. The three index sites keep the plain index, because a value outside 1 to 4 no longer reaches them. Breath aim skips hex number 0 and any hex number above 60, and the direction table stays. A failed aim creates no effect for that strike and advances the strike index once. The token reaches `Done` when the index meets the strike count and no effect remains. `EvalBreath` returns 0 before it scores the path. The original faulted on that input, so no compared result depends on the old score. Shipped breath reaches 4 hexes, and radius 4 ends at hex number 60 (`HexGeometry.RadiusToHexNumberTable`). A mod that gives breath a longer reach gets no cone past hex 60, because the table has no row there. The path marker draws the cone only for hex numbers 1 to 6, the leading cell a successful aim stores on the path.

| layer | handling |
|---|---|
| product tests | `LevelCapTests` refuses 0 and 5 for a unit level, a spell level and a city size, once through the original image, once through the own document and once through the file boundary. `HeroLevelAbove4Loads` loads a hero at level 5. `ShippedUnitsSpellsAndCitiesStayInside1To4` loads the installed unit list, spell list, city resources and heroes. `BreathOwnHexTests` runs `EvalBreath`, `CalculateRangedPath`, `NextStrike` and the path marker on the attacker's hex, and `EvalBreath` on hex number 61. On main each of those breath reads throws `IndexOutOfRangeException`. `TokenEventFailureTests.ABreathOnTheSourceHexSkipsTheConeAndKeepsTheStrike` runs one step and reads `Retry`, no effect, move points 0 and no dialog. `ABreathOnTheUnitsHexFinishesWithNoCone` and `AModBreathPastHex60FinishesWithNoCone` run the executor to completion, pump each effect frame, and read `Done`, no dialog and no error log. `BreathOwnHexTests.EvalBreathSkipsAFailedAimBeforeScoringThePath` returns 0 for an own-hex target and for hex number 61 and leaves the value unchanged. `ANamelessUnitNamesItsListPositionAtTheFileBoundary` and `ANamelessCityNamesItsListPositionAtTheFileBoundary` name list position 0. `ANamelessUnitLoadNamesTheClass` and `ANamelessCityLoadNamesTheClass` name the class and do not name a list position. `AnUnloadedSpellSlotIsRefusedWhenASessionSaves` refuses `SpellLevel` 0 by the written slot id and writes no bytes |
| oracle, scenarios, frames | unaffected. Every shipped unit level, spell level and city size is inside 1 to 4. The 50 shipped heroes use the hero level field, from 1 to 6, and no leader is shipped. No oracle trace aims breath at the attacker's hex |
| persistence | unaffected for a shipped file. A document whose unit level, spell level or city size is outside 1 to 4 is refused by the content rules, including converter check |

## 63. A combat-action factory releases the action it built when initialization throws (issue 559)

**Original.** The Delphi factories construct the action, fill it, and return it. A throw during that fill is a fault. The process ends, so the original runs no release on that path.

**Port.** `RefCountedInitialization.Run` builds the object and then runs the work that follows. The construct function returns the object before any later call, so a throw inside an object initializer stays outside the helper. The initialize action sets the holder, calls `Initialize`, and reads the lookups the site needs. A throw releases that reference when the work has not handed the object to an owner, and the original exception continues. The return stays outside the helper. A release that itself throws is discarded, and the original exception still continues. `Run` accepts only `IRefCounted`. A type whose `Release` throws `NotSupportedException` cannot reach the helper. No static field keeps a game object after `Run` returns. A test watches the built object through `Observe`, a delegate the test passes in. Nested calls name each object in order.

A derived constructor runs after the base has set the refcount to 1. Those constructors release `this` when the rest of the body throws. `EventLog` sets the count as its last statement, so a throw before that assignment is not this leak, and that constructor stays as it is. A site that hands the built object to a receiver ends the creator reference through `RefCountedInitialization.HandOffAndRelease`. The handoff runs in its `try` and the creator `Release` in its `finally`, so a throw anywhere in the handoff ends the creator reference too. Each receiver takes its own reference before any later step of the handoff can throw. A stored object keeps the receiver's reference and loses only the creator's, and an object a receiver refused goes back to refcount 0. The original stored first and took the reference after in `ReferenceNode.AddChild`, `EventLogList.AddChild`, `HeroLibrary.AddChild` and the setters that keep an event, a request, a task, settings or a selector. The port takes the reference first in each of them. `EventLog.SetOwner` and `AIGroup.AddUnits` end their own pin in a `finally`. A damage log releases inside the army update and then validates, which is the original order. A throw before that release still releases.

A built combat action is executed inside `HandOffAndRelease`, and the lookup of the battle runs inside the handoff too. The logbook takes its own reference when combat-action logging is on. On the success path and on a throw after that log line, the creator reference ends once and the logbook reference stays until the logbook clears the action.

`Spell.CreateCombatAction<TAction>` matches the built action with a pattern. A failed match releases the action and throws `InvalidCastException` with the message the direct cast throws. A null action stays null.

`MeleeRound` hands a strike to `IMeleeStrikeHolder` before the calls that throw, and the helper leaves that strike for the holder's failure end. The header builder in `Battle.SetLogbookHeader` is wrapped the same way. Its execute assigns the combat header and has no throwing step a test can reach, so it has no test of its own. Token execution keeps its hold list. The token failure end releases every held action, so those sites do not pass through the helper.

`HealingAbility.Activate` builds a unit selector and hands it to the activation. The original omits the creator `Release` there, so the selector never reaches 0. The port ends the creator reference after the handoff, as `DispelMagicAbility.Activate` does in the original. `UnitSelector` implements `IRefCounted` for these two sites.

`Bless` does not override the combat-action overload, so `BlessCreateCombatActionReachesTheUnitSpellBody` reaches the `UnitSpell` body. That body was already wrapped, so this test passes on the tree from before the fold. The suite does not carry one test per factory. It covers the release shapes. A throwing initialize leaves the refcount at 0. A melee hold leaves the refcount at 1. A wrong-branch cast leaves the refcount at 0 and throws `InvalidCastException`. An execute that throws releases the creator reference once. A nested `Run` names the outer object and then the inner object.

| layer | handling |
|---|---|
| product tests | `CombatActionFactoryReleaseTests` covers the release shapes above. It does not have one test for each wrapped factory. `MeleeRoundHolderKeepsTheStrikeWhenGenerateThrows` leaves the refcount at 1. `BlessCreateCombatActionReachesTheUnitSpellBody` reaches the `UnitSpell` body. `NetworkTroopHoldTests.Fold559DiplomaticSendToARemoteControlReleasesTheEvent` reads refcount 0 on a diplomatic token event that a remote token control refused. `NetworkTroopHoldTests.Fold559NewDayLogbookAddThatThrowsReleasesTheEvent` reads refcount 0 on a day event whose logbook add asserted |
| oracle, scenarios, frames | unaffected. A compared run does not throw inside these factories |
| persistence | unaffected. The helper writes no save field |

## 64. Day 1 drops the detached leader from the heroes list (issue 343)

**Original.** On day 1 of a non-campaign game whose leaders are not fixed, `Player.StartDayAfterChildren` sets `Leader.Owner` to null and calls `Heroes.RemoveChild` with the player (`Player.PAS` 983 to 1011, the port at `Player.cs`). `HeroList` admits a `Hero` only, so the remove drops nothing. Continuous play keeps the detached leader in `Player.Heroes`. The save writes `Leader` and does not write `Heroes`. `Hero.Activate` inserts a hero into that list only when the player and the owner are both set, so a reload of the detached leader leaves the list empty.

**Port.** The same day-1 path passes the leader to `RemoveChild`. Continuous play drops the leader, and a reload already lacks it. The leader field stays. A campaign, a game with fixed leaders, and any later day leave the list alone. Under the emulation switch the call still passes the player, so the leader stays in the list.

| layer | handling |
|---|---|
| product tests | `Day1LeaderRemovalTests` pins the drop on day 1 and the kept leader under the switch. A later day, fixed leaders and a campaign keep the leader |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so day 1 leaves the detached leader in the list as the original does |
| persistence | unaffected. The save writes `Leader` and does not write `Heroes`. The load path does not run this day-1 call |

## 65. A load keeps a detached hero in its saved group (issue 343)

**Original.** `Hero.Activate` clears `GroupId` when `Owner` is null, before `Troop.Activate` (`Hero.PAS` 761, the port at `Hero.cs`). `Troop.Activate` adds the unit to `AIGroupManager` only when `GroupId` is not 0 and that group is already stored. A detached leader and a released hero therefore load outside the group. Continuous play left the saved id in place, and the unit stayed in the group.

**Port.** While the engine is loading a map and the emulation switch is off, the clear is skipped when `AIGroupManager` already holds that group. `Troop.Activate` then adds the unit. A missing group still clears the id. An activation in play, with the load bit clear, still clears it. Under the emulation switch the clear stays.

| layer | handling |
|---|---|
| product tests | `DetachedHeroGroupTests` pins the kept group on a load, the cleared id under the switch, the cleared id in play, and the cleared id when the group is missing |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a load still clears a detached hero's group |
| persistence | unaffected. The save already writes `GroupId`. This path changes activation only |

## 66. An army activates its units from the first index up (issue 343)

**Original.** `Army.Activate` walks `Units` from the last index down to 0 and activates each unit that is not yet activated (`Army.PAS` 870, the port at `Army.cs`). `Troop.Activate` appends the unit to its AI group and to `UnitControl`. A reload of one army therefore stores that army's units in reverse. `Unit.Activate` disposes a unit that has no resource (`Unit.PAS` 2110). Removing that unit from the live list skips the unit after it.

**Port.** With the emulation switch off, `Army.Activate` copies the units in index order and activates that copy from the first index up. The copy still holds every unit, including the one after a unit that disposes itself. `Army.SetBehavior` and `AIGroup.AddUnits` keep their own loops. With the switch on, the live descending loop stays.

| layer | handling |
|---|---|
| product tests | `ArmyActivationWalkTests` pins the ascending group order, the descending order under the switch, and the unit after a disposed unit on both paths |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so an army still activates from the last unit down |
| persistence | unaffected. The save writes the army's children in stored order. This path changes activation only |

## 67. A load keeps an empty AI group (issue 343)

**Original.** `AttachToEngineAfterChildren` calls `Activate` and then `ValidateEmpty` (`AIGroup.PAS` 515, the port at `AIGroup.cs`). `ValidateEmpty` sets `Empty` and calls `Release` when the group has no units and no transporter. `Release` drops the reference count to 0 and disposes the group. A reload therefore drops an empty group that continuous play still holds.

**Port.** While the engine is loading a map and the emulation switch is off, the attach skips `ValidateEmpty`. The `Empty` flag stays unset and the reference count stays 1. A later `AddUnit` does not add a second reference. An attach with the load bit clear still validates, and so does an attach under the emulation switch. `AddUnit`, `DeleteUnit`, `Army.SetBehavior` and `AIGroupManager.CreateGroup` are unchanged.

| layer | handling |
|---|---|
| product tests | `EmptyAIGroupLoadTests` pins the kept group on a load, the release under the switch, the release in play, the reference count after a later `AddUnit`, and the release when `DeleteUnit` empties the group after the load |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a load still releases an empty group |
| persistence | unaffected. The save already writes the group. This path changes the load attach only |

## 68. A load keeps the stored group status and the stored orders (issue 343)

**Original.** The save does not write `AIGroup.Status`, `AIGroup.UnitOrder`, `HeroControl.HeroOrder` or `Player.StructureOrder`. A reload rebuilds them. The attach sets `Activated` on a group. Activation appends units, heroes and structures in the order it walks them. `Done` and `Split` from the previous day are gone.

**Port.** Own format version 10 stores the four members when the emulation switch is off. `Status` is stored even when it is empty. An id list is stored only when it holds an id. A load keeps each present member and does not write the live field during the read. `StrategicMap.Activate` applies them after `base.Activate` and before `StartLoadedMap`, only when the switch is off and the day is not 0. The stored ids move to the front through `MoveChild`. An id the live list does not hold is skipped. A live id the stored list omits stays after the stored ids. The stored status is assigned after the move, so the move does not leave `Changed` in place of the stored status. The schema set name is `AIGroupStatusElement`, the stored name, the same way `Army.Mode` binds `ArmyModeElement`. The original image cannot carry a present member. `--allow-lossy` drops each one and returns exit code 3. `PrisonersArmy.Items` has no projection and stays a hard refusal. Ids `1073741829` and `1073741830` were reserved for the `Player.Heroes` order remainder and the enchantment-order remainder. Version 10 does not write them. Version 11 writes them, and section 70 records that set. Under the emulation switch the writer omits the members and a load skips a present one.

| layer | handling |
|---|---|
| product tests | `StoredMemberLoadTests` pins the status and the three orders, the pending holder, the reorder edges and the emulating skip. `PortProjectionTests` pins the reserved ids, the lossy drop and the strict refusal |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a save omits the members |
| persistence | qualified. The own document stores the members. Strict export still refuses a present one |

## 69. A played-save load keeps a missing savings budget (issue 343)

**Original.** `AIBudgetManager.AttachToEngineAfterChildren` constructs an `AISavingsBudget` whenever the player is not human and the budget list has none. A played save that never had one gains one on the next load.

**Port.** With the emulation switch off, a load whose day is not 0 does not construct a savings budget the loaded list lacks. `FindChild` still assigns `DefaultBudget` when the list has one. A day-0 load still constructs one, and so does an attach while `LoadingHsm` is clear. With the switch on, the attach constructs one as before. `RequestBudgetExpense` and `BudgetExpenseMade` already leave a null budget alone and spend the pool.

| layer | handling |
|---|---|
| product tests | `SavingsBudgetLoadTests` pins the played-save skip, the kept budget, the day-0 construct, the play construct and the emulating construct |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a load still constructs the budget |
| persistence | unaffected. The save already writes the budget list. This path changes the load attach only |

## 70. A load keeps the orders activation rebuilds (issue 343)

**Original.** Several player lists are filled by `AddChild` or `Add` during activation. The engine walks children from the last down, so a load appends those lists in the reverse of the stored child order. `Player.AIGroups` is that reverse of the manager list, and a later `SortOnProcessPriority` plus a new group leaves an order the manager list does not hold. `Player.Heroes` is filled from `Hero.Activate` and from `Hero.SetPlayer`, which does not follow `HeroControl.HeroOrder`. `Player.Armies` is filled from `Army.Activate`. `UnitControl.Units` is append order from `RegisterUnit`, and a load registers units in the activation walk. `PlayerMagicControl.Enchantments` is a stored child list, and the resume order still differs from play, so the child list alone does not keep the play order. `OutOfMana` walks that list from the end and keeps the higher index on an equal upkeep. `UpdateSkirmishGroups` walks `Player.AIGroups` from the end and sorts candidates with a compare that exchanges equals. `FindAvailableTransporter` walks `Player.Armies` from the end and returns the first free transporter. `CastSpellAIPlayerAction` walks `Player.Heroes` from the first index.

**Port.** Own format version 11 stores `Player.HeroesOrder` (`1073741829`), `PlayerMagicControl.EnchantmentOrder` (`1073741830`), `UnitControl.UnitOrder` (`1073741831`), `Player.GroupOrder` (`1073741832`) and `Player.ArmyOrder` (`1073741833`) when the emulation switch is off. An empty list is absent, except `Player.HeroesOrder`. That member is written for every player, Independent included, and an empty list is written as an empty list. A present list is membership. With the switch off, the stored-load fixup removes from `Player.Heroes` every rebuilt hero the stored list does not name and unregisters that hero's power source, then applies the order. An absent list is not membership. An older document omitted the empty list, and a load of that document leaves the rebuilt heroes in place. A load keeps each present member and does not write the live field during the read. `StrategicMap.Activate` applies them in `ApplyStoredMembers`, beside the version 10 orders, after `base.Activate` and before `StartLoadedMap`, only when the switch is off and the day is not 0. An army key is the first unit id, or a negative packed location when the army has no unit. `Player.ProductionControls` is not stored. Play appends a structure and its control in the same `Activate` or `SetPlayer` call, so the control order is the relative structure order. After the stored structure order is applied, the load moves each structure's control to that position. Income is a sum. Power is a sum. Neither scan reads those lists for a first match.

`Troop.Deactivate` unregisters a troop from `UnitControl` and from enchantments while the save tree keeps the troop. `Army.Deactivate` removes an army from its player list while the tree keeps that army. A save taken in that state gains rebuilt members on a load, and an order remainder leaves them after the stored prefix. The corpus boundaries follow `NewDay` and hold no such deactivated troop. Hero order stays safe because its stored list is membership.

| layer | handling |
|---|---|
| product tests | `StoredMemberLoadTests` pins the five orders, the emulating omission, the production-control rebuild, an explicit empty hero list and a named Independent hero. `PortProjectionTests` pins the drop projection. `StoredNameBindingTests` lists the pending fields |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a save omits the members |
| persistence | qualified. The own document stores the members. Strict export still refuses a present one |

## 71. A load rebuilds fog for the seated player (issue 343)

**Original.** `FogCount` is byte 2 of a field's flags. No save stores it. A load builds the plane while the map is still seated on Player1, the constructor seat. The playing seat is written afterwards, and a seat that did not change does not walk. The plane keeps Player1's sight. The seated player's fog answer reads that plane. Another player's answer walks sight and does not.

**Port.** With the emulation switch off, once the loaded seat is final, the map forgets every remembered unfog radius, clears the fog on each level and runs the visibility walk for that seat. The turn loaded-map start and the simultaneous loaded-map start do this after they seat the local human. A resumed day does it after the boundary seat is written and before the boundary snapshot. Day 1 keeps the constructor seat and rebuilds that seat, which is the sight activation already built. This rebuild writes only the unstored fog plane. Its visibility walk leaves every stored explored bit as the save held it. With the switch on, the plane stays as the load built it and the original visibility walk can set explored bits.

| layer | handling |
|---|---|
| product tests | `SeatedFogLoadTests` pins a reload seated on Player2 against continuous play, the emulating load that keeps the constructor plane, and preserved explored bits during the rebuild |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a load keeps the constructor-seat plane |
| persistence | unaffected. The save still omits `FogCount`. The rebuild reads armies, structures and watchers the save already stores |

## 72. An original-format save cannot carry hero membership (issue 343)

**Original.** The image does not write `Player.Heroes`. `Hero.Activate` adds a hero to that list and registers its power source when `Player` and `Owner` are both set. Play's emerge path does not take that add. `MakeHeroEmerge` places the hero as Independent, and `SetPlayer` returns without adding when the player is already Independent. From day 16 of the `large` port recording, the save no longer holds `EmergingHeroId` 252 and the emerge log for Borak is gone. Continuous play still leaves unit 252 out of every hero list. A load of that image has nothing that separates him from a map-placed Independent hero.

**Port.** Option A applies a load fix to an original-format save when the image holds the state the fix reads. Hero membership is not in that image. The own document stores it, and section 70 records the fix. The document version stays 11. An absent `HeroesOrder` and a stored empty list are different shapes of that version. A new version refuses every existing version 11 document, and this repository loads version 11 only. An original-format load still registers the emerged hero. The widened `large` resume is the count. Day 11 starts at seat 0 heroes `[]` and 7 power sources, and the load resumes at `[252]` and 8. Each later day through day 20 adds one power source for each extra Independent hero. The day-16 load adds 7 heroes and 7 power sources.

| layer | handling |
|---|---|
| product tests | `StoredMemberLoadTests` pins the own-document cases. No test claims an original-format load drops Borak |
| oracle, scenarios, frames | an own-format resume uses the stored list. An original-format load keeps the activation registration |
| persistence | known limit of option A. The original image has no membership member |

## 73. A new day refreshes troop strength caches (issue 343)

**Original.** `Troop.Changed` recomputes `AbilityAttack`, the ability defense, resistance and damage values, the offensive strength bytes and the defensive strength. Activation calls it. Play also changes morale, abilities and hit points without calling it on every path. The cached values then stay from an earlier state while a load recomputes them from the save. `Player.UpdateTurnInfo` reads those caches through `GetStrengthMax`, and `AIGroupProductionControl` remaining strength reads them through the AI strength comparisons.

**Port.** With the emulation switch off, `PlayerControl.NewDay` calls `UnitControl.RefreshStrengthCaches` after `Players.EndUpdate`, just before it returns. `StrategicMap.StartLoadedMap` calls it after activation, stored-member fixups and `BeforeStartLoadedMap`, and before the resume hook. `Troop.RefreshStrengthCache` recomputes the offensive and defensive strengths and the enchanted flag. `Unit.RefreshStrengthCache` also recomputes the four ability-stat caches. These calls update no morale or visibility state and send no change notifications. Continuous play and a load therefore rebuild every cache from the same unit state before the next turn and before the segment boundary snapshot. This is a boundary fix. A writer that skips `Changed` leaves the cache stale until the next `NewDay`, so a save taken mid-day can still diverge when `StartLoadedMap` refreshes it. That limit is a later item. With the switch on, the day start leaves the caches stale as the original does.

| layer | handling |
|---|---|
| product tests | `TokenInjectorTests.NewDayRefreshesStaleStrengthCaches` pins the refresh, `LoadedMapRefreshesStaleStrengthCachesBeforeTheResumeHook` pins the loaded-map path, and `EmulatingNewDayKeepsStaleStrengthCaches` pins the original stale values |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so their saves and AI decisions keep the original cache behavior |
| persistence | unaffected. These are runtime caches, and the save still omits them |

## 74. A killed troop's unit enchantments lose their source (issue 343)

**Original.** `Troop.Killed` unregisters each enabled unit enchantment from its source player but leaves the ability and its `Source` on the troop. Continuous play no longer charges that player upkeep. A later load activates the stored ability and registers it again, so the resumed game charges upkeep before the same death path runs. In the `magic` recording, unit 116 leaves enchantment id 33554433 on player 2 in this state.

**Port.** With the emulation switch off, `Troop.Killed` sets each unit enchantment's `Source` to -1 after the unregister walk. The dead troop keeps its enabled ability and combat behavior, but a later activation has no source player to register. With the switch on, the ability and its source remain, and a load repeats the original registration.

| layer | handling |
|---|---|
| product tests | `FiveSiteTroopDisposalTests.KilledDetachesUnitEnchantmentsFromTheDeadTroop` checks the kept ability and detached source, and `EmulatingKilledKeepsUnitEnchantmentsOnTheDeadTroop` checks the emulated retention |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a dead troop keeps its stored enchantment and a load registers it |
| persistence | qualified. A port-mode save of the dead troop keeps the ability and stores source -1. An emulated save keeps the original source |

## 75. A production control belongs to a player's list once (issue 343)

**Original.** Owner changes can add the same production control to one player's `ProductionControls` more than once. `ProductionControlList.Remove` deletes only the first copy, so a later owner change can leave another copy on the old player's list. `AIBudgetManager.UpdateProductionUpkeep` then charges production upkeep to both players, while a load registers the control only on its current player. In the `small` recording, Mandora at (23, 24) changes owners and holds a duplicate registration from day 16.

**Port.** With the emulation switch off, `ProductionControlList.Add` returns the existing slot when the control is already present. `Remove` deletes every copy and returns the first slot it found. With the switch on, an add appends a duplicate and a remove deletes only the first copy, as the original does. The production-control list is runtime state and no save member changes.

| layer | handling |
|---|---|
| product tests | `StoredMemberLoadTests.ProductionControlListKeepsSingleMembershipAndRemovesEveryDuplicate` pins a duplicate add, removal of all copies, and both original behaviors under the switch |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so duplicate production registrations and their upkeep remain |
| persistence | unaffected. The list is rebuilt by activation and is not stored |

## 76. A day boundary refreshes crop income (issue 343)

**Original.** `PlayerCropStructure.UpdateIncome` removes the merchandise bonus when a city starts an upgrade. Continuous play can hold the previous bonus until a later update, while a load recomputes income during activation. `Player.UpdateTurnInfo` and `AIBudgetManager.UpdateBudgets` then read different `Player.Income` values on a resume. On `large`, the difference is 4, 8, 10 or 6 gold on six boundaries. The campaign cases also hold income from before a player-type change, so a load applies the CPU5 multiplier to a different cache.

**Port.** With the emulation switch off, `PlayerControl.NewDay` calls `RefreshCropIncome` for every player beside the troop-cache refresh. `StrategicMap.StartLoadedMap` does it after `BeforeStartLoadedMap`, so a campaign host's final player type also decides the income. The next turn and the boundary snapshot use income from the current production state. The existing per-player `NewTurn` refresh remains. With the switch on, the stale bonus remains until the original update paths run.

| layer | handling |
|---|---|
| product tests | `TurnIncomeRefreshTests.NewDayRefreshesCropIncomeBeforeTheNextTurn` pins the day-boundary value, `NewDayAppliesTheCurrentPlayerTypeToRefreshedIncome` pins a player-type change, and the existing `NewTurn` tests pin the credit under both switch states |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so their saves and AI budgets keep the original income cache behavior |
| persistence | unaffected. `Income` is a runtime cache and is not stored |

## 77. An own save keeps the army's independent relation (issue 343)

**Original.** `Army.IndependentRelation` is runtime state and is not in the save. `Army.UpdateIndependentRelation` derives it from the unit races and alignments, with the map field's relation as the fallback when the units have no shared race. The field in turn reads the army's current relation. A load starts that field without the old value and derives -3 for the mixed Unaligned defenders on `underground`, while continuous play holds 6 in the traced combat. The own save therefore cannot rebuild the play value from stored state alone.

**Port.** Own format version 11 stores `Army.IndependentRelation` as port member 1073741834 when the emulation switch is off and the relation is not the default -1. `StrategicMap.ApplyStoredMembers` applies it after activation and the player order fixups. Copy and assignment apply it at their completion, so a copied army keeps the relation instead of falling back to the default. `Army.Clear` resets the relation to -1, so assignment into a reused army does not retain the target's relation when the source omits the member. An absent member on a fresh load leaves the recomputed relation, so an original-format load keeps its previous behavior. With the switch on, a save omits the member and a load skips a present one. Strict export drops the member through the existing port projection and reports the loss.

| layer | handling |
|---|---|
| product tests | `StoredMemberLoadTests.ArmyIndependentRelationRoundTripsTheStoredValue` pins storage, application, and the emulating omission and skip. `ArmyAssignmentUsesTheDefaultWhenTheRelationIsAbsent` pins the reused-army default. `PortProjectionTests` pins the drop projection |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a load recomputes the relation as the original does |
| persistence | qualified. The own document stores the member. Strict export still refuses a present one |

## 78. A full screen size chosen in the video dialog replaces the play scene (issue 579)

**Original.** `TVideoDialog.ApplyBtnClick` stores the selected list entry in `FDisplayWidth` and `FDisplayHeight` and calls `ChangeResolution` with that size (`AoWVideoDlg.pas` 212 to 224). From a window, `ChangeResolution` writes that size onto `DXDC` and then calls `SwapDC` (`AoWVideoDlg.pas` 163 to 166). `SwapDC` raises `OnSwapDC` before it activates the new controller (`DisplayC.pas` 1767 to 1778). `TMainForm.DisplaySwapDC` then, when resolution switches are allowed, replaces the `DXDC` size with `FSceneWidth` and `FSceneHeight` (`AoWUnit.pas` 448 to 460). Play stores that scene once, from the display size at the start of the game (`AoWWinMan.pas` 641). The chosen entry is ignored. Already in full screen, the same button calls `SwitchResolution` with the chosen size (`AoWVideoDlg.pas` 156 to 160), so the entry does take effect there. A later Alt+Enter still reads the scene stored at the start of the game (`AoWUnit.pas` 448 to 460), so that choice does not survive the round trip. The window path is not a restart rule. The next launch reads the saved display size.

**Port.** `ApplySelectedMode` stores the chosen entry as the play scene before `ChangeResolution` (`VideoDialog.cs`), from a window and from full screen. The swap reads that scene. A later Alt+Enter keeps the entry on both paths. The title scene is a mark, not a stored size, and a read computes it from the desktop (`FullscreenTitleSize`). That part is the port addition in `graphics.md` section 7.4, not this deviation.

| layer | handling |
|---|---|
| product tests | `TitleSceneSizeTests.ChosenFullScreenEntryFromAWindowReplacesTheStartupScene` pins a choice made from a window over the scene stored at the start, and the same size on the next Alt+Enter. `ChosenFullScreenEntryWhileFullScreenStaysAcrossAltEnter` pins a choice made while already full screen, and the same size after two Alt+Enter presses |
| oracle, scenarios, frames | unaffected. Those runs do not open the video dialog |
| persistence | unaffected. The display size is a setting. The exit write already stored the chosen entry |

## 79. A stored full screen size is fitted to the current desktop (issue 579)

**Original.** `TMainForm.FormCreate` writes the registry display size onto `DXDC` (`AoWUnit.pas` 297 to 308), and `TVideoDialog.ApplyMode` and `TMainForm.DisplaySwapDC` pass `FDisplayWidth` by `FDisplayHeight` or `FSceneWidth` by `FSceneHeight` directly to DirectDraw (`AoWVideoDlg.pas` 372 to 388, `AoWUnit.pas` 448 to 460). DirectDraw changes the monitor's video mode to that size.

**Port.** The port uses borderless desktop full screen and never changes the monitor's video mode (`graphics.md` section 7.4). Applying a stored size larger than the current desktop without fitting shows it at scale 1 and crops every side, which happens when a display changes, a laptop undocks, or the desktop resolution drops. Every full screen read of a stored display size or explicit scene size goes through `VideoDialog.FitToDesktop`: a size that fits the current desktop is used as is, otherwise the largest full screen size offered for that desktop that fits is used, otherwise the title rule size (`W` by 480) is used. `VideoDialog.DesktopChanged` marks the mode changed whenever the host is full screen, not only on the title scene, and `DisplaySwapDisplayController` restores the last full screen mode on a swap back from a window so a subsequent desktop change stays full screen. The stored `DisplayWidth`, `DisplayHeight`, `_sceneWidth` and `_sceneHeight` are not rewritten, so the player's choice stays in settings and applies again when the larger desktop returns.

| layer | handling |
|---|---|
| product tests | `TitleSceneSizeTests.FullScreenStartWithStoredSizeLargerThanTheDesktopFitsTheDesktop` pins full screen startup with stored 1920 by 1080 on a 1280 by 720 desktop. `PlaySceneFitsWhenTheDesktopShrinksWhileFullScreen` pins a desktop shrink during full screen play. `PlaySceneFitsOnAltEnterAfterTheDesktopShrinksWhileWindowed` pins a desktop shrink while windowed followed by Alt+Enter. `StoredDisplaySizeSurvivesShrinkAndAppliesWhenTheDesktopGrowsBack` pins that the stored setting is untouched and applies again when the larger desktop returns. `FullScreenOptionOffOnTinyDesktopFallsBackToTitleRuleSize` pins the title rule fallback when no listed full screen size fits. `FullScreenAfterAltEnterRoundTripStaysFullScreenOnDesktopChange` pins that a desktop change after an Alt+Enter round trip stays full screen |
| oracle, scenarios, frames | unaffected. Those runs do not run on a smaller desktop than their stored size |
| persistence | unaffected. The stored setting keeps the player's chosen size |

## 80. Map mouse handlers guard off-map hex coordinates before reading a field (issue 578)

**Original.** `THSMapMouse.GetXhx` and `GetYhx` compute the column and row separately (`HSEngine.pas` 3540 to 3569). In the top 16 pixels of an odd column on row 0, or past the bottom of the map, `Xhx` is valid while `Yhx` is -1. Several mouse handlers test only `Xhx <> -1`, or test neither coordinate, before calling `MapContainer.GetField(Xhx, Yhx, L)`: `TCombatUnitSelectionControl.MouseDownEvent` (`AoWTC.pas` 3100, 3127, 3153 and 3171), `TCombatUnitSelectionControl.ExecuteMoveSelection` (`AoWTC.pas` 2982 and 2996), `TAoWHSMap.MouseMoved` (`AoWHSMap.PAS` 2478), `TSelectedArmy.MouseDownEvent` and `SelectPath` (`Army.PAS` 3819, 3851 and 3876), `TMoveSelector.SelectPath` (`Structur.PAS` 4202), `TAoWHSMapMouse.DblClick` (`AoWHSMap.PAS` 1203) and `THSMapMouse.MouseDown` through `SelectLocation` (`HSEngine.pas` 3586). With `Yhx` at -1, `GetField` reads memory in front of the map level's field block.

**Port.** Each site guards `HexY != -1` (and `HexX != -1` where the original omitted both) before calling `GetField` or `CalculateMovePath`. Where the original result is defined with `HexY == -1`, the port keeps it: a plain left click in `CombatUnitSelectionControl.MouseDownEvent` with `CurrentMove == -1` still enters `ExecuteMoveSelection` (`AoWTC.pas` 3169), a non-seated click still calls `UnselectLocation` (`AoWTC.pas` 3173), and a right click in `HexSpriteMapMouse.MouseDown` still calls `UnselectLocation` (`HSEngine.pas` 3594).

| layer | handling |
|---|---|
| product tests | `PortReview578Tests.CombatPlainClickWithLockedNearestUnitOnTopOddPixelRunsExecuteMoveSelection` pins the defined `ExecuteMoveSelection` path. `CombatNonSeatedClickOffMapUnselectsWithoutOutOfRangeRead`, `HexSpriteSelectionSelectLocationGuardsNegativeHexY`, `AowHexSpriteMapMouseDoubleClickGuardsNegativeHexY`, `SelectedArmyShiftClickGuardsNegativeHexY`, `SelectedArmyCtrlClickGuardsNegativeHexY`, `SelectedArmySelectPathGuardsNegativeHexY`, and `MoveSelectorSelectPathGuardsNegativeHexY` pin the guards on every other site |
| oracle, scenarios, frames | unaffected. No compared input clicks an off-map `HexY == -1` pixel on these handlers |
| persistence | unaffected. The guards add no stored state |

## 81. Reflecting pools center in stable list order (issue 578)

**Original.** `ComparePools` returns `Integer(Item1) - Integer(Item2)` (`ReflectingPool.pas` 97), so `TReflectingPool.NewFrame` cycles the camera across reflecting pools in heap-address order (`ReflectingPool.pas` 110).

**Port.** `ReflectingPool.ComparePools` returns 0, and `ReflectingPool.NewFrame` calls `SortStable`, so pools keep their deterministic insertion order from `ListReflectingPools`. Camera centering is presentation only and changes no saved state.

| layer | handling |
|---|---|
| product tests | `StableOrderTests.ReflectingPoolsKeepInsertionOrder` pins that `ComparePools` returns 0 and `SortStable` keeps insertion order |
| oracle, scenarios, frames | unaffected. Camera centering changes no save, and no compared frame fixture captures a reflecting pool camera cycle |
| persistence | unaffected. The change adds no stored state |

## 82. Healing Showers animates only healed armies the seated player sees (issue 578)

**Original.** `THealingShowersTE.Process` (`GlobalTargetSpells.pas` 2209 to 2220 on current recovery main, the old 2248 to 2258 in the October numbering) creates and places `TImageSequenceAnimation` on every healed army and gates only the sound and watch test on `VisibleForPlayer`. `TAnimation.AnimationControlMode` (`Animation.pas` 159 to 161) includes `amFixedVisible`, so `TAbstractAoWHSMap.UpdateDynamicScene` (`AoWHSMap.PAS` 833 to 860) adds every `DynamicFixedVisibleHS` child to `DynamicVisibleHS` with no exploration or fog check. `TAoWHSMap.DrawDynamicScene` (`AoWHSMap.PAS` 2983 to 2986) calls `inherited DrawDynamicScene` before `DrawFog`, and `TImageSequenceAnimation.Show` (`Animation.pas` 493 to 499) checks only `GetLhx = FAnimationMap.ViewL`. On an explored-but-fogged hex, `TAbstractAoWHSMap.DrawFog` (`AoWHSMap.PAS` 666 to 694) draws the transparent-keyed fog overlay `AoWHSSet.FGeneralImages[1]`, so the healing animation drawn before it shows through the fog and reveals the hidden army's position.

**Port.** The port follows the same draw path (`ImageSequenceAnimation` inherits `FixedVisible` from `Animation.cs`, `GameMap.UpdateDynamicScene` adds `DynamicFixedVisibleHexSprite` unconditionally, `StrategicMap.DrawDynamicScene` runs before `GameMap.DrawFog`, `ImageSequenceAnimation.Show` checks only `HexLevel`, and `GeneralImages[1]` leaves explored fogged terrain visible while `ArmyHexSprite.Show` hides the army). With the emulation switch off, `HealingShowersTokenEvent.Process` gates animation creation and `PlaceHex` on `VisibleForPlayer` alongside the sound check, so a fogged or unexplored hex shows no animation. Both visible and hidden armies still heal, and only presentation changes with no saved state affected. With the switch on (`GateSwitches.EmulateOriginalBugs`), every healed army receives the animation as in the original.

| layer | handling |
|---|---|
| product tests | `PortReview578Tests.HealingShowersAnimatesOnlyVisibleHealedArmies` pins port mode (both armies heal and only the visible hex receives an `ImageSequenceAnimation`). `RecoveryReview576Tests.HealingShowersAnimatesAHealedArmyThatIsNotVisible` pins the original un-gated placement under `GateSwitches.EmulateOriginalBugs` |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so compared runs match the original animation placement |
| persistence | unaffected. The guard adds no stored state |

## 83. A stored count stays inside the domain its byte holds (issue 558)

**Original.** Unit levels, spell levels and city sizes are 1 to 4, and a load refuses a value outside that range (section 62). A hero level is derived from experience and stops at `GetLevelMax`, which is 30 unless a campaign stores a lower `FHeroLevelMax` (`Hero.PAS` 1016 to 1026). `ExperienceToLevel` adds one table row per step and stops when the level reaches that maximum (`Hero.PAS` 1049 to 1060). The table has six rows, indexes 0 to 5 (`Combat.pas` 297). The loop indexes `Level div 5` and leaves the loop before level 30, so the last index it reads is 5.

Each count below is one byte, and every value those caps allow fits that byte.

Production and research store the turn count in a Shortint and decrement it only while it is above zero (`Structur.PAS` 125 to 126 and `Structur.PAS` 813). Zero completes the order. Minus one is the trade sentinel and does not count. A wrapped value from -128 to -2 also stays where it is, because the decrement runs only for a positive count.

A fire stores turns left as a Shortint (`Structur.PAS` 3368 to 3374, the byte write at 3371). `NewTurnDone` decrements a nonzero count and destroys the fire when the count reaches zero (`Structur.PAS` 3593 to 3596). A stored zero is permanent fire. It damages and is not destroyed (`Structur.PAS` 3598). The file byte 255 is the Shortint -1. That value decrements. It is not permanent fire.

Holy ground, unholy ground, a raised mountain and a poison plant store a Shortint and decrement it only while it is above zero. Frozen water decrements until the count is no longer above zero (`Structur.PAS` 4283 to 4304). A flood stores restore days as a Shortint, writes it with fallback -1 (`GlobalEnchantmentSpells.pas` 1241) and decrements until the count is no longer above zero (`GlobalEnchantmentSpells.pas` 1294 to 1295). An enchantment duration is a Shortint, and -1 means permanent. `GetDuration` returns that field as a Byte (`AoWAb.PAS` 933).

Building days are a Byte and decrement until zero (`Structur.PAS` 1483 to 1484). A duration ability is a Byte (`AoWAb.PAS` 10) filled from an Integer total (`AoWAb.PAS` 19). Altar recharge is a Byte that increments until it equals `GetRechargeDays` (`Altar.pas` 223). Sphere picks max is a Byte (`intf_P2_07.inc` 216).

A hero's stored level is a Byte (`intf_P2_07.inc` 42, the byte write at `Hero.PAS` 1650). A city upgrade level is a Byte (`City.pas` 2114). `SetUpgradeLevel` clamps it to the city size and then raises a value below 1 to 1 (`City.pas` 1991 to 1992). Unit upkeep is a Byte (`intf_P2_05.inc` 62). An army stores upkeep in a Byte (`intf_P2_07.inc` 431) and its `GetUpkeep` returns a Byte (`intf_P2_07.inc` 482). A unit resource returns upkeep as a Shortint (`intf_P2_05.inc` 251). City income is written through `SetIncome` of a Byte (`Crops.pas` 296, `City.pas` 1728 to 1735).

**Port.** The game model holds each count as a plain int. The own document keeps the one existing key for that count. No second key is stored. The document version stays 11.

A load of an original file and of an own document refuses a value outside the domain named here. The refusal matches a level outside 1 to 4. A computed value outside its domain is clamped to the nearer end. With `AOW_EMULATE_ORIGINAL_BUGS` on, that write keeps the original truncation, and a step uses the original byte wrap, so an oracle host keeps the original result.

Production turns left and turns total are -1 to 127. Minus one stays the trade sentinel. Fire turns left are 0 to 127. The file byte 255 sign-extends to -1 and is refused, and a stored 0 stays permanent. Holy ground, unholy ground, a raised mountain, a poison plant and an enchantment duration are -1 to 127. Minus one does not step, and a computed duration is clamped. Frozen water days and flood restore days are -128 to 127, the whole signed byte. A step below -128 clamps to -128 and the countdown ends, because the count is no longer above zero. Emulation wraps that step to 127 and the countdown continues. Building days, a duration ability and sphere picks max are 0 to 255, and a computed value above 255 is clamped to 255. Altar recharge is 0 to 10. The persist check and the file rule both read `CountDomain.AltarRechargeMinimum` and `CountDomain.AltarRechargeMaximum`. `GetRechargeDays` returns that maximum, and a step past the target lands on the target. A hero level is 1 to 30. `SetLevel` and the experience path already stop at `GetLevelMax`. A city upgrade level is 1 to 4 at load, the same cap as a city level, and 1 to the city size on a write.

The level cap bounds the turn totals that come from a unit level, a spell level or a city size. Those inputs are 1 to 4, so the totals fit -1 to 127. A test that needs a larger total overrides the time function and leaves the level inside 1 to 4.

`GetDuration` returns the stored int when the emulation switch is off, and the original byte when it is on. A permanent enchantment of -1 stays -1 on the port path. Hero upgrade event levels stay unsigned bytes. Dispel resistance stays a signed byte.

| layer | handling |
|---|---|
| product tests | `QuantityWrapTests` pins each load refusal, each clamp past the original byte, and a countdown inside the domain that reaches its end. `LevelCapTests` still pins 1 to 4 |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a computed count still truncates. A shipped file stays inside every domain, and a value outside it is refused at load |
| persistence | The own document stores the same key as before this change. An original file maps the byte as before, and the domain check then refuses a value outside it. No new member exists, so strict export is unchanged |

## 84. Leadership reads the named package bytes (issue 580)

**Original.** `TLeadershipAbility.GetAttack` and `GetDefense` (`AoWAb.PAS` 1216 and 1227) read one byte at `P4LeadershipAttack` and `P4LeadershipDefense` (`Combat.pas` 872 and 873). The shipping package `AoWEPACK.dpl` (image base `0x55700000`) places the attack bytes at VA `0x558E83E7` and the defense bytes at VA `0x558E83EB`. `GetAttack` is at VA `0x557661FC` and `GetDefense` at VA `0x55766210`. Each reader is `mov al, [eax+disp32]` and returns that byte. The nine named bytes from the attack base through the end of defense are 0, 1, 1, 2, 2, 0, 1, 1, 2. Attack level 5 reads 0. Attack levels 6, 7 and 8 read 1, 1 and 2. The next symbol starts at VA `0x558E83F0`. It is a 12-byte-stride table referenced at VA `0x5574CFC4`, and the recovered source does not name it. `GetLevel` returns a byte or 0. Level 0 returns 0 without a read. `AoW.exe` holds neither these tables nor these readers.

**Port.** A level of 0 or below returns 0. `GetLevel` does not return a negative level. A level from 1 through 4 reads that table's entry. With the switch off, a level above 4 uses the last entry of that table, which is 2. With the switch on, a read that lands on one of the nine named bytes returns that byte, so attack level 5 returns 0 and attack levels 6, 7 and 8 return 1, 1 and 2. An attack level of 9 or more, and a defense level of 5 or more, lands past the named bytes. The port does not reproduce that read. It uses the last entry of the table under the switch as well.

| layer | handling |
|---|---|
| product tests | `LeadershipTableTests` reads attack and defense at levels 5 and 9 with the switch off and on, and the named attack bytes at levels 6, 7 and 8 with the switch on. `PublishedCustomMapTests` loads TheRiverlandWars.hsm. That map stores a leadership level past the table, and activation completes |
| oracle, scenarios, frames | emulated for a named byte. A level past the named bytes uses the last entry, which is the same value the switch-off path uses |
| persistence | unaffected. The stored level is unchanged |

## 85. Day 1 rebuilds abilities and then updates the formation (issue 580)

**Original.** `TUnit.NewDay` (`Unit.PAS` 2120) runs when the day becomes 1. It clears the ability count and copies the abilities of the unit resource. That walk happens after `TArmy.Activate` has called `Update`, and `Update` calls `UpdateFormation` (`Army.PAS` 841 and 852). `TArmy.NewDay` (`Army.PAS` 2245) resets the destination, explores and initializes group behavior. It does not call `Update` or `UpdateFormation`. A new game therefore keeps the formation from before the ability rebuild, and external leadership applied by the first update is gone. A loaded game calls `Update` from activation after the abilities are already the stored day-1 set, so the leader bonus is present.

**Port.** After `StartNewMap` returns, each army calls `Update` again. That call is the whole `TArmy.Update` (`Army.PAS` 841). It sorts the units, updates visibility, fog, upkeep, concealment and the independent relation, calls `UpdateFormation`, and raises the update event. The pass runs after every day-1 ability rebuild, including a rebuild that runs later in the same walk than the army that owns the unit. The leader bonus matches a game that was saved and loaded. Under the switch the second call is left out, and a new game keeps the original gap. `TArmy.Activate` adds an army to a player army list only when the army has a player, so an army with no player is not in this pass.

| layer | handling |
|---|---|
| product tests | `DayOneLeadershipTests` takes an army with a leader through `Activate` and the day-1 `NewDay`, with the switch off and on. `PublishedCustomMapTests.OwnFormatSaveRoundTrips` starts each published map and compares the two own-format saves. TheRiverlandWars.hsm showed the leadership chain move to the front on the loaded start and stay there |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so a new game leaves the formation stale as the original does |
| persistence | unaffected. The stored ability data is the data the running game holds |

## 86. An own load keeps equal-priority sprites in stored order (issue 580)

**Original.** `TMapField.AddHS` (`HSEngine.pas` 2092) inserts a sprite before every sprite of equal show priority. A save writes the live list. A later load inserts that list again, so a run of equal priorities reverses. `msComparing` (`HSEngine.pas` 2884) is set only while a comparison load is prepared, and that load appends instead.

**Port.** An own-format load appends each stored hex sprite in document order. The map inside an own campaign save loads the same way since version 13. Before, a campaign held that map as an original image, and its load reversed the runs. The first load of an original map still inserts before equals, so the stack matches the original. Under the switch an own-format load inserts before equals as well.

| layer | handling |
|---|---|
| product tests | `EqualPrioritySpriteOrderTests` saves a field with two equal-priority sprites and loads the own document, the original image, the own document under the switch, and a document written in a known stored order. `PublishedCustomMapTests.OwnFormatSaveRoundTrips` starts each published map and compares the two own-format saves. Athendore.hsm and Coming of the Dread Lord.hsm store several flag messages of one resource on one hex, and the second save keeps that order |
| oracle, scenarios, frames | emulated. The hosts start with the switch, and an original-format load keeps the insert either way |
| persistence | The own document stores the live list. A load of that document keeps the list order |

## 87. A selection with no entry deactivates and one entry is current (issue 592)

**Original.** `TCombatUnitSelectionControl.GetTCUnitHS` returns nil when `FCurrentMove` is -1 (`AoWTC.pas` 2763 to 2768). A Shift click on the only selected unit unselects it, and the sprite unselect clears the whole selection (`AoWTC.pas` 3119 to 3122 and `TCUnitHS.pas` 457 to 463), so the next plain click goes to location selection. A Ctrl click on the only selected unit instead stores -1 as the current move and keeps the mouse capture (`AoWTC.pas` 3127 to 3150). Ctrl toggles the current entry inside a group, and the strategic side allows it only above one army (`Army.PAS` 3873 to 3890). A group of one with no current entry has no group move, and the single-unit branch of `ExecuteMoveSelection` then reads `GetTCUnitHS.FSelectedAbility` from nil (`AoWTC.pas` 3023 to 3028). `CalculateRangedPath` reads the same nil result (`AoWTC.pas` 2887 to 2898), and `TRangedPathHS.Show` reads `FSelection.GetTCUnitHS` while a ranged path is on screen (`AoWTC.pas` 4819 to 4844). On the strategic side a Shift add leaves a group with no current entry (`Army.PAS` 3845 to 3873), destroying one army of a group leaves one survivor with no current entry (`Army.PAS` 3673 to 3683), and `TSelectedArmy.ExecuteMove` reads the move settings at `FCurrentMove` (`Army.PAS` 3904 to 3914). Road building starts with the builder army current (`Army.PAS` 4120 to 4143). A Shift add then keeps the mode with no current army, `TSelectedArmy.ValidateSelection` reads `GetArmyHS.FArmy` (`Army.PAS` 3742 to 3749), and `TSelectedArmy.CalculateMovePath` reads `GetArmyHS.FArmy.FPlayer` in its road block (`Army.PAS` 3751 to 3793). Each nil read faults in the original.

**Port.** `MoveSelector.NormalizeSelection` holds one rule. The list primitives `AddMoveObject`, `DeleteMoveObject`, `DeleteMoves` and `SetCurrentMove` keep the original behavior, and the rule runs once at the end of each operation that changes a selection: a Shift click in either selector, a Ctrl click in the combat selector, a removal for death, flight, possession or army destruction, and `SelectBuildRoad`. A plain click, a rectangle and a current-move change inside a group already end in a right state and get no call. No entry left deactivates the selector and releases the mouse capture, the state before anything was selected. One entry left becomes the current entry, so a Ctrl click on the only selected unit ends with that unit still current and a destroyed group leaves its survivor current and movable. Two or more entries keep the original state, a group with no current entry included, and the selection events of the operations that worked stay the events of the original. `SelectBuildRoad` ends with exactly one entry, the builder army, current, active and captured, from every start, and does not start road mode when it cannot reach that state. In `SelectedArmy` the same rule ends road building when the one current army is not the builder army, and the road test also runs where road mode is used, in `ValidateSelection`, `CalculateMovePath`, `ExecuteMove` and `SetSelection`, because no change of an army's units reaches the selector. Road building never passes to another army and never validates a hex without its owner test. A unit or army that dies or leaves the battle leaves the list at the same moment, by the sprite or the army the entry holds and before the sprite loses its field, through `MoveSelector.RemoveMoveObject` and the army match in `SelectedArmy.OnDestroyArmy` (`Army.PAS` 3673 to 3683). `CalculateRangedPath` keeps its null test for a direct call from outside the selector, and `RangedPathHexSprite.Show` keeps its null test because a group with no current entry reaches it from the combat unit info window. The early returns in `ExecuteMoveSelection`, `SelectedArmy.ExecuteMove` and the owner test skip in `SelectedArmy.ValidateSelection` are gone, because the rule makes their states unreachable. A crash is never emulated, so the emulation switch does not apply to this entry.

| layer | handling |
|---|---|
| product tests | `SelectionNoCurrentUnitTests` drives the real mouse dispatch. A Shift deselect and a plain click that selects the next unit, a Ctrl click on the only unit and a plain click that selects the next unit, a Ctrl click and a Shift deselect and a plain click that selects again, a destroyed group army whose survivor moves on M, a rectangle drag with one, two and three units or armies and a destination click that plots a path, the selection event sequences of the original for a plain click, a Shift add, a Ctrl click, a Shift remove and a rectangle in both selectors, road building from a selected builder army with two destination clicks that give the road order, road building with two armies or another army selected ending with the builder alone current, road building after a Shift add and a destroy, road building ending when a non-builder army becomes current or the builder troop leaves a living army, a ranged path calculation with pre-plotted points and obstacles and no current unit, a ranged path draw with no current unit, the only selected unit dying and a plain click that selects the next unit, and one of two selected units dying with the survivor current |
| oracle, scenarios, frames | unaffected. Selection, capture and road mode are local view state between player inputs. Compared saves, token traces and frames record completed actions only, and none of them holds a selection between inputs |
| persistence | unaffected. The change adds no stored state |

## 88. A throwing map or campaign dispose still clears the slot (issue 607)

**Original.** `THSEngine.LoadHSM` (`HSEngine.pas` 5183) frees `FHSMap` and then calls `SetHSMap(nil)`. That free sits outside the empty `except` that swallows a later load error. `LoadHSMfromStream` (`HSEngine.pas` 5224), `NewHSM` (`HSEngine.pas` 5324) and `THSEngine.CloseHSM` (`HSEngine.pas` 5338) free the map and then clear it, with no `try`/`finally`. `TAoWEngine.CloseHSM` (`Army.PAS` 5895) calls the inherited close and then clears `FGameMap` and `AoWHSMap`. Any exception from that block is replaced with `exception occurred during CloseHSM`. `TAoWEngine.CloseCampaign` (`Army.PAS` 5983) frees `FCampaign` and then assigns nil. `TAoWCombatMap.Destroy` (`AoWTC.pas` 2213) calls the inherited destroy and then assigns `AoWCombatMap` nil. `THSMap.Destroy` (`HSMAP.PAS` 37) triggers the destroy events before that inherited destroy, and `TEObject.Destroy` (`Engine.pas` 2436) is `SetOwner(nil)`, so a raise from the events skips the owner clear and the global clear. `TAoWHSMap.ReleaseCombatMap` (`AoWHSMap.PAS` 2891) frees `FCombatMap` and then assigns nil. `TAoWHSMap.DestroyCombat` (`AoWHSMap.PAS` 2929) frees `FCombat` and then assigns nil. A raise from `Destroy` or `Free` skips the clear, so the half-freed object stays in the field. The next load, close or battle frees that same object again.

**Port.** `DisposeInstalledMap` disposes the installed map and then clears the hex sprite map slot when that slot still holds the map. Both steps run, and the dispose exception still leaves the method. `NewHsm` calls it before it installs the next map, and that dispose exception still leaves the method as the raw exception. `LoadHsm` reads beside the installed map and installs through `InstallReadMap`. A refused file leaves the installed map. `InstallReadMap` closes through `CloseHsm` before it installs the next map. A dispose throw from that close leaves as `InvalidOperationException` with the text `exception occurred during CloseHSM`. `CloseHsm` raises `HexSpriteMapClosing` before the dispose. `SetProgressHandler` assigns the handler field and invokes nothing, so a closing subscriber is the pre-dispose throw. A throw from a closing subscriber leaves the map in the slot, because the player retries the close. A throw from dispose clears the slot when it still holds that map and is still reported as `InvalidOperationException` with the text `exception occurred during CloseHSM` and with no inner exception. `GameMap.Dispose` runs every step and detaches the owner last. `CombatMap.Dispose` runs every step. It clears `GameEngine.CombatMap` only when that slot holds this map. A throw from `MapDestroying` or from the effects loop still clears the owner and that slot when it holds this map, so the engine does not dispose that map again. A dispose of an older combat map leaves a newer map in both pointers. `ReleaseCombatMap` runs the destroyed event, the dispose, the field clear and the seated-player reset, in that order. The field is cleared when it still holds this map. `DestroyCombat` runs deactivate, finalize, the turn-log branch, the dispose and the field clear, in that order. The field is cleared when it still holds this battle. A throw from the destroyed event, from deactivate or from finalize still runs the later steps, and the first exception leaves the method. `DestroyCombat` also takes the game-over lock and drops it in a later step, before the battle dispose. `ArmyCombatMoveTokenEvent` and the fast path of `ExplorationSite` take that lock across `DestroyCombat` and drop it by disposing the holder, so a throw from `DestroyCombat` still leaves the count at zero. The stored game-over events flush when the count reaches zero. A flush that throws while another exception is in flight is logged and that exception continues. A flush that throws on its own leaves. The next defeat is delivered. `TeardownSequence` logs each later exception with the step name. The hot-seat branch of an army battle takes the AI executor lock and the game-over lock and sets the combat mode to restoring before the user event, where `MoveT.PAS` 2939 does those three after the trigger, so a callback that runs at once leaves the mode at moving and the move continues. `TacticalBattle.Finalize` still runs the base finalize after the map release, so the executing flag is cleared, and the first exception leaves that method. The next battle starts. `CloseCampaign` disposes the campaign and then clears `Campaign` when the slot still holds that campaign. The dispose exception still leaves the method. `NewCampaign` creates the campaign with a null owner, so a campaign is never an engine child. There is no emulation switch. The port reads a map beside the installed one and closes the previous map through `CloseHsm` at install.

| layer | handling |
|---|---|
| product tests | `MapSlotTeardownTests` covers `LoadHsm`, `InstallReadMap`, `NewHsm`, `CloseHsm`, `CloseCampaign`, `ReleaseCombatMap` and `DestroyCombat`. A dispose that throws once leaves the hex slot, the combat slot and the owner empty. `NewHsm`, `CloseHsm` and the combat paths report the same exception as before. `LoadHsm` and `InstallReadMap` report `exception occurred during CloseHSM` when the previous map's dispose throws. The next load installs a new map. After `ReleaseCombatMap` the next `InitializeCombatMap` loads a battle map, and after `DestroyCombat` the next `CreateCombat` installs a battle. A one-shot throw from `CombatMapDestroyed` and a one-shot throw from a combat object in `Deactivate` each leave the field clear, and the next battle starts. Disposing an older combat map leaves the newer map in `GameEngine.CombatMap`. A throw from `DestroyCombat` in an army battle and in a site search leaves the game-over lock count at zero, and the player who then loses is out of the game. A second failing step of `ReleaseCombatMap` is logged with the step name. A hot-seat callback that runs twice releases the game-over lock and the AI executor lock once |
| oracle, scenarios, frames | unaffected. A compared run does not throw from map or campaign dispose |
| persistence | unaffected. No stored field changes |

## 89. Wall target rows keep the opponent cpu id (issue 513)

**Original.** `TCombatPredictorUnit.UpdateWallTargets` stores cpu id 0 in every cached row (`CombatPredictor.pas` 119 and 138). The stale-row scan and the fill loop then disagree with the plain target cache. With an opponent whose id is 0, stale rows stay and every other opponent is appended again. Without that opponent, every row is removed and recomputed on every update. Duplicates reach `RoundTargets` and `IncomingCombatValue`.

**Port.** With `GateSwitches.EmulateOriginalBugs` off, both wall-row construction paths store `u.CpuId`, as `UpdateTargets` already does. A repeated update keeps one row per opponent and adds no work. With the switch on, the rows store 0 and the original scan, duplication and work counts remain.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.WallTargetRowsKeepTheirOpponentIdsAndDoNotDuplicate` covers an opponent with id 0 under both switch states. `PredictorStaleTargetTests.TheWallScanKeepsRowsOrRebuildsThemUnderEmulation` covers the rebuild without opponent 0 |
| oracle, scenarios, frames | emulated. The hosts set the switch for comparison with native results, so these runs exercise the original cache behavior |
| persistence | unaffected. Predictor caches are runtime state |

## 90. Deleting a combat target returns its incoming wall value (issue 513)

**Original.** `TCombatObject.AddTarget` adds wall combat value to `Target.FIncomingWallCombatValue`, but `DeleteTarget` subtracts only ordinary incoming combat value (`Combat.pas` 5479 and 5506). Dead, fled and side-changing attackers leave their wall value on defenders. `TCombatWall.GetTargetPriority` reads the leaked total.

**Port.** With the switch off, `CombatObject.DeleteTarget` subtracts the reverse row's `WallCombatValue` before removing that row. The incoming total then equals the sum of `TargetedBy` after every add and delete. With the switch on, the subtraction is left out as in the original.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.DeleteTargetReturnsItsIncomingWallValue` and `CombatObjectCachesEqualARebuildAfterAddsDeletesSideMovesAndDamage` check the totals and reverse rows |
| oracle, scenarios, frames | emulated. Compared runs keep the original leaked total |
| persistence | unaffected. Target caches are rebuilt at runtime |

## 91. Predictor efficiency counts lost hit points (issue 514)

**Original.** A surviving damaged unit adds `Round(ObtainValue * HitPoints / (InitialHitPoints * 2))` to its side's loss (`CombatPredictor.pas` 886 and 887). `HitPoints` is the amount left, so a nearly dead survivor contributes less loss than a slightly damaged one.

**Port.** With the switch off, the loss numerator is `ObtainValue * (InitialHitPoints - HitPoints)`. With the switch on, the original integer multiplication and real division remain unchanged.

`InitialHitPoints` comes from a signed-byte hit-point count times 100. A surviving damaged unit has positive hit points below that initial value, so the subtraction is nonnegative and bounded by `InitialHitPoints`. The corrected path converts the obtain value and the initial hit points to `double` before multiplication. Its numerator and denominator therefore have no 32-bit integer multiply. The rounded term has magnitude at most half the obtain value and fits `int`, including every stored obtain value. The existing accumulation of side losses is unchanged.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.EfficiencyCountsHitPointsLostRatherThanLeft` gives 55 under emulation and 500 with the correction for the same survivors |
| oracle, scenarios, frames | emulated. Native comparisons retain the original loss term |
| persistence | unaffected. Efficiency is a runtime cache |

## 92. Target priority leaves the target-strength cache alone (issue 514)

**Original.** `TCombatObject.GetTargetPriority` and `TFastBattleUnit.GetTargetPriority` store priority divided by the attacker count in `FTargetStrength` (`Combat.pas` 5548 to 5552 and `AIGroup.pas` 6973 and 6993). They do not set the strength-invalid flag. A strength read before a priority read therefore changes every later strength read until the next target change. Safety and flee estimates depend on call order.

**Port.** With the switch off, neither priority implementation writes `TargetStrength`. The ordinary and fast-battle priority formulas are unchanged, so this correction adds no arithmetic. With the switch on, both write normalized priority into the strength cache as the original does.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.BaseTargetPriorityDoesNotOverwriteTargetStrength` covers the base method. `TargetPriorityDoesNotOverwriteTargetStrength` covers the fast-battle override and its `CombatUnit` strength reader |
| oracle, scenarios, frames | emulated. Compared runs keep the original call-order dependence |
| persistence | unaffected. These are runtime caches |

## 93. Defender melee estimates use defender damage types (issue 514)

**Original.** `TMeleeRound.CalculateUnitStrikes` and `CalculateStrikes` evaluate both sides with `FAttackerDamageTypes` (`AoWAb.PAS` 1575 to 1579 and 1686 to 1690). A defender's retaliation estimate therefore uses the wrong immunities and protections. The real defensive strike already uses `FDefenderDamageTypes`.

**Port.** With the switch off, each loop selects `_defenderDamageTypes` for a defender-side strike and `AttackerDamageTypes` otherwise. With the switch on, both loops use the attacker's types for every strike. Only type selection changes, so the damage arithmetic and its bounds are unchanged.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.DefenderStrikesUseTheDefendersDamageTypes` covers troop and combat-object entry points. A fire-and-physical attacker with physical immunity against a physical defender produces a positive emulated estimate and zero corrected estimate |
| oracle, scenarios, frames | emulated. Compared runs keep the original estimate |
| persistence | unaffected. Melee rounds are runtime estimates |

## 94. Predictor work is charged once (issue 514)

**Original.** `TCombatPredictor.Execute` charges `FWork * 58` but never resets `FWork` (`CombatPredictor.pas` 461). Every later execution charges all earlier target evaluations again and consumes more of the AI time slice.

**Port.** With the switch off, `Execute` captures the current work and resets `Work` before charging the captured value. The next execution charges only work done since that point, including zero for a fully cached repeated execution. With the switch on, the lifetime total is charged every time. The multiplication by 58 is unchanged, and `Work` remains a count of target evaluations accumulated between charges.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.ExecuteChargesOnlyWorkDoneSinceThePreviousCharge` records charges 116 and 0 with the correction and 116 twice under emulation |
| oracle, scenarios, frames | emulated. Compared runs retain the original process-time charges |
| persistence | unaffected. Work and process time are runtime counters |

## 95. Deleting a predictor unit subtracts its side strength (issue 513 cache audit)

**Original.** `TCombatPredictor.DeleteUnit` adds the deleted unit's strength to every damage-type total (`CombatPredictor.pas` 479 to 481). The side totals then count that unit twice rather than removing it. This is the same asymmetric running-total class as section 90, found during the requested cache audit.

**Port.** With the switch off, deletion subtracts each strength value that `AddUnit` added, and it reads strength only for a troop that is neither disposed nor retired. After pruning departed units, the predictor clears and rebuilds the affected side total from the remaining live troops, so no disposed troop is read. With the switch on, deletion adds the value and pruning leaves the old total as in the original. The strength arithmetic and its operands are unchanged apart from the sign of the same loaded value.

| layer | handling |
|---|---|
| product tests | `CombatEstimateCacheTests.DeleteUnitSubtractsItsSideStrength` checks the remaining side total under both switch states. `PredictorCachesEqualARebuildAfterAddsDeletesAndRepeatedSetup` compares every damage-type total with a rebuild |
| oracle, scenarios, frames | emulated. Compared runs retain the original addition |
| persistence | unaffected. Predictor side strengths are runtime caches |

## 96. Showing a panel clears its hidden mark (issue 533)

**Original.** `TAOWPanel.SetVisible` sets `FHidden` when it shows a panel (`AoWPanel.pas` 191 to 211). The next draw treats the panel as though it had just been hidden.

**Port.** A shown panel clears `IsHidden`. With the switch on, it keeps the original assignment and marks the panel hidden.

| layer | handling |
|---|---|
| product tests | `ControlsReview533Tests.ShowingAPanelClearsItsHiddenMark` pins both switch states (deviations.md section 96) |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so the compared draw keeps the original hidden mark |
| persistence | unaffected. Panel visibility is not saved state |

## 97. Moved masked windows invalidate strips at the frame edges (issue 533)

**Original.** `TAOWWinManager.DrawSurface` starts the right strip of a window that moved left at `FWinLeft + FFrameRight`. The top strip of a horizontal move ends at `FBackRect.Top + FFrameBottom` (`AOWWinManager.pas` 276 to 325).

**Port.** The right strip starts at the right edge of the new right frame. The top strip uses the top frame height. With the switch on, both original edges remain.

| layer | handling |
|---|---|
| product tests | `ControlsReview533Tests.MovedMaskedWindowUsesTheNewRightFrameAndTheOldTopFrame` pins both switch states (deviations.md section 97) |
| oracle, scenarios, frames | emulated. The hosts start with the switch, so the compared dirty rectangles use the original edges |
| persistence | unaffected. Dirty rectangles are not saved state |

## 98. The peace answer counts gold and mana escrow (issue 524)

**Original.** `OfferPeace.AnswerAI` adds `EscrowGold` twice in the outnumbered peace answer (`Diplomacy.pas` 758). The sibling war declaration adds gold and mana. The port copied the doubled gold term.

**Port.** With the emulation switch off, the peace answer compares the random threshold with `EscrowGold + EscrowMana`. With the switch on, it keeps the doubled gold term. A mana-only offer can therefore be accepted in port mode and is rejected in emulation.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.PeaceAnswerCountsEscrowMana` pins both switch states (deviations.md section 98) |
| oracle, scenarios, frames | emulated. AI diplomacy keeps the original threshold |
| persistence | unaffected. The escrow members are unchanged |

## 99. A failed save restores the turn timer (issue 524)

**Original.** `SaveGameTokenEvent.Execute` enables the turn timer only after a successful save (`MoveT.PAS` 1866 to 1881). An exception leaves it disabled.

**Port.** The enable call runs in `finally`, after both a successful save and a caught failure. No emulation branch exists because a failed save is outside the compared runs and the successful path is unchanged.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.FailedSaveRestoresTheTurnTimer` refuses the write and reads the restored timer (deviations.md section 99) |
| oracle, scenarios, frames | unaffected. They do not inject a save failure |
| persistence | unaffected. The save bytes and failure handling are unchanged |

## 100. Incoming e-mail validates and releases both preview maps (issue 524)

**Original.** `EmailGameControl.ValidateIncomingGame` checks the previous map's current player against the new map's player count (`Diplomacy.pas` 2606 to 2614). A current player outside the previous map's own count reads past that list.

**Port.** The guard reads `previousMap.Players.Count`. Both previews are disposed in nested `finally` blocks, so a failure while disposing one still releases the other. The earlier port left both previews undisposed on the refusal path. No emulation branch exists because emulation never reproduces the invalid read or the leak. A rejected overwrite takes the next unused file name instead of disappearing into the exception log.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.IncomingEmailChecksThePreviousMapsOwnPlayerCountAndDisposesBothMaps` uses a previous map with fewer players and counts both disposals (deviations.md section 100) |
| oracle, scenarios, frames | unaffected. They do not receive PBEM turns |
| persistence | unaffected. Only preview reads and the destination choice change |

## 101. Day-1 hero counts exclude the detached leader (issue 524)

**Original.** Day 1 leaves the detached leader in `Player.Heroes`, as section 64 records. `UpdateHeroJoin` starts the first offer when that list holds one hero. `HeroCountMax` is compared with the same count, `TurnInfo.Heroes` stores it, and `GetAverageHeroCount` averages it. Continuous play therefore counts one hero too many on a custom map without fixed leaders.

**Port.** Section 64's emulation-gated removal also corrects those consumers in port mode. The first-offer rule asks for no hero beside the leader in port mode and for one hero under emulation. Section 170 has the case of the campaign, where the leader stays in the list. The cap comparison, turn statistics, and average read the resulting list without another special case.

| layer | handling |
|---|---|
| product tests | `Day1LeaderRemovalTests.HeroConsumersUseTheCorrectedDay1Membership` pins the statistics, average, and cap comparison. `FirstHeroOfferUsesTheEmptyPortHeroList` and `FirstHeroOfferKeepsTheOriginalCountUnderEmulation` pin both first-offer rules (deviations.md section 101) |
| oracle, scenarios, frames | emulated. Day-1 membership and the first-offer condition match the original |
| persistence | unaffected. `Player.Heroes` remains runtime membership, with own-format membership covered by section 70 |

## 102. The PBEM end-turn fallback uses its player argument (issue 524)

**Original.** The non-playing or non-human arm of `PbemPlayerControl.EndTurn` calls the base method with the current player instead of the method's `player` argument.

**Port.** The fallback passes `player`, matching the playing-human arm and the base contract. No emulation branch exists because compared runs do not drive a PBEM hand-over.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.PbemEndTurnUsesItsPlayerArgumentOutsideThePlayingHumanArm` separates the current and passed players and reads the passed player's end-turn state (deviations.md section 102) |
| oracle, scenarios, frames | unaffected. They do not run PBEM hand-over |
| persistence | unaffected for compared saves. The correct player receives the turn notices in PBEM play |

## 103. Campaign exit saving checks the campaign file name (issue 524)

**Original.** `PlayerControl.ExitGame` and `SaveGameOnExitCallback` test the strategic map extension when deciding whether a campaign already has a save name. A campaign map extension can hide an existing campaign save name and produce an unnecessary Save As prompt.

**Port.** Both decisions test `Campaign.FileName` with `DocumentKind.CampaignMap`. The prompt also names that campaign file. No emulation branch exists because this is an exit-dialog path outside compared runs.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.CampaignExitSaveChecksTheCampaignFileNameAtBothDecisions` pins the named prompt and the direct-save decision (deviations.md section 103) |
| oracle, scenarios, frames | unaffected. They do not drive the exit dialog |
| persistence | unaffected. The existing campaign save name selects the same save operation |

## 104. Canceling a connection save exits once (issue 524)

**Original.** `PlayerConnectionEventLog.ExitSaveGameCallback` calls `ExecuteExitGame` in the empty-file arm and again after the conditional (`PlayerC.PAS` 1703 to 1711).

**Port.** The empty-file arm does nothing, and the single trailing exit runs for cancel and for a successful save. No emulation branch exists because the duplicate UI exit is outside compared runs.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.CancelingAConnectionSaveExitsOnce` counts one exit (deviations.md section 104) |
| oracle, scenarios, frames | unaffected. They do not open the connection-loss dialog |
| persistence | unaffected. No save is written on cancel |

## 105. Unassigned leader skill points fail validation (issue 524)

**Original.** `Player.Validate` adds the unassigned-skill-point diagnostic but leaves its result true (`Player.PAS` 536 to 542). The sphere and placement diagnostics return false.

**Port.** With the emulation switch off, the skill-point diagnostic also returns false. With the switch on, validation keeps the original success result after logging the diagnostic.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.UnassignedLeaderSkillPointsFailMapValidation` pins both switch states and the diagnostic (deviations.md section 105) |
| oracle, scenarios, frames | emulated. A compared map with unassigned points keeps the original acceptance |
| persistence | qualified. Port mode refuses a map with unassigned leader skill points, while emulation accepts it |

## 106. A duplicate empty player name gets a suffix (issue 524)

**Original.** `SetupControl.ValidatePlayerName` reads the last character of a duplicate name without checking its length (`AoWSetup.pas` 986 to 990). Two empty names fault.

**Port.** An empty name takes the no-digit arm and becomes `2`. A duplicate nonempty name without a trailing digit from 1 to 8 gains that same shipped suffix. No emulation branch exists because emulation never reproduces a crash.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.DuplicateEmptyPlayerNameGetsANumericSuffix` validates the second empty name, a duplicate `Bob`, and a duplicate `Ann8` (deviations.md section 106) |
| oracle, scenarios, frames | unaffected. They do not join a setup session with an empty name |
| persistence | A duplicate nonempty name without a trailing digit from 1 to 8 is stored with the shipped suffix `2` |

## 107. A rejected setup preview is disposed (issue 524)

**Original.** `SetupControl.PickMap` frees a preview only on the accept arm (`AoWSetup.pas` 1209 to 1215). An e-mail map or a map rejected by another host rule stays allocated.

**Port.** A `finally` disposes the preview on accept, reject, and exception paths. No emulation branch exists because only resource lifetime changes.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.RejectedPreviewMapIsDisposed` rejects an e-mail map and counts its destruction (deviations.md section 107) |
| oracle, scenarios, frames | unaffected. Preview content and acceptance are unchanged |
| persistence | unaffected. No file changes |

## 108. Multi-move validation combines every event (issue 524)

**Original.** `MultiMoveTokenEvent.Execute` overwrites `valid` while walking events down to index 0 (`MoveT.PAS` 3317 to 3326). The first event alone decides the reported result and whether the moves execute.

**Port.** With the emulation switch off, a conditional expression combines the current value with each `events[i].Validate()` call, so every event runs its validation and any invalid event rejects the multi-move. With the switch on, the assignment keeps only the first event's result.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.MultiMoveCombinesEveryValidation` places a valid event before an invalid one and pins both switch states (deviations.md section 108) |
| oracle, scenarios, frames | emulated. Multi-move execution and validation reports keep the original result |
| persistence | unaffected. The event list is unchanged |

## 109. Campaign-transfer preview failure releases the map (issue 524)

**Original.** `CampaignTransferSettings.SetupSelection` frees its preview after the transfer values are read (`Diplomacy.pas` 2044). An exception during those reads leaves the preview allocated. `SetupControl.PickMap` has the same gap on its accept path beside the rejected-preview leak in section 107.

**Port.** Both methods dispose their previews in `finally`, covering refusal, success, and exception paths. No emulation branch exists because only resource lifetime changes.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.CampaignTransferFailureDisposesThePreview` throws after a successful preview read and counts its destruction. `RejectedPreviewMapIsDisposed` covers the PickMap refusal arm (deviations.md section 109) |
| oracle, scenarios, frames | unaffected. Preview content and successful transfer values are unchanged |
| persistence | unaffected. No file changes |

## 110. A refused negotiation move cancels the answer's effects (issue 524)

**Original.** `NegotiateTokenEvent.Accept` and `Reject` pass the result of `CreateArmyMoveTokenEvent` to the executor without a nil check (`Diplomacy.pas` 216 to 220 and 238 to 242). A stored move cost above the army's current points passes `Validate`, which has no move-point comparison, but the factory returns null. Accept has already deducted the gold when the null is inserted. Reject inserts the null attack on the same path. The army target also transfers before Accept discovers that the current payer balance is below the offered gold.

**Port.** `NegotiateTokenEvent.Execute` checks the current payer balance and creates the required move before it asks the field or target. A failed check reports validation failure and ends the token without asking the target, so there is no transfer, gold payment, success message, or queued move. The target handlers keep their target-specific pledge checks. Accept and Reject use the prepared move, and a direct call outside Execute keeps guarded gold and factory fallbacks. The token owns each prepared move until executor handoff. Handoff clears the token field before insertion. Every other exit releases the retained move, including a refused accept, no target answer, an exception, and token disposal. `Validate` keeps the original checks and does not compare stored and current move points. No emulation branch exists because emulation never reproduces a crash.

| layer | handling |
|---|---|
| product tests | `NegotiationAndSetupTests.AcceptWithStoredCostAboveCurrentPointsTakesNoGoldAndQueuesNoMove` and `RejectWithStoredCostAboveCurrentPointsQueuesNoAttackAndDoesNotThrow` cover the token boundary. `NegotiateTransactionTests` drives an independent army and a city with its garrison through accept and reject with too few move points and accept with too little current gold. It checks owners, gold, mana, unit counts, messages, and queued events, and proves the target is not asked. The successful army accept pays once and executes the prepared combine. Release-count tests cover refused accept, no target answer, target exception, disposal before execution, and executor handoff followed by token disposal |
| oracle, scenarios, frames | unaffected. They do not inject move-point loss or gold loss between a queued negotiation and its answer |
| persistence | unaffected. Stored move points and the negotiation token keep their existing fields |

## 111. Transfer and leader setup close their brackets on failure (issue 524)

**Original.** `CampaignTransferSettings.ExecuteSelection` ends its synchronized bracket only after all transfer work. An exception leaves the map synchronized, which changes later random calls. `SetupControl.SetupMap` clears `Leader.UpdateFromLibrary` only after `Leader.Assign`, so an exception leaves hero persistence in the updating mode.

**Port.** `ExecuteSelection` calls `SynchronizeEnd` in `finally`. `SetupMap` calls `UpdateFromLibraryEnd` in `finally`. No emulation branch exists because compared runs do not inject these failures and successful behavior is unchanged.

| layer | handling |
|---|---|
| product tests | `NegotiationAndSetupTests.TransferFailureClosesTheSynchronizedBracket` throws with no leader and reads a clear synchronized state. `LeaderAssignFailureClearsUpdatingFromLibrary` throws from Assign and reads a clear UpdatingFromLibrary flag (deviations.md section 111) |
| oracle, scenarios, frames | unaffected. No failure is injected |
| persistence | unaffected. Successful transfer state and leader assignment are unchanged |

## 112. Preview teardown and layout retries finish every pending step (issue 524)

**Original.** The port's e-mail preview cleanup ran two disposals in one `finally`, so a throwing first dispose skipped the second. `LayoutSession.Resolve` consumed fixups as soon as a module registered, and a later failure discarded the module without restoring those fixups. A replacement module missed the assignments and other components could retain references to the disposed tree.

**Port.** E-mail preview disposal nests the two `finally` blocks, so both maps are released even when the first dispose throws. `LayoutSession` retains applied fixups by module and requeues them when that module fails. A replacement applies them again, and an unreplaced failure leaves them pending instead of silently succeeding with stale references. No emulation branch exists because these are port-only failure paths.

| layer | handling |
|---|---|
| product tests | `SessionReview524Tests.PreviousPreviewDisposeFailureStillReleasesTheIncomingPreview` throws from the previous map teardown and counts both releases. `LayoutSessionTests.FailureAfterResolveForgetsTheModuleAndAllowsTheSameNameAgain` also proves that the replacement receives the consumed fixup (deviations.md section 112) |
| oracle, scenarios, frames | unaffected. Normal preview and layout behavior is unchanged |
| persistence | unaffected. No stored state changes |

## 113. Diplomatic tokens act only while the action is unanswered (issue 524)

**Original.** `DiplomaticAction.CanAccept` and `CanReject` always return true, and `CanSend` checks only resources and the proposal. A duplicate token can accept or reject an answered action, move a settled log through a null reference, or deduct resources for a second send while the first offer remains unanswered.

**Port.** Accept and reject require `Reaction == None`. Send also requires that state and no earlier successful send, held in a runtime flag. A duplicate token finishes without another resource deduction, relation change, or log move. The flag is not persisted. This is a transaction guard, not an emulation branch.

| layer | handling |
|---|---|
| product tests | `SessionOriginalBug524Tests.SettledDiplomaticActionCannotBeAcceptedOrRejectedAgain` rejects a second answer. `DuplicateDiplomaticSendDoesNotChargeEscrowTwice` sends once, proves the second CanSend is false, and keeps gold and mana unchanged (deviations.md section 113) |
| oracle, scenarios, frames | unaffected. Normal first-send behavior is unchanged |
| persistence | unaffected. Reaction and the runtime sent flag supply the guard, and no field is added to stored state |

## 114. A failed song advances within one playlist round (issue 529)

**Original.** `TSongPlayer.Play` and `PlayEx` leave `spPlaying` set when the backend rejects a song. `Update` advances on the next tick and retries song 0 after the last song (`Sound.pas:909-967`). An early port addition cleared `spPlaying` and retried only after a list change. It also restarted song 0 after an explicit stop when the list changed.

**Port.** A direct play or an update tries each song at most once in list order, wrapping at the end. A failure skips to the next song. A success starts that song. One full round of failures clears `spPlaying`, and later updates do not retry. A list change that removes the playing song also spends one full round through `Play(0)`. A list change after an explicit stop leaves playback stopped. This avoids both the original's retry of one corrupt song on every tick and the early port's silent stall.

Restoring a saved song seeks its order but does not restore a tempo change made inside that order or its row position. libopenmpt derives tempo from the pattern and exports current speed only for reading. The saved `Speed` value remains for diagnosis. This is a small known difference after a load.

| layer | handling |
|---|---|
| product tests | `SongRetryTests.AFailedSongSkipsToTheNextSong`, `OneFullFailedRoundStopsWithoutRetryingOnUpdate`, and `AListChangeAfterStopDoesNotRestartAStoredFailure` pin this section, 114 |
| audio | the playlist uses fake backends and no audio device. Real module rendering is unchanged |
| oracle, scenarios, frames, persistence | unaffected. Song failure handling changes no saved state or presented image |

## 115. The Sfx volume getter uses the 0 to 127 master scale (issue 529)

**Original.** `TGalaxySoundSystem.GetSFXVolume` divides Galaxy's 0 to 127 sample master by 32767 and rounds (`GalSndS.pas:458-466`). Every nonnegative setting therefore reads 0.

**Port.** `SdlSoundSystem.GetSfxVolume` divides by 127, the inverse of the setters' scale. Settings of 0, 50, and 100 read back 0, 50, and 100. The original has no reader of this getter, and no compared save, trace, or frame depends on it, so there is no emulation switch.

| layer | handling |
|---|---|
| product tests | `PlatformAudioTests.SfxVolumeRoundTripsThroughGalaxyMasterScale` pins this section, 115 |
| audio | `GalaxyChecks` checks the corrected getter with a memory mixer and no audible output |
| oracle, scenarios, frames, persistence | unaffected. The getter has no game reader and changes no saved state or presented image |

## 116. Save names keep dots before a final save extension (issue 531)

**Original.** The save dialog and the exit-save default cut a name at its first dot (`AoWFileDialog.pas:362-363` and `:477-481`, `PlayerC.PAS:326`). A stored name such as `Mountain Clash.hsgn.asg` becomes `Mountain Clash.asg`.

**Port.** With `GateSwitches.EmulateOriginalBugs` off, a file-derived default loses exactly one final file ending, whatever that ending is. A typed name or a title inside the map keeps every other dot. The save-name path-part validation still applies. With the switch on, that one method returns the original prefix before the first dot for typed, remembered and exit-save names.

| layer | handling |
|---|---|
| product tests | `FileDialogRegressionTests.SaveNamesFollowTheOriginalBugSwitch` pins both switch states. `FileNamesLoseExactlyOneLastEnding` covers a file-derived default. `MapTitlesKeepTheirDots` covers a title inside the map (deviations.md section 116) |
| oracle, scenarios, frames | emulated. Dialog text and written names keep the original first-dot truncation |
| persistence | qualified. Port mode removes one file ending from file-derived names and preserves dots in typed names and map titles. Emulation truncates at the first dot as the original does |

## 117. The wizard tower price ends with a full stop (issue 631)

**Original.** `WizardsTowerDialog.ShowTower` ends the gold price with a comma (`AoW.exe`, `ShowTower`). The comma is a slip. A full stop is the mark this sentence takes.

**Port.** The price ends with a full stop. With `GateSwitches.EmulateOriginalBugs` the price ends with the shipped comma.

| layer | handling |
|---|---|
| product tests | `OriginalDialogBugTests.WizardTowerPricesFollowTheOriginalOnlyUnderEmulation` pins both switch states (deviations.md section 117) |
| oracle, scenarios, frames | unaffected. No expectation records this label |
| persistence | unaffected. The price is a label and is not stored |

## 118. The intro film plays at the music volume (issue 49)

**Original.** `TIntroScene.InitializeSound` releases the sound system and plays the film through a DirectSound buffer of its own (`AoWIntroScene.pas` 42 to 75). It creates the buffer without volume control and never sets a volume, so a player who turned the music down or off still hears the film at full volume.

**Port.** The film's sound is a stream in the mixer (`SoundStream`) with the gain of the music. A change of the music volume takes effect with the next block of 50 ms while the film plays. The film is silent when the music is off or its volume is 0, and it keeps its time. The effects volume has no part in it (owner, 2026-12-23).

| layer | handling |
|---|---|
| product tests | `SoundStreamTests.TheStreamFollowsTheMusicVolumeWhileItPlays` changes the volume and the music switch between blocks and checks the output and the position |
| oracle, scenarios, frames | unaffected. No compared run plays the film, and none compares sound, so the switch `AOW_EMULATE_ORIGINAL_BUGS` has no part in it |
| persistence | unaffected. The film stores nothing |

## 119. A bridge at the edge of the map connects (issue 521)

**Original.** `THexagonBridge.Connect` and `Disconnect` (`HxBridge.pas` 117 and 135) step their walk over the six neighbours inside the bounds test, so a neighbour off the map holds the walk for ever. `UpdateExclusiveMoves` (`HxBridge.pas` 246) reads the terrain of its neighbours with no bounds test. `DirectionValid` accepts a bridge that leads north to south in column 0, so a bridge can stand there. The map editor of the original lays a border six hexes wide around every level (`TAoWHSMap.InitializeMapLevel`, `AoWHSMap.PAS` 2261), and no piece stands on the border, so its own maps never meet the case.

**Port.** `HexBridge.Connect` and `Disconnect` step the walk after the test, and a neighbour off the map is no side of the bridge. There is no emulation switch, because the original computes no result here.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.ABridgeOnTheEdgeOfTheMapConnectsAndDisconnects` places a bridge in column 0 and fails after a bound of 20 seconds without the fix |
| oracle, scenarios, frames | unaffected. The border keeps a bridge off the edge of a compared map |
| persistence | unaffected. No stored field changes |

## 120. A cave that leads nowhere is no way (issue 521)

**Original.** `TCave.MoveExclusive` (`Cave.pas` 214) reads the terrain of its destination when the entrance is idle and there is no destination. The other members of the cave (`Destroy`, `EnterMovePoints`, `CanEnterSelection` and `ArmyPlaced`) step one level up or down with no bounds test, so an upward cave on level 0 (section 121) reads level -1.

**Port.** `Cave.DestinationLevel` gives the level an entrance leads to, or null for an idle entrance and for one that leads off the map. Without a destination the cave offers no move, no unit enters, the enter cost is -1, and an army on it explores nothing. There is no emulation switch, because the original fails here.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.ACaveThatLeadsNowhereIsNoWayAndNoError` covers an idle entrance, an upward cave on level 0 and a downward cave on the last level |
| oracle, scenarios, frames | unaffected. A cave with a destination gives the same answers as before |
| persistence | unaffected. No stored field changes |

## 121. An upward cave needs a level above it (issue 521)

**Original.** `TCave.CanPlace` (`Cave.pas` 161) tests the level below a downward cave and accepts an upward cave on every level. Outside the edit mode the placement of an upward cave on level 0 then reads level -1.

**Port.** With the switch off, `Cave.CanPlace` rejects an upward cave on level 0. With the switch on, it accepts one as the original does.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.ACaveNeedsALevelToLeadTo` pins both directions on both levels and the emulated answer |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. A load does not ask `CanPlace` |

## 122. An idle hero has no casting to cancel (issue 519)

**Original.** `THero.CancelCasting` (`Hero.PAS` 2264) compares the spell in progress with -1, but the idle spell id is 0, so the test is always true. A cancel for an idle hero queues a `THeroUpdateTE` that fails and stops the token run of that turn (`erDoneHalt`). The spell book shows its cancel button only while the hero casts.

**Port.** With the switch off, `Hero.CancelCasting` queues a token only for a hero with a casting in progress. With the switch on, an idle hero queues one too.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.OnlyAHeroWhoCastsHasACastingToCancel` counts the queued tokens of an idle and of a casting hero under both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. No stored field changes |

## 123. A mana deficit ends the player's own global enchantments (issue 519)

**Original.** `TGlobalMagicControl.OutOfMana` (`Spells.PAS` 2747) starts its search with the last global enchantment of the world, whoever owns it, and replaces it only by a cheaper one of the player. A player without global enchantments ends those of the others, city enchantments included, one after another, until their upkeep covers the deficit. Every playing player gets the removed log (`EventLog.DistributeEventLog`). A player whose own enchantments all cost more than the last one ends that one too. A flood that ends stays in the list without upkeep until its water has gone (`TFloodEnchantment.Deactivate`, `GlobalEnchantmentSpells.pas` 1322). Any later deficit that reaches this step freezes while a receding flood is the last enchantment of the world, or belongs to the player in deficit. An upkeep of 0 is below every other, so the search picks that flood again and again, the deficit never shrinks, and the game hangs.

**Port.** With the switch off, `GlobalMagicControl.OutOfMana` ends the player's own global enchantments, the cheapest first and the last one among equals, until the deficit is covered or none is left. An enchantment without upkeep covers nothing and stays. Each step covers at least one point, so the loop ends. With the switch on, the original search remains. The freeze is not emulated. The loop stops when the picked enchantment has no upkeep and `Deactivate` returned false. The unit enchantments of the player go first in both cases (`PlayerMagicControl.OutOfMana`), as in the original. The city, watcher and smoke cloud enchantments stand in the global list and follow the same order.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.AManaDeficitLeavesTheEnchantmentsOfOthersAlone` pins both switch states. `AManaDeficitTakesTheOwnCheapestEnchantmentsUntilItIsCovered` checks the order and the end. `AManaDeficitThatEndsAFloodComesToAnEnd` runs in both switch states and has a bound of 20 seconds |
| oracle, scenarios, frames | emulated. The hosts set the switch, so a compared run ends the enchantments the original ends |
| persistence | a save after a deficit holds the enchantments that remain. The format is unchanged |

## 124. Fire spreads into row 0 (issue 521)

**Original.** `TFire.NewTurnDone` (`Structur.PAS` 3561) accepts a neighbour with X of 0 or more and Y of more than 0, so a fire never spreads into the top row of a map. On a map of the original editor that row is border, which does not burn.

**Port.** With the switch off, `Fire.NewTurnDone` accepts row 0. With the switch on, it leaves the row out. The random calls differ only for a fire in row 0 or 1, and both rows are border on a map of the original editor.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.AFireSpreadsIntoRowZero` pins both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch, and rows 0 and 1 of a compared map are border |
| persistence | unaffected. No stored field changes |

## 125. A ground effect of the independents ends early too (issue 521)

**Original.** `TPoisonPlant`, `THolyGround` and `TUnHolyGround` give back the ground under them when a new ground spell takes the hex, but only when their caster is a player above 0 (`PoisonP.pas` 236, `HolyG.pas` 240, `UnHolyG.pas` 238). Player 0 is the independents. An effect without a caster, which a map maker placed, has the player -1. The turn count of the same effects does include player 0.

**Port.** With the switch off, an effect of any caster with days left ends early. With the switch on, one of player 0 stays. An effect without a caster stays in both cases.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.AGroundEffectOfTheIndependentsEndsEarlyToo` covers the three effects under both switch states. `MapFieldNotificationTests.RestoreTerrainRunsRealHolyGroundAndPoisonPlantWithGuardsInBothStates` keeps the effects without a caster |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. No stored field changes |

## 126. A hidden army is noticed inside true vision only (issue 521)

**Original.** `TAoWHSMap.UpdatePlayerSeen` (`AoWHSMap.PAS` 2359) sets the flag that shows hidden armies at the first owned hex inside the true vision radius and never clears it. The walk of an army or a structure starts on its own hex, so the flag is set for the whole sight range, and every hidden army in sight counts as seen. The flag has no defined value when no owned hex is inside the radius. The result is the day a player first and last saw another, which decides whom diplomacy knows.

**Port.** With the switch off, each hex decides the flag by its own distance. With the switch on, the flag stays set. The port starts it at false in both cases.

| layer | handling |
|---|---|
| product tests | `MapFieldQueryTests.UpdatePlayerSeenCarriesSeenAlwaysAcrossRadiusOnlyInTheOriginal` places a hidden army outside the radius, with and without an owned hex inside it, under both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch, so the compared first and last days are those of the original |
| persistence | a save holds the first and last days. The format is unchanged |

## 127. A move starts in every row of a high map (issue 521)

**Original.** `TMoveControl.SetupMove` (`MoveT.PAS` 1208) tests the row of the start against the width of the level. On a map higher than wide, a move from a row past the width fails the assertion `Invalid settings (TMoveControl)`. The editor of the original makes square maps only (`NewMapDialog.pas` 56 to 72).

**Port.** With the switch off, `MoveControl.SetupMove` tests the row against the height. With the switch on, it tests the width.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.AMoveStartsInARowPastTheMapWidth` pins both switch states on a map of 3 by 6 |
| oracle, scenarios, frames | emulated. Every compared map is square, where both tests agree |
| persistence | unaffected. No stored field changes |

## 128. A terrain change at the right edge reports its hexes (issue 521)

**Original.** `THSMap.ChangeTerrain`, `ChangeTerrainEx` and `ClearTerrain` (`HSMAP.PAS` 284, 357 and 459) write the clipped right edge of the changed rectangle into its left edge. The reported rectangle then starts at the width of the map and holds no hex of it, and the overview map, which redraws from it, does not show the change. The view of the map redraws by its own mark. `TerrainChangedRad` (`HSMAP.PAS` 157) clips the same rectangle into the right edge.

**Port.** With the switch off, `GameMap.ChangedRectangle` clips the right edge. With the switch on, it keeps the original edges.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.ATerrainChangeAtTheRightEdgeReportsItsHexes` pins the rectangle of all three routines under both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch, so the compared redraws use the original edges |
| persistence | unaffected. The rectangle is not saved |

## 129. A walk over neighbours stays on the map (issue 521)

**Original.** `TGroupDefenseSelector.Execute` (`AIGroup.pas` 1728) reads the field and the six neighbours of a group's location with no bounds test. `TMultiHexMO.OverrideTerrain` and `SortMapFields` (`MAPOBJ.PAS` 1067 and 1102) test the bounds only for a hex of the piece that has an overlay and no terrain, because the `or` in the condition has no parentheses around it. Beside an edge they read memory outside the field table.

**Port.** The three walks skip a hex off the map. There is no emulation switch, because the original reads undefined memory. Section 25 is the same rule for the flood.

| layer | handling |
|---|---|
| product tests | `OriginalBugs521Tests.TheDefendersOfACornerAreSoughtOnTheMapOnly` and `AWidePieceOverTheEdgeSortsAndChangesTheFieldsOnTheMapOnly` |
| oracle, scenarios, frames | unaffected. The border keeps a group and a piece off the edge of a compared map |
| persistence | unaffected. No stored field changes |

## 130. A failed draw is left out and the frame goes on (issue 618)

**Before this change.** A draw catch logged the exception and showed a message on every failure, including the same failure on the next frame. A cursor draw that threw left the frame procedure, so that frame did not scroll the map, and the exception ended the process when it reached the display loop. A battle effect whose NewFrame threw for a reason other than a checked overflow stayed not done, and a ranged attack waiting on that flag did not go on.

**Port.** The playable host records each distinct failure once. The key is the kind of item, the exception type and the first port frame outside the throw helpers and outside ImageDraw. The list holds 64 keys and then one line that further errors are not logged. Installing a game clears the keys. The player sees one message in the process, after the frame. The sentence and the default log name live with the other host messages (`InputFault.DrawLeftOut`, `InputFault.DrawLogName`). The host fills in the open log path. A test host and the headless host do not catch, so the same failure fails the run.

A failed window, control, map sprite or scanner strip counts as drawn, and the frame goes on to the next item. A cursor that cannot be drawn is not drawn, and its rectangle is stored once after the lock. A scroll failure, the window draw and a cursor failure are three records. ProcessSound, ShowFrameRate and ApplyMode are skipped for that frame when they throw. ApplyMode clears its changed flag before it works, so a failed mode change does not run again. A setup or an update records the kind Update. A deferred setup action and the return to the title stay fatal.

A picture draw can advance a presentation counter and the presentation random stream. A half-done draw leaves that consumed. Battle-effect NewFrame draws the rules random stream. A failed NewFrame marks the state unknown and marks the effect done, so a ranged attack that waits on the effect goes on. An effect that never built its path then fails in the attack's own handler. A checked overflow in that NewFrame, and in the effect Show, keeps the warning and does not finish the effect. A checked overflow in the unit sprite Show keeps the warning and returns. The stored wrap and the skipped blit stay as they were. A world-effect NewFrame failure still shows the dialog `Error during NewFrame` with the effect caption, and the frame goes on.

| layer | handling |
|---|---|
| product tests | `DrawFaultTests`, including a missing fog picture and a missing highlight picture as two records. `BattleAIOverflowShapeTests` pins the overflow warning, including the unit sprite Show, and the effect that keeps running. `RecoveryReview576Tests.NewFrameReportsTheErrorTextBeforeTheCaption` pins the world-effect dialog (deviations.md section 130) |
| oracle, scenarios, frames | unaffected. Fail-fast hosts rethrow, and a draw that is left out writes the pixels of the items that finished |
| persistence | unaffected. A draw failure is not saved state |

## 131. A stored spell page, an untranslated relation, a sorted file list and an empty seat (issues 645, 646 and 647)

**Original.** `TSpellBook.ShowCasting` (`AoWSpellBook.pas` 536) keeps the stored page when that page has no spell of the recalled type, and the page store lives for the process. `TRelationWindow.HighlightPlayer` adds `TDiplomaticRelationRStr` with no `TranslateRStr`. `TFileDialog.SortByName` (`AoWFileDialog.pas` 522) returns the folder rows to two of the three file lists, and a click then reads another row. The task bar and the start menu run a seated player's command while the seat is empty.

**Port.** The book opens that type on page 0, and starting a game clears the stored pages. The relation under a player shield goes through `TranslateResourceString`. The file window keeps one list of rows and copies that list into the three boxes. Those commands do nothing while the seat is empty. There is no emulation switch. The page is a view, the tooltip is a label, and the file rows are the dialog's own list.

| layer | handling |
|---|---|
| product tests | `DialogReview645Tests.SpellBookOpensAShortListOnPageZero`, `GameStartTests.StartGameClearsTheStoredSpellPage`, `RelationBandTests.APlayerShieldNamesTheRelationInTheActiveLanguage`, `FileDialogSortTests.AClickAfterANameSortUsesTheClickedFile` and `DialogReview646Tests.TaskBarAndStartMenuDoNothingWhileNobodyIsSeated` |
| oracle, scenarios, frames | unaffected. The page is not part of a compared trace, the tooltip is not drawn into a capture, and neither the file list nor the empty seat is a compared picture |
| persistence | unaffected. None of these values is a stored field |

## 132. Original writes refuse values outside their declared fields (issue 593)

**Original.** A narrow store keeps the low bits when range and overflow checks are off. A `Byte` field therefore accepts every integer and stores its low eight bits. A `Shortint` stored by `rwByte` keeps the same byte and reads back signed. Values outside the declared field are truncated in original saves, maps, packets and game set files.

**Port.** The game model holds natural-width integers. Original-image writers take those integers and refuse a value outside the declared Delphi field with `E_UNREPRESENTABLE`, naming class, member, value and bounds. Own JSON documents keep the whole value. A signed value stored unsigned has a named two's-complement mapping in the schema, so logical -1 round-trips through stored 255. Plain unsigned ids do not use that mapping. With `GateSwitches.EmulateOriginalBugs` on, the original low-bit write remains for comparison. The converter never enters that switch and stays strict.

An original write running beside an own save is best effort. Its refusal leaves the old original file intact, and the resource is stored inline in the new own document. The inline member is authoritative on reload. `RetrieveHssCrc` covers the whole own document whenever any resource came from it. Packet sends skip the refused packet and follow the existing connection-loss path. No packet reaches the peer, the transport stays open, and the sender retains a token the peer never receives. Campaign maps probe the real encoder and nest their own JSON form on refusal without a first-chance exception.

| layer | handling |
|---|---|
| product tests | `OriginalWidthTests` pins refusal, probe recording and the single switch. Natural-width loads keep values above 65,535. Mapping, packet, game-set and campaign tests pin the handled paths |
| oracle, scenarios, frames | emulated. Original writes keep the low bits as the original does |
| persistence | own format version 12 holds natural-width integers and logical signed values. Strict original export refuses values outside the declared field. Original-representable files keep their bytes |

## 133. A message finish shows the event a notice held (issues 645, 646 and 647)

**Original.** `TMessageDlg.FinishDialog` (`AoWMessageDlg.pas` 68 to 80) hides the window, runs the completion and releases the event. The original keeps no second event. A message replaces the one on screen.

**Port.** This item holds one event while a notice with no event is on screen. `MessageDialog.FinishDialog` shows that held event after the current event's completion, and a hide during the finish does not enter the method again. There is no emulation switch. The original has no held event, so a frame cannot show one.

| layer | handling |
|---|---|
| product tests | `DialogReviewFold3Tests.FinishDialogShowsTheHeldEvent` shows the held event after the finish |
| oracle, scenarios, frames | port only. No compared picture shows a held event |
| persistence | unaffected. The held event is not a stored field |

## 140. A hero spell without room for the hero is refused (issue 636)

**Original.** `Call Hero`, `Animate Hero` and `Resurrect Hero` (`GlobalSpells.pas` 1026, 1126 and 1264) look at the hexes within 29 steps of the caster and read the army of the hero at once. When no hex takes the hero, for example around a ship on a large sea or in a full cave, the read faults. The hero then counts as alive and has no place, and the mana is not charged.

**Port.** `HeroArrival` lists the heroes that have a free hex, before the cast starts and again when the hero arrives. A hero without one is not chosen. When no hero has one, the spell is refused with the text of the summoning spells, `No nearby summon location found`, and it costs nothing. A spell that takes several turns stays ready. With no hero at all the spells run as before and say that nobody answers. There is no emulation switch, because the original faults.

| layer | handling |
|---|---|
| product tests | `MissingSubject636Tests.AHeroSpellWithoutRoomIsRefusedAndCostsNothing` covers the three spells with and without room |
| oracle, scenarios, frames | unaffected. When every hero has room, the list and the random draws are those of the original |
| persistence | unaffected. No stored field changes |

## 141. A window without its unit closes (issue 636)

**Original.** The windows for healing, dispelling, disjunction, cosmagic surgery, construction and unit spells find their caster again by its id when the player confirms, and most of them read it without a test. In a simultaneous game an event of another player ends the caster while the window is open, and the read faults. The unit window keeps the freed unit itself. A queued order for a hero that is gone faults in `THeroUpdateTE.Execute` (`Hero.PAS` 2291), and the player sees an error message.

**Port.** `BaseWindow.HasSubject` tells whether what the window is about is still in the game. The window closes at its next update when it is not, and a button that acts on the subject calls `ValidateSubject` first, so it closes the window and does nothing else. `Troop.HasLeftGame` is the one test for a unit that is gone. A dead hero counts as gone, although the game keeps its id. `General.SelectedUnit` reads as none for a unit that leaves the game while it is selected. A hero who was dead before is shown, for example from the hero list of the realm window, which keeps a hero who dies while it is open. That hero has no player, so the window says that he has no leader. The original reads the leader of player -1 there and faults. A queued order for a missing hero does nothing and gives the result that the original gives after its error message. The arena window leaves out a unit that is gone, does not train it, and closes without the last one.

`UnitControl.FindUnitInPlay` finds a unit by its id under that test, and everything that finds a unit by id and then uses it as alive goes through it. The window for a hero's new level closes without its hero, and so does the offer of a hero to join. That offer does not open for a hero who is dead already. The offer of a party leaves out a unit that is gone and closes without the last one. The hero list of the realm window does not go to the place of a dead hero, and neither does the event of a ready spell, which does not open the spell book for him either. A queued scroll and a queued rebuild do nothing for a dead hero. The choice of a target on the map ends with its caster, for a storm too. `TStormSpell` names itself and not the caster as the source, so the original keeps the choice open and faults at the click.

| layer | handling |
|---|---|
| product tests | `MissingSubject636Tests` and `MissingSubjectWindow636Tests` cover each window at its update and at its button, with a unit that is not listed any more and with a dead hero. The second one opens a dead hero from the realm window and from a hero event, and it covers the hero upgrade, the offers of a hero and of a party, the realm list, the ready spell, the scroll, the rebuild and the storm. `JoinUnitListTests` lists the units of an offer. `UncheckedOwnerCastTests.UpdateTokenHaltsForANonHeroAndAMissingId` pins the queued order |
| oracle, scenarios, frames | unaffected. A compared window has its unit |
| persistence | unaffected. No stored field changes |

## 142. A missing farm, name or picture is left out (issue 636)

**Original.** These reads have no test for a value that can be missing. `TCrop.EndTurn` (`Crops.pas` 136) reads the player of the farm of a crop, and a map maker can place a crop with no farm beside it. `TCommandAbility.Uncommand` (`AoWAb.PAS` 5361) reads the data of the commanded unit one line before its test. `TCosmagicSurgeryEnchantment.GetName`, `TUnitEnchantmentAbility.GetSourceName` and the face of a hero after a cosmagic surgery read a unit, a leader and a face. The pictures of faces, items and terrain transitions read an image library that a broken install or a changed game set does not have.

**Port.** A crop without a farm belongs to nobody, and no army tramples it. A commanded unit without its data is set free and keeps its side. A name without its unit is empty, and a player without a leader is `Unknown`. A picture that is not there is not drawn. There is no emulation switch, because the original faults.

| layer | handling |
|---|---|
| product tests | `MissingSubject636Tests` covers the crop, the commanded unit, the enchantment and the resources without a library |
| oracle, scenarios, frames | unaffected. A compared game has these values |
| persistence | unaffected. No stored field changes |

## 143. A quick battle that nobody can decide ends (issue 635)

**Original.** `TFastCombat.ExecuteCombatRound` (`AIGroup.pas` 7268) ends a battle only after a round in which no unit did anything. A web and an entanglement hold an enemy and do no damage, and their estimate counts the hit points of the target as if it died. A Spider Queen that attacks three Battering Rams with their full hit points webs one of them in every round and never strikes, and the rams never fight back. The battle does not end. Its log grows until the list is full.

**Port.** With the switch off, `FastBattle.EndStalledBattle` ends such a battle after 1,000 rounds in a row in which nobody was able to decide anything: no hit point, no unit and no mana changed, and every command was a holding touch, or a holy touch on an undead unit that is immune to it, on a target that is not able to fight. The result is that of a round in which nobody does anything, `Cannot inflict damage`, so the attacker stays where it is and the defender keeps the place. A second limit of 2,000 rounds without any change ends every other battle that nobody can change. A damage command hits with a chance of 10% or more and a deadly touch succeeds with 1% or more, so a battle that still has an outcome passes that limit with a chance below 1 in 100 million. With the switch on, neither limit counts.

The first limit is that high because the held units decide whether a holder strikes. A queen strikes only when every free ram is worth less than a hit, for example a ram that lost two hit points. She wins then, after many rounds in which she only webs. Three queens won all of 160 battles against seven rams with one of them damaged. The longest run without a hit was 179 rounds, and two of the 160 battles had one of 100 or more. Against eight rams the longest was 428 rounds in 40 battles. From the way the lengths fall off, the limit cuts fewer than 1 in 1,000 battles of either kind. For eight rams this is an estimate from those 40 battles, about 4 to 8 in 10,000, and three queens against nine or more rams were not measured and are cut more often. A battle that runs to the limit takes 0.06 to 0.23 seconds in a Release build, up to 0.9 seconds the first time. While it runs, its log holds 6,000 to 10,000 entries, which is 0.7 to 0.9 MiB of memory.

The log of a battle that one of the limits ends is shortened. Every player who took part or sees the place keeps the log for three days, and a save writes each of these logs. `FastBattle.ShortenLogbook` keeps the rounds up to the last change, five rounds after it and the last five rounds, and puts one header such as `Round: 10 - 999` in place of the rounds between them. The replay shows that header and goes on with the last rounds. About 110 to 140 entries stay. With one such battle on each of 20 days and two players who keep its log, a save of 3.2 MB grows by 0.24 to 0.36 MB, and it does not grow after the third day. With the whole logs it grew by 9.9 to 13.0 MB.

| layer | handling |
|---|---|
| product tests | `StalledFastBattleTests` fights with the units of the installed game: a Spider Queen and a Black Spider against rams, a damaged ram, two queens against five rams, three against seven, units that fight back, two units that rarely hit, and the switch on. `TheLogOfAStalledBattleLeavesOutTheRoundsInTheMiddle` reads the shortened log and plays it to its end |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | no stored field changes. The log of a stalled battle holds fewer entries. The counts belong to a battle that runs in one event |

## 144. The mana income of a turn counts for the victory (issue 638)

**Original.** `TPlayerMagicControl.NewTurn` (`Spells.PAS` 2136) stores the new amount of mana and then calls `SetMana` with the same amount. `SetMana` tests for the victory only when the amount changes, so the income of a turn does not count. The victory comes with the next spell or gift. `TPlayer.SetGems` tests at every call, so gold has no such gap.

**Port.** With the switch off, `PlayerControl.NewTurn` tests for the victory when the start of the turn is complete. A victory gives the armies and the structures of the losers to the independents, so the test does not run inside the walk that starts the turn of every object. With the switch on, there is no test.

| layer | handling |
|---|---|
| product tests | `OriginalRules638Tests.TheManaIncomeOfATurnCountsForTheVictory` pins both switch states above, at and below the bar. `AVictoryByManaIncomeComesAfterTheWholeTurnStart` has a loser with a city, an army and a global enchantment, and an ally |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. No stored field changes |

## 145. A bridge over underground ice is a way (issue 655)

**Original.** The movement table (`AoWEPACK.dpl`, file offset 0x1E72FC) holds -1, impassable, for underground ice with a road and with a bridge, for all eight kinds of movement. The same ice alone costs 4, and a bridge over surface ice, water, underground water, lava or coast costs 3 on foot and 4 in the air. The game ships a bridge resource for underground ice, so such a bridge stands on a map as a wall. Nobody enters it, no path crosses it, and an army on a bridge over underground water keeps Path of Frost from freezing that water. Freeze Water skips every hex with an army by its own rule.

**Port.** With the switch off, `MovementTables.CreateMovePointTables` takes the two entries of each kind of movement from surface ice: 3 for walking, forestry, cave crawling and mountaineering, 4 for flying, and impassable for swimming, lava crossing and tunneling alone. Every shipped unit that crosses lava or tunnels also walks or flies. Underground ice without a bridge is open to lava crossing at 4, as in the original, so a unit of a mod with lava crossing alone walks on the ice beside the bridge and not over the bridge. Every reader of the movement points starts from these tables, so path finding, transports, the computer players and battles agree. A battle on such a bridge opens `TCMaps/BrUIA000.HSM`, `BrUIB000.HSM` or `BrUIC000.HSM`. Their way over the bridge is a road on wasteland, so the two entries change nothing on them. With the switch on, the entries stay -1. The tables are built once per process, at their first read. No road resource exists for underground ice, so the road entry changes no map.

| layer | handling |
|---|---|
| product tests | `FrozenBridge655Tests.UndergroundIceCostsWhatSurfaceIceCostsUnderARoadAndABridge` compares all 256 sets of movement, and `AnArmyCrossesAnUndergroundBridgeOverIce` finds the path of a walker, a flyer and a tunneler, each under both switch states. `ATacticalBattleOnAnUndergroundBridgeOverIceIsPlayedToItsEnd` and `AFastBattleOnAnUndergroundBridgeOverIceEnds` cover the three battle maps. `EngineStartupSnapshot.json` holds the tables of the port |
| oracle, scenarios, frames | emulated. The hosts set the switch before the engine starts |
| persistence | unaffected. The tables are not saved |

## 146. Ice under a bridge melts (issue 655)

**Original.** A hexagon bridge keeps its terrain in a field of its own (`FTerrain`, `HxBridge.pas` 100), which a load takes from the resource and a placement from the map field. A terrain change replaces the resource only (`HxBridge.pas` 327 and `MAPOBJ.PAS` 848). When the water under a bridge freezes, the bridge takes the picture for ice and still answers water. The map field reads its terrain from the bridge, so it goes back to water, and Path of Frost, Freeze Water and Ice Storm place no melting timer. The next load takes the terrain from the resource. The hex is then ice without a timer and stays ice for the rest of the game. A Fire Storm leaves the ice under a surface bridge for the same reason. It happens on the surface and underground. `TBridge` and the roads answer the terrain of their resource and do not have the defect.

**Port.** With the switch off, `HexBridge.SetResource` takes the terrain of the new resource. The hex freezes at once, holds a timer across a save and a load, and thaws like every other hex. With the switch on, the bridge keeps its old terrain. Ice without a timer in a save from before this change stays, because the save does not tell it from the ice of the map.

| layer | handling |
|---|---|
| product tests | `FrozenBridge655Tests.ABridgeThatFreezesThawsLikeEveryOtherHex` covers the three ways to freeze, with and without a save and a load, and `AFireStormMeltsTheIceUnderASurfaceBridge` the other direction, each under both switch states. `AnArmyOnTheBridgeStaysWhenItFreezesAndThaws` keeps the army under both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | the format is unchanged. A save holds the resource of the bridge, and now also the timer of the ice under it |

## 147. Land that a player never saw is not visible (issue 521)

**Original.** `TAoWHSMap.TerrainVisible` (`AoWHSMap.PAS` 1559) starts with the answer yes when exploration is on. Its four siblings start with yes when exploration is off. In a game with exploration a player hears the storms of the others and gets the animations of their terrain spells on land that he never saw.

**Port.** With the switch off, a hex is visible when the seated player explored it or when exploration is off. With the switch on, the test is that of the original. The answer decides sounds and animations only.

| layer | handling |
|---|---|
| product tests | `OriginalRules638Tests.LandIsVisibleWhenItIsExploredOrExplorationIsOff` pins both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. No stored field changes |

## 148. A loaded map reports an open edge (issue 521)

**Original.** The editor closes every level with six rows of border terrain (`TAoWHSMap.InitializeMapLevel`, `AoWHSMap.PAS` 2261). The path search and other walks over neighbors rely on it and have no test for the edge. Nothing tests a loaded map.

**Port.** `MapLevel.ValidateMapBeforeChildren` tests that the outer six rows on every side of a level are border terrain, as the editor writes them, and adds a message to the `MapValidationReport`, as the checks of cities and teleporters do. The validation of a map in the editor (`StrategicMap.ValidateMap`) fails on an open edge too. Every load of a map runs the check and writes the message to the log. The map still loads. All 96 shipped and published maps pass, with six rows on each of their 212 levels.

| layer | handling |
|---|---|
| product tests | `OriginalRules638Tests.AMapReportsAnOpenEdge` and `AMapReportsOneOpenHexOnEachSide`. `PublishedCustomMapTests` tests the sixteen published maps |
| oracle, scenarios, frames | unaffected. Every compared map has its border |
| persistence | unaffected. No stored field changes |

## 150. A failure of the battle AI ends its turn and not the battle (issue 657)

**Original.** `TTCAI.EvalBattle` (`AoWTC.pas` 1628 to 2145) plans a turn in six states, one state per frame. Each state is one `try`, and its `except` shows a message. The step to the next state is the last statement of the `try`, so a throw skips it. The next frame runs the same state with the same units again, and a throw that repeats shows its message for ever. The other player never gets a turn.

**Port.** The states have one failure end, `BattleAI.EndTurnOnFailure`. A throw in the states 0 to 4 sets the status to done, drops the planned moves and starts the next turn at state 0. `CombatMap.NewFrame` then ends the turn through its normal path. The battle goes on, and the next turn of that player plans anew. In state 5 the move that failed leaves the list, the selected ability and spell of its unit are cleared, and the next move is tried. A selection that a player on Auto made before is cleared as well. State 5 cuts the move points of a unit before it sends the event of a move, and a move that failed before its event gives them back. A move that failed after it sent its event counts as sent, so no second move starts beside that event. When no move is left, the turn ends as it does without a failure.

The report is the one of section 29 (`TacticalArithmetic.ReportFailureOnce`): the first failure of a turn logs at error and shows the original dialog, and a later failure of the same turn logs at debug and shows none. The next turn reports again. The status is set before the report, so a fault in the report still ends the turn. A checked overflow takes the same end, because the same operands overflow again. The combat tokens keep their overflow rule (section 29), because only the ranged token has checked counters and neither one repeats. The delay stores the wrapped value before it throws, so the next call goes on from another value. The other counter counts the random tries for a landing hex, and each call starts it anew.

The eight catches inside the work on one unit or one target stay as they are. The state goes on to the next unit after them. A throw outside the states, such as in `TokenManager.PlayerReady`, leaves the method as before.

A tactical battle has no round limit. When the computer plays both sides and both fail in every turn, the rounds go on without end, with one message for each failed turn. A player at the screen ends this with Auto off. A headless host relies on its frame limit.

| layer | handling |
|---|---|
| product tests | `BattleAIFailureTests.AFailedPlanEndsTheTurnOnceAndTheBattleGoesOnToItsEnd` fails the first turn of a whole battle in each of the states 1 to 4, and `AFailedUnitListEndsTheTurnOnceAndTheBattleGoesOnToItsEnd` in state 0, with a checked overflow as a second case. Each reads one dialog, one error entry, a turn of the other player and the end of the battle. `AFailedMoveIsDroppedAndTheNextOneRuns` puts two failing moves before the good ones. `AMoveThatFailsBeforeItsEventKeepsTheMovePointsOfItsUnit` fails a move after the cut of its move points. `AFailureAfterTheMoveWasSentLeavesTheRestOfTheTurnAlone` fails the camera after the move sent its event |
| oracle, scenarios, frames | unaffected. A battle without a failure runs the same statements and the same random draws |
| persistence | unaffected. The plan of a turn is not stored |

## 151. A computer hero looks for cover from its own hex (issue 657)

**Original.** In state 4 a hero that has nothing to do compares the safety of its own hex with the hex of every other own unit. When another hex is safer, it takes the path to that unit and moves to the last hex before it. `Settings.SetSourcePos(U.FUnitHS.GetXhx, U.FUnitHS.GetXhx, 0)` (`AoWTC.pas` 1981) starts that path at (X, X) in place of (X, Y). The hero goes to the wrong side of the unit, or it stays when (X, X) has no way to the unit.

**Port.** With the switch off, the path starts at the hex of the hero. With the switch on, it starts at (X, X).

| layer | handling |
|---|---|
| product tests | `BattleAIFailureTests.AHeroLooksForCoverFromItsOwnHex` moves a friend to a hex where the two starts give different answers and compares the chosen hex with the path from each start under both switch states |
| oracle, scenarios, frames | emulated. The hosts set the switch |
| persistence | unaffected. No stored field changes |

## 152. A target whose ship is gone is dropped (issue 636)

**Original.** The target finder stores the id of the transporter that a target needs. `TAIGroupTargetSelector.Process` in state 20 (`AIGroup.pas` 3718), `TAIGroup.SetupTarget` and `TAIGroup.SetupTargetEx` (`AIGroup.pas` 314 and 283) look the unit up and pass the result to `AddTransporter` without a test. In a simultaneous game another player moves between two frames of the search and sinks the ship. The read of nil raises an access violation, and the group loses the rest of its day.

**Port.** `AIGroupTargetSelector.Validate` runs before the states of each frame. It drops a target whose transporter is gone together with the targets that are gone themselves, and the search goes back to state 0 or 10 as it does for those. State 21 keeps its target, because the group moved already. `AIGroup.SetupTarget` leaves the group without a target and answers false. A transporter is gone when no unit has its id, when the unit was killed, or when it belongs to another player than the group.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.ASunkShipDropsTheTargetAndTheNextOneIsTaken` and `ASunkShipOfTheLastTargetEndsTheSearch` run the states 20, 22 and 32 with an unregistered ship. `SetupTargetTakesOnlyAShipOfTheGroup` covers both `SetupTarget` methods with a ship that is there, one that is gone and one of another player |
| oracle, scenarios, frames | unaffected. A compared run with a missing ship raises the access violation in the original |
| persistence | unaffected. The targets of a search are not stored |

## 153. A group whose move fails eight times without progress ends its day (issue 657)

**Original.** `TAIMoveExecuter.Process` (`AIGroup.pas` 6257) catches every exception and sets `mesInvalidated`. `TAIGroupControl.MoveExecuterDone` (`AIGroup.pas` 1084) then sets the state of the group back to 0, and the group plans its day anew. Most groups make the same plan again, and it fails again. The turn of the computer player never ends, and no message is shown. A wandering group draws its target at random, so it gets another target on each plan and goes on until one works.

**Port.** `AIMoveExecutor.HasFailed` tells a move that threw from one that another change invalidated. The two reads of an empty army list that raise an access violation in the original count as a throw. After a failure the group plans anew, as in the original. `AIGroupControl` counts the failures that leave the group with the same sum of move points. After the eighth one its day ends as `AIGroupControl.Process` ends it after a throw of its own, so a group that draws its target has seven more tries. The count starts again when the move points changed, because the group moved. A move that ends without a failure and without progress leaves the count as it is.

In the main phase the group stands for the rest of the day. In the loop phase `GroupControlLoopAIPlayerAction.Activate` clears the done flag of every group for each cycle, so there the group ends its cycle and is tried again in the next one.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.AMoveThatFailsAgainWithoutProgressEndsTheDayOfTheGroup` reads eight plans and the end of the day. `AMoveThatFailsAfterProgressIsPlannedAgain` changes the move points between the failures, and `AMoveThatEndsWithoutAFailureDoesNotHideTheFailedOnes` puts an invalidated move between them, which does not start the count again. `FailedMoveTests.AGroupWhoseThirdTargetIsGoodMovesThere` fails two moves of a real army and reads the arrival of the third |
| oracle, scenarios, frames | unaffected. No compared run has a move that fails eight times |
| persistence | unaffected. No stored field changes |

## 154. A path search that throws leaves the path finder free (issue 657)

**Original.** The map and the tactical battle have one path finder each. `TMoveControl.Activate` (`MoveT.PAS` 1460) marks it as in use and asserts that it was free, and `Deactivate` frees it. `ProcessMove`, `CanMove`, `CalculatePath` and the target finder of the computer player call `Deactivate` only when the search ends well. After a throw inside a search the path finder stays in use, and every later search fails on the assertion, the ones for the units of the player included.

**Port.** Each of these searches frees the path finder in a `finally`, and `Activate` frees it when it fails after it marked it. The assertion stands before that, so a search inside another one still fails and leaves the outer one alone. Without this change the sections 150 and 153 do not help much after a throw inside a search, because the next move and the next group fail as well.

| layer | handling |
|---|---|
| product tests | `FailedMoveTests.ASearchThatThrowsLeavesThePathFinderFree` lets each kind of search throw on a real map and reads a good path after it. `BattleAIFailureTests.AFailedMoveIsDroppedAndTheNextOneRuns` does the same for a move in a battle |
| oracle, scenarios, frames | unaffected. A search that ends well frees the path finder at the same place |
| persistence | unaffected. The path finder is not stored |

## 155. A group gives no order to a place that it no longer owns (issue 636)

**Original.** The computer player lists the places of a group that can produce units, and the group orders its units there in a later frame. `TAIGroupProductionLocation.Validate` (`AIGroup.pas` 903) always answers true. In a simultaneous game another player can take or raze a place between the two frames. The order then empties the queue of the new owner and spends the gold of the new owner. A razed place has no owner, and the order fails there.

`TAIGroup.UnitProduced` (`AIGroup.pas` 446) removes the finished unit from the production list of the group only when the group has a leader. Without one, the list goes on to name a unit that is no longer in production and that can die.

**Port.** `AIGroupProductionLocation.Validate` answers whether the owner of the place is the player of the group. The production step asks it before it chooses, and it chooses and orders in the same frame. `AIGroup.UnitProduced` removes the entry in every case.

| layer | handling |
|---|---|
| product tests | `OriginalAIBugTests.OnlyAPlaceOfTheGroupStaysInTheListOfProductionPlaces` reads a place of the group, one of another player and one without an owner. `AProducedUnitLeavesTheProductionListOfAGroupWithoutALeader` reads the list after the unit is done |
| oracle, scenarios, frames | unaffected. The finder lists only places of the player, and in a classic game none of them changes its owner before the order |
| persistence | unaffected. Neither list is stored |

## 156. The doubled price of a Mastery counts everywhere (issue 661)

**Original.** While a Mastery is active, a spell of the opposite sphere costs the double mana, for every player. `THero.CastingMana` (`Hero.PAS` 2098) gives that price, and only a part of the game asks for it.

- In a battle the spell book tests the normal price and shows a spell as ready that a click then refuses. The computer player and the automatic battle test the normal price and charge the doubled one, so the channeling points and the mana go below what the caster has.
- Slow, Entangle, Turn Undead, Mind Decay, Recall Spirits and Animate Dead charge the normal price in an automatic battle.
- On the world map the book shows and tests the doubled price, and then every spell that does not act on chosen units charges the normal one. The computer player tests and charges the normal one.
- The page of the research, the window of the magic and the window of the wizard's tower show the normal price.

**Port.** `Spell.GetCastingMana` gives the price, and `Troop.CastingMana` asks it. Every test, charge and display reads it through these two or through the mana that the token of the cast carries. A hero of the computer player on the world map that lacks the points for the doubled price prepares the spell over several turns, as the hero of a player does.

A spell that the hero cannot cast in a battle is grey in the book. Its line shows the reason after the price, in the words of a refused cast, in place of the number of turns and the upkeep. A battle has no later turn for a cast in preparation. The line does so for every reason, also without a Mastery.

With `GateSwitches.EmulateOriginalBugs` each place has the price of the original (`Spell.GetCastingManaWithOriginalSlip`), and the book has the text of the original.

| layer | handling |
|---|---|
| product tests | `DoubledManaTests` has the three kinds of caster in a battle, each with the exact points and with one less: `TheBookOfABattleShowsASpellAsAClickOnItAnswers`, `AComputerHeroCastsOnlyWithTheDoubledPoints` and `AHeroInAnAutomaticBattleCastsOnlyWithTheDoubledPoints`. `EverySpellOfAnAutomaticBattleTakesTheDoubledPrice` and `EverySpellOfTheWorldMapTakesTheDoubledPrice` go through all spells. `AComputerHeroOnTheWorldMapPreparesASpellThatItCannotPayAtOnce` reads the preparation. `OriginalDialogBugTests.WizardTowerPricesFollowTheOriginalOnlyUnderEmulation` reads the window of the tower |
| oracle, scenarios, frames | emulated. The compared runs keep the prices and the texts of the original |
| persistence | unaffected. The price is not stored, and a spell in preparation is stored as before |

## 157. A placed bridge leaves the map level alone (no issue)

**Original.** `TBridge.PlaceHX` (`HSEPack/Bridge.pas` 63) runs `TMapField(OldOwner.Owner).UpdateOverlayType` when the bridge already has a place. The owner of a map field is a map level, so a routine for a map field runs on the memory of a map level. Its result is undefined. No input from play was found that places a bridge a second time.

**Port.** `Bridge.PlaceHex` has no such call. It updates the overlay of the new field, as the original does.

| layer | handling |
|---|---|
| product tests | none. The original has no defined result to compare with |
| oracle, scenarios, frames | unaffected. No compared run places a bridge a second time |
| persistence | unaffected |

## 158. A save is read before the running game closes (issue 645)

**Original.** `LoadGame` (`AoWWinMan.pas` 289) calls `CloseHSM` before it loads the file, and it stops the music before that load. `LoadCampaign` (`AoWWinMan.pas` 256) closes the running map first as well. `THSEngine.LoadHSM` (`HSEngine.pas` 5179) frees the current map before it reads the file. A file that cannot be read then has no running game.

**Port.** `General.LoadGame` reads the save beside the installed map. The music stops and the new map is installed only after that read returns a map. A save that cannot be read reports the drops, recalls a pending exit and leaves the installed map and the music as they are. The file dialog reads a map or a campaign to the end before it closes the running game. `InstallPreparedCampaign` closes the running map only after the campaign and its started map have been read. There is no emulation switch. Section 88 records a throwing dispose of the old map. This section records the order of the read and the close.

| layer | handling |
|---|---|
| product tests | `DialogReview645Tests.ARefusedGameLoadLeavesTheInstalledMap` reads a missing game and keeps the installed map. `DialogReviewFold3Tests.LoadGameClosesTheRunningGame` reads a game that loads and closes the running one. `DialogReviewFold3Tests.ANarrowLoadRefusalKeepsTheRunningGameAndShowsTheErrorAfterWindowsReturn` keeps the running game when activation refuses the file. `DialogReviewFold3Tests.ARefusedMapLoadClearsExitPending` and `ARefusedCampaignLoadClearsExitPending` keep the running map when the named file is missing. `FileDialogPreviewErrorTests.ARefusedCampaignOpenKeepsTheMapAndTheCampaign` keeps the map and the campaign when the campaign file is refused |
| oracle, scenarios, frames | unaffected. A compared run cannot show the kept game, because the original has already closed it |
| persistence | The save is read beside the installed map. A refused file does not replace the installed map |

## 159. Loading the same name from another folder asks, and a save on exit remembers a usable name (issue 666)

**Original.** A load compares the running file with `FDirectory` plus the typed name (`AoWFileDialog.pas` 361 and 367). `FDirectory` is the folder of the last finished open or save (272, 377, 403), not the folder on screen. A file of the same name in another folder therefore counts as the running game, and a modified game reloads with no "save game?" question.

A save on exit or by e-mail stores the extension on the event and stores `FLastFileName` as the name with that extension cut off (`AoWFileDialog.pas` 393 and 402). The next Open fills the box from `FLastFileName` (494). That name has no file, so Open does nothing.

**Port.** A load compares the running file with the folder on screen plus the typed name (`FileDialogWindow.OpenbutClick`). A different folder is a different file, and a modified game asks before it loads.

A save on exit or by e-mail stores the name `FileBoundary.WriteName` returns, extension included, on the event and in `LastFileName`. The next Open fills the box with that name, and Open loads the file.

| layer | handling |
|---|---|
| product tests | `FileDialogRegressionTests.LoadingTheSameNameFromAnotherFolderAsksToSave` reads the question. `ASaveOnExitRemembersANameTheNextOpenCanLoad` reads the name the next Open fills in, and that name is a file |
| oracle, scenarios, frames | unaffected. No compared run loads a same-named file from another folder or opens again after a save on exit |
| persistence | unaffected. The remembered name is not a stored field of the save |

## 160. A list action follows the row, and the place walks end (issue 666)

**Original.** A sort moves the rows and leaves the highlight on the old index. The text, the numbers and the button beside the list stay with that index, so they describe another row, and the action uses the row now at the index.

Disjunction stores the enchantment id when a row is chosen (`AoWDisjunctionDlg.pas` `SelectEnchantment` 137, the id at 146). A sort does not choose again (`SortEnchantments` 116, the clicks at 220 and 228). Cast uses the stored id, so the highlight and the cast can name two enchantments. Nothing rebuilds the list when an enchantment ends. `UpdateEnchantments` calls `UpdateChance` (113) and nothing calls that when an enchantment ends, so the mana line stays as it was. The next `UpdateChance` (126) shows the spell cost plus the mana from `GetMana`, and a missing enchantment makes that mana -1 (`GlobalSpells.pas` 851). `CanCast` (883) ends at 912 with the result false and leaves the reason untouched.

City migration sorts and does not choose again (`AoWCityScreen.pas` `SortMigration` 537, `UpdateInfo` calls it at 421, the clicks at 972, 979 and 986). `SelectMigration` (549) writes the turns, the relation text and the Migrate button. A rebuild calls `SelectAction`, and Migrate then chooses index 0 (687).

The magic window sorts and does not choose again (`AoWMagic.pas` `SortEnchantments` 159, `SortGlobalEnchantments` 171, `SortPowerSources` 182, the clicks from 476). A rebuild of the own list and of the global list chooses the old index (`RefreshMagicWindow` 229, `RefreshGlobalMagic` 248). The power list is filled and not chosen again (205). Dispel reads the row at the index.

Previous and Next walk the seated player's structures (`AoWProdScreen.pas` 896 and 918, `AoWCityScreen.pas` 1168 and 1190). Previous with a start of -1 wraps before the loop, so a non-empty list never returns to -1. Next with a start of -1 ends when it finds a match, because the match sets the index back to the start before the loop test. An empty list makes Previous leave and makes Next read past the end. The production window and the city window close when that place changes to another player (`PlaceChanged` 313, `CityChanged` 376). Those closes do not read Debug Mode. Debug Mode lets the info window open another player's structure (`AoWInfoWin.pas` 607).

**Port.** The selection follows its object across a sort and across a rebuild. The text, the numbers and the buttons beside the list are set again for that object. A sort scrolls the row into view. A rebuild scrolls that row into view only when it was visible before the rebuild. Otherwise the offset stays, clamped to the new length. When the object is gone, nothing is selected and the action is not possible. Disjunction, city migration, and the magic window's own enchantments, global enchantments and power sources share this. Migration follows the race, because a rebuild makes new items. The others follow the object.

A city change runs `UpdateInfo`, which tells `SelectAction` that the call is a rebuild. `SelectAction` hides the Migrate button with the other actions, then chooses the held race again, so the button, the turns and the relation text are set for that race. When the race is gone, nothing is selected and the button stays hidden. Every other call of `SelectAction` chooses the first race.

Disjunction refuses with "The enchantment can no longer be chosen". The mana line shows the spell cost alone while nothing is selected. The line changes when `UpdateChance` runs, on a chosen row or a move of the chance slider, not at the moment the enchantment ends.

With `GateSwitches.EmulateOriginalBugs` the disjunction highlight stays on the index, the list is not rebuilt, the mana line keeps the formula, and the refusal stays empty. A migration sort and a magic sort also leave the index, and a migration rebuild chooses index 0. A compared cast names an enchantment, so those runs keep the original numbers. The place walks are not emulated. The hang is not kept.

With Debug Mode on, the production window and the city window of another player stay open across an update. A capture still closes them, because the structure event has no Debug Mode check. Previous and Next still end when the shown place is missing from the seated list or the list is empty. With three places, Next walks first, second, third, first, and Previous walks the other way.

Leader abilities and hero abilities stay on the index. The change there can be undone. The realm lists clear the highlight. The unit ability lists clear the highlight and hide the ability button.

| layer | handling |
|---|---|
| product tests | `Issue666WindowTests` reads the disjunction highlight after each sort, after another enchantment ends, and after the selected one ends, with and without the switch. It reads the migration race and its text, the magic rows and the Dispel buttons after a sort and after a rebuild, the scroll that keeps the held row in view after a sort, and the offset a rebuild leaves when that row was not in view. It reads the Migrate button after a city change and after a queue order followed by the Migrate box. It reads both walks for an empty list, a missing place, a listed place, a capture and a click, Debug Mode for both windows, and Previous and Next across three places |
| oracle, scenarios, frames | emulated for the disjunction highlight, the mana line, the empty refusal, and the index a migration sort or a magic sort leaves behind. The place walks are not emulated. No compared run sorts those lists or opens those walks on a missing place |
| persistence | unaffected. The highlight and the walk index are not stored |

## 161. The pop-up option for a rebellion counts for a desertion (issue 670)

**Original.** `TArmy.Desert` (`Army.PAS` 2104) chooses the occasions that open the window of a desertion: always a click in the logbook, and with the pop-up option "rebellion" also the event itself and, in hot seat, by e-mail and in simultaneous turns, the next start of a turn. `TArmyInfoEventLog.ReadWrite` (`Army.PAS` 273) does not store them. Every player receives a copy of the log, a copy is a write and a read, and a new log opens on all three occasions. So the window opens with the option off too. The log of a party that joins (`Army.PAS` 2389) opens only on a click, and it loses that choice in the same way.

**Port.** `ArmyInfoEventLog.Triggers` is a member of the own format with the port id `1073741835`. A copy, a save and a load keep it. The member is absent when the log opens on all three occasions, so a version 12 document from before the member loads as it did. The option is read when the party deserts, as the original reads it, and not when the window opens.

With `GateSwitches.EmulateOriginalBugs` the member is neither written nor read.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests.TheRebellionOptionDecidesTheDesertionWindow` lets a party desert in the whole game with the option on and off, for one player and in hot seat, and reads the window, the start of the next turn and the click in the logbook. `StoredMemberLoadTests.ArmyInfoLogTriggersRoundTripTheStoredValue` reads the copy, the load, the absent member and the emulation. `PortProjectionTests.TheTriggersOfAnArmyInfoLogDrop` reads the export |
| oracle, scenarios, frames | emulated. The compared runs open the window as the original does |
| persistence | one optional member of the own format. The export to an original file refuses it, as it refuses the other port members |

## 162. A new map starts without the items and the battle unit of the last one (issue 669)

**Original.** The close of a map raises no deselect event, so the start of the next game (`StartGame`, `AoWWinMan.pas` 307) deselects the army and the structure by hand. It leaves out the items on the ground. The info window tests its item bag before the structure (`AoWInfoWin.pas` 167), so after a load with items selected the center button of a structure moves the view to the place of a freed item bag. The port threw there. The selected unit of a battle also outlives a battle that ends without a deselect event.

**Port.** `General.StartGame` also calls `MapEvents.TheMapItemsDeselected` and clears `General.CombatUnit`. `CombatMapEvents.CombatMapDeactivateMap` clears `General.CombatUnit` at the end of every battle.

| layer | handling |
|---|---|
| product tests | `GameStartTests.StartGameForgetsTheItemsAndTheBattleUnitOfTheLastMap` reads both after a start. `EventWindowBattle670Tests.TheEventQueueWaitsForEachBattleAndKeepsItsOrder` reads the unit after a battle |
| oracle, scenarios, frames | unaffected. No compared run loads a map while items are selected |
| persistence | unaffected. Neither is stored |

## 163. Sound switched on in the dialog has the chosen volumes and music (issue 669)

**Original.** A new sound system starts at full volume and plays no song. The start of the program sets the two volumes after it (`AoWUnit.pas` 287). The three sound qualities of the sound dialog (`AoWSoundDlg.pas` 264 to 328) start the system after "none" and set nothing. The effects then play at full volume until a slider moves, and the music stays silent until the next scene.

**Port.** `SoundDialog.StartSoundSystem` sets both volumes from the sliders and plays the first song when music is on. A change from one quality to another keeps the running system and does not start the song again.

| layer | handling |
|---|---|
| product tests | `SoundDialogStartTests.AQualityAfterNoneStartsWithTheSliderVolumesAndTheMusic` has the three qualities, and the highest one with music off |
| oracle, scenarios, frames | unaffected. No compared run opens the sound dialog, and none plays sound |
| persistence | unaffected |

## 170. The first hero of a campaign mission (issue 673)

**Original.** `TPlayer.UpdateHeroJoin` offers a hero on day 1 when `Heroes` holds one hero and the leaders are not fixed. In a campaign that one hero is the leader. Day 1 removes the leader from the list in other games only (section 64).

**Port.** Section 101 changed the test to an empty list. That is right where the leader is gone from the list, and it took the first hero from a campaign player, whose list still holds the leader. The port now asks that no hero other than the leader is in the list. Both cases follow from that rule. Two rare cases differ from the original. A player whose one listed hero is not the leader gets no offer, and a campaign player with an empty list gets one. No stock campaign map has such a player.

A census of day 1 over the stock campaign maps (both campaigns, new games, no hero carried over) gives the same hero to the same player in the port and under emulation. The human player gets a hero in eight missions: Dwarf4, Elf1, Lizardman2, Lizardman3, Orc1, Orc2, Undead2 and Undead4. In Undead4 the hero waits at another of the four cities, because the random draws before that point differ. No computer player gets one.

| layer | handling |
|---|---|
| product tests | `Day1LeaderRemovalTests.ACampaignPlayerWithOnlyTheLeaderGetsTheFirstHero` has the leader on the map and off it, a human and a computer player. `ALoadedSaveOfDay1KeepsTheAnswer` opens a save of day 1. `ACompanionOrFixedLeadersPreventTheFirstHero` and `ACompanionOfARemovedLeaderPreventsTheFirstHero` have the cases without an offer |
| oracle, scenarios, frames | emulated. The original count stays |
| persistence | unaffected |

## 171. Items on the field of a dungeon battle come back to the player (issue 673)

**Original.** `TDungeon.SetupCombat` gives the prisoners to the battle as its item list. When the battle map closes, each item that is left on the field gets the unit list of the prisoners as its owner, where an item has no place. No player finds such an item again.

**Port.** The items go to the item list of the prisoners (`PrisonersArmy.Items`).

- After a won battle, and after a search that meets no defenders, the items lie on the hex of the dungeon, as after a battle in the open.
- After any other result the items stay in the dungeon. The next tactical battle there lays them out on its field, as the battle at an item site does. The first of the two shipped dungeon maps has places for eight items and the second has none. There the items lie at the places of the defenders. Items share a place when there are more items than places. An empty list draws no random number.
- A loaded save registers the items. Where a won battle of an older version left items in a dungeon without prisoners, nobody can search that dungeon again, so the load puts the items on its hex. The save format is unchanged.

| layer | handling |
|---|---|
| product tests | `DungeonItems673Tests` plays tactical and fast battles in a dungeon of the installed game, won and lost, with more items than the field has places on both dungeon maps, a search without defenders, and a save with items with and without prisoners |
| oracle, scenarios, frames | unaffected. No compared run leaves an item in a dungeon |
| persistence | `PrisonersArmy.Items` keeps its id and its form. A save after a won battle has no such member |

## 172. The window of a node shows what the node gives (issue 673)

**Original.** `TProductionPlace.GetPower` gives a node 10 power and 5 more for each sphere pick of its owner, and nothing without a pick. The window of the node (`ListIncomeInfo`) leaves out the 10. It adds a row "Extra Power" of 25% for a node that produces nothing, and `GetPower` has no such part. Its header shows the 10 gold of `GetIncome`. A node has no income source, so nobody gets that gold. The shipped resources hold no gold value and no bonus for a node.

**Port.** The rows are the base of 10 and the part of the sphere picks, and they add up to `GetPower`. A node without power shows 0 for its sphere. `GetIncome` of a place with a magic sphere is 0. The rule itself is unchanged.

| layer | handling |
|---|---|
| product tests | `NodeWindow673Tests` compares the rows with `GetPower` for each node of an installed save and each owner, and pins the original rows and the 10 gold under emulation |
| oracle, scenarios, frames | emulated. The rows and `GetIncome` stay as in the original |
| persistence | unaffected |

## 164. The event queue waits for the end of a battle (issue 670)

**Original.** A tactical battle hides every window (`HideWindows`, `AoWWinMan.pas` 484). A window of the event queue that closes reports its log done, whoever closed it. So a battle that starts while the window is open drops the event unread, and the queue (`ExecuteNextEventLog`, `AoWHSMap.PAS` 1928) opens the next window over the battle. When the hidden window is "Do you want to save this game?", `TPlayerControl.SaveGameOnExitCallback` (`PlayerC.PAS` 326) knows only Yes, No and Cancel. The exit callback stays set, and Load, Quit and the window close then do nothing. `ExitNetworkGameCallback` (`PlayerC.PAS` 372) clears the callback for no answer at all.

**Port.** `StrategicMap.BattleEvents.cs` holds the queue from the moment the battle map is installed to the last step of `DestroyCombat`. New events join the queue. The other entries keep their order.

- A log whose window the battle closes keeps its place, its callback does not run, and the window opens again after the battle. A new-turn window is the exception (`EventLog.ReopensAfterBattle`): it says whose turn it is and its callback seats the player, so it counts as closed.
- An entry that waited opens only while it is due (`EventLog.IsDueAfterBattle`). A hero offer needs a hero who is still independent and willing. A party or a city that offers to join needs its units. An upgrade needs a hero with a pending upgrade. A proposal needs a sender who still plays. An entry that is not due is completed without a window, with its callback. "X is defeated" always opens.
- In hot seat and by e-mail "your turn continues" opens before the entries that waited, because it seats their player. An entry of a player who is not seated after the battle is completed, and the logbook shows it at the start of that player's next turn.
- An entry of a player who fell while it waited is completed without a window (section 167).
- A lost connection, its save question, and the tutorial text about tactical combat open over the battle (`EventLog.ShowsDuringBattle`).
- A map that closes during the battle opens no window.

A question that closes without an answer counts as Cancel in both exit callbacks. A fast battle has no map of its own and does not hold the queue.

With `GateSwitches.EmulateOriginalBugs` the queue runs on during the battle and a hidden window counts as closed.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests` plays battles in the whole game: three events before and in battles that follow each other, a lost connection and the tutorial text over the battle, a new-turn window, a fast battle, the load question with Load, Quit and the window close after it, a hero offer, an upgrade, a proposal and a defeat with and without their reason, hot seat and e-mail, the attack of a computer player in hot seat, a simultaneous game with a player who falls in the battle, a map that closes during the battle, and the emulation |
| oracle, scenarios, frames | emulated. The queue does not pause the computer players or the tokens, so the order of token events is the same with and without the emulation |
| persistence | unaffected. The queue is not stored |

## 165. A battle that ends with nobody seated leaves the turn window open (issue 680)

**Original.** In hot seat and by e-mail nobody is seated while the window that gives the turn to the next player is open. A token that still moves, such as an army of a computer player, starts a battle behind it. At the end of the battle `TTurnPlayerControl` announces "X is moving" in the same dialog (`ShowNewTurn`, `AoWNewTurnDialog.pas` 69). The call overwrites the callback of the open window, and that callback seats the player. The new window does not close on a key, so nobody sits down and the game stands still. Before that, the end of the battle map reads the seated player (`aowCombatMapEvents`) and reports an exception, because there is none.

**Port.**

- "X is moving" does not replace a window that gives the turn to the same player X (`NewTurnDialog.KeepsOpenTurn`). The key then seats X.
- After the battle the queue does not add "your turn continues" while a window that gives the turn to the same player is open (`QueueTurnContinues`).
- The end of the battle map treats an empty seat as a player without the single-process mode.
- Any other log that takes the dialog reports the first one (section 168).

With `GateSwitches.EmulateOriginalBugs` the dialog and the queue do as the original.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests.ABattleThatEndsWithNobodySeatedKeepsTheTurnWindow`, hot seat and e-mail, with and without waiting events, with battles that end before and after their first round |
| oracle, scenarios, frames | emulated. No recorded game has a battle with an empty seat |
| persistence | unaffected |

## 166. A window that fails gives the event queue back (issue 680)

**Original.** `ExecuteNextEventLog` (`AoWHSMap.PAS` 1928) takes the lock of the computer players, and only the window gives it back. The map control catches an exception of the window and shows a message. The log then has no window, nobody reports it done, and the queue and the computer players wait for the rest of the game. A log without a renderer has the same effect. A callback that raises an exception skips the unlock. A window that reports its log done twice gives the lock back twice, and the queue opens the next window over the open one.

**Port.** Each showing of an entry has its own token (`EventLogShowing`). The first report of a showing completes the entry and gives the lock back once. Every later report of that showing has no effect, also after the queue moved on.

- The map control marks a log whose handler raised an exception. The queue then reports it done: its callback runs and the next entry opens. An immediate log gets the same answer.
- A log without a renderer is reported done at once.
- A window that is half open when its handler fails closes, because it cannot draw what it shows (`MapEvents.TheMapExecuteEventLog`). Windows that were open before stay.
- A callback that raises an exception still releases its log and the lock (`CompleteEventLog`, `ExecuteEventLogDone`). The exception goes on to the caller, and the message appears as before.
- The first failure is the one that is reported. A callback, a hiding window or a release of the log that fails while an exception is on its way goes to `openaow.log` (`TeardownSequence.RunRelease`).

With `GateSwitches.EmulateOriginalBugs` a failed window reports nothing and each report counts.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests.AWindowThatFailsLetsTheQueueGoOn`: no window, no renderer, a window that is half open, a callback that fails, the same after a battle, three reports, a late report of an old window, an immediate log. `AFailingCallbackDoesNotHideTheFailureBeforeIt`: a window, a callback and a release that fail together |
| oracle, scenarios, frames | emulated. Without a failure the order and the lock count are the same with and without the emulation |
| persistence | unaffected |

## 167. A player who falls in a battle sees the defeat first (issue 680)

**Original.** The windows of the queue open over the battle, so this case does not arise. In the port the queue waits for the battle (section 164). A player who loses the last leader in it read the older events, and answered offers, before "You are defeated".

**Port.** An entry that waited is not due when its player was in the game when it joined the queue and is out of it now (`StrategicMap.IsStillDue`). It is completed without a window, with its callback. The defeat screen and a new-turn window always open. A player who fell earlier and watches the game still gets the later messages.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests.APlayerWhoFallsSeesTheDefeatFirst`, with a player who watches |
| oracle, scenarios, frames | emulated. The queue does not wait |
| persistence | unaffected |

## 168. A second event in an open window closes the first one (issue 680)

**Original.** Most dialogs for events store the log and its callback in two fields and overwrite them on the next call. When the dialog is open for one log and gets another, the callback of the first never runs. Five dialogs (arena, army event, hero information, fast battle, relations) raise an assertion error in this case, and the callback of the second log never runs. For an entry of the queue that means the lock stays, as in section 166. The queue shows one entry at a time, so the second log comes from outside it: an immediate log (a request to an arriving army, a revived hero, an out-of-sync message) or the "X is moving" window. `Help` and the tutorial window call `FinishDialog` first and are right.

**Port.** The other dialogs do the same as `Help`: `EventWindows.CloseForNextLog` closes the window as if the player closed it. The first log is reported done, and then the window opens for the second. An offer that is closed this way is not answered, as with the Escape key. A combat question that closes without a click answers as a fight of the preselected kind, as in the original.

| dialog | handling |
|---|---|
| `ArenaDialog`, `ArmyEventDialog`, `ArmyInfoDialog`, `CityJoinDialog`, `CityRebelDialog`, `CombatChoice`, `FastBattleWindow`, `FileDialogWindow` (save), `HeroInfoDialog`, `HeroJoinDialog`, `HeroUpgradeDialog`, `ItemsFoundDialog`, `MessageDialog`, `MessageReceiveDialog`, `PartyJoinDialog`, `PasswordDialog`, `RelationWindow`, `SendEmailGameDialog`, `SmtpDialog`, `SpellBook` (research, researched), `WizardsTowerDialog`, `WorldMap` (book) | closes the first log |
| `NewTurnDialog` | closes the first log, except in the case of section 165 |
| `HelpWindow`, `TutorialWindow` (tutorial, flag) | unaffected, the original closes the first log |
| `MagicWindow` (out of mana, acknowledge) | unaffected, reports at once |
| city production, production place | unaffected, always immediate and without a callback |
| `PyreScreen` and the results | unaffected, only the queue opens them |

With `GateSwitches.EmulateOriginalBugs` the callback of the first log is lost.

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests.ALogThatTakesAnOpenWindowReportsTheFirstOne` opens each kind of log twice and counts the reports, `TheEmulationKeepsTheLocksOfTheOriginal` |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 190. A finished order leaves no price for a later refund (issue 677)

**Original.** `ProductionDone` (`Structur.PAS` 793) moves a repeating order to the end or frees the finished head, then starts the next order or sets the control idle. It leaves the gold and the mana in the settings. A cancel pays `Round(TurnsLeft * Gold / TurnsTotal)` while the control is producing and the total is not 0 (`CancelProductionReturnGold`, 261). After a finish the turns left are 0. A following order that starts while the control is still producing runs that cancel, pays nothing and clears the settings. A following order that cannot start leaves the control waiting and leaves the old gold. An empty queue sets the control idle and leaves the old gold. A later cancel of an order that writes no gold of its own then pays the old gold back. The gold goes to the owner of the city, so a new owner and a computer player receive it too. An upgrade and a wall write their price when they start. A unit and a research write their price and clear it when they finish. Trade, migration and loot write no price of their own. Loot writes 0. The repeat box stays on when the finished order is not itself a repeating one.

**Port.** `ProductionControl.ProductionDone` clears the settings when the following order does not start, and when the queue is empty. A following order that starts still clears them in the cancel, and that cancel pays nothing because the turns left are already 0. The clear of an idle finish runs at that point, so a migration or a loot that is still producing keeps the relation its own cancel pays. Gold upkeep and mana upkeep stay. The repeat box stays as the finish left it. A running order that a capture keeps still refunds its own remainder.

Trade and migration write gold 0 and mana 0 when they start. An upgrade, a wall and loot write mana 0 when they start. Loot already writes gold 0. A unit and a research already write their own gold and mana. An unknown id never starts, so it writes nothing. Trade, migration and loot write gold 0 and mana 0 again in `Cancel`, before the refund is read. A trade, a migration or a looting that was already running in an older save then pays none of the stored price back. The relation a cancelled migration or looting pays stays as it was. An idle control loaded from an older save keeps its old gold until such an order starts, and that start replaces the old price with 0, so the cancel pays none of it back. The gold still goes to the owner of the city. Gold upkeep, mana upkeep and the group id are not a refund, and these orders leave them. An upgrade and a wall do not write in `Cancel`. They refund the gold they wrote when they started, and the mana the settings hold.

With `GateSwitches.EmulateOriginalBugs` the finish leaves the gold in the settings. Trade and migration leave the stored gold and the stored mana when they start and when they are cancelled. An upgrade, a wall and loot leave the stored mana when they start. Loot leaves the stored gold and the stored mana when it is cancelled. A later cancel pays that stored price back.

| layer | handling |
|---|---|
| product tests | `Issue677RefundTests` reads the gold before and after the three plays of the issue. Merchandise deleted after a finished upgrade stays at the gold the upgrade left. The first trade button, a delete of the queue and then a unit stay at that gold until the unit pays its own price. A migration cancelled after the upgrade stays at that gold. The same class reads a finished upgrade, a finished wall, a trade after an upgrade, the repeat box, a looped trade, a follower that cannot start, a trade queued behind a running upgrade, the new owner, a computer player's delete, each kind cancelled in the same turn, a running upgrade replaced in the same turn, an upgrade and a wall cancelled after one turn, a finished research, a unit order cancelled in the same turn, and loot. An idle control that still holds 250 gold pays nothing back for merchandise, the first trade button or a migration, for a person and for a computer player. An idle control that holds 80 mana pays nothing back for an upgrade, a wall or loot. A running trade, a running migration and a running loot that hold 60 gold and 40 mana pay nothing back. A loot cancelled at once ends at the relation it had before the order, with the gold and the mana unchanged. A loot cancelled with turns left below the total ends 10 below that relation and pays no gold. The emulating facts pay the stored price back |
| oracle, scenarios, frames | emulated. A compared run that finishes an order and later refunds keeps the original gold. A compared run that starts a trade, a migration, an upgrade, a wall or loot on a stored price keeps the original refund. A compared run that cancels a trade, a migration or a loot that is already running on a stored price keeps the original refund |
| persistence | emulated. The settings gold and mana are stored with the production control. A finish stores 0 unless the switch is on. A running trade or migration stores gold 0 and mana 0 unless the switch is on. A running upgrade, wall or loot stores mana 0 unless the switch is on. A cancel of a running trade, migration or loot pays none of the stored price into the player's gold or mana, unless the switch is on |

## 191. The day of the last e-mail turn is stored with the local game (issue 677)

**Original.** `TEmailGame.ReadWrite` (`Diplomacy.pas` 2464) writes the name, the two ids, the address and the security id (`$14` to `$18`). It does not write `FLastDay`. The day lives only in memory (`intf_P5_04.inc`). A restart loads the record with the day at 0. An older turn file then passes the day check and overwrites the incoming file.

**Port.** `EmailGame.PersistFields` stores `LastDay` as property id 25. That id is the next free id of this class, and the class inherits no properties, so the id is free. The fallback is 0, and a day of 0 is left out of the file. A file from before the member has no day and loads as 0. The format version stays 12.

With `GateSwitches.EmulateOriginalBugs` a save leaves the day out, and a load skips a day that is present. A PBEM turn keeps the map day in memory. A compared save then matches the original file, which has no day.

| layer | handling |
|---|---|
| product tests | `Issue677EmailTests.AStoredLastDayLoadsWithTheLocalGame` reads a stored day. `AnAbsentLastDayLoadsAsZero` reads a file that has no day. `EmulatingASaveLeavesTheDayOut` reads a day of 5 left out of the file, and a load of that stored day under the switch. The file tests write under the engine fixture |
| oracle, scenarios, frames | emulated. A PBEM resumption leaves the day out, so the compared file matches the original |
| persistence | one optional member, property id 25, on `EmailGame`. The format version stays 12. With the switch on the member is omitted, and a present member is skipped |

## 192. A failed e-mail save leaves the player in the turn (issue 677)

**Original.** `EndTurnGameSavedCallBack` (`PlayerC.PAS` 1036) sets the e-mail status to turn done and clears playing, then writes the file, all inside one `try`. A failed write shows "Could not save" and asks for the turn again, and the status stays turn done. Leaving the game saves only while the status is playing, so that turn file is never written. The same `try` holds the saved message and `EndTurn`, so a failure after a successful write is also reported as "Could not save". The game-file path (`EndTurn`, 1079) sets the status the same way and, on a failed write, ends the e-mail game.

**Port.** Both paths set the status before the write, so a file that was written still contains turn done. The write is the only call inside the `try`. A throw from the write puts the previous status back and shows "Could not save". The named-file path then asks for the turn again. The game-file path shows the warning and stays in the game, so the player can end the turn again. The saved message and `EndTurn` run only after the write has returned, outside the `try`. An empty file name changes nothing and asks again.

There is no emulation switch. A file that was written has the status the original stores. A failed write is not a compared run.

| layer | handling |
|---|---|
| product tests | `Issue677EmailTests.AFailedNamedSaveLeavesThePlayerPlayingAndAsksAgain` reads the status and the question after a named save that throws. `AFailedGameFileSaveLeavesThePlayerPlaying` reads the status after a game-file save that throws, and the game stays open. `AnEmptySaveNameAsksAgainAndLeavesThePlayerPlaying` reads an empty name. `AGameFileEndTurnWritesTurnDone` and `ANamedEndTurnWritesTurnDone` read the written file and find turn done, with playing clear |
| oracle, scenarios, frames | unaffected. A compared run writes the file, and the stored status matches the original |
| persistence | unaffected. The status of a written file is the one the original stores |

## 193. "X produced at Y" is written when the unit is placed (issue 677)

**Original.** `TCityProductionControl.UnitProduced` (`City.pas` 653) and `TProductionPlaceControl.UnitProduced` (`PrdPlace.pas` 184) try to place the unit and then always add a log line. The text is `XProducedAtYRStr` (`intf_P1_01.inc` 620), `%0:s produced at %1:s`. The line is written when the place returns nothing. The order stays at 0 turns and each later day tries again and writes the line again. The only "no location" string in the game is `NoSummonLocationFoundRStr` (`intf_P1_01.inc` 223), and that string belongs to a summon.

**Port.** Both controls write the line only when the place returns a unit. A day with no room writes nothing, and a later day with no room writes nothing. The order still stays and the next day tries again. No new string was added.

With `GateSwitches.EmulateOriginalBugs` the line is written when the place returns nothing, because the event log is compared.

| layer | handling |
|---|---|
| product tests | `Issue677ProductionLogTests` reads a city and a production place. With room, each writes one line. With no room, each writes nothing, and the emulating facts write the line |
| oracle, scenarios, frames | emulated. A compared run that produces a unit with no room keeps the original line |
| persistence | emulated. The event log is stored with the player |

## 194. A click on a Migrate order shows that race (issue 675)

**Original.** `QueueLBChange` (`AoWCityScreen.pas` 1022) calls `SelectAction`. For Migrate, `SelectAction` calls `SelectMigration(0)` (687). The turns and the relation text then name the first race in the list. `SetMode(2)` clears the list highlight and leaves those two labels. The button becomes Delete.

**Port.** After `SelectAction`, a queue click on a Migrate order chooses the list row whose race is the race of the order. `SelectMigration` writes the turns and the relation text of that race. `SetMode(2)` then clears the highlight and the held race and leaves the labels. The button becomes Delete, as before. `SelectAction` itself still chooses the first race on a call that is not a rebuild (section 160).

With `GateSwitches.EmulateOriginalBugs` the click leaves the first race, which is the choice `SelectAction` made.

`UpdateInfo` is unchanged here. A run of the whole method keeps the held race, as section 160 describes.

| layer | handling |
|---|---|
| product tests | `Issue675CityScreenTests.AClickOnAMigrateOrderChoosesThatRace` reads the turns of the order's race and the Delete button. `EmulatingAClickOnAMigrateOrderChoosesTheFirstRace` reads the first race. `UpdateInfoKeepsTheHeldMigrationRace` runs the whole `CityScreen.UpdateInfo` and reads the held race |
| oracle, scenarios, frames | emulated. The switch keeps the first race. No compared run clicks a Migrate order in the queue |
| persistence | unaffected. The highlight and the labels are not stored |

## 195. Check E-mail remembers a file that is no turn (issue 669)

**Original.** `TPOP3Dlg.CheckAttachments` (`AoWPOP3Dlg.pas` 87) lists `*.asg` on every poll. A file it can open for reading and writing, share mode 0, is copied into `EmailIn`, and `ValidateIncommingGame` (`Diplomacy.pas` 2576) reads that copy. An empty destination deletes the copy and leaves the attachment where it was. The next poll copies it again. A file another program still has open is skipped for that poll, because the exclusive open fails.

**Port.** A file whose destination is empty is not copied. The poll opens the file for reading and writing and shares reading (`FileShare.Read`), so another reader can open it and a writer cannot. The check uses the bytes from that open and does not open the file again. The poll remembers the path in Unicode form C, the length, and the time of the last change. The path compare is ordinal, so two names that differ only in case stay two files when the listing returns both. The file service returns one of them, the ordinal-first stored name, whether the volume keeps both spellings or folds them to one file. A change to the spelling the listing left out does not change the remembered stamp. A later poll skips the file while the length and the time are equal to the remembered stamp. A missing listing drops the memory for the names that are gone. The memory is not written to a file. `ResetSearch` clears it, so opening the window again reads each file once more. A read that fails, for any reason, is not remembered. A file is remembered only when the read returns the listed length, the last-change time after the handle closes is the listed time, and those bytes are not a turn this game takes for a reason in the file. A file that is still being written is read again on the next poll. A listed size that is negative, or larger than 128 MiB, is not allocated and is not remembered, and the poll goes on to the next file. A turn addressed to another player, and a turn whose day is not past the day stored for that game, is remembered together with the local address and the stored games. The next poll reads it again when that text changes. A turn the game takes still moves, in the order the listing returns, from the bytes already read, and the first look at a file still reads it on that poll.

There is no emulation switch. A compared run does not poll a folder of files that are no turn. A turn the game takes still moves to the same name.

| layer | handling |
|---|---|
| product tests | `PbemCheckEmailTests.AFileThatIsNoTurnIsSkippedUntilItsLengthOrLastChangeChanges` reads a file that is no turn, skips it on the next poll, reads it again after `ResetSearch`, and reads it again after a same-length replacement. `ResetSearchReadsARememberedNonTurnAgain` reads a remembered file again after `ResetSearch`. `AWindowsShareNoneLockOnTheSecondOpenDoesNotKeepTheTurn` takes a turn from the one read while a real `FileShare.None` handle is armed for a second open. On Windows that handle blocks a second open. On Linux and macOS the same handle is taken, and the turn is still taken from the one read. `AListedFileOfTwoGigabytesDoesNotEndThePoll` lists a size of `int.MinValue` and still reads the next file. `AClockThatGoesBackIsReadAgain` reads a file whose last-change time moves backward. `AMissingAttachmentFolderIsSkippedAndTheFileIsReadWhenItReturns` reads an empty listing and then the file again. `AFileStillBeingWrittenIsNotRemembered` reads the file on both polls. `TwoNamesThatDifferOnlyInCaseStaySeparate` keeps the two names apart when the file service lists both. `AListingFoldsCaseTwinsToTheOrdinalFirstName` reads the one name the listing keeps, leaves the other name unread when its time changes, and reads the listed name again when that name's time changes. `ANewLastChangeTimeOrANewLengthReadsTheFileAgain` reads one file again after a new last-change time and after new content of another length. `ATurnOfAnotherPlayerIsReadAgainWhenTheAddressChanges` and `ATurnThatIsNotDueYetIsReadAgainWhenTheDayChanges` skip until the game changes, then move the file. `AChangedFileAtARefusedNameStagesOnTheNextPoll` reads a refused name that was replaced with a file that is no turn, and does not stage it. `PbemDialogTests.CheckEmailScansAndRefusesAFileThatIsNoTurnFile` opens the file, leaves it in place, writes no staged copy, and does not open it on the next poll. `UIConstructionTests.ConstructorStateOwnerObservationAndTeardownMatchBaseCommit` records `Pop3Dialog._notTurns` on the constructed dialog |
| oracle, scenarios, frames | unaffected. No compared run polls a folder of files that are no turn |
| persistence | unaffected. The memory lives on the dialog and is not stored |

## 210. Every way out of the question for the kind of a battle lets the game go on (issue 624)

**Original.** An attack of a network game asks one human for the kind of the battle: the attacker, or the defender of an attack by a computer player. Every PC stops the turn timer and the computer players and gives the control to this player (`TArmyCombatMoveTE.SetupCombat`, `MoveT.PAS`). The answer sends a `TCombatFlowControlTE` that starts both again. In classic turns "Cancel" sends nothing (`MoveT.PAS` 2586 to 2595). The timer and the computer players then stand still for the rest of the game. The same happens when the player who decides leaves the game, when the turn ends before the answer, when the window fails to open, and when a second attack drops the answer of the first one. A save while the window is open starts the timer before the answer.

**Port.** `StrategicMap` holds at most one open request. `OpenCombatRequest` stops the timer and the computer players for the first request, and a second request takes its place. `CloseCombatRequest` starts both again and does nothing without an open request. It runs for the answer, which "Cancel" now sends in classic turns too and which a window that fails to open sends as well. It also runs when the player who decides leaves the game (`TerminatePlayerTokenEvent`) and when the turn of this player ends. All of them are events that every PC runs, so the PCs stay equal. In classic turns the control goes back to the attacker. `EnableTurnTimer` does nothing while a request is open.

Limit: when two questions are open at once, the first answer starts the computer players and the timer, although the second question still waits.

| layer | handling |
|---|---|
| product tests | `NetworkCombatRequest624Tests` has one test for each way: each answer, Cancel, an answer that comes twice, a window that fails, the player who leaves, the end of the turn, a second attack, two windows, a save and the next map. After each one a computer player acts |
| oracle, scenarios, frames | not emulated. No compared run has a network game |
| persistence | unaffected. The request is not stored, and a map that a load installs has no open request |

## 211. Anarchy refuses a city without an owner (issue 679)

**Original.** Anarchy takes every enemy city as a target except those of the independent player (`CitySpells.pas` 867). A city has no owner while armies of two players stand in it, and after Animate Ruins until an army enters it. The spell then writes to the logbook of the owner, which no player has. The port threw there, and the cast ended with an error message.

**Port.** `Anarchy.ValidTargetCity` refuses a city without an owner. Town Quake and Animate Ruins do not read the owner and stay as they are. Every other city spell takes cities of the caster or of a named player only.

| layer | handling |
|---|---|
| product tests | `CitySpellWithoutOwnerTests` offers such a city to each city spell and starts the cast of those that take it |
| oracle, scenarios, frames | not emulated. No compared run casts Anarchy on such a city |
| persistence | unaffected |

## 212. A turn timer that stands still loses no time (issue 624)

**Original.** `DisableTurnTimer` (`AoWHSMap.PAS` 3090) subtracts the time since the start of the timer. A timer that stands still has the start `-1`, so the second stop subtracts the time since the start of the PC. The rest of the turn time is then gone. A save stops the timer, so a save while it stands still does this.

**Port.** `StrategicMap.DisableTurnTimer` does nothing when the timer stands still. With `GateSwitches.EmulateOriginalBugs` it subtracts as the original does.

| layer | handling |
|---|---|
| product tests | `NetworkCombatRequest624Tests.ATimerThatIsStoppedTwiceLosesNoTime` with and without the switch |
| oracle, scenarios, frames | emulated. A save stores the time that is left, also in a game without a turn time |
| persistence | the format is unchanged. A game without a turn time now stores the time as it was |

## 213. A battle that fails leaves the map (issue 624)

**Original.** `ExecuteCombat` creates the battle, runs it and destroys it. An exception in between skips the end, and the token executor only shows a message. The battle stays on the map, so each later battle stops with "Combat already created". The attacker keeps the mark of a moving army. The search of an exploration site has the same gap.

**Port.** `ArmyCombatMoveTokenEvent.ExecuteCombat` and `ExplorationSite.ExecuteSearch` end a failed battle with `StrategicMap.EndFailedCombat` and pass the exception on. The message stays. `EndFailedCombat` runs `DestroyCombat`, which ends the battle, puts the units back and takes the battle off the map. The attacker stops on its hex. A failure of this end or of the stop only goes to the log, so the message names the first failure. "Combat already created" does not come again.

Section 260 has the units and the armies after a failure.

| layer | handling |
|---|---|
| product tests | `FailedBattle624Tests` lets a unit of either side throw once while the battle is set up, in the fight and at the first step after it, and runs the next battle. It also has an attacker that cannot stop. `FailedBattleEnd685Tests` has the later failures (section 260). `MapSlotTeardownTests` has the search of a site, fast and tactical |
| oracle, scenarios, frames | unaffected. No compared run has a battle that fails |
| persistence | unaffected |

## 180. A storm gives the event windows back however it ends (issue 676)

**Original.** `TStorm.InitializeStorm` (`Storms.pas` 219) holds the event windows back and `FinalizeStorm` (231) lets them open again. The event of the spell and the event of the altar call `FinalizeStorm` only after the last frame. The token executer catches a failure inside an event, shows a message and goes on (`Network/NetworkE.pas` 1444). A storm that fails on its way then stays on the map as a still picture, and no event window opens for the rest of the game. A map that closes during a storm also leaves the storm: the image library of an ice, death, divine or lightning storm keeps one link too many.

A storm that kills its caster ends in the original too. A dead hero stays registered (section 141), so the event finds him on its next run.

**Port.** The storm remembers the map that waits for it. `Storm.FinalizeStorm` gives the lock and the images back once, and `Storm.Dispose` calls it for a storm that did not reach its last frame. `StormSpellTokenEvent` and `Altar` dispose of the storm when a run fails, and the failure goes on to the executor as before. A map that closes disposes of the storm on it, and no event window opens on that map any more.

No save stores a storm, in the original and in the port. A save from a game with a storm that stayed loads without it.

| layer | handling |
|---|---|
| product tests | `StormFinish676Tests` plays the whole game with a display that shows nothing. `AStormThatFailsGivesTheWindowsBack` and `AMapThatClosesInAStormGivesTheImagesBack` failed before the change. `AFireStormThatKillsItsCasterEnds`, `AStormThatKillsTheLeaderOfItsCasterEnds`, `ALeaderWhoDiesOfHisOwnStormEndsTheGame` and `ASaveWithAStormOnTheMapLoadsWithoutIt` passed before it too |
| oracle, scenarios, frames | unaffected. No compared run has a storm that fails or a map that closes in a storm, so there is no emulation |
| persistence | unaffected. A storm is not stored |

## 181. A choice of a target does not touch the storm that runs (issue 676)

**Original.** An altar keeps one storm field (`Altar.pas` 21) for two things: the storm that runs, and the storm whose hexes the choice of a target shows. In a simultaneous game the event of the altar waits while another player moves, and `Target` (164) opens a second choice in that time. The event then puts its storm into the same field. The end of the second choice frees it (`OnTargetSelectionChange`, 128): the mana is spent, the altar starts to charge, no damage happens, and no event window opens for the rest of the game. When the mana is gone before the event runs, the event finds the storm of the choice in the field, runs it without a start and fails with an error message.

A click that the altar or a storm spell refuses, because an event of the player still waits, also removes the handler of the choice. The target cursor stays, and every later click does nothing until a right click ends the choice.

**Port.** `Altar` has `_runningStorm` and `_previewStorm`. The choice shows and ends only the second one, and `Target` opens no choice while either exists. A refused click leaves the choice as it was, for the altar and for the storm spells, as the city spells do in the original. The next click counts.

The price of an altar falls with its charge, and a storm takes the charge. A choice that opened at a lower price than the altar has after the start of its storm closes at that start. A choice that showed a price of 0 thus never costs the 500 mana of an empty altar. A choice that opened at the price that the altar has after that start stays open.

| layer | handling |
|---|---|
| product tests | `StormFinish676Tests` has six tests in a simultaneous game, and each failed before the change: `ACancelledSecondTargetLeavesTheStormOfTheAltar`, `AFreeChoiceOfTheAltarClosesWhenItsStormStarts`, `ASecondTargetOfTheAltarLeavesTheStorm`, `AnAltarThatCannotPayLeavesItsNextTarget`, `ARefusedTargetOfTheAltarKeepsTheChoice` and `ARefusedTargetOfASpellKeepsTheChoice` |
| oracle, scenarios, frames | unaffected. No compared run opens a second choice, so there is no emulation |
| persistence | unaffected. Neither storm is stored |

## 182. An event that ends early gives back what it holds (issue 676)

**Original.** Five more events hold something from one frame to the next, and only their last step gives it back. The executer drops an event that fails without that step.

- An army that moves has a mark that hides it from the other armies on its hex (`GetNoneMovingArmyHS`). When a frame of the move fails, the army keeps the mark, and the next army on its hex does not join it. Units that leave an army are a second army on the same hex from the first frame of the move, and only `FinishMove` joins the two again when the move ends there.
- Tremors and the insect swarm play a looped sound in battle. A battle that closes before their last step leaves the sound on.
- The tornado, the vortex and the healing showers keep one picture on the map. When their event fails, the picture stays until the map closes.

**Port.** `MoveArmyTokenEvent.Execute` takes the mark and the movement from the army when a frame fails, and then calls `FinishMove`, as after every other move. Section 220 has the rule for an army that cannot join the other one. The failure goes on to the executor, also when the army is gone. `CombatAbilityRangedTokenEvent.Dispose` ends the sound, and `Dispose` of the three spell events ends the picture.

| layer | handling |
|---|---|
| product tests | `StormFinish676Tests.AMoveThatFailsFreesItsArmy`, `AMoveThatFailsJoinsItsSplitArmyAgain`, `AMoveThatFailsWithoutItsArmyKeepsItsError`, `ABattleSpellThatIsClosedStopsItsLoopedSound` and `ASpellThatIsDroppedTakesItsPicture` failed before the change |
| oracle, scenarios, frames | unaffected. No compared run has an event that fails, and none closes a battle in an effect |
| persistence | unaffected. A load already clears the mark of a moving army |

## 183. No save stores a Town Quake (issue 676)

**Original.** `TTownQuake` puts a mode on the city at its first frame and takes it away at frame 50, and the city shakes in between. `TCity` stores its modes. The normal save waits for the end of the spell, but the save at the exit of the game does not. A city from such a save shakes until another Town Quake on it ends.

**Port.** The quake is a passing mode. `City.PersistFields` leaves it out of a save and takes it out at a load, so an older save with it, from the original or from the port, loads with the city at rest. The other modes stay. The format has no new version. The spell itself does not go on after the load, as before: the event is not stored.

| layer | handling |
|---|---|
| product tests | `StormFinish676Tests.ASaveInATownQuakeLoadsWithTheCityAtRest` saves and loads in the quake and loads a city that has the mode stored. It failed before the change |
| oracle, scenarios, frames | unaffected. No compared save is made in a quake, so there is no emulation |
| persistence | the mode is absent from every new save, in the own and in the original format |

## 220. One army on a hex (issue 682)

**Original.** A unit that changes sides in a quick battle in the open is placed on the hex of the battle as an army. The winners move in after a victory without the test of an ordinary move (`TArmyCombatMoveTE.ExecuteCombat`). When both do not fit in one army, the end of the move (`TMoveArmyTE.FinishMove`) ignores the refusal and two armies stand on the hex. The next load keeps the one that the hex shows and frees the other with its units (`TArmyHS.Activate`). When the unit belongs to an ally of the attacker, the end of the move gives it to the attacker. An army can also cross the hex of an ally or of a full army of its own player. When the move fails there (section 182), it takes the units of the ally, or two armies stay on the hex. The Town Gate spell has a loss of its own. A part of an army that goes through the gate to a hex with an army of the same player is placed as a second army, the map refuses it, and the units are gone.

**Port.** No army is lost to another one on its hex, and no hex keeps two armies, with one exception. When an army can stand on no hex of its path and the level has no free hex within 30 hexes, both armies stay on the hex. A load keeps both and tries again.

- After a victory the winners move in when nobody stands on the hex. When an army stands there, the test of an ordinary move decides. Winners that do not fit, or that find the unit of an ally, stay on the hex from which they attacked. That is the rule of the tactical battle, which orders an ordinary move after a victory.
- The end of a move joins an army only when it belongs to the same player and takes every unit. Otherwise the arriving army goes back along its path to the last hex where it can stand, if possible one without fire, poison or other ground that hurts it. A hex that hurts it is taken only when the path has no other one, and it hurts the army again. The army joins the rest of its units there. When it can stand on no hex of its path, it goes to the nearest free hex that does not hurt it. The move points of the way stay spent.
- No path attacks from the hex of an ally: its last hex before the enemy is a free one. `ArmyCombatMoveTokenEvent.CanMoveNext` also refuses such a battle. This is a guard, because `ExecuteCombat` takes every unit on the hex of the attacker into the battle.
- A loaded save with two armies on a hex keeps both. The army that the hex shows stays, and the other one goes to the nearest free hex. The start of a new map is unchanged.
- The save at the exit of the game does not wait for a move that runs. An army that stands on the hex of another one at that moment is the second army in the save. After the load the army that moved keeps the hex, and the other one stands on the nearest free hex.
- While an army crosses the hex of another one, the message about damage from a fire or from unholy ground shows the army that is hurt. The original asks the hex for its army, which can be the other one.
- An army can refuse a unit that its old army already gave up, when the test before the join was too weak (`Army.AddUnits`, `AddUnitSelection`, `ExecuteCombat`). The unit is gone, as in the original. The log gets a warning with the unit, the army, the player and the hex.
- The units that go through a Town Gate join the army at the target. The spell asks before that they fit.

| way to two armies on a hex | handling |
|---|---|
| a taken unit and the winners, quick battle | happened, the winners stay |
| a taken unit of an ally and the winners, quick battle | the attacker received the unit, the winners stay |
| the same two after a tactical battle | the test of an ordinary move was there. The move after a victory now also stops at the unit of an ally |
| a part of an army through a Town Gate | the units were lost, they join |
| the end of a move without room, or on the army of another player | happened after a failure, the arriving army goes back |
| a loaded save | both armies stay, on two hexes |
| prisoners, a summon, an arriving or joining hero, production, rebels, deserters, negotiation, the units of a battle that go home | placed through `Troop.Place`, `ArmyHexSprite.Place` or `PlaceHex`, which join with a test or search a free hex |
| tornado and Warp Party | the target has no army |
| a retreat | the army does not move |
| network and e-mail play | the same events run on each computer |

| layer | handling |
|---|---|
| product tests | `OneArmyPerHex682Tests` fights quick and tactical battles with eight attackers and a taken defender, with a save and a load, with six attackers that fit, and with the taken unit of an ally. It opens a save with two armies on a hex in the port and under emulation, ends a move without room, shows the messages of damage of two armies on one hex, reads the warnings about refused units, and casts Town Gate with a part of an army. `StormFinish676Tests` leaves the game with a save in the middle of a move and loads it. It fails a move on the hex of an ally, of an enemy, of an independent army and of a full army, with fire on the way back, with fire on every hex of the way back and with no way back. It tests the guard with an army that the test puts in the way |
| oracle, scenarios, frames | emulated |
| persistence | the format is unchanged. The load of a save with two armies on a hex differs as described |

## 221. The items of a hero that dies without a place (issue 682)

**Original.** `THero.Killed` drops the items at the place of the hero. A hero that Decay ends after a battle is on no map, and neither is a hero below deck when the ship sinks in a tactical battle. The items stay with the dead hero and nobody finds them.

**Port.** The items that a hero of a battle still holds after its death go where the items of the battlefield go: on the hex of the battle, or to the list of an exploration site. A won dungeon gives that list to the hex.

| layer | handling |
|---|---|
| product tests | `HeroItems682Tests` has Decay after a quick and a tactical battle, a sunk ship in both, and the list of a site |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 222. The stay of siege shooters counts the rounds of the battle (issue 681)

**Port only.** Section 7 lets a shooter of a computer player stay at a wall for three rounds without damage. The count read the round of the battle map, which advances when the first attacking player starts a turn. When all units of that player are gone and an ally fights on, that counter stops and the stay never ended. The count now reads the round of the battle. Both counters are equal while the first attacking player has units.

| layer | handling |
|---|---|
| product tests | `BattleRules681Tests.TheStayOfAnAlliedShooterEndsAfterThreeRoundsWithoutDamage` |
| oracle, scenarios, frames | unaffected. The stay is off under emulation |
| persistence | unaffected |

## 223. No battle window for a capture without defenders (issue 681)

**Original.** `TCombatEventLog.Execute` refuses the window for a battle without defenders. It reads a result in the logbook that nothing sets (`Combat2.pas` 497), so it never refuses. In an e-mail game that asks for the kind of battle, the owner of a captured structure sees the window of a battle in which nobody fought.

**Port.** The test reads the result of the final data, which the end of the battle sets. The entry in the logbook stays, and a click opens it. The unused member `CombatLogbook.CombatResult` is gone.

| layer | handling |
|---|---|
| product tests | `BattleRules681Tests.ACaptureWithoutDefendersOpensNoBattleWindowForTheOwner` reads each kind of connection in the port and under emulation |
| oracle, scenarios, frames | emulated |
| persistence | unaffected. The member was not stored |

## 224. An ally of the defender does not flee (issue 681)

**Original.** A unit that ends a move on a flee hex leaves the battle when it does not belong to the defending player (`CombatTE.pas` 316). The flee hexes light up for a selected unit by the same question (`FleeLoc.pas` 138). The move cost and the computer player ask for the side (`FleeLoc.pas` 120, `AoWTC.pas` 1987). So the player of an ally of the defender sees the flee hexes light up, and a unit that ends its move there leaves the battle.

**Port.** The move and the light ask for the side too. Only units on the side of the attacker flee, and the flee hexes light up only for them.

| layer | handling |
|---|---|
| product tests | `BattleRules681Tests.AnAllyOfTheDefenderThatEndsAMoveOnAFleeHexStays` and `FleeHexesLightUpForTheAttackerOnly` in the port and under emulation |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 260. A battle that fails loses no unit (issue 685)

**Original.** `TCombat.Finalize` puts the units back one after the other, and an exception stops the loop. Units that the battle still holds are freed with it. An army without units can stay on the map, and an army that failed in its update never updates again (section 261). The same gap is in every event that takes units out of one army and puts them into another one.

**Port.** The end of a battle runs in steps. A failure of one step does not stop the next one, and the first failure goes to the player. The later ones go to the log.

- `Battle.Deactivate`, `Battle.Finalize`, `Battle.Dispose` and `TacticalBattle.Deactivate` run every step.
- `Battle.UnitsReturn.cs` looks at the state after these steps. A living unit that is in no army on the map goes back to the hex that it came from, without a question to the unit. When an army of another player stands there, or for a unit that changed sides, it is the nearest hex with an army of its player that has room, or the nearest free hex. A hex never gets a second army (section 220). An empty army leaves the map.
- A death that failed halfway ends there. The unit does not come back, and the items of a hero lie where the items of the battlefield lie (section 221).
- A unit that Animate Dead or Recall Spirit raised for the battle, or that Decay ends after it, does not go back to the map. When the unit fails at this question, it goes back, because a living unit counts more.
- A player whose leader dies in these steps is out of the game, as after a death in the fight.
- The defenders of an exploration site go back to the site one by one, and one that fails does not stop the others.
- `Troop.SetOwner` finishes a move between two armies when the old army fails after it let the unit go. A unit that leaves for no army then has no army either, and does not name the old one. When the new army fails before it lists the unit, the unit goes back to the old one. `Army.TakeBack` lists the unit before it asks the unit for anything.
- An army whose unit fails while the army is activated stays on the map (`Army.Activate`, `ArmyHexSprite.MainPlace`). The original takes its sprite out of play, and the units are lost with it. The log has the failure.
- A split of an army that fails gives the units back: the start of a move, the winners that move in, a part of an army that goes through a Town Gate, and prisoners who leave their dungeon.

These steps run for the battle on the map only. The window of a quick battle shows copies of the units from the logbook, and nothing that happens to a copy changes the map. After a battle that ends well the steps find nothing to do, except for a leader with Decay. When the original cannot place a unit within 30 hexes it frees the unit, and the port returns it.

**Decay and a leader.** The original ends the game of a player whose leader died before it asks Decay (`TDecayAbility.CombatDone`) to end its units. A leader that dies through Decay after the battle leaves a player without a leader who plays on. In the port the game of this player ends.

| layer | handling |
|---|---|
| product tests | `FailedBattleEnd685Tests` lets a unit fail at each question of a small quick battle, on both sides, once, at each repeat of the same question and at every later question, with and without a unit that is dead before the failure. On the installed map it does the same for the end of a quick and of a tactical battle with a living and a dead hero with items, a taken unit and a dead unit. It checks the armies, the items, the locks, the message and the invariants, and the small world runs a second battle. Its other tests let a unit of one battle and a leader that dies at the end fail, and have a leader with Decay in a quick and a tactical battle. `BattleWindowCopies685Tests` and `EventWindowBattle670Tests.TheWindowOfAQuickBattleShowsItAndCloses` replay a battle that ends well, jump in it and close it, with a dead unit, a dead hero with items and a dead leader, and compare the whole map. `UnitMove685Tests` lets a unit fail between two armies and gives the units of a split back. `DungeonItems673Tests.TheItemsOfADeadHeroLieOnTheHexOfTheDungeonAfterAWonBattle` has the items of a hero that dies in a dungeon |
| oracle, scenarios, frames | unaffected. No compared run has a battle that fails, so the steps need no emulation. The end of a death that failed halfway, the return of a unit without a place, the end of the game after Decay and the army whose activation fails are off under emulation |
| persistence | unaffected |

## 261. An army that fails in an update gives its lock back (issue 685)

**Original.** `TArmy.Update` (`Army.PAS` 841) locks its own changes while it runs, and the start of a turn locks each army around its units. A failure in between keeps the lock. The army never updates again: its picture, its view and its upkeep stay as they are, and when its last unit leaves, the empty army stays on the map.

**Port.** `Army.Update` and the start of a turn (`Army.GuardWalk`) give the lock back when they fail. So does the new army of units that desert (`Army.MakeIndependent`). When it fails after it got its hex, it stays there and gets its orders. When the units fail before the new armies exist, they go back to their army. The event of a battle for the logbook gives its synchronized section back.

The lock is not in a save, in the port and by the source of the original. A game of an older version with such an army is repaired when it is saved and loaded.

| layer | handling |
|---|---|
| product tests | `ArmyLock685Tests` lets a unit fail in an update, at the start of a turn and at each question while it deserts, and saves and loads an army with a lock |
| oracle, scenarios, frames | unaffected. No compared run has an update that fails, so there is no emulation |

## 230. The dice of a battle do not follow the pictures (issue 683)

**Original.** The event of a ranged attack draws the pause before each strike from the generator of the map (`CombatTE.pas` 1429). It goes on after the last strike, every four to six frames, until the list of effects of the battle is empty. That list also holds what an earlier event left. A blow with fire, lightning, magic, poison, holy, death or cold damage leaves an effect of 15 to 20 frames, or of 29 to 40 frames when the target resists the second effect. A death under Mind Decay leaves 58 frames. The end of a blow does not wait for them. The spells with the shortest pictures last 7 to 29 frames. In a network game each machine runs the same events in the same order, and the next event starts at another frame on each machine. A machine on which the flames of the last blow still burn draws more numbers during the next spell. From then on the machines throw different dice.

**Port.** The pause is drawn and counted only while a strike is left. Nothing reads it after the last strike. Every number of the generator of the map then depends on the event alone.

Mind Decay sends seven comets, and each comet that finds an enemy strikes it when its path ends. The original draws the length of a path from the global generator, which leftover effects move in each frame. On two machines the comets land in another order, and another unit loses its mind. The port sets the global generator from the seed of the map and the frame of the spell before it lays the path of a comet, and draws the whole path from it. The comets land in the same frames of the spell on each machine.

The survey `BattleRules683Tests.ARangedAttackDrawsTheSameOnEveryMachine` runs each of the 22 ranged abilities and 47 battle spells with a picture against a target in reach, with two more enemies beside it. Each runs alone on four machines: twice alike, once with an effect of 400 frames left over, and once with the global generator changed in each frame. Each also runs after the strike of another unit on ten machines, with pauses from 0 to 100 frames and with a changing global generator. The seed of the map, the damage, the states of the units and the walls are the same on all machines, from six start seeds (the test in the suite keeps two of them). Under emulation, with one start seed, 50 of the 138 rows differ, 46 alone and 4 after the strike. Without the rule for the comets, Mind Decay differs from each of the six start seeds. Recall Spirits and Animate Dead find no dead unit in the survey and draw nothing. Real play shows the same: a Salamander strikes with fire at a unit whose enchanted weapon strikes back, and Entangle follows at once or 100 frames later.

Each draw of a battle that a frame, an effect, a sound or a picture can reach:

| draw | result |
|---|---|
| pause between strikes, `CombatAbilityRangedTokenEvent.Execute` | followed the leftover effects. Fixed |
| free strike on a unit that walks past, `CombatMoveTokenEvent.DefaultMove` | the original passes over a unit that still plays its hit, 3 to 5 frames long. Call Flames ends one or two frames after its hit, so the next unit that walks past the struck one took no free strike when it left at once, and took one when it left later. The port asks for no picture there. Fixed |
| impacts, chain, tremors, cloud, ring and beam strikes of the same event | one draw at a fixed frame of an effect that the event made itself. The same on each machine |
| Self Destruct, Invoke Death, Possess and Wall Crushing | one draw in each event, before its picture. Judged by reading, not part of the survey |
| path lengths of the comets of Mind Decay, which set the order of the strikes | followed the global generator. Fixed |
| path lengths of arrows, stones and drops, which set the frame of an impact | drawn from the global generator. The order of the strikes does not depend on them. The same on each machine of the survey, also when the global generator changes in each frame |
| a blow, a touch, a round attack | one draw per strike, in the order of the strikes. A round attack strikes at fixed frames of its own animation. The same on each machine |
| burning and decay at the start of a turn | drawn inside the end-of-turn event. The same on each machine |
| Sacred Wrath | its picture never ends, in the original neither. The game takes the spell out of its lists (`GameEngine.cs`). Left out |
| sounds and pure pictures | their own generators (sections 10 and 15) |
| the waiting time between two orders of the computer player, `AIExecutor.CaptureTokenCycles` | not in a battle, and it draws nothing |

| layer | handling |
|---|---|
| product tests | `BattleRules683Tests`: `ARangedAttackDrawsTheSameOnEveryMachine`, `AStrikeOrATouchDrawsTheSameOnEveryMachine`, `ASpellDrawsTheSameHoweverSoonItFollowsAStrike` and `AFreeStrikeFallsHoweverSoonTheMoveFollowsAnAttack`, in the port and under emulation |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 231. A web holds the same for both sides (issue 683)

**Original.** A hold counts its turns at the start of the turns of one player, whose number stands in its data. Entangle writes the player of the unit that holds (`AoWAb.PAS`). A web writes nobody, so 0 stays there, the first attacking player. A web of the attacker costs its victim three turns. A web of the defender counts down once before the victim has lost a turn, and costs two.

**Port.** `WebCombatAction` writes the player of the unit that threw the web, as Entangle does. Both webs cost three turns. Three is right by the data: `TotalDuration` is 3, the name of the state shows it as "3/3", and Entangle, the same hold by other means, costs three turns from either side.

Each timed state of a battle and the player it counts by:

| state | counts by | result |
|---|---|---|
| Webbed | nobody, so player 0 | fixed |
| Entangled, by the ability, the spell and the strike | the player who holds | right |
| Turned Undead, by the ability and the spell | the player who turns | right |
| Frozen, Stunned | the player on turn | right. A state from a blow in return, in the turn of the victim, costs the same number of turns by either player |
| Burning | player 0 | the state does nothing between two counts and rolls damage once at each, so it rolls three times by either player |
| Decay | player 0 | has no end, and does its damage once in a round by either player |
| Poisoned, Cursed, Vertigo, Holy Fear, Crusader | days, at the turn of the independent player | one count each day for every unit. Not a matter of the battle. Unchanged |

| layer | handling |
|---|---|
| product tests | `BattleRules683Tests.AWebOfTheDefenderHoldsAsLongAsOneOfTheAttacker` counts the lost turns for a web and for vines, from each side, in the port and under emulation |
| oracle, scenarios, frames | emulated |
| persistence | unaffected. The player of the state was stored before |

## 232. A hold ends though its player has no unit left (issue 683)

**Original.** The end of a turn in a tactical battle passes over each player without a unit (`CombatTE.pas` 178). What counts by the turns of that player stops. A fire that the player lit burns, spreads and goes out at the turns of that player (`CombatFire.pas` 98), so it stays on its hex and does nothing for the rest of the battle. When an ally of that player fights on, a unit that the player entangled, froze, stunned or turned stays held for the rest of the battle. The fast battle gives each player its turn, with or without a unit, and has no such hold.

**Port.** The end of the turn runs the turn of a player that it passes over, for the states of the units and for the fires. The fires burn in the order of their hexes and draw from the generator of the map, inside the event that ends the turn. No player gets a turn from it, and no window of the battle shows it. In the viewer of a logbook each passed turn is one more step, with the sound of a turn and its pause. When the last unit of the battle dies in a passed turn, nobody gets a turn after it. The states of section 231 depend on this rule more than before, because a web of a defender now counts by the defender.

| layer | handling |
|---|---|
| product tests | `BattleRules683Tests.AHoldEndsWhenItsPlayerHasNoUnitLeft` with vines and with a web in the port, and with vines under emulation. `AFireBurnsOnWhenItsPlayerHasNoUnitLeft` compares the fires, the walls and the seed after each turn on four machines, in the port and under emulation. `NobodyGetsATurnWhenTheLastUnitDiesInAPassedTurn` covers the end of the battle |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 233. The will of a possessed body is the will of the spirit inside (issue 683)

**Original.** An Incarnate enters a body and takes it over. When the body dies the spirit is back. Three rules lose a unit there.

1. Charm, Seduce and Dominate refuse a possessed body (`AoWAb.PAS` 5176). Mind Decay takes it (`CombatSpells.pas` 1207). The body dies of the spell, and the spirit appears unhurt on the side of the caster and stays there after the battle.
2. The death of a unit asks its abilities from the last number to the first. Charm has 148 and is asked. Possessed has 107 and puts the spirit in the place of the body. Seduce (29) and Dominate (28) of the body are never asked. A unit that the body took with Charm returns, and one that it took with Seduce or Dominate stays. No unit returns when the spirit leaves the body for another one.
3. The state Charmed, Seduced or Dominated belongs to the form that the spirit leaves. A spirit that is commanded and enters a body is no longer commanded, stays with the side of the commander, and does not return when the commander dies.

**Port.** One rule for each case.

1. Mind Decay refuses a possessed body, because the spell consumes the will of the unit, and a possessed body is "controlled from the inside by a possessing unit".
2. The units that a body took return when the body dies or the spirit leaves it, whichever ability took them, because the commander is then gone, and each other commander frees its units with its death.
3. The command goes with the spirit, into a body and out of a dead one, because "the unit mindlessly obeys the orders of another" speaks of the mind, and the mind is that of the spirit. The spirit returns to its own side when its commander dies, in whichever form it is.

`CombatUnit.DestroyObject` asks only Possessed when a possessed body dies, so no result depends on the numbers of the abilities. A command still ends with the battle, and a unit that is commanded then stays, as before.

| layer | handling |
|---|---|
| product tests | `BattleRules683Tests`: `MindDecayDoesNotTakeAPossessedBody`, `AUnitTakenByAPossessedBodyReturnsWithTheBody` with the three abilities, by death and by leaving, and `ACommandedSpiritReturnsWhenItsCommanderDies` with the three abilities, inside the body and after its death, in the port and under emulation |
| oracle, scenarios, frames | emulated |
| persistence | unaffected |

## 234. A side change behind a city wall after a possession (issue 683)

**Original.** The unit that a spirit enters leaves an entry without a unit in the list of the battle. When a unit changes its side, each entry of the other side values it again. The first of the two questions skips an entry that is destroyed (`Combat.pas` 1408). The second, which only a battle with a wall asks, does not (`Combat.pas` 1450), and fails on the missing unit. Charm, Seduce, Dominate, Mind Decay and the return of a commanded unit then stop halfway. The unit has changed its side, and its commander does not know it, so it never returns.

**Port.** An entry without a unit has the value 0 in both kinds of battle.

| layer | handling |
|---|---|
| product tests | `BattleRules683Tests.ASideChangesBehindAWallAfterAPossession` in the port and under emulation |
| oracle, scenarios, frames | emulated |

## 270. A raised count or flag has a holder (issue 623)

**Original.** A method raises a count that holds events back, does its steps and lowers the count. An exception in a step leaves the count raised for the rest of the game, so the events of that kind never come again. Delphi code has a `try` and `finally` at some of these places and not at others.

**Port.** The method that raises the count gets a `HeldLock`, and a `using` scope gives the count back. The holder gives it back once. When an exception ends the scope and the release fails too, the log takes the second exception and the first one goes on, as in section 166. A release that fails alone leaves as the failure of that step. A scope that opens inside a `catch` block follows the same two rules, because the holder compares the exception at its end with the one at its start. `UpdateBatch` of the engine nodes does the same. A caller that wants the count to stay raised says so with `KeepRaised`. A place with several steps in its teardown runs them all through `TeardownSequence`. A place where a second method lowers the count keeps the two calls, and its teardown runs the lower as a step of its own.

A flag that a method sets and clears, and a value that it takes away and puts back, are in a `finally` block or a holder in the same way. Section 274 lists them.

The analyzer AOW0006 reports a method that raises a count and lowers it outside a `finally` block, a call between the raise and its `try`, and a holder that nothing keeps. It does not read flags. `analyzers/README.md` lists what it reads as a count and what it does not see.

| layer | handling |
|---|---|
| product tests | `HeldLock623Tests.AHolderGivesItsCountBackOnce` and `AReleaseThatThrowsIsLoggedAndTheFirstErrorLeaves`, `HeldFlag623Tests.AReleaseThatFailsInsideACatchBlockLeaves` and `AReleaseInsideACatchBlockDoesNotHideTheErrorOfItsScope`, and `HeldCountTests` for the analyzer |
| oracle, scenarios, frames | unaffected. The order of the events of a step that works is the same |
| persistence | unaffected |

## 271. A turn, a day or a start that fails (issue 623)

**Original.** The start of a turn holds back the visibility and the redraw of the map, the end of a turn holds back the changes of the relations, and a new day also holds back the income and the logbook of every player. An exception in a step leaves these counts raised. The map then no longer redraws, the fog stays as it was, and the income and the logbook on the screen stay old until the game ends. A new day of a hot seat game empties the seat first and fills it at its end. A failure in between leaves no seated player, and the end of the turn needs one.

In a simultaneous game without a network the computer players wait until the player closes the first window. The original locks them after it opens the window. A window that ends at once lowers the count before it is raised. That fails the assertion in `Unlock`, and the start of the game stops there.

**Port.** Each of these steps has a holder. A failure gives the counts back and refreshes the map and the relations. The end of a round in a simultaneous game and the effect of a proposal on the races report the relations only after a failure, because a later step reports them otherwise. A new day that fails gives the hot seat back to its player. The flood, the random battle map, a change of the seated player and the visibility walk give their counts back too. The computer players are locked before the first window opens. The lock ends with the window or with its failure, and only once.

| layer | handling |
|---|---|
| product tests | `HeldLock623Tests` makes the turn start, the turn end, the day, the first window, the visibility walk and the flood fail, reads the counts and runs the next one. `HeldFlag623Tests.ADayThatFailsKeepsTheSeatOfAHotSeatGame` and `ARelationStepReportsTheRelationsOnlyWhenItFails` |
| oracle, scenarios, frames | unaffected |
| persistence | unaffected |

## 272. A target choice that fails (issue 623)

**Original.** The choice of a target takes the mouse and locks the keyboard. The end of the choice gives both back and then tells its listeners. An exception at the start leaves the choice half open, and one at the end leaves the keyboard locked, so the keys of the map stay dead.

**Port.** A choice that fails to start ends at once. At the end every step runs: the mouse, the keyboard and the event of the listeners. The first exception goes on. The selection of an army or of a unit in a battle takes the mouse in the same way and follows the same rule.

| layer | handling |
|---|---|
| product tests | `HeldLock623Tests.AChoiceThatFailsToStartGivesTheKeyboardAndTheMouseBack` and `AChoiceThatFailsToEndGivesTheKeyboardBack`, with a key and a second choice after the failure, and `HeldFlag623Tests.ASelectorThatFailsToStartGivesTheMouseBack` |
| oracle, scenarios, frames | unaffected |
| persistence | unaffected |

## 273. A control of a computer player that fails (issue 623)

**Original.** A computer player keeps the control of the group that it moves and the control of the move in a field. The release deactivates the control, disposes it and then clears the field. An exception in between leaves a disposed control in the field, and every later step of that player uses it.

**Port.** The field is clear after a release in every case. A control that fails to start is released at once. The error reaches the log as before, and the next group gets a new control.

| layer | handling |
|---|---|
| product tests | `HeldLock623Tests.AGroupControlThatFailsIsNotKept` and `AMoveControlThatFailsIsNotKept` |
| oracle, scenarios, frames | unaffected |
| persistence | unaffected |

## 274. A field, a flag and a borrowed value after a failure (issue 623)

**Original.** Shadows, unit sprites, pictures of screens and child nodes are disposed first and cleared after that. An exception in the dispose leaves the old object in its field. The end of a map stops at the first exception, so a battle that fails to end leaves the players, the token manager and the songs of the closed map alive.

A terrain change locks its hex with a flag while the sprites change and while the neighbours hear of it. An exception in a sprite leaves the flag set, and that hex never changes its terrain again. Other steps set a flag or replace a value for one call and leave it after an exception too: the crops of a city or a farm, the anarchy and the town quake of a city, a hero that is read from its library or compared with another one, the seed of the rebels, the marks of a path in a battle, the place of an image in its library, the wall state of a unit in a fast battle and the terrain that a question tries out.

**Port.** The field is cleared in every case. `OwningNode.SetChild` puts the new child in its place when the old one fails to leave. The end of a map and of a player runs every step, and the first exception leaves at the end. A terrain change that fails reports its hexes, so the map shows them. The hexes that it did not reach get their old terrain back, and no hex stays locked. The other flags are clear and the other values are back after a failure.

These places keep the original form, because the next use sets the value again or the object ends with the failure: the prefetched token control, the playing state of the song list (the next frame tries the next song), the destroying state of a pack, the seed of a twinkle, the tool tip that draws without its buffer, the cloud that moved this turn (one turn), and the state of the controls that each frame draws.

| layer | handling |
|---|---|
| product tests | `HeldLock623Tests.AMapThatFailsToEndLeavesNoControlBehind`, `AChildThatFailsToLeaveDoesNotKeepItsPlace` and `ATerrainChangeThatFailsReportsItsHexesAndTheNextOneWorks`. `HeldFlag623Tests` makes the terrain change fail at each step, the terrain questions, the crops, the anarchy, the comparison of heroes, the image and the image library. `SelectionNoCurrentUnitTests.CombatPathThatFailsLeavesNoMarkOnTheMap` |
| oracle, scenarios, frames | unaffected |
| persistence | unaffected |

## 275. A sound device that fails to close (issue 623)

**Original.** The sound system and the samples are disposed first and cleared after that. A device that goes away while the player closes it, or changes the sound settings, stays in the field, and each later sound uses the dead device. A sample whose callback fails stays in the list, and every frame calls it again.

**Port.** The field and the list are clear after the release in every case. A system that fails to start is not kept. The next sound settings open a new device.

| layer | handling |
|---|---|
| product tests | `HeldAudio623Tests` makes the start, the end and a sample callback fail and plays the next sound |
| oracle, scenarios, frames | unaffected |
| persistence | unaffected |

## 276. The number of a unit or an enchantment is given once (issue 674)

**Original.** `TUnitControl.GetFreeID` (`Unit.PAS` 39) returns the counter and does not step past it. It steps only while a unit with that id is in the table. When the last numbered unit dies, the next new unit gets the id of the dead one. An event, a group of the computer player or a window that still names the dead unit then names the new one.

The counter of the enchantments of the world (`TGlobalMagicControl`, `Spells.PAS` 2677) starts at 1 in a new control, and a load without a stored counter sets it to 0. 38 stock maps store none. The first enchantment of the world or of a city on such a map gets the id 0. `ValidateEnchantmentID` (`Spells.PAS` 2706) takes 0 for "no id" and numbers that enchantment again at each load.

**Port.** The counter of the units steps past each id that it gives, and past the id of each unit that is registered with one, as a load does. So the id of a dead unit is not given again. A load without a counter of enchantments starts at 1. An own document stores the counters with this meaning (`own-formats.md` 2.2, version 15). An event of an original save can name a dead unit with an id at or above the stored counter, and a load does not look for one. An export for the original keeps the numbers, and the original accepts them.

| layer | handling |
|---|---|
| product tests | `IdCounter674Tests` covers a unit that takes the place of a dead one, a stored counter below the id of a loaded unit, and a map without a counter of enchantments, each with the switch on and off. |
| oracle, scenarios, frames | the old rule stays behind `GateSwitches.EmulateOriginalBugs`, so every run against the original keeps its ids |
| persistence | an original without the counter keeps that fact in `$original.$absent`. Its export is unchanged |

## 200. Damaged files get a bounded refusal (issue 671)

**Original.** A stored collection count drives allocation and decoding without a total import budget. A long property table repeats a linear search for earlier ids. A child that starts at the end of its data and an enumeration value outside its declared members read unrelated memory. The original then drops the child, continues, or uses the value that happened to occupy that memory.

**Port.** An original import has one shared budget of 128 MiB of decompressed bytes and 8,000,000 decoded values, including nested campaign maps. It also has 8,000,000 decoded nodes, depth 256, 1,000,000 items per collection, and 16 MiB per string. Bit lists, bit arrays, terrain grids, and all other variable-size collections check their counts before expansion. Fixed-size records and lists keep their declared shapes. The limits follow a census of 556 original files and 412 current own documents. The largest real payload is 14,424,536 bytes, the largest decoded document has 557,661 JSON values, the largest list has 922 items, and the deepest document has 21 levels. No census file has an undeclared enumeration value.

A table with at least 32 entries checks duplicate ids through a hash set. Smaller tables keep the linear scan. The decoded entries and their order do not change. A child that starts at the end of its data gets a corrupt-file refusal in the converter, the original tree reader, and both sides of original comparison. A slot list uses the same threshold for its lookups. The first entry of a duplicate slot still wins, and additions keep their stored order.

A mapped case field checks lowercase hexadecimal text before decoding it. A negative map dimension is refused before grid allocation. Every identity-bearing slot is below the collection limit in both input formats, before an index-keeping game list can grow to that slot. A bit-list count in an own document has the same collection limit as an original image.

Map dimensions are 1 to 255. The container's level count equals its stored levels, every level has the container's width and height, and `HexLevel` equals the level's child index. An own document does not store these repeated values since version 14, so the rule is one for original files (`own-formats.md` 2.3). These checks join the existing document preflight, so a bad map leaves the running game intact. The readers `Byte`, `RawByte`, `SByte`, `RawSByte`, `UInt16`, `Int16`, and `UInt32`, and their list-item counterparts, refuse a value outside their model type with the member, value, and object. `UnsignedByte` preserves every raw byte value. Typed signed-byte ids retain all 256 stored values and their existing id validation. The four ability members widened by the own-format design declare natural-width transfer explicitly. `Int16AsUInt16` keeps its wide resource-index exception. These checks run at load. Save-time refusal stays in the original backend, whose packet callers handle `E_UNREPRESENTABLE`.

An ability data id equals its stored slot. `PlayerIndex`, `RaceIndex`, and combat-party `Position` also equal their slots. The catalog ability and spell lists take their slots from their registered objects, and resource indexes derive from child position, so those lists have no second stored id to compare. A hero inventory has 9 slots, worn items have 6, a player collection has 13 including the independent player, and a race list has 128. An oversized slot refuses the whole file with the member path and slot before child placement and list growth. Image-sequence layers charge the shared value budget once each. A 556-original and 412-owner census found a largest slot of 438, a largest bit list of 32 items, a largest map of 127 by 127, and at most 3 levels. No good file approaches the collection limit or exceeds the original byte range.

An unexpected nonfatal exception during preflight becomes a corrupt-file refusal that names the file. The log retains the original exception and stack. `OutOfMemoryException` stays outside this catch. File reads and engine `CompressStream` inflation stop at the byte limit before further allocation. A refusal leaves the running game and the source file intact.

An original file with an undeclared enumeration value is refused at load with the member and value. This covers direct members, lists, record fields, and image-sequence modes. Own documents retain the numeric representation of an undeclared value, since their validation and use are separate from original import.

| layer | handling |
|---|---|
| product tests | `HostileOriginalTests` generates small hostile images in code, including the three-byte child list, all three missing item checks, aggregate budgets, tables of 1,000, 100,000 and 1,000,000 entries, and enum positions. `SymbolicTests`, `MapShapeTests`, `ListAndSlotTests`, `TreeTests`, and `GameSwitchTests` cover the new document and tree refusals, including slot lists of 1,000, 100,000 and 200,000 entries. `HostilePreflightTests` checks the file diagnostic, the logged original exception, and the out-of-memory exclusion. `StreamReadTests` checks compressed and uncompressed byte limits |
| oracle, scenarios, frames | unaffected. The census found no undeclared enum value, and valid files keep their decoded content |
| persistence | valid original files round-trip as before. Only resource abuse, a child at the end of its data, and undeclared enum values gain a refusal |

## 240. A screen at the end of a game that fails ends as a finished one ends (issue 689)

**Original.** `TPyreScreen.ShowGameOver` (`AOWPyreScrn.pas` 127) sets the overlay to 249 and keeps the log, then loads the pictures and switches the video mode. A failure leaves the overlay up. The map gives the mouse and the keys only to windows at or above that overlay, so nothing takes input. The Continue button of the results screen (`AoWResultsWin.pas` 294) is the place that calls `Handled` and then leaves for the title, the campaign map or the next person. A failure before that click leaves out all of it. A campaign map that fails (`AoWWorldMap.pas`) leaves an empty title window, because the game closed before. `ClearExecuteEventLogBuffer` (`AoWHSMap.PAS` 1917) runs each callback and then deletes the entry. A callback that fails leaves that entry at the head, leaves the later entries, releases no log and stops the end of the turn. A second `ShowGameOver` stores the new log over the old one and does not release the old one. A second `Handled` of one player ends the turn of the person who plays then.

**Port, the chain.** The defeat or victory screen, the results screen and the way out are one chain. A screen of the chain that fails puts back what it changed, and then the whole end that Continue runs is run for it (`ResultsWindow.EndGameOver`): the sounds, `Handled`, the overlay, the callback and the reference of the log, the panel, the music, the way out. It runs once. The frame runs it after the map and the windows are done (`PyreScreen.EndFailedScreen`), where a click on Continue runs it too, because the end can close the map and the screen can fail inside a move of that map. The exception of the screen goes on, so the player sees one message. A failure of the end after that message goes to `openaow.log`.

Every step of the end runs, also after a step that failed. `General.ReturnToTitle` is the last way out. It is taken when the campaign map fails, and when the game did not take the fallen player out, because that person would keep the turn for ever. It runs every step too, so a map that fails to close still ends at the title. A switch of the video mode that fails in a game that goes on leaves the map in play.

A second `Handled` of a player does nothing.

| game | what the player sees after a defeat, victory or results screen that fails |
|---|---|
| one person, lost or won | the message, then the title |
| hot seat, another person still plays | the message, then the turn window of the next person |
| hot seat, the last person | the message, then the title |
| campaign mission won | the message, then the campaign map with the mission done, and the next mission starts there |
| campaign mission lost | the message, then the campaign map, and the mission starts again there |
| simultaneous turns, with and without a turn time | the message, then the title. The state of a game that is over with nobody seated lasts for one call, as after Continue, so the turn time finds no game |
| e-mail | the message, then the window that sends the turn to the next person. The last person sees the title |
| network, both kinds of turns | the message, then the title, as after Continue. The port has no code yet that leaves a network session (`MapEvents.TheMapPlayerTerminated`). It shows a message of its own when the player falls, before the first screen and also when no screen fails |

| other way out that fails | what the player sees |
|---|---|
| the campaign map after a mission | the title. The game wrote a won mission to the campaign save `<map>_Won` before the first screen, and a load of that save opens the campaign map with the win. A lost mission starts again from the campaign save that the player has |
| the campaign map at the start of a campaign | the message, then the title |
| the campaign map after a load of a campaign | the message, then the title. The save is unchanged |
| `Handled`, or another step of the end | the title in a game that is over or that did not take the player out. Every other step still runs |
| closing the map on the way to the title (Continue, Exit, Quit) | the message, then the title |

The title is the end of the chain. When its own pictures do not load, the game has no screen left to show.

**Port, what a failed show puts back.** The show of a defeat puts back the overlay, the panels, the song, the fire sample, the directory and the video scene. It also puts back what lies outside those values:

- The music fades in to the volume of the slider again. The show had faded it to 0.
- The screen returns to the size it had. A mode that was already applied is applied again with the old values (`VideoDialog.RestoreScene`).
- The event queue puts both overlay values back to the pair from before the log (`MapEvents.TheMapExecuteEventLog`), after it hides windows that opened during the log. When the show closed a window that was open before (section 168), the overlay goes to 0, as after any close of that window.

A fast battle that fails before its window opens ends its viewer, releases the reference it took and puts the overlay back to the value after the close of an earlier fast battle. The viewer drops the open mark when that open did not finish, so the next battle does not end an open that has no logbook.

**Port, the event queue.** `ClearExecuteEventLogBuffer` deletes the entry first, runs the callback, and releases the log in every case. This order also holds without a failure. Each failure goes to `openaow.log` and none leaves, so End Turn ends the turn at the first press.

A second `ShowGameOver` of a different log releases the first reference and does not call its callback. The same log a second time takes no extra reference. Section 168 still leaves the pyre out of the close-first rule. This step releases the reference only.

The other shows of the queue set the overlay and then show the window, or set the overlay last, after the window is visible. Hiding that window clears the overlay. The queue restore covers a throw before the window counts as visible. A reference those shows keep until the next open is not an input lock.

With `GateSwitches.EmulateOriginalBugs` each of these paths stays as the original left it. The original can reach the picture load, the video mode, the unguarded clear, the overwritten reference, a results screen that fails, a campaign map that fails, a fast battle that fails, an overlay a log leaves up, a second `Handled` and a title that stops at its first step that fails. No path in this section stays fixed while the switch is on.

| place | left after a throw | fixed or safe | why |
|---|---|---|---|
| `PyreScreen.ShowGameOver`, victory and defeat | overlay 249, the reference, fire, song, music volume 0, panels, video scene, screen size | fixed | the show puts them back, the end of Continue runs, and the exception goes on |
| `PyreScreen.FinishScreen` and the results | overlay 249, the title window without a panel, `Handled` not called, the reference | fixed | the end of Continue runs, way out included, and the exception goes on |
| `ResultsWindow.ContinueBtnClick` | the steps behind the one that failed | fixed | every step runs, and the title is the last way out |
| `WorldMap.ShowCampaignMap`, after a mission, at the start and after a load | overlay 249, the world panel or an empty title window, the game closed | fixed | the title opens. Each caller has left its own screen by then |
| `General.ReturnToTitle` | the steps behind the one that failed, the title hidden | fixed | every step runs |
| `FastBattleWindow.ShowCombatEvent` | overlay 49, the dialog reference, the viewer marked open | fixed | the viewer ends, the reference and the overlay return |
| `MapEvents.TheMapExecuteEventLog` | the overlay of the failed show | fixed | both overlay values return to the pair from before the log, or to 0 when the show closed a window that was open |
| `ClearExecuteEventLogBuffer` | the failing entry stays, later entries stay, no release, the turn does not end | fixed | every callback runs, every log is released, and each failure goes to the log file |
| a second `ShowGameOver` | the first reference stays | fixed | a different log is released and its callback is not called |
| `ArenaDialog.ShowArena` | the overlay, then the window is visible | safe | hide runs `ClearEvent`, which sets the overlay to 0. The queue restore covers a throw before the window is visible |
| `PopupWindows.ShowInformationBook` | the overlay is the last statement, after the book is visible | safe | closing the book sets the overlay to 0 |
| `CityScreen.ShowCity`, `ProductionScreen.ShowPlace` | the overlay is the statement before the window. Work that throws is earlier | safe | hide clears the overlay |
| `NewTurnDialog.ShowNewTurn` | no overlay in the show. A throw after `AddRef` keeps the reference until the next open | safe | there is no input lock. Hide runs `FinishDialog`, which releases the log |
| `SpellBook.ShowResearchEvent`, `ShowResearchedEvent` | `AddRef`, then the work, then `ShowBook` sets the overlay and shows the book | safe | a throw before the book leaves the overlay down, also when the show closed the book of an earlier log. The next open releases the reference |
| `CombatChoice.ShowCombatType` | overlay 49, then the work, then the window | safe | hide and the queue restore clear the overlay. A reference taken before the window stays until the next open |
| `RelationWindow.ShowRelations`, `ShowDiplomaticEvent` | overlay 49, then the work, then the window | safe | the queue restore covers a throw before the window. The reference stays until the next diplomatic open |
| message, joins, wizard tower, items, password, mail, tutorial, help, army and hero info, magic | the overlay is set in the show or in the book, and hide clears it | safe | the same hide and the queue restore |
| target selection, load progress, combat map events, disjunction | outside this item | safe | these are not a queue show at the end of a game, and the battle-end files stay as they are |

| layer | handling |
|---|---|
| product tests | `EventWindowBattle670Tests`: `AFailingScreenLeavesAsTheContinueButtonDoes` runs each kind of game of the first table with a first screen and with a results screen that fails, `AFailingScreenOfACampaignKeepsTheCampaignAndItsWins` the campaign, its start and its load, `AnEndThatFailsReturnsToTheTitle`, `ASecondReportOfTheDefeatDoesNothing`, `ATurnEndsWhenAWaitingCallbackFails`, `AFailingShowDropsTheOverlayOfTheWindowThatItClosed`, `AFailingDefeatScreenGivesTheScreenSizeBack`, and the clear, a second show and a fast battle. The defeat, the clear and the second show run with the switch on too. The network rows run without a second machine |
| oracle, scenarios, frames | emulated. A compared run has no failing picture load and no callback that fails during a clear |
| persistence | unaffected. The reference count is not stored |
