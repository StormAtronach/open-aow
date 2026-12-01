using System.Diagnostics;
using Aow.Engine.Nodes;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;

namespace Aow.Game.Tests;

/// <summary>
/// Headless tests for the issue #334 five-site troop disposal rule and the first moved kind (Army.Desert).
/// Covers the Opus finding 1 Dispel Magic / Summoned nesting reproduction, operation and temporary-list
/// pin deferral, explicit disposal through every Army.Desert caller, ObjectDisposedException guards on
/// post-dispose use, stale CombatPredictor cleanup, and registered hero survival.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FiveSiteTroopDisposalTests
{
    [Fact]
    public void UnitSpellDispelMagicOnSummonedDefersDisposalUntilEventDisposes()
    {
        // Reproduction of c334/review/review-opus.md finding 1:
        // Player 1 owns a summoned unit (AbilityId.Summoned sourced from Player 1) carrying a foreign
        // unit enchantment (AbilityId.Blessed sourced from Player 2). Player 1's hero casts the
        // registered DispelMagic spell through TokenExecutor. DispelMagic dispels Summoned, which
        // calls Killed and SetOwner(null) inside UnitSpellTokenEvent.Process. The target stays alive
        // for Process's target.Changed() call (RefCount == 1 held by _targetUnits) and disposes when
        // the spell event is released and clears _targetUnits.
        using DisposalWorld world = new();
        (Army casterArmy, Hero caster) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army targetArmy, Unit target) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player1);
        Assert.True(caster.ExpandAbility(AbilityId.SpellCasting));
        caster.SetCastingPoints(20);
        world.Map.Players[PlayerId.Player1].MagicControl.SetMana(100);
        _ = world.Map.Players[PlayerId.Player1].MagicControl.Spells.Add(SpellIdExtensions.ToOriginal(SpellId.DispelMagic));

        Assert.True(target.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment!;
        summonedEnchantment.SetSource(PlayerId.Player1);
        summonedEnchantment.DispelResistance = 0;

        Assert.True(target.ExpandAbility(AbilityId.Blessed));
        UnitEnchantment foreignEnchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment!;
        foreignEnchantment.SetSource(PlayerId.Player2);
        foreignEnchantment.DispelResistance = 0;

        Assert.Equal(1, target.RefCount);
        Assert.Same(targetArmy, target.Owner);
        Assert.Empty(InvariantChecks.Check(world.Invariants));

        // Seed 0 yields Random(100) < dispelChance (DispelMana >= 25 vs resistance 0 -> chance >= 90).
        world.Map.DefendersSeed = 1;
        DelphiRandom.RandSeed = 1;

        UnitSpellTokenEvent spellEvent = new(null) { Holder = EngineFixture.Engine };
        using UnitUserList targets = new(null) { Holder = EngineFixture.Engine };
        _ = targets.AddUnit(target);
        spellEvent.Initialize(SpellId.DispelMagic, source: caster, targets: targets, mana: 5);
        targets.Clear();
        Assert.Equal(1, target.RefCount);

        ExecuteResult result = world.Map.TokenManager!.TokenExecutor.ExecuteTokenEvent(spellEvent);

        Assert.Equal(ExecuteResult.Done, result);
        Assert.Null(target.Owner);
        Assert.True(target.UnitStatus.Contains(UnitStatuses.Killed));
        Assert.False(target.UnitStatus.Contains(UnitStatuses.Activated));
        Assert.Null(world.Map.UnitControl!.FindUnit(target.UnitId));

        // After Process finishes, _targetUnits still holds target (RefCount == 1) and target is not yet disposed.
        Assert.False(target.IsDisposed);
        Assert.Equal(1, target.RefCount);
        Assert.False(casterArmy.IsDisposed);

        // Releasing the event disposes _targetUnits (UnitUserList.Clear), which disposes target once.
        _ = spellEvent.Release();

        Assert.True(target.IsDisposed);
        AssertDisposedTroopThrowsOnUse(target, army: casterArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void RetiredTroopUnderNestedOperationAndTemporaryListDisposesOnceOnFinalRelease()
    {
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, unit))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            using UnitUserList eventTargets = new(null) { Holder = EngineFixture.Engine };
            _ = eventTargets.AddUnit(unit);
            int refCountBeforeRetire = unit.RefCount;

            using (unit.PinOperation())
            {
                using (unit.PinOperation())
                {
                    unit.Retire();
                    unit.Killed();
                    unit.SetOwner(null);
                    Assert.False(unit.IsDisposed);
                    Assert.True(unit.IsRetired);
                }

                // Outer frame still works on the retired troop cleanly (matching UnitSpellTokenEvent.Process line 111).
                Assert.False(unit.IsDisposed);
                unit.Changed();
            }

            // Event target list still pins the troop until the event disposes and clears the list.
            Assert.False(unit.IsDisposed);
            Assert.Equal(refCountBeforeRetire, unit.RefCount);
            Assert.Equal(0, destroyedNotifications);

            eventTargets.Clear();

            Assert.True(unit.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
            Assert.Equal(refCountBeforeRetire, unit.RefCount);
            AssertDisposedTroopThrowsOnUse(unit, army: army);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }
    }

    [Fact]
    public void ArmyDesertDisposesSummonedUnitAndKeepsIndependentDesertersAlive()
    {
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit regular = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));
        Assert.Equal(1, summoned.RefCount);
        Assert.Equal(1, regular.RefCount);

        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, summoned))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            // Both units desert: summoned is killed and explicitly disposed, and regular becomes independent.
            army.Desert(selection: 0b11);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(summoned.IsDisposed);
        Assert.True(summoned.IsRetired);
        Assert.Equal(1, summoned.RefCount);
        Assert.Equal(1, destroyedNotifications);
        Assert.Null(summoned.Owner);
        Assert.Null(world.Map.UnitControl!.FindUnit(summoned.UnitId));

        Assert.False(regular.IsDisposed);
        Assert.False(regular.IsRetired);
        Assert.Equal(PlayerId.Independent, regular.Player);
        Assert.NotNull(regular.Owner);

        // Second Dispose is a no-op, and every operational entry point throws ObjectDisposedException.
        summoned.Dispose();
        Assert.Equal(1, destroyedNotifications);
        AssertDisposedTroopThrowsOnUse(summoned, army: regular.ArmyOwner!);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyMessageProcUpdateDesertionDisposesSummonedUnitAndRejectsPostDisposeUse()
    {
        // Exercises the sole production caller chain of Army.Desert:
        // Army.MessageProc (537001986) -> Army.NewTurn -> Army.UpdateDesertion -> Army.Desert.
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));
        summoned.MoraleValue = 0;
        Assert.Equal(1, summoned.RefCount);

        // With only a morale-0 unit, GetPartyStatus returns Unruly (chance 50). Pick a seed where Random(100) < 50.
        int chosenSeed = 0;
        for (int seed = 1; seed < 1_000; seed++)
        {
            DelphiRandom.RandSeed = seed;
            if (DelphiRandom.Random(100) < 50)
            {
                chosenSeed = seed;
                break;
            }
        }

        Assert.NotEqual(0, chosenSeed);
        world.Map.DefendersSeed = chosenSeed;
        DelphiRandom.RandSeed = chosenSeed;

        EngineMessage.InitializeMessage(out EngineMessage turnMessage, messageId: 537_001_986, sender: world.Map);
        turnMessage.Payload = PlayerIdExtensions.ToOriginal(PlayerId.Player1);
        army.MessageProc(ref turnMessage, sender: world.Map);

        Assert.True(summoned.IsDisposed);
        Assert.True(summoned.IsRetired);
        Assert.Equal(1, summoned.RefCount);
        Assert.Null(summoned.Owner);
        Assert.Null(world.Map.UnitControl!.FindUnit(summoned.UnitId));

        // Create a live army to test SetOwner(liveArmy) as well as SetOwner(null) on the disposed unit.
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(summoned, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertDisposesSummonedUnitWhileStaleCombatPredictorDropsItCleanly()
    {
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));

        // Two predictors hold stale slots pointing to the summoned unit: one as side 0 and one as opponent.
        CombatPredictor friendlyPredictor = new(army);
        friendlyPredictor.AddUnit(summoned);
        friendlyPredictor.AddUnit(keeper);
        CombatPredictor opponentPredictor = new(army);
        opponentPredictor.AddOpponent(summoned, behindWall: 0);

        // Desert only summoned (bit 0). Stale predictor slots do not keep summoned alive.
        army.Desert(selection: 0b01);

        Assert.True(summoned.IsDisposed);
        Assert.True(summoned.IsRetired);
        Assert.False(keeper.IsDisposed);

        // Deleting from predictors and disposing them handles the disposed troop without touching it.
        friendlyPredictor.DeleteUnit(summoned);
        opponentPredictor.DeleteOpponents();
        friendlyPredictor.Dispose();
        opponentPredictor.Dispose();

        Assert.False(keeper.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertKeepsRegisteredSummonedHeroAliveForResurrect()
    {
        // Watch list item 2: detaching a registered hero is not death, even if it has AbilityId.Summoned.
        using DisposalWorld world = new();
        (Army army, Hero hero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(hero.ExpandAbility(AbilityId.Summoned));

        int heroBit = 1 << army.Units.IndexOf(hero);
        army.Desert(selection: heroBit);

        Assert.False(hero.IsDisposed);
        Assert.False(hero.IsRetired);
        Assert.True(hero.Registered);
        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        Assert.Null(hero.Owner);
        Assert.False(keeper.IsDisposed);
        Assert.NotEqual(-1, world.Map.HeroControl!.IndexOf(hero));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertDefersDisposalWhileTemporaryUnitUserListHoldsSummonedUnit()
    {
        // Watch list item 1 across Army.Desert: a temporary UnitUserList holding the troop keeps it
        // alive across Desert, and disposes it once when the list clears.
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));

        using UnitUserList temporaryList = new(null) { Holder = EngineFixture.Engine };
        _ = temporaryList.AddUnit(summoned);

        army.Desert(selection: 0b01);

        Assert.True(summoned.IsRetired);
        Assert.False(summoned.IsDisposed);
        Assert.Null(summoned.Owner);

        temporaryList.Clear();

        Assert.True(summoned.IsDisposed);
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(summoned, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void DispelMagicCombatActionOnSummonedKeepsCombatUnitTroopAliveUntilBattleFinalize()
    {
        // Fold ruling 1 (battle rule): DispelMagicCombatAction dispels Summoned on a battle target,
        // then reads targetUnit.Troop and deals lethal damage at lines 48 and 50. CombatUnit's
        // battle participation pin keeps the troop alive through action execution and until battle
        // finalize drops it via SetUnit(null), both today (counted) and once package 2 retires it.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));

        UnitEnchantment summonedEnchantment = summonedDefender.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned)!.Enchantment!;
        summonedEnchantment.SetSource(PlayerId.Player2);
        int enchantmentId = summonedEnchantment.EnchantmentId;

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            X: 2,
            Y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit? sourceUnit = null;
        CombatUnit? targetUnit = null;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit candidate)
            {
                if (ReferenceEquals(candidate.Troop, attacker))
                {
                    sourceUnit = candidate;
                }
                else if (ReferenceEquals(candidate.Troop, summonedDefender))
                {
                    targetUnit = candidate;
                }
            }
        }

        Assert.NotNull(sourceUnit);
        Assert.NotNull(targetUnit);

        DispelMagicCombatAction action = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
        };
        _ = action.EnchantmentIds.Add(enchantmentId);

        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, summonedDefender))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            action.Execute(battle);

            // Dispel stripped Summoned, killed and detached the troop, then line 48 read Troop and
            // line 50 dealt lethal combat damage, while CombatUnit kept the troop undisposed.
            Assert.False(summonedDefender.IsDisposed);
            Assert.Null(summonedDefender.Owner);
            Assert.False(summonedDefender.GetAbilityEnabled(AbilityId.Summoned));
            Assert.True(targetUnit.Status.Contains(CombatObjectStatuses.Destroyed));
            Assert.Equal(0, destroyedNotifications);

            // Pinning package 2: even when retired mid-battle, CombatUnit keeps it alive until finalize.
            summonedDefender.Retire();
            Assert.True(summonedDefender.IsRetired);
            Assert.False(summonedDefender.IsDisposed);
            Assert.False(targetUnit.Troop!.GetAbilityEnabled(AbilityId.Summoned));
            Assert.Equal(0, destroyedNotifications);

            battle.UpdateStatus();
            battle.Finalize();

            Assert.True(summonedDefender.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = action.Release();
        }

        battle.Dispose();
        Assert.False(attacker.IsDisposed);
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(summonedDefender, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertWhileHeldByMoveSelectorKeepsNextUseSafe()
    {
        // Fold ruling 2 and R4: a summoned troop held by cached non-owning AIMoveTargetSelector
        // disposes at Desert, and the selector's next read and release reports the broken timing
        // gate in Debug builds while dropping the disposed troop cleanly without throwing.
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));

        using AIMoveTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
        selector.SetupTransport(summoned, resetSettings: true);
        selector.MovePointsMin = 10;
        selector.SourceLocation = new MapCoordinate(2, 2, 0);
        AITargetInfo targetInfo = selector.TargetInfo;
        targetInfo.Player = PlayerId.Player1;
        selector.TargetInfo = targetInfo;
        selector.SetTargetFoundHandler(static (_, ref _) => { });

        army.Desert(selection: 0b01);

        Assert.True(summoned.IsDisposed);
        Assert.False(keeper.IsDisposed);

        // Next use of AIMoveTargetSelector sees IsDisposed, reports the broken timing gate in
        // Debug builds, and clears the stale holder cleanly without throwing.
        List<string> assertFailures = [];
        using (WithRecordingListener(assertFailures))
        {
            Assert.False(selector.Search(null!));
            Assert.False(selector.ProcessBufferedTransportTargets());
            selector.SetTransporter(null);
            selector.Reset();
        }

#if DEBUG
        Assert.NotEmpty(assertFailures);
#endif

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertWhileHeldByOverviewSpriteDefersDisposalUntilSpriteReleases()
    {
        // Fold 3 (Opus nit 4): OverviewUnitHexSprite takes a recorded holder pin, so a deserting
        // garrison troop stays alive while held by the preview sprite (including a same-troop SetU
        // refresh) and disposes once with no pin left when the sprite replaces it or disposes.
        using DisposalWorld world = new();
        (Army army, Unit firstSummoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit secondSummoned = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(firstSummoned.ExpandAbility(AbilityId.Summoned));
        Assert.True(secondSummoned.ExpandAbility(AbilityId.Summoned));

        int firstDestroyed = 0;
        int secondDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, firstSummoned))
            {
                firstDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, secondSummoned))
            {
                secondDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            using OverviewUnitHexSprite replaceSprite = new(null) { Holder = EngineFixture.Engine };
            replaceSprite.SetU(firstSummoned);

            OverviewUnitHexSprite disposeSprite = new(null) { Holder = EngineFixture.Engine };
            disposeSprite.SetU(secondSummoned);

            army.Desert(selection: 0b011);

            Assert.True(firstSummoned.IsRetired);
            Assert.False(firstSummoned.IsDisposed);
            Assert.Equal(0, firstDestroyed);

            Assert.True(secondSummoned.IsRetired);
            Assert.False(secondSummoned.IsDisposed);
            Assert.Equal(0, secondDestroyed);
            Assert.False(keeper.IsDisposed);

            // Re-setting the same retired troop keeps the pin and does not dispose it early.
            replaceSprite.SetU(firstSummoned);
            Assert.False(firstSummoned.IsDisposed);
            Assert.Equal(0, firstDestroyed);

            // Replacing with a live troop releases the pin and disposes firstSummoned once.
            replaceSprite.SetU(keeper);
            Assert.True(firstSummoned.IsDisposed);
            Assert.Equal(1, firstDestroyed);
            Assert.False(keeper.IsDisposed);

            // Releasing the live troop keeps keeper alive and clears the recorded pin cleanly.
            replaceSprite.SetU(null);
            Assert.False(keeper.IsDisposed);

            // Disposing the sprite releases the pin and disposes secondSummoned once.
            disposeSprite.Dispose();
            Assert.True(secondSummoned.IsDisposed);
            Assert.Equal(1, secondDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        // Scope temporary in OverviewUnitHexSprite records no pin and releases without underflow.
        using Unit scopeTemp = new(null) { Holder = EngineFixture.Engine };
        scopeTemp.SetUnitResource(keeper.UnitResource);
        scopeTemp.MarkScopeTemporary();
        using (OverviewUnitHexSprite tempSprite = new(null) { Holder = EngineFixture.Engine })
        {
            tempSprite.SetU(scopeTemp);
            tempSprite.SetU(null);
        }

        Assert.False(scopeTemp.IsDisposed);

        (Army probeArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(firstSummoned, army: probeArmy);
        AssertDisposedTroopThrowsOnUse(secondSummoned, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDesertWhileHeldByCombatUnitDefersDisposalUntilCombatUnitReleases()
    {
        // Fold ruling 2: CombatUnit pins battle participation, so a summoned troop held by a
        // CombatUnit stays undisposed across Army.Desert and disposes once on SetUnit(null).
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));

        using CombatUnit combatUnit = new(null) { Holder = EngineFixture.Engine };
        combatUnit.SetUnit(summoned);

        army.Desert(selection: 0b01);

        Assert.True(summoned.IsRetired);
        Assert.False(summoned.IsDisposed);
        Assert.Same(summoned, combatUnit.Troop);
        Assert.True(combatUnit.Troop!.GetAbilityEnabled(AbilityId.Summoned));

        combatUnit.SetUnit(null);

        Assert.True(summoned.IsDisposed);
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(summoned, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ThrowingUnitUserListAddLeaksNoPinAndBarredSlotOpsThrow()
    {
        // Fold ruling 3: a throwing add rolls back slot, reference, and pin so later Retire disposes
        // immediately, and inherited raw slot mutators throw on both UnitUserList and ObservableNode.
        using DisposalWorld world = new();
        (_, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        int refCountBefore = unit.RefCount;

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        list.CollectionChanged += (_, _) => throw new InvalidOperationException("Simulated listener failure.");

        _ = Assert.Throws<InvalidOperationException>(() => list.AddUnit(unit));
        Assert.Equal(0, list.Count);
        Assert.Equal(refCountBefore, unit.RefCount);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => list.SetUnit(-1, troop: unit));
        _ = Assert.Throws<InvalidOperationException>(() => list.SetUnit(0, troop: unit));
        Assert.Null(list.GetChild(0));
        Assert.Equal(refCountBefore, unit.RefCount);

        // Barred inherited slot operations throw through both UnitUserList and ObservableNode.
        ObservableNode baseView = list;
        _ = Assert.Throws<NotSupportedException>(() => list.SetChild(0, child: unit));
        _ = Assert.Throws<NotSupportedException>(() => baseView.SetChild(0, child: unit));
        _ = Assert.Throws<NotSupportedException>(() => list.DropChild(unit));
        _ = Assert.Throws<NotSupportedException>(() => baseView.DropChild(unit));
        _ = Assert.Throws<NotSupportedException>(list.ClearChildren);
        _ = Assert.Throws<NotSupportedException>(baseView.ClearChildren);

        // No pin leaked: retiring disposes the unit immediately.
        unit.Retire();
        Assert.True(unit.IsDisposed);
    }

    [Fact]
    public void OperationPinDoubleDisposeAndCopiedReferenceDecrementOnce()
    {
        // Fold ruling 3: releasing the same OperationPin handle twice (or through a copied reference)
        // decrements the troop pin count once and never brings disposal forward into an outer frame.
        using DisposalWorld world = new();
        (_, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);

        Troop.OperationPin outerPin = unit.PinOperation();
        Troop.OperationPin innerPin = unit.PinOperation();
        Troop.OperationPin copiedInnerPin = innerPin;
        Assert.False(outerPin.IsDisposed);
        Assert.False(innerPin.IsDisposed);

        unit.Retire();
        Assert.True(unit.IsRetired);
        Assert.False(unit.IsDisposed);

        innerPin.Dispose();
        Assert.True(innerPin.IsDisposed);
        Assert.True(copiedInnerPin.IsDisposed);
        innerPin.Dispose();
        copiedInnerPin.Dispose();

        // Outer pin still protects the troop.
        Assert.False(outerPin.IsDisposed);
        Assert.False(unit.IsDisposed);

        outerPin.Dispose();
        Assert.True(outerPin.IsDisposed);
        Assert.True(unit.IsDisposed);

        // Extra release on already-released outer pin stays a no-op.
        outerPin.Dispose();
    }

    [Fact]
    public void RetireRefusesRegisteredHeroAndTemporariesInEveryBuild()
    {
        // Fold ruling 4: Retire refuses registered heroes and scope, production, or predictor
        // temporaries with InvalidOperationException in every build (not Debug.Assert only).
        using DisposalWorld world = new();
        (_, Hero registeredHero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(registeredHero.Registered);

        _ = Assert.Throws<InvalidOperationException>(registeredHero.Retire);
        Assert.False(registeredHero.IsRetired);
        Assert.False(registeredHero.IsDisposed);

        using Unit scopeUnit = new(null) { Holder = EngineFixture.Engine };
        scopeUnit.MarkScopeTemporary();
        _ = Assert.Throws<InvalidOperationException>(scopeUnit.Retire);
        Assert.False(scopeUnit.IsRetired);

        using Unit productionUnit = new(null) { Holder = EngineFixture.Engine };
        productionUnit.MarkProductionPrototype();
        _ = Assert.Throws<InvalidOperationException>(productionUnit.Retire);
        Assert.False(productionUnit.IsRetired);

        using Unit predictorUnit = new(null) { Holder = EngineFixture.Engine };
        predictorUnit.MarkPredictorOwned();
        _ = Assert.Throws<InvalidOperationException>(predictorUnit.Retire);
        Assert.False(predictorUnit.IsRetired);
    }

    [Fact]
    public void OuterFrameCannotReEnterOrResurrectRetiredTroop()
    {
        // Fold ruling 4: while an outer pin defers disposal of a retired troop, SetOwner(nonNull),
        // Place, Activate, Resurrect, and Animate all refuse re-entry with InvalidOperationException.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (Army targetArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);

        using (unit.PinOperation())
        {
            unit.Retire();
            unit.Killed();
            unit.SetOwner(null);

            Assert.True(unit.IsRetired);
            Assert.False(unit.IsDisposed);

            _ = Assert.Throws<InvalidOperationException>(() => unit.SetOwner(targetArmy));
            _ = Assert.Throws<InvalidOperationException>(() => unit.Place(3, 3, L: 0, player: PlayerId.Player1, mode: UnitPlaceModes.None));
            _ = Assert.Throws<InvalidOperationException>(unit.Activate);
            _ = Assert.Throws<InvalidOperationException>(unit.Resurrect);
            _ = Assert.Throws<InvalidOperationException>(unit.Animate);
            Assert.Null(unit.Owner);
        }

        Assert.True(unit.IsDisposed);

        // Unregistered hero behaves the same way under Hero.SetOwner, Hero.Activate, and Hero.Resurrect.
        Hero unregisteredHero = new(null) { Holder = EngineFixture.Engine };
        using (unregisteredHero.PinOperation())
        {
            unregisteredHero.Retire();
            Assert.False(unregisteredHero.IsDisposed);
            _ = Assert.Throws<InvalidOperationException>(() => unregisteredHero.SetOwner(targetArmy));
            _ = Assert.Throws<InvalidOperationException>(unregisteredHero.Activate);
            _ = Assert.Throws<InvalidOperationException>(unregisteredHero.Resurrect);
            _ = Assert.Throws<InvalidOperationException>(unregisteredHero.Animate);
        }

        Assert.True(unregisteredHero.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void UnitUserListClearContinuesPastDirectlyDisposedTroop()
    {
        // Fold nit 6: if a troop inside UnitUserList was disposed directly, Clear drops its slot
        // per item and still releases all remaining live troops and clears the list.
        using DisposalWorld world = new();
        (_, Unit first) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit second) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        int secondRefBefore = second.RefCount;

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(first));
        Assert.True(list.AddUnit(second));
        Assert.Equal(secondRefBefore + 1, second.RefCount);

        // Dispose first directly outside the list.
        first.Dispose();
        Assert.True(first.IsDisposed);

        list.Clear();

        Assert.Equal(0, list.Count);
        Assert.False(second.IsDisposed);
        Assert.Equal(secondRefBefore, second.RefCount);

        // Second's holder pin was released too, so retiring second disposes it immediately.
        second.Retire();
        Assert.True(second.IsDisposed);
    }

    // Fold 2 R1: retiring a troop inside a real FastBattle without combat damage (so the
    // CombatUnit is not Destroyed) keeps Battle.Finalize, SetParty, and UpdateParty safe.
    // Surviving units return to the strategic map, the retired troop disposes once, and no pin leaks.
    [Fact]
    public void NonLethalMidBattleRetirementDisposesRetiredTroopAndReturnsSurvivorsInFastBattle()
        => RunNonLethalMidBattleRetirementTest(useTacticalBattle: false);

    // Fold 2 R1: same non-lethal mid-battle retirement check through TacticalBattle.Finalize.
    [Fact]
    public void NonLethalMidBattleRetirementDisposesRetiredTroopAndReturnsSurvivorsInTacticalBattle()
        => RunNonLethalMidBattleRetirementTest(useTacticalBattle: true);

    private static void RunNonLethalMidBattleRetirementTest(bool useTacticalBattle)
    {
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        (_, Unit attackerSurvivor) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit defenderSurvivor) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit defenderRetired = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        using Battle battle = useTacticalBattle
            ? new TacticalBattle(null!) { Holder = EngineFixture.Engine }
            : new FastBattle(null!) { Holder = EngineFixture.Engine };

        Assert.True(battle.Setup(
            attackerPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            X: 2,
            Y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Activate();

        CombatUnit? retiredCombatUnit = null;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit candidate && ReferenceEquals(candidate.Troop, defenderRetired))
            {
                retiredCombatUnit = candidate;
                break;
            }
        }

        Assert.NotNull(retiredCombatUnit);

        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, defenderRetired))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            // Retire without combat damage so the CombatUnit keeps a non-Destroyed status.
            defenderRetired.Retire();
            defenderRetired.Killed();
            defenderRetired.SetOwner(null);

            Assert.True(defenderRetired.IsRetired);
            Assert.False(defenderRetired.IsDisposed);
            Assert.False(retiredCombatUnit.Status.Contains(CombatObjectStatuses.Destroyed));
            Assert.False(retiredCombatUnit.GetEnabled());
            Assert.Equal(0, destroyedNotifications);

            // Party updates and reassignment skip non-null SetOwner for a retired troop.
            retiredCombatUnit.UpdateParty();
            Assert.Null(defenderRetired.Owner);
            retiredCombatUnit.SetParty(battle.CombatData.Parties.GetParty(0));
            Assert.Null(defenderRetired.Owner);

            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();

            Assert.True(defenderRetired.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
            Assert.Equal(0, battle.CombatData.GetCount());
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        battle.Dispose();

        // Surviving troops returned to the strategic map and are alive.
        Assert.False(attackerSurvivor.IsDisposed);
        _ = Assert.IsType<Army>(attackerSurvivor.Owner);
        Assert.False(defenderSurvivor.IsDisposed);
        _ = Assert.IsType<Army>(defenderSurvivor.Owner);
        Assert.NotSame(defenderRetired, defenderSurvivor);

        (Army probeArmy, _) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(defenderRetired, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatUnitRecordsBattlePinPerHolderAndTroopSetterIsPrivate()
    {
        // Fold 2 R2: CombatUnit.Troop has a private setter and records per-holder pin ownership so
        // an unpinned temporary troop never underflows or releases another holder's pin.
        System.Reflection.PropertyInfo? troopProperty = typeof(CombatUnit).GetProperty(nameof(CombatUnit.Troop));
        Assert.NotNull(troopProperty);
        Assert.NotNull(troopProperty.SetMethod);
        Assert.True(troopProperty.SetMethod.IsPrivate);

        using DisposalWorld world = new();
        (_, Unit counted) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        using Unit scopeTemp = new(null) { Holder = EngineFixture.Engine };
        scopeTemp.MarkScopeTemporary();

        using CombatUnit combatUnit = new(null) { Holder = EngineFixture.Engine };
        combatUnit.SetUnit(scopeTemp);
        Assert.Same(scopeTemp, combatUnit.Troop);
        combatUnit.SetUnit(null);
        Assert.Null(combatUnit.Troop);
        Assert.False(scopeTemp.IsDisposed);

        combatUnit.SetUnit(counted);
        counted.Retire();
        Assert.False(counted.IsDisposed);
        combatUnit.SetUnit(null);
        Assert.True(counted.IsDisposed);
        combatUnit.SetUnit(null);
    }

    [Fact]
    public void CombatPredictorListRequiredAndUselessUnitsSkipDisposedTroopsAndAssertGateBreak()
    {
        // Fold 2 R3 and R4: ListRequiredUnits and ListUselessUnits skip a disposed cached troop
        // instead of passing it to AddUnit, and report the broken timing gate in Debug builds.
        using DisposalWorld world = new();
        (Army attackerArmy, Unit summoned) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        _ = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (_, Unit defender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));

        using CombatPredictor predictor = new(attackerArmy);
        predictor.AddUnit(summoned);
        predictor.AddUnit(keeper);
        predictor.AddOpponent(defender, behindWall: 0);

        attackerArmy.Desert(selection: 0b01);
        Assert.True(summoned.IsDisposed);
        Assert.False(keeper.IsDisposed);

        using UnitUserList required = new(null) { Holder = EngineFixture.Engine };
        using UnitUserList optional = new(null) { Holder = EngineFixture.Engine };
        using UnitUserList useless = new(null) { Holder = EngineFixture.Engine };
        using UnitList uselessList = new(null) { Holder = EngineFixture.Engine };

        List<string> assertFailures = [];
        using (WithRecordingListener(assertFailures))
        {
            _ = predictor.CanPassWall();
            _ = predictor.Execute();
            _ = predictor.GetEfficiency();
            predictor.ListRequiredUnits(required, optional, useless, superiority: 100);
            predictor.ListUselessUnits(uselessList);
        }

#if DEBUG
        Assert.NotEmpty(assertFailures);
#endif

        Assert.Equal(-1, required.IndexOf(summoned));
        Assert.Equal(-1, optional.IndexOf(summoned));
        Assert.Equal(-1, useless.IndexOf(summoned));
        Assert.Equal(-1, uselessList.IndexOf(summoned));

        Assert.True(
            required.IndexOf(keeper) != -1
            || optional.IndexOf(keeper) != -1
            || useless.IndexOf(keeper) != -1);

        required.Clear();
        optional.Clear();
        useless.Clear();
        if (uselessList.IndexOf(keeper) != -1)
        {
            _ = attackerArmy.AddUnit(keeper);
        }

        uselessList.Clear();
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void UnitUserListSetUnitWithSameTroopReturnsEarlyWithoutDisposingRetiredTroop()
    {
        // Fold 2 R6: writing the same troop into a UnitUserList slot that already holds it returns
        // early without dropping its holder pin, disposing a retired troop, or firing a spurious change.
        using DisposalWorld world = new();
        (_, Unit counted) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit retiring) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(counted));
        Assert.True(list.AddUnit(retiring));

        int countedRefBefore = counted.RefCount;
        int changeCount = 0;
        list.CollectionChanged += (_, _) => changeCount += 1;

        list.SetUnit(0, troop: counted);
        Assert.Equal(countedRefBefore, counted.RefCount);
        Assert.Equal(0, changeCount);

        retiring.Retire();
        Assert.True(retiring.IsRetired);
        Assert.False(retiring.IsDisposed);

        list.SetUnit(1, troop: retiring);
        Assert.False(retiring.IsDisposed);
        Assert.Same(retiring, list[1]);
        Assert.Equal(0, changeCount);

        list.Clear();
        Assert.True(retiring.IsDisposed);
        Assert.False(counted.IsDisposed);
    }

    private static IDisposable WithRecordingListener(List<string> failures)
    {
        TraceListener[] saved = new TraceListener[Trace.Listeners.Count];
        Trace.Listeners.CopyTo(saved, index: 0);
        RecordingTraceListener.Install(record: failures.Add);
        return new ListenerRestoreScope(saved);
    }

    private sealed class ListenerRestoreScope(TraceListener[] saved) : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            IsDisposed = true;
            Trace.Listeners.Clear();
            Trace.Listeners.AddRange(saved);
        }
    }

    private static void AssertDisposedTroopThrowsOnUse(Troop disposed, Army army)
    {
        Assert.True(disposed.IsDisposed);
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.SetOwner(null));
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.SetOwner(army));
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.SetPlayer(PlayerId.Player1));
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.RemoveAbility(AbilityId.Summoned));
        _ = Assert.Throws<ObjectDisposedException>(disposed.RemoveEnchantments);
        _ = Assert.Throws<ObjectDisposedException>(disposed.RemoveHandicaps);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Killed);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Resurrect);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Animate);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Changed);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Activate);
        _ = Assert.Throws<ObjectDisposedException>(disposed.Deactivate);
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.AddRef());
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.Release());
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.GetStrength(DamageType.Physical));
        _ = Assert.Throws<ObjectDisposedException>(() => disposed.Place(1, 1, L: 0, player: PlayerId.Player1, mode: UnitPlaceModes.None));
        _ = Assert.Throws<ObjectDisposedException>(() =>
        {
            EngineMessage message = default;
            disposed.MessageProc(ref message, sender: null);
        });
        _ = Assert.Throws<ObjectDisposedException>(() =>
        {
            using Troop.OperationPin pin = disposed.PinOperation();
        });
        _ = Assert.Throws<ObjectDisposedException>(disposed.Retire);
    }

    private sealed class DisposalWorld : IDisposable
    {
        private readonly IDisposable _packScope;
        private readonly IDisposable _mapScope;
        private readonly SoundSystem? _previousSound;
        private readonly ISettingsStore? _previousSettings;
        private readonly GameSettings _previousRegistry;
        private readonly GamePack _pack;
        private readonly UnitResource _unitResource;
        private readonly HeroResource _heroResource = new(null) { Holder = EngineFixture.Engine };
        private readonly int _heroResourceIndex;
        private int _nextUnitId = 1;

        internal bool IsDisposed { get; private set; }

        internal StrategicMap Map
        {
            get
            {
                ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
                return field;
            }
            private init;
        }

        internal InvariantWorld Invariants
        {
            get
            {
                ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
                return InvariantWorld.Of(Map);
            }
        }

        internal DisposalWorld()
        {
            _previousSound = AudioHost.SoundSystem;
            AudioHost.SoundSystem = null;
            _previousSettings = RtlHost.Settings;
            _previousRegistry = EngineFixture.Engine.Registry;
            RtlHost.Settings = new MemorySettingsStore();
            EngineFixture.Engine.Registry = new GameSettings();
            EngineFixture.Engine.Registry.SetAutoSave(false);

            _pack = new GamePack(null, holder: EngineFixture.Engine);
            _packScope = EngineFixture.UsePack(_pack);
            while (_pack.RaceResources.Count < 2)
            {
                _ = new RaceResource(_pack.RaceResources);
            }

            UnitGraphicsResource unitGraphics = new(null) { Holder = EngineFixture.Engine, Name = "TestUnit" };
            _ = _pack.UnitGraphicsResources!.AddChild(unitGraphics);
            _heroResourceIndex = _pack.HeroResources.AddChild(_heroResource);
            _pack.AbilityControl.RegisterAbility(PassiveAbilities.CreateMovementAbility(AbilityId.Walking, name: "Walking", moveTypes: MoveTypes.Walking, engine: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new LeadershipAbility(null, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new TransportAbility(null!, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new VisionAbility(null!, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.TrueVision, name: "TrueVision", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new SpellCastingAbility(null!, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new SummonedAbility(null, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(new BlessedEnchantment(null!, holder: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Resurrected, name: "Resurrected", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
            _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Animated, name: "Animated", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
            _pack.SpellControl.RegisterSpell(new DispelMagic(null, holder: EngineFixture.Engine));
            _unitResource = new UnitResource(null) { Holder = EngineFixture.Engine, Attack = 4, Level = 1, Race = -1 };
            _ = _unitResource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
            _unitResource.SetOwner(_pack.UnitResources);

            Map = new StrategicMap(null, holder: EngineFixture.Engine)
            {
                Day = 3,
                ConnectionType = PlayerConnectionType.Local,
            };
            _mapScope = EngineFixture.UseMap(Map);
            while (Map.Races.Count < 2)
            {
                _ = new Race(Map.Races);
            }

            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
            MapLevel level = new(container);
            level.CreateMapFieldList(5, 5);
            container.Width = 5;
            container.Height = 5;
            container.LevelCount = 1;
            Map.MapContainer = container;
            EngineMessage.InitializeMessage(out EngineMessage containerMessage, messageId: 0x2000_0008, sender: Map);
            containerMessage.Payload = EngineFixture.Engine;
            level.MessageProc(ref containerMessage, sender: Map);
            for (int x = 0; x < 5; x++)
            {
                for (int y = 0; y < 5; y++)
                {
                    bool isBorder = x is 0 or 4 || y is 0 or 4;
                    container.GetField(x, y, level: 0).SetTerrain(isBorder ? TerrainType.Border : TerrainType.Grass);
                }
            }

            while (Map.Players.Count < 3)
            {
                Player added = new(null) { Holder = EngineFixture.Engine };
                added.SetOwner(Map.Players);
            }

            for (int slot = 0; slot < Map.Players.Count; slot++)
            {
                Player player = Map.Players[slot];
                player.PlayerIndex = PlayerId.FromInt32(slot);
                player.SetGems(1_000);
                player.Status = slot <= 2 ? PlayerStatus.Playing : PlayerStatus.Terminated;
                player.PlayerType = slot switch
                {
                    0 => PlayerType.Independent,
                    1 or 2 => PlayerType.Human,
                    _ => PlayerType.Cpu3,
                };
                if (slot is 1 or 2)
                {
                    player.PlayerRace = (sbyte)(slot - 1);
                }

                if (slot >= 1)
                {
                    player.DiplomaticRelations.ValidateHistory();
                }
            }

            Map.TurnOrder.Clear();
            _ = Map.TurnOrder.Add(0);
            _ = Map.TurnOrder.Add(1);
            _ = Map.TurnOrder.Add(2);
            PlayerCommunicationControl localComm = new(EngineFixture.Engine);
            _ = localComm.Setup(Map.Players.Count);
            _ = Map.PlayerCommunicator!.ActivatePlayerCommunicationControl(localComm);
            localComm.Release();
            Map.TokenManager!.Initialize(Map.PlayerCommunicator);
            Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
            Map.Players.Update();
            Map.CurrentPlayer = PlayerId.Player1;
            Map.SeatedPlayer = PlayerId.Player1;
            Map.TokenManager.TokenExecutor.ActivateTacticalBattle(1);
        }

        internal MapField Field(int x, int y)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            return Map.MapContainer!.GetField(x, y, level: 0);
        }

        internal (Army Army, Unit Unit) PlaceUnitArmy(int x, int y, PlayerId player)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            Army army = CreateArmy(x, y, player: player);
            Unit unit = AddUnitToArmy(army, player: player);
            return (army, unit);
        }

        internal Unit AddUnitToArmy(Army army, PlayerId player)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            Unit unit = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = player,
                UnitId = _nextUnitId++,
            };
            unit.SetUnitResource(_unitResource);
            _ = unit.ExpandAbility(AbilityId.Walking);
            unit.SetHitPoints(5);
            unit.SetMovePoints(16);
            JoinInPlay(army, troop: unit);
            return unit;
        }

        internal (Army Army, Hero Hero) PlaceHeroArmy(int x, int y, PlayerId player)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            Army army = CreateArmy(x, y, player: player);
            Hero hero = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = player,
                UnitId = _nextUnitId++,
                HeroName = "TestHero",
            };
            hero.SetHeroResourceIndex(_heroResourceIndex);
            hero.SetHitPoints(10);
            hero.SetMovePoints(40);
            JoinInPlay(army, troop: hero);
            _ = Map.HeroControl!.RegisterHero(hero);
            _ = Map.Players[player].Heroes.AddChild(hero);
            return (army, hero);
        }

        private Army CreateArmy(int x, int y, PlayerId player)
        {
            MapField field = Field(x, y);
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.SetOwner(field);
            sprite.Connect();
            Army army = sprite.Army!;
            army.Player = player;
            army.Location = field.Location;
            army.Status |= ArmyStatuses.Activated;
            army.SetUpdateHandler(sprite.ArmyUpdated);
            _ = Map.Players[player].Armies.AddChild(army);
            field.UpdateMapField();
            return army;
        }

        private void JoinInPlay(Army army, Troop troop)
        {
            ArmyStatuses previous = army.Status;
            army.Status = previous & ~ArmyStatuses.Activated;
            _ = army.AddChild(troop);
            troop.SetOwnerWithoutNotify(army);
            army.Status = previous;
            // Release creator's hold so only the live army holds the troop (RefCount == 1 for a Unit).
            _ = troop.Release();
            troop.UnitStatus |= UnitStatuses.Registered | UnitStatuses.Activated;
            Map.UnitControl!.UnitTable.Add(troop.UnitId, value: troop);
            Map.UnitControl.Units.Add(troop);
        }

        public void Dispose()
        {
            if (IsDisposed)
            {
                return;
            }

            try
            {
                Map.Dispose();
                _pack.Dispose();
            }
            finally
            {
                IsDisposed = true;
                EngineFixture.Engine.Registry = _previousRegistry;
                RtlHost.Settings = _previousSettings;
                AudioHost.SoundSystem = _previousSound;
                _mapScope.Dispose();
                _packScope.Dispose();
            }
        }
    }
}
