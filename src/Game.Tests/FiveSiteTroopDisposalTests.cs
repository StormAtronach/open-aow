using System.Reflection;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Invariants;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.UI.Windows;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// Headless tests for the issue #334 five-site troop disposal rule, package 1 (Army.Desert),
/// package 2 (Troop.RemoveAbility through SummonedAbility.Remove and CrusaderAbility.Remove),
/// package 3 (Hero.SetOwner), package 4 (CombatUnit.SetUnit), and package 5 (Troop.SetOwner).
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class FiveSiteTroopDisposalTests
{
    [Fact]
    public void UnitSpellDispelMagicOnSummonedDefersDisposalUntilEventDisposes()
    {
        // Reproduction of c334/review/review-opus.md finding 1 through the real retirement path:
        // Player 1 owns a summoned unit (AbilityId.Summoned sourced from Player 1) carrying a foreign
        // unit enchantment (AbilityId.Blessed sourced from Player 2). Player 1's hero casts the
        // registered DispelMagic spell through TokenExecutor. DispelMagic dispels Summoned, which
        // retires, kills, and detaches target inside UnitSpellTokenEvent.Process. Operation pins and
        // _targetUnits keep target alive for Process's target.Changed() call, and releasing the spell
        // event clears _targetUnits and disposes target once.
        using DisposalWorld world = new();
        (Army casterArmy, Hero caster) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army targetArmy, Unit target) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player1);
        Assert.True(caster.ExpandAbility(AbilityId.SpellCasting));
        caster.SetCastingPoints(20);
        world.Map.Players[PlayerId.Player1].MagicControl.SetMana(100);
        world.Map.Players[PlayerId.Player1].MagicControl.Spells.Add(SpellIdExtensions.ToOriginal(SpellId.DispelMagic));

        Assert.True(target.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        summonedEnchantment.SetSource(PlayerId.Player1);
        summonedEnchantment.DispelResistance = 0;

        Assert.True(target.ExpandAbility(AbilityId.Blessed));
        UnitEnchantment foreignEnchantment = target.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Blessed).Enchantment;
        foreignEnchantment.SetSource(PlayerId.Player2);
        foreignEnchantment.DispelResistance = 0;

        Assert.Same(targetArmy, target.Owner);
        Assert.Empty(InvariantChecks.Check(world.Invariants));

        // Seed 1 yields Random(100) < dispelChance (DispelMana >= 25 vs resistance 0 -> chance >= 90).
        world.Map.DefendersSeed = 1;
        EngineFixture.Engine.Random.Seed = 1;

        UnitSpellTokenEvent spellEvent = new(null) { Holder = EngineFixture.Engine };
        using UnitUserList targets = new(null) { Holder = EngineFixture.Engine };
        _ = targets.AddUnit(target);
        spellEvent.Initialize(SpellId.DispelMagic, source: caster, targets: targets, mana: 5);
        targets.Clear();

        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, target))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(spellEvent);

            Assert.Equal(ExecuteResult.Done, result);
            Assert.True(target.IsRetired);
            Assert.Null(target.Owner);
            Assert.True(target.UnitStatus.Contains(UnitStatuses.Killed));
            Assert.False(target.UnitStatus.Contains(UnitStatuses.Activated));
            Assert.Null(world.Map.UnitControl.FindUnit(target.UnitId));

            // After Process finishes, _targetUnits still pins target and target is not yet disposed.
            Assert.False(target.IsDisposed);
            Assert.Equal(0, destroyedNotifications);
            Assert.False(casterArmy.IsDisposed);

            // Releasing the event disposes _targetUnits (UnitUserList.Clear), which disposes target once.
            _ = spellEvent.Release();

            Assert.True(target.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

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
            Assert.Equal(0, destroyedNotifications);

            eventTargets.Clear();

            Assert.True(unit.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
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
    public void ArmyTurnStartUpdateDesertionDisposesSummonedUnitAndRejectsPostDisposeUse()
    {
        // Exercises the sole production caller chain of Army.Desert:
        // the StartTurn walk (0x20020002) -> Army.StartTurnAfterChildren -> Army.NewTurn ->
        // Army.UpdateDesertion -> Army.Desert.
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));
        summoned.MoraleValue = 0;

        // With only a morale-0 unit, GetPartyStatus returns Unruly (chance 50). Pick a seed where Random(100) < 50.
        int chosenSeed = 0;
        for (int seed = 1; seed < 1_000; seed++)
        {
            EngineFixture.Engine.Random.Seed = seed;
            if (EngineFixture.Engine.Random.Next(100) < 50)
            {
                chosenSeed = seed;
                break;
            }
        }

        Assert.NotEqual(0, chosenSeed);
        world.Map.DefendersSeed = chosenSeed;
        EngineFixture.Engine.Random.Seed = chosenSeed;

        EngineWalk.Walk<ITurnCycle>(
            army,
            notice: ITurnCycle.StartTurnNotice,
            before: static receiver => receiver.StartTurnBeforeChildren(PlayerId.Player1),
            after: static receiver => receiver.StartTurnAfterChildren(PlayerId.Player1));

        Assert.True(summoned.IsDisposed);
        Assert.True(summoned.IsRetired);
        Assert.Null(summoned.Owner);
        Assert.Null(world.Map.UnitControl.FindUnit(summoned.UnitId));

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
        Assert.NotEqual(-1, world.Map.HeroControl.IndexOf(hero));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ATerrainLossInPlayCrushesTheWalkingUnitOfTheArmy()
    {
        // Issue 501. The field holds grass with no terrain-giving sprite, so a re-read leaves no terrain and
        // the notice carries -1 to the activated army (Army.PAS:3072, 3075). A walking unit reads cost -1
        // there, so ValidateTerrainEx marks it (Army.PAS:730 to 731). In play on day 3 the original crushes
        // it with the crushed text and icon 2 (Army.PAS:737 to 778), and Validate kills it (Army.PAS:781, 798).
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Player player = world.Map.Players[PlayerId.Player1];
        int eventCount = player.EventLogbook.GetCount();

        // In play a terrain change runs inside a token, so the map is synchronized for the event log.
        world.Map.SynchronizeBegin();
        try
        {
            world.Field(2, 2).UpdateTerrain();
        }
        finally
        {
            world.Map.SynchronizeEnd();
        }

        Assert.False(world.Field(2, 2).TryGetTerrain(out _));
        Assert.True(unit.UnitStatus.Contains(UnitStatuses.Killed));
        Assert.True(unit.IsRetired);
        Assert.True(army.IsDisposed);
        Assert.Null(world.Field(2, 2).GetArmyHexSprite());
        Assert.Equal(eventCount + 1, player.EventLogbook.GetCount());
        ArmyEventLog log = Assert.IsType<ArmyEventLog>(player.EventLogbook[player.EventLogbook.GetCount() - 1]);
        Assert.Equal("Units Crushed", log.ArmyText);
        Assert.Equal(2, log.ArmyIcon);
    }

    [Fact]
    public void ATerrainLossInPlayDropsTheItemOfACrushedHeroOnTheField()
    {
        // Issue 501. The same crush kills a hero, and Hero.Killed drops its items to the ground (Hero.PAS:885).
        // TItem.PlaceOnMap tests the stored terrain number against the border (Army.PAS:4479), and -1 passes,
        // so an item sprite on the field takes the item.
        using DisposalWorld world = new();
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Item item = new(null) { Holder = EngineFixture.Engine, ItemId = 9_001, ItemType = ItemType.Head, Name = "Helm", LibraryId = -1 };
        item.SetArrayOwner(hero.Inventory, index: 0);
        world.Map.ItemControl.RegisterItem(item);

        // In play the map is the engine's sprite map, and the item sprite reports changes to it. A terrain
        // change runs inside a token, so the map is synchronized for the event log.
        GameMap? previousMap = EngineFixture.Engine.HexSpriteMap;
        EngineFixture.Engine.SetHexSpriteMapWithoutCurrentMap(world.Map);
        world.Map.SynchronizeBegin();
        try
        {
            world.Field(2, 2).UpdateTerrain();
        }
        finally
        {
            world.Map.SynchronizeEnd();
            EngineFixture.Engine.SetHexSpriteMapWithoutCurrentMap(previousMap);
        }

        Assert.False(world.Field(2, 2).TryGetTerrain(out _));
        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        ItemHexSprite? sprite = world.Field(2, 2).FindOwnedChild<ItemHexSprite>(ItemHexSprite.ClassId);
        Assert.NotNull(sprite);
        Assert.Same(sprite.Items, item.Owner);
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
        => RunDispelMagicCombatActionOnSummonedTest(useTacticalBattle: false);

    [Fact]
    public void DispelMagicCombatActionOnSummonedInTacticalBattleRetiresDealsLethalDamageAndDisposesAtFinalize()
        => RunDispelMagicCombatActionOnSummonedTest(useTacticalBattle: true);

    private static void RunDispelMagicCombatActionOnSummonedTest(bool useTacticalBattle)
    {
        // Real retirement path under CombatUnit's battle pin: DispelMagicCombatAction dispels Summoned,
        // which retires, kills, and detaches targetUnit.Troop. ExecuteDispelledSummonDamage still deals
        // lethal combat damage, sets Destroyed, and awards experience to sourceUnit, while CombatUnit's
        // battle pin keeps the retired troop undisposed until Battle.Finalize drops it via SetUnit(null).
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));

        UnitEnchantment summonedEnchantment = summonedDefender.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        summonedEnchantment.SetSource(PlayerId.Player2);
        int enchantmentId = summonedEnchantment.EnchantmentId;

        using Battle battle = useTacticalBattle
            ? new TacticalBattle(null) { Holder = EngineFixture.Engine }
            : new FastBattle(null) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        if (useTacticalBattle)
        {
            battle.Activate();
        }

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

        DispelMagicCombatAction action = new(null)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
        };
        action.EnchantmentIds.Add(enchantmentId);

        int experienceBefore = sourceUnit.Experience;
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

            // Real retirement ran inside SummonedAbility.Remove, lethal damage ran through
            // ExecuteDispelledSummonDamage, source gained experience, and CombatUnit kept it undisposed.
            Assert.True(summonedDefender.IsRetired);
            Assert.False(summonedDefender.IsDisposed);
            Assert.Null(summonedDefender.Owner);
            Assert.False(summonedDefender.GetAbilityEnabled(AbilityId.Summoned));
            Assert.True(targetUnit.Status.Contains(CombatObjectStatuses.Destroyed));
            Assert.False(targetUnit.GetEnabled());
            Assert.True(sourceUnit.Experience > experienceBefore);
            Assert.Equal(0, destroyedNotifications);

            if (useTacticalBattle)
            {
                battle.Deactivate();
            }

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
    public void MoveTargetSelectorPinsTransporterAcrossDesertAndDispelMagicUntilReleased()
    {
        // Package 3 Section 7 item 7: AIMoveTargetSelector._transporter takes a recorded holder pin,
        // so a summoned transporter retired by Army.Desert or DispelMagic stays alive until the
        // selector clears, replaces, resets, or disposes it, with zero Debug timing-gate asserts.
        using DisposalWorld world = new();
        (Army army, Unit deserted) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit dispelled = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit disposedOnTeardown = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(deserted.ExpandAbility(AbilityId.Summoned));
        Assert.True(dispelled.ExpandAbility(AbilityId.Summoned));
        Assert.True(disposedOnTeardown.ExpandAbility(AbilityId.Summoned));

        int desertedDestroyed = 0;
        int dispelledDestroyed = 0;
        int teardownDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, deserted))
            {
                desertedDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, dispelled))
            {
                dispelledDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, disposedOnTeardown))
            {
                teardownDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            List<string> assertFailures = [];
            using (WithRecordingListener(assertFailures))
            {
                using AIMoveTargetSelector searchSelector = new(null) { Holder = EngineFixture.Engine };
                searchSelector.SetupTransport(deserted, resetSettings: true);
                searchSelector.MovePointsMin = 10;
                searchSelector.SourceLocation = new MapCoordinate(2, 2, 0);
                AITargetInfo targetInfo = searchSelector.TargetInfo;
                targetInfo.Player = PlayerId.Player1;
                searchSelector.TargetInfo = targetInfo;
                searchSelector.SetTargetFoundHandler(static (_, ref _) => { });

                using AIMoveTargetSelector replaceSelector = new(null) { Holder = EngineFixture.Engine };
                replaceSelector.SetTransporter(dispelled);

                AIMoveTargetSelector teardownSelector = new(null) { Holder = EngineFixture.Engine };
                teardownSelector.SetTransporter(disposedOnTeardown);

                // Retire deserted through Army.Desert (using its post-sort index) and dispelled/disposedOnTeardown through RemoveAbility.
                int desertedBit = 1 << army.Units.IndexOf(deserted);
                army.Desert(selection: desertedBit);
                Assert.True(dispelled.RemoveAbility(AbilityId.Summoned));
                Assert.True(disposedOnTeardown.RemoveAbility(AbilityId.Summoned));

                Assert.True(deserted.IsRetired);
                Assert.False(deserted.IsDisposed);
                Assert.Equal(0, desertedDestroyed);

                Assert.True(dispelled.IsRetired);
                Assert.False(dispelled.IsDisposed);
                Assert.Equal(0, dispelledDestroyed);

                Assert.True(disposedOnTeardown.IsRetired);
                Assert.False(disposedOnTeardown.IsDisposed);
                Assert.Equal(0, teardownDestroyed);
                Assert.False(keeper.IsDisposed);

                // Same-troop SetTransporter keeps the pin without disposing early.
                searchSelector.SetTransporter(deserted);
                Assert.False(deserted.IsDisposed);
                Assert.Equal(0, desertedDestroyed);

                // Search sees the retired transporter and releases it cleanly via SetTransporter(null).
                Assert.False(searchSelector.Search(null!));
                Assert.True(deserted.IsDisposed);
                Assert.Equal(1, desertedDestroyed);
                Assert.False(searchSelector.ProcessBufferedTransportTargets());
                searchSelector.Reset();

                // Replacing dispelled with keeper disposes dispelled once and keeps keeper alive.
                replaceSelector.SetTransporter(keeper);
                Assert.True(dispelled.IsDisposed);
                Assert.Equal(1, dispelledDestroyed);
                Assert.False(keeper.IsDisposed);
                replaceSelector.SetTransporter(null);
                Assert.False(keeper.IsDisposed);

                // Disposing teardownSelector releases its pin and disposes disposedOnTeardown once.
                teardownSelector.Dispose();
                Assert.True(disposedOnTeardown.IsDisposed);
                Assert.Equal(1, teardownDestroyed);

                // Scope temporary takes no holder pin and releases cleanly without underflow.
                Unit scopeUnit = new(null) { Holder = EngineFixture.Engine };
                scopeUnit.MarkScopeTemporary();
                replaceSelector.SetTransporter(scopeUnit);
                replaceSelector.SetTransporter(null);
                Assert.False(scopeUnit.IsDisposed);
                scopeUnit.DiscardScope();
                Assert.True(scopeUnit.IsDisposed);
            }

            Assert.Empty(assertFailures);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        AssertDisposedTroopThrowsOnUse(deserted, army: army);
        AssertDisposedTroopThrowsOnUse(dispelled, army: army);
        AssertDisposedTroopThrowsOnUse(disposedOnTeardown, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void MoveTargetSelectorClearsRetiredTransporterAtStateGuardsAndDisposeReturns()
    {
        // Package 3 fold: a retired transporter disposes once at the state 10 guard, the state 12
        // guard, and ProcessBufferedTransportTargets. A second Dispose returns without a second notice.
        using DisposalWorld world = new();
        (Army army, Unit state10Unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit state12Unit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit bufferedUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit disposeTwiceUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(state10Unit.ExpandAbility(AbilityId.Summoned));
        Assert.True(state12Unit.ExpandAbility(AbilityId.Summoned));
        Assert.True(bufferedUnit.ExpandAbility(AbilityId.Summoned));
        Assert.True(disposeTwiceUnit.ExpandAbility(AbilityId.Summoned));

        int state10Destroyed = 0;
        int state12Destroyed = 0;
        int bufferedDestroyed = 0;
        int disposeTwiceDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, state10Unit))
            {
                state10Destroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, state12Unit))
            {
                state12Destroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, bufferedUnit))
            {
                bufferedDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, disposeTwiceUnit))
            {
                disposeTwiceDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        AIMoveTargetSelector? state12Selector = null;
        AIMoveTargetSelector? disposeTwiceSelector = null;
        bool disposeTwiceReleased = false;
        try
        {
            using AIMoveTargetSelector state10Selector = new(null) { Holder = EngineFixture.Engine };
            state10Selector.SetTransporter(state10Unit);
            state10Selector.MovePointsMax = 0;
            state10Selector.MovePointsMin = 10;
            state10Selector.SourceLocation = new MapCoordinate(2, 2, 0);
            AITargetInfo state10Info = state10Selector.TargetInfo;
            state10Info.Player = PlayerId.Player1;
            state10Selector.TargetInfo = state10Info;
            state10Selector.SetTargetFoundHandler(static (_, ref _) => { });
            Assert.True(state10Selector.Search(null!));
            Assert.True(state10Unit.RemoveAbility(AbilityId.Summoned));
            Assert.True(state10Unit.IsRetired);
            Assert.False(state10Unit.IsDisposed);
            Assert.False(state10Selector.Process());
            Assert.True(state10Unit.IsDisposed);
            Assert.Equal(1, state10Destroyed);

            state12Selector = new AIMoveTargetSelector(null) { Holder = EngineFixture.Engine };
            state12Selector.SetTransporter(state12Unit);
            SetMoveTargetSelectorState(state12Selector, state: 12);
            Assert.True(state12Unit.RemoveAbility(AbilityId.Summoned));
            Assert.True(state12Unit.IsRetired);
            Assert.False(state12Unit.IsDisposed);
            Assert.False(state12Selector.Process());
            Assert.True(state12Unit.IsDisposed);
            Assert.Equal(1, state12Destroyed);

            using AIMoveTargetSelector bufferedSelector = new(null) { Holder = EngineFixture.Engine };
            bufferedSelector.SetTransporter(bufferedUnit);
            Assert.True(bufferedUnit.RemoveAbility(AbilityId.Summoned));
            Assert.True(bufferedUnit.IsRetired);
            Assert.False(bufferedUnit.IsDisposed);
            Assert.False(bufferedSelector.ProcessBufferedTransportTargets());
            Assert.True(bufferedUnit.IsDisposed);
            Assert.Equal(1, bufferedDestroyed);

            disposeTwiceSelector = new AIMoveTargetSelector(null) { Holder = EngineFixture.Engine };
            disposeTwiceSelector.SetTransporter(disposeTwiceUnit);
            Assert.True(disposeTwiceUnit.RemoveAbility(AbilityId.Summoned));
            Assert.True(disposeTwiceUnit.IsRetired);
            Assert.False(disposeTwiceUnit.IsDisposed);
            disposeTwiceSelector.Dispose();
            Assert.True(disposeTwiceUnit.IsDisposed);
            Assert.Equal(1, disposeTwiceDestroyed);
            disposeTwiceSelector.Dispose();
            Assert.Equal(1, disposeTwiceDestroyed);
            disposeTwiceReleased = true;
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            state12Selector?.Dispose();
            if (!disposeTwiceReleased)
            {
                disposeTwiceSelector?.Dispose();
            }
        }

        AssertDisposedTroopThrowsOnUse(state10Unit, army: army);
        AssertDisposedTroopThrowsOnUse(state12Unit, army: army);
        AssertDisposedTroopThrowsOnUse(bufferedUnit, army: army);
        AssertDisposedTroopThrowsOnUse(disposeTwiceUnit, army: army);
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
        Assert.True(combatUnit.Troop.GetAbilityEnabled(AbilityId.Summoned));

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

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        list.CollectionChanged += (_, _) => throw new InvalidOperationException("Simulated listener failure.");

        _ = Assert.Throws<InvalidOperationException>(() => list.AddUnit(unit));
        Assert.Equal(0, list.Count);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => list.SetUnit(-1, troop: unit));
        _ = Assert.Throws<InvalidOperationException>(() => list.SetUnit(0, troop: unit));
        Assert.Null(list.GetChild(0));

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

        // A stale copy disposed after a new pin starts never releases the new pin (ABA safety).
        Troop.OperationPin secondPin = unit.PinOperation();
        copiedInnerPin.Dispose();
        Assert.False(secondPin.IsDisposed);
        secondPin.Dispose();
        Assert.True(secondPin.IsDisposed);
        Assert.False(unit.IsDisposed);

        outerPin.Dispose();
        Assert.True(outerPin.IsDisposed);
        Assert.True(unit.IsDisposed);

        // Extra release on already-released outer pin and default value stay no-ops.
        outerPin.Dispose();
        Troop.OperationPin defaultPin = default;
        Assert.True(defaultPin.IsDisposed);
        defaultPin.Dispose();

        // Stack ref-struct OperationPin allocates zero bytes on the hot path after first thread warmup.
        (_, Unit hotUnit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        using (hotUnit.PinOperation())
        {
        }

        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            using Troop.OperationPin loopPin = hotUnit.PinOperation();
        }

        long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0, bytesAfter - bytesBefore);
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

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(first));
        Assert.True(list.AddUnit(second));
        Assert.Equal(1, OperationPins(second));

        // Dispose first directly outside the list.
        first.Dispose();
        Assert.True(first.IsDisposed);

        list.Clear();

        Assert.Equal(0, list.Count);
        Assert.False(second.IsDisposed);
        Assert.Equal(0, OperationPins(second));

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
            ? new TacticalBattle(null) { Holder = EngineFixture.Engine }
            : new FastBattle(null) { Holder = EngineFixture.Engine };

        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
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
        PropertyInfo? troopProperty = typeof(CombatUnit).GetProperty(nameof(CombatUnit.Troop));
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
        Assert.Null(combatUnit.TroopOrNull);
        Assert.False(scopeTemp.IsDisposed);

        combatUnit.SetUnit(counted);
        counted.Retire();
        Assert.False(counted.IsDisposed);
        combatUnit.SetUnit(null);
        Assert.True(counted.IsDisposed);
        combatUnit.SetUnit(null);
    }

    [Fact]
    public void CombatPredictorReadersPruneDisposedTroopsBeforeListingRequiredAndUselessUnits()
    {
        // Package 3 fold 2: a disposed cached troop is removed at reader entry.
        // ListRequiredUnits and ListUselessUnits never pass it to AddUnit, and they do not
        // report a timing-gate break for a slot that was already gone.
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

        Assert.Empty(assertFailures);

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

        int changeCount = 0;
        list.CollectionChanged += (_, _) => changeCount += 1;

        list.SetUnit(0, troop: counted);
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

    [Fact]
    public void NonLethalMidBattleSummonedEnchantmentDispelDisposesOnceAndReturnsSurvivorsInFastBattle()
        => RunNonLethalMidBattleSummonedDispelTest(useTacticalBattle: false);

    [Fact]
    public void NonLethalMidBattleSummonedEnchantmentDispelDisposesOnceAndReturnsSurvivorsInTacticalBattle()
        => RunNonLethalMidBattleSummonedDispelTest(useTacticalBattle: true);

    private static void RunNonLethalMidBattleSummonedDispelTest(bool useTacticalBattle)
    {
        // A summoned unit loses Summoned through real enchantment dispel during an active battle
        // without combat damage (so CombatUnit is not Destroyed). CombatUnit's battle pin keeps the
        // retired troop alive through battle deactivation and finalize, where it disposes once while
        // all surviving units return to the strategic map.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);

        (_, Unit attackerSurvivor) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit defenderSurvivor) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit summonedDefender = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = summonedDefender.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        summonedEnchantment.SetSource(PlayerId.Player2);
        _ = world.Map.Players[PlayerId.Player2].MagicControl.RegisterEnchantment(summonedEnchantment);

        using Battle battle = useTacticalBattle
            ? new TacticalBattle(null) { Holder = EngineFixture.Engine }
            : new FastBattle(null) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Activate();

        CombatUnit? summonedCombatUnit = FindCombatUnit(battle, troop: summonedDefender);
        Assert.NotNull(summonedCombatUnit);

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
            // Real enchantment dispel during battle (no combat damage).
            int enchantmentIndex = world.Map.Players[PlayerId.Player2].MagicControl.Enchantments.IndexOfChild(summonedEnchantment);
            Assert.NotEqual(-1, enchantmentIndex);
            Assert.True(world.Map.Players[PlayerId.Player2].MagicControl.ExecuteDispelEnchantment(enchantmentIndex));

            Assert.True(summonedDefender.IsRetired);
            Assert.False(summonedDefender.IsDisposed);
            Assert.False(summonedCombatUnit.Status.Contains(CombatObjectStatuses.Destroyed));
            Assert.False(summonedCombatUnit.GetEnabled());
            Assert.Equal(0, destroyedNotifications);

            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();

            Assert.True(summonedDefender.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
            Assert.Equal(0, battle.CombatData.GetCount());
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        battle.Dispose();
        Assert.False(attackerSurvivor.IsDisposed);
        _ = Assert.IsType<Army>(attackerSurvivor.Owner);
        Assert.False(defenderSurvivor.IsDisposed);
        _ = Assert.IsType<Army>(defenderSurvivor.Owner);
        (Army probeArmy, _) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(summonedDefender, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatUnitNewTurnSkipsTriggerNewCombatTurnForRetiredTroop()
    {
        // Design section 7 item 1: CombatUnit.NewTurn skips TriggerNewCombatTurn for a retired troop.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Stunned));
        DurationAbilityData stunnedData = summonedDefender.GetAbilityData<DurationAbilityData>(AbilityId.Stunned);
        stunnedData.Duration = 1;
        stunnedData.PlayerIndex = PlayerId.Player2;

        using FastBattle battle = new(null) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit? defenderUnit = FindCombatUnit(battle, troop: summonedDefender);
        Assert.NotNull(defenderUnit);

        // Retire via the real RemoveAbility(Summoned) path while battle holds the troop pinned.
        Assert.True(summonedDefender.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedDefender.IsRetired);
        Assert.False(summonedDefender.IsDisposed);

        // NewTurn skips TriggerNewCombatTurn so Stunned duration stays untouched and is not removed.
        defenderUnit.NewTurn((byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2));
        Assert.True(summonedDefender.GetAbilityEnabled(AbilityId.Stunned));
        Assert.Equal(1, stunnedData.Duration);

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedDefender.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedCommandCombatActionSkipsExperienceAndCommandForRetiredTroop()
    {
        // Design section 7 item 1: a queued CommandCombatAction whose source retired after queuing
        // leaves the retired source's experience unchanged and does not command the target.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit summonedSource) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit defender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedSource.ExpandAbility(AbilityId.Summoned));
        Assert.True(summonedSource.ExpandAbility(AbilityId.Dominate));

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: summonedSource)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: defender)!;
        int experienceBefore = summonedSource.GetExperience();
        int targetPlayerBefore = targetUnit.CombatPlayer;

        CommandCombatAction action = new(null!) { Holder = EngineFixture.Engine, AbilityId = AbilityId.Dominate };
        action.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        // Source retires after action was queued.
        Assert.True(summonedSource.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedSource.IsRetired);
        Assert.False(summonedSource.IsDisposed);

        action.Execute(battle);
        _ = action.Release();

        Assert.Equal(experienceBefore, summonedSource.GetExperience());
        Assert.Equal(targetPlayerBefore, targetUnit.CombatPlayer);
        Assert.False(defender.GetAbilityEnabled(AbilityId.Dominated));

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedSource.IsDisposed);
        Assert.False(defender.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedMindDecayCombatActionSkipsExperienceAndDecayForRetiredTroop()
    {
        // Design section 7 item 1: a queued MindDecayCombatAction skips experience on a retired
        // source and skips expanding Decay onto a retired target.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit summonedSource) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedTarget) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedSource.ExpandAbility(AbilityId.Summoned));
        Assert.True(summonedTarget.ExpandAbility(AbilityId.Summoned));

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: summonedSource)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: summonedTarget)!;
        int experienceBefore = summonedSource.GetExperience();

        MindDecayCombatAction action = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
            Succeeded = true,
        };

        // Both source and target retire after the action was queued.
        Assert.True(summonedSource.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedTarget.RemoveAbility(AbilityId.Summoned));

        action.Execute(battle);
        _ = action.Release();

        Assert.Equal(experienceBefore, summonedSource.GetExperience());
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Decay));

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedSource.IsDisposed);
        Assert.True(summonedTarget.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedPossessCombatActionSkipsRetiredSourceOrTargetAndKeepsLivePinsSafe()
    {
        // Finding 1 gate: a queued PossessCombatAction whose source (oldUnit) retired after queuing
        // is skipped by CombatAction.Execute, leaving both units untouched until Battle.Finalize
        // disposes the retired source once.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit oldUnit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit newUnit) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(oldUnit.ExpandAbility(AbilityId.Summoned));
        Assert.True(oldUnit.ExpandAbility(AbilityId.Possess));
        oldUnit.SetExperience(12);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: oldUnit)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: newUnit)!;

        PossessCombatAction action = new(null!) { Holder = EngineFixture.Engine };
        action.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        int oldUnitDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, oldUnit))
            {
                oldUnitDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            // Retire oldUnit after PossessCombatAction was queued.
            Assert.True(oldUnit.RemoveAbility(AbilityId.Summoned));
            Assert.True(oldUnit.IsRetired);
            Assert.False(oldUnit.IsDisposed);

            action.Execute(battle);

            // The CombatAction gate skipped execution: no possession, no mutation on target, oldUnit still pinned.
            Assert.False(oldUnit.IsDisposed);
            Assert.Equal(0, oldUnitDestroyed);
            Assert.Same(oldUnit, sourceUnit.Troop);
            Assert.Same(newUnit, targetUnit.Troop);
            Assert.False(newUnit.GetAbilityEnabled(AbilityId.Possessed));

            battle.UpdateStatus();
            battle.Finalize();

            Assert.True(oldUnit.IsDisposed);
            Assert.Equal(1, oldUnitDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = action.Release();
        }

        battle.Dispose();
        Assert.False(newUnit.IsDisposed);
        (Army probeArmy, _) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(oldUnit, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedPossessCombatActionSkipsRetiredTargetUntilBattleFinalize()
    {
        // Companion to QueuedPossessCombatActionSkipsRetiredSourceOrTargetAndKeepsLivePinsSafe:
        // when newUnit (target) retired after PossessCombatAction was queued, CombatAction.Execute
        // skips execution so live oldUnit does not take over a retired troop, and Battle.Finalize
        // disposes newUnit once.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit oldUnit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit newUnit) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(oldUnit.ExpandAbility(AbilityId.Possess));
        Assert.True(newUnit.ExpandAbility(AbilityId.Summoned));

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: oldUnit)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: newUnit)!;

        PossessCombatAction action = new(null!) { Holder = EngineFixture.Engine };
        action.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        int newUnitDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, newUnit))
            {
                newUnitDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            Assert.True(newUnit.RemoveAbility(AbilityId.Summoned));
            Assert.True(newUnit.IsRetired);
            Assert.False(newUnit.IsDisposed);

            action.Execute(battle);

            Assert.Same(oldUnit, sourceUnit.Troop);
            Assert.Same(newUnit, targetUnit.Troop);
            Assert.False(newUnit.IsDisposed);
            Assert.False(newUnit.GetAbilityEnabled(AbilityId.Possessed));
            Assert.Equal(0, newUnitDestroyed);

            battle.UpdateStatus();
            battle.Finalize();

            Assert.True(newUnit.IsDisposed);
            Assert.Equal(1, newUnitDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = action.Release();
        }

        battle.Dispose();
        Assert.False(oldUnit.IsDisposed);
        (Army probeArmy, _) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(newUnit, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedSingleTargetExpandActionsSkipRetiredTarget()
    {
        // Finding 1 shape 1: queued single-target Expand actions (Entangle, EntangleSpell, Slow, Web,
        // TurnUndead, TurnUndeadSpell, TacticalBattleHighPrayer, TacticalBattleTerror) skip execution
        // through the CombatAction gate when their target retired after queuing.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedTarget) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedTarget.ExpandAbility(AbilityId.Summoned));
        summonedTarget.SetHitPoints(2);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: attacker)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: summonedTarget)!;

        EntangleCombatAction entangle = new(null!) { Holder = EngineFixture.Engine };
        entangle.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        EntangleSpellCombatAction entangleSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
            Succeeded = true,
        };

        SlowCombatAction slow = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
            Succeeded = true,
        };

        WebCombatAction web = new(null!) { Holder = EngineFixture.Engine };
        web.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        TurnUndeadCombatAction turnUndead = new(null!) { Holder = EngineFixture.Engine };
        turnUndead.Setup(sourceId: sourceUnit.Id, targetId: targetUnit.Id, damage: 2, effects: DamageTypes.None, damageTypes: DamageTypes.Holy, defensive: false);

        TurnUndeadSpellCombatAction turnUndeadSpell = new(null!) { Holder = EngineFixture.Engine };
        turnUndeadSpell.Setup(sourceId: sourceUnit.Id, targetId: targetUnit.Id, damage: 2, effects: DamageTypes.None, damageTypes: DamageTypes.Holy, defensive: false);

        TacticalBattleHighPrayerCombatAction tacticalPrayer = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
            Succeeded = true,
        };

        TacticalBattleTerrorCombatAction tacticalTerror = new(null!) { Holder = EngineFixture.Engine };
        EngineFixture.Engine.Random.Seed = 1;
        tacticalTerror.Generate(sourceUnit, target: targetUnit);

        // Target retires before any queued action executes.
        Assert.True(summonedTarget.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedTarget.IsRetired);

        entangle.Execute(battle);
        entangleSpell.Execute(battle);
        slow.Execute(battle);
        web.Execute(battle);
        turnUndead.Execute(battle);
        turnUndeadSpell.Execute(battle);
        tacticalPrayer.Execute(battle);
        tacticalTerror.Execute(battle);

        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Entangled));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Slow));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Webbed));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.TurnedUndead));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.HighPrayerBlessing));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Panicked));
        Assert.Equal(2, summonedTarget.GetHitPoints());

        _ = entangle.Release();
        _ = entangleSpell.Release();
        _ = slow.Release();
        _ = web.Release();
        _ = turnUndead.Release();
        _ = turnUndeadSpell.Release();
        _ = tacticalPrayer.Release();
        _ = tacticalTerror.Release();

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedTarget.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedMultiTargetCombatActionsFilterRetiredTargetIdsAtExecute()
    {
        // Finding 1 shape 2: multi-target actions generated before a target retires filter retired
        // entries out of TargetIds at Execute time while still applying to live targets.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (Army attackerArmy, Unit liveAlly) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit summonedAlly = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (Army defenderArmy, Unit liveEnemy) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit summonedEnemy = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        Assert.True(summonedAlly.ExpandAbility(AbilityId.Summoned));
        Assert.True(summonedEnemy.ExpandAbility(AbilityId.Summoned));
        liveAlly.SetHitPoints(2);
        summonedAlly.SetHitPoints(2);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Activate();

        CombatUnit liveAllyUnit = FindCombatUnit(battle, troop: liveAlly)!;
        CombatUnit summonedAllyUnit = FindCombatUnit(battle, troop: summonedAlly)!;
        CombatUnit liveEnemyUnit = FindCombatUnit(battle, troop: liveEnemy)!;
        CombatUnit summonedEnemyUnit = FindCombatUnit(battle, troop: summonedEnemy)!;

        // Generate before either summoned unit retires so both sit in stored TargetIds.
        FastBattleHighPrayerCombatAction prayer = new(null!) { Holder = EngineFixture.Engine };
        prayer.Generate(liveAllyUnit);
        Assert.Contains(liveAllyUnit.Id, collection: prayer.TargetIds);
        Assert.Contains(summonedAllyUnit.Id, collection: prayer.TargetIds);

        FastBattleTerrorCombatAction terror = new(null!) { Holder = EngineFixture.Engine };
        terror.Generate(liveAllyUnit);
        if (terror.TargetIds.IndexOf(liveEnemyUnit.Id) == -1)
        {
            terror.TargetIds.Add(liveEnemyUnit.Id);
        }

        if (terror.TargetIds.IndexOf(summonedEnemyUnit.Id) == -1)
        {
            terror.TargetIds.Add(summonedEnemyUnit.Id);
        }

        // Retire both summoned targets after the multi-target actions were generated.
        Assert.True(summonedAlly.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedEnemy.RemoveAbility(AbilityId.Summoned));

        prayer.Execute(battle);
        terror.Execute(battle);

        // Live targets received the effects, and retired targets were filtered out and untouched.
        Assert.True(liveAlly.GetAbilityEnabled(AbilityId.HighPrayerBlessing));
        Assert.True(liveAlly.GetHitPoints() > 2);
        Assert.False(summonedAlly.GetAbilityEnabled(AbilityId.HighPrayerBlessing));
        Assert.Equal(2, summonedAlly.GetHitPoints());

        Assert.True(liveEnemy.GetAbilityEnabled(AbilityId.Panicked));
        Assert.False(summonedEnemy.GetAbilityEnabled(AbilityId.Panicked));

        _ = prayer.Release();
        _ = terror.Release();

        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedAlly.IsDisposed);
        Assert.True(summonedEnemy.IsDisposed);
        Assert.False(liveAlly.IsDisposed);
        Assert.False(liveEnemy.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatUnitExecuteDamageEffectsAndStrikeSideEffectsSkipRetiredTarget()
    {
        // Finding 1 shape 3: CombatUnit.ExecuteDamageEffects returns None after a zero DoDamage on a
        // retired troop, and queued Damage and Strike actions do not expand fire, lightning, fear, or
        // entangle effects onto a retired target.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedTarget) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedTarget.ExpandAbility(AbilityId.Summoned));

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: attacker)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: summonedTarget)!;

        DamageCombatAction damageAction = new(null!) { Holder = EngineFixture.Engine };
        damageAction.Setup(sourceId: sourceUnit.Id, targetId: targetUnit.Id, damage: 3, effects: DamageTypes.Fire | DamageTypes.Lightning, damageTypes: DamageTypes.Fire | DamageTypes.Lightning, defensive: false);

        StrikeCombatAction strikeAction = new(null!) { Holder = EngineFixture.Engine };
        strikeAction.Setup(sourceId: sourceUnit.Id, targetId: targetUnit.Id, damage: 3, effects: DamageTypes.Fire | DamageTypes.Lightning, damageTypes: DamageTypes.Physical, defensive: false);
        strikeAction.StrikeMode = StrikeModes.CausedFear | StrikeModes.Entangled;

        Assert.True(summonedTarget.RemoveAbility(AbilityId.Summoned));

        damageAction.Execute(battle);
        strikeAction.Execute(battle);

        // Direct DoDamage returns 0 and direct ExecuteDamageEffects does nothing on the retired troop.
        Assert.Equal(0, sourceUnit.DoDamage(targetUnit, damage: 3));
        Assert.Equal(DamageTypes.None, targetUnit.ExecuteDamageEffects(DamageTypes.Fire | DamageTypes.Lightning));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Burning));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Stunned));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Panicked));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Entangled));

        _ = damageAction.Release();
        _ = strikeAction.Release();

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedTarget.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void QueuedSourceSideCastingDoneAndSetEnabledSkipRetiredSource()
    {
        // Finding 1 shape 4: when source retired after queuing, DispelMagicAbilityCombatAction,
        // HealingCombatAction, DispelMagicSpellCombatAction, and AnimateDeadCombatAction skip
        // execution so SetEnabled, CastingDone, and source.Troop.Player reads never run.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (Army attackerArmy, Unit summonedCaster) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit woundedAlly = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (_, Unit enemy) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        woundedAlly.SetHitPoints(1);

        Assert.True(summonedCaster.ExpandAbility(AbilityId.Summoned));
        Assert.True(summonedCaster.ExpandAbility(AbilityId.DispelMagic));
        Assert.True(summonedCaster.ExpandAbility(AbilityId.Healing));
        Assert.True(enemy.ExpandAbility(AbilityId.Blessed));
        world.Map.Players[PlayerId.Player1].MagicControl.SetMana(50);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Status |= CombatStatuses.Executing;

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: summonedCaster)!;
        CombatUnit allyUnit = FindCombatUnit(battle, troop: woundedAlly)!;
        CombatUnit enemyUnit = FindCombatUnit(battle, troop: enemy)!;

        DispelMagicAbilityCombatAction dispelAbility = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = enemyUnit.Id,
        };

        HealingCombatAction healAction = new(null!) { Holder = EngineFixture.Engine };
        healAction.Initialize(sourceId: sourceUnit.Id, targetId: allyUnit.Id);

        DispelMagicSpellCombatAction dispelSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = enemyUnit.Id,
            SpellId = SpellId.DispelMagic,
            ManaCost = 10,
        };

        AnimateDeadCombatAction animateDead = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = enemyUnit.Id,
            Succeeded = true,
        };

        // Source retires before any queued action executes.
        Assert.True(summonedCaster.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedCaster.IsRetired);

        dispelAbility.Execute(battle);
        healAction.Execute(battle);
        dispelSpell.Execute(battle);
        animateDead.Execute(battle);

        // None of SetEnabled, CastingDone, HealUnit, or AnimateDead ran on or for the retired source.
        Assert.True(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<DispelMagicAbility>(AbilityId.DispelMagic).GetEnabled(summonedCaster));
        Assert.True(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).GetEnabled(summonedCaster));
        Assert.Equal(50, world.Map.Players[PlayerId.Player1].MagicControl.Mana);
        Assert.Equal(1, woundedAlly.GetHitPoints());
        Assert.Same(enemy, enemyUnit.Troop);

        _ = dispelAbility.Release();
        _ = healAction.Release();
        _ = dispelSpell.Release();
        _ = animateDead.Release();

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedCaster.IsDisposed);
        Assert.False(woundedAlly.IsDisposed);
        Assert.False(enemy.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    private readonly struct RegisteredSpell(SpellControl control, Spell spell) : IDisposable
    {
        public static RegisteredSpell OnSharedEngine(Spell added)
        {
            SpellControl spellControl = EngineFixture.Engine.GamePack.SpellControl;
            spellControl.RegisterSpell(added);
            return new RegisteredSpell(spellControl, spell: added);
        }

        public void Dispose()
        {
            if (ReferenceEquals(control[spell.SpellId], spell))
            {
                control.UnregisterSpell(spell);
            }
        }
    }

    [Fact]
    public void RetiredTargetSkipsTargetBodyWhileSourceSideCostsAndEffectsStillRun()
    {
        // Fold 2 Opus finding 1: when only the target retired after queuing, the target-side body is
        // skipped while every source-side effect still runs: mana and casting point charges across
        // Exclusive, CombatSpell, TacticalBattleTerror, DispelMagicSpell, and UnitSpell families,
        // non-destroyed AnimateDead rejection, one-shot Healing and DispelMagicAbility consumption,
        // and SelfDestruct destroying its live source.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        using RegisteredSpell registeredEntangle = RegisteredSpell.OnSharedEngine(new Entangle(null, holder: EngineFixture.Engine));
        using RegisteredSpell registeredTerror = RegisteredSpell.OnSharedEngine(new Terror(null, holder: EngineFixture.Engine));
        using RegisteredSpell registeredBless = RegisteredSpell.OnSharedEngine(new Bless(null!, holder: EngineFixture.Engine));
        using RegisteredSpell registeredAnimateDead = RegisteredSpell.OnSharedEngine(new AnimateDead(null, holder: EngineFixture.Engine));

        (Army attackerArmy, Hero casterHero) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit abilitySource = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (_, Unit summonedTarget) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);

        Assert.True(casterHero.ExpandAbility(AbilityId.Walking));
        for (int level = 0; level < 5; level++)
        {
            Assert.True(casterHero.ExpandAbility(AbilityId.SpellCasting));
        }

        casterHero.SetCastingPoints(50);
        Assert.Equal(50, casterHero.CastingPoints);
        world.Map.Players[PlayerId.Player1].MagicControl.SetMana(100);
        Assert.True(abilitySource.ExpandAbility(AbilityId.Healing));
        Assert.True(abilitySource.ExpandAbility(AbilityId.DispelMagic));
        Assert.True(summonedTarget.ExpandAbility(AbilityId.Summoned));
        summonedTarget.SetHitPoints(1);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Status |= CombatStatuses.Executing;

        CombatUnit heroUnit = FindCombatUnit(battle, troop: casterHero)!;
        CombatUnit abilityUnit = FindCombatUnit(battle, troop: abilitySource)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: summonedTarget)!;

        // Build every queued action while the target is still live.
        EntangleSpellCombatAction entangleSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = heroUnit.Id,
            TargetId = targetUnit.Id,
            SpellId = SpellId.Entangle,
            ManaCost = 10,
            Succeeded = true,
        };
        CombatSpellCombatAction combatSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = heroUnit.Id,
            TargetId = targetUnit.Id,
            SpellId = SpellId.Entangle,
            ManaCost = 7,
            Damage = 5,
            Effects = DamageTypes.Fire,
        };
        TacticalBattleTerrorCombatAction tacticalTerror = new(null!) { Holder = EngineFixture.Engine };
        tacticalTerror.Generate(heroUnit, target: targetUnit);
        tacticalTerror.ManaCost = 5;

        UnitSpellCombatAction unitSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = heroUnit.Id,
            TargetId = targetUnit.Id,
            SpellId = SpellId.Bless,
            Mana = 6,
        };
        DispelMagicSpellCombatAction dispelSpell = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = heroUnit.Id,
            TargetId = targetUnit.Id,
            SpellId = SpellId.DispelMagic,
            ManaCost = 4,
        };
        AnimateDeadCombatAction animateDead = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = heroUnit.Id,
            TargetId = targetUnit.Id,
            SpellId = SpellId.AnimateDead,
            ManaCost = 8,
            Succeeded = true,
        };
        HealingCombatAction healAction = new(null!) { Holder = EngineFixture.Engine };
        healAction.Initialize(sourceId: abilityUnit.Id, targetId: targetUnit.Id);

        DispelMagicAbilityCombatAction dispelAbility = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = abilityUnit.Id,
            TargetId = targetUnit.Id,
        };
        SelfDestructCombatAction selfDestruct = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = abilityUnit.Id,
            TargetId = targetUnit.Id,
            Damage = 10,
            Effects = DamageTypes.Fire,
        };

        // Target retires before execution without Destroyed status.
        Assert.True(summonedTarget.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedTarget.IsRetired);
        Assert.False(targetUnit.Status.Contains(CombatObjectStatuses.Destroyed));

        entangleSpell.Execute(battle);
        combatSpell.Execute(battle);
        tacticalTerror.Execute(battle);
        unitSpell.Execute(battle);
        dispelSpell.Execute(battle);
        animateDead.Execute(battle);
        healAction.Execute(battle);
        dispelAbility.Execute(battle);
        selfDestruct.Execute(battle);

        // Source-side costs and effects all ran (10 + 7 + 5 + 6 + 4 + 8 = 40 mana spent).
        Assert.Equal(60, world.Map.Players[PlayerId.Player1].MagicControl.Mana);
        Assert.Equal(10, casterHero.CastingPoints);
        Assert.False(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).GetEnabled(abilitySource));
        Assert.False(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<DispelMagicAbility>(AbilityId.DispelMagic).GetEnabled(abilitySource));
        Assert.Equal(0, abilityUnit.HitPoints);
        Assert.True(abilityUnit.Status.Contains(CombatObjectStatuses.Destroyed));

        // Target-side bodies were all skipped.
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Entangled));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Panicked));
        Assert.False(summonedTarget.GetAbilityEnabled(AbilityId.Blessed));
        Assert.Equal(0, combatSpell.DamageDone);
        Assert.Equal(0, selfDestruct.DamageDone);
        Assert.Equal(1, summonedTarget.GetHitPoints());
        Assert.Same(summonedTarget, targetUnit.Troop);

        _ = entangleSpell.Release();
        _ = combatSpell.Release();
        _ = tacticalTerror.Release();
        _ = unitSpell.Release();
        _ = dispelSpell.Release();
        _ = animateDead.Release();
        _ = healAction.Release();
        _ = dispelAbility.Release();
        _ = selfDestruct.Release();

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedTarget.IsDisposed);
        Assert.False(casterHero.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatViewerReplayMatchesLiveBattleWhenActionsSkipRetiredTargetOrCancelRetiredSource()
    {
        // Fold 2 Opus finding 1 (replay record): Battle.ExecuteCombatAction omits cancelled
        // retired-source actions from the logbook and CombatAction records SkipTarget on logged
        // actions, so CombatViewer.SetPosition replaying on fresh unretired copies matches the live
        // battle result for both skipped targets and source-side effects.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (Army attackerArmy, Unit healerAttacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit bomberAttacker = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (Army defenderArmy, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        _ = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        Assert.True(healerAttacker.ExpandAbility(AbilityId.Healing));
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));
        summonedDefender.SetHitPoints(1);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: true));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit healerUnit = FindCombatUnit(battle, troop: healerAttacker)!;
        CombatUnit bomberUnit = FindCombatUnit(battle, troop: bomberAttacker)!;
        CombatUnit summonedUnit = FindCombatUnit(battle, troop: summonedDefender)!;
        byte healerId = healerUnit.Id;
        byte bomberId = bomberUnit.Id;
        byte summonedId = summonedUnit.Id;

        // Target retires after Battle.Initialize captured InitialData copies (copies are unretired).
        Assert.True(summonedDefender.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedDefender.IsRetired);

        EntangleCombatAction skippedEntangle = new(null!) { Holder = EngineFixture.Engine };
        skippedEntangle.Initialize(sourceId: healerId, targetId: summonedId, successful: true);
        battle.ExecuteCombatAction(skippedEntangle);
        _ = skippedEntangle.Release();

        HealingCombatAction skippedHeal = new(null!) { Holder = EngineFixture.Engine };
        skippedHeal.Initialize(sourceId: healerId, targetId: summonedId);
        battle.ExecuteCombatAction(skippedHeal);
        _ = skippedHeal.Release();

        SelfDestructCombatAction skippedTargetSelfDestruct = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = bomberId,
            TargetId = summonedId,
            Damage = 10,
        };
        battle.ExecuteCombatAction(skippedTargetSelfDestruct);
        _ = skippedTargetSelfDestruct.Release();

        // Action with a retired source is cancelled before logging and never enters Logbook.Actions.
        EntangleCombatAction cancelledAction = new(null!) { Holder = EngineFixture.Engine };
        cancelledAction.Initialize(sourceId: summonedId, targetId: healerId, successful: true);
        battle.ExecuteCombatAction(cancelledAction);
        _ = cancelledAction.Release();

        // Trailing marker so CombatViewer.SetPosition(Actions.Count) replays all 3 preceding actions.
        NewCombatRoundCombatAction trailingRound = new(null!) { Holder = EngineFixture.Engine };
        battle.ExecuteCombatAction(trailingRound);
        _ = trailingRound.Release();

        // Live battle expectations.
        Assert.Equal(4, battle.Logbook!.Actions.Count);
        Assert.False(summonedDefender.GetAbilityEnabled(AbilityId.Entangled));
        Assert.Equal(1, summonedDefender.GetHitPoints());
        Assert.False(healerAttacker.GetAbilityEnabled(AbilityId.Entangled));
        Assert.False(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).GetEnabled(healerAttacker));
        Assert.Equal(0, bomberUnit.HitPoints);
        Assert.True(bomberUnit.Status.Contains(CombatObjectStatuses.Destroyed));

        // Replay the logbook in CombatViewer on fresh unretired InitialData copies.
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(battle.Logbook);
        viewer.SetPosition(battle.Logbook.Actions.Count);

        CombatUnit replayHealer = viewer.Combat.CombatData.FindId<CombatUnit>(healerId)!;
        CombatUnit replayBomber = viewer.Combat.CombatData.FindId<CombatUnit>(bomberId)!;
        CombatUnit replaySummoned = viewer.Combat.CombatData.FindId<CombatUnit>(summonedId)!;

        Assert.NotNull(replaySummoned.TroopOrNull);
        Assert.NotNull(replayHealer.TroopOrNull);
        Assert.False(replaySummoned.Troop.IsRetired);
        Assert.False(replaySummoned.Troop.GetAbilityEnabled(AbilityId.Entangled));
        Assert.Equal(1, replaySummoned.Troop.GetHitPoints());
        Assert.False(replayHealer.Troop.GetAbilityEnabled(AbilityId.Entangled));
        Assert.False(EngineFixture.Engine.GamePack.AbilityControl.GetAbility<HealingAbility>(AbilityId.Healing).GetEnabled(replayHealer.Troop));
        Assert.Equal(0, replayBomber.HitPoints);
        Assert.True(replayBomber.Status.Contains(CombatObjectStatuses.Destroyed));

        viewer.Finalize();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedDefender.IsDisposed);
        Assert.False(healerAttacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void DispelMagicCombatActionNarrowBridgeKeepsGetEnabledFalseAndBlocksNestedActionInDestroyedCallback()
    {
        // Finding 2: public GetEnabled stays false for the retired summoned target throughout
        // DoDispelledSummonDamage and its CombatObjectDestroyed callback. A nested dispel, damage
        // call, and queued action fired inside CombatObjectDestroyed all treat the retired unit as
        // gone and perform no second action or second experience award.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = summonedDefender.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned)!.Enchantment!;
        summonedEnchantment.SetSource(PlayerId.Player2);
        int enchantmentId = summonedEnchantment.EnchantmentId;

        bool callbackRan = false;
        bool enabledInCallback = true;
        int nestedDoDamageResult = -1;
        int nestedDispelDamageResult = -1;
        CombatUnit? capturedSource = null;
        Battle? capturedBattle = null;

        ProbeDestroyedCallbackAbility probeAbility = new(EngineFixture.Engine, onDestroyed: destroyedObject =>
        {
            callbackRan = true;
            enabledInCallback = destroyedObject.GetEnabled();
            CombatUnit destroyedUnit = Assert.IsAssignableFrom<CombatUnit>(destroyedObject);
            nestedDoDamageResult = capturedSource!.DoDamage(destroyedUnit, damage: 5);
            nestedDispelDamageResult = capturedSource.DoDispelledSummonDamage(destroyedUnit, damage: 5);

            // Second dispel and an expand action inside the callback both see the retired unit as gone.
            DispelMagicCombatAction secondDispel = new(null!)
            {
                Holder = EngineFixture.Engine,
                SourceId = capturedSource.Id,
                TargetId = destroyedUnit.Id,
            };
            secondDispel.EnchantmentIds.Add(enchantmentId);
            secondDispel.Execute(capturedBattle!);
            _ = secondDispel.Release();

            EntangleCombatAction nestedEntangle = new(null!) { Holder = EngineFixture.Engine };
            nestedEntangle.Initialize(sourceId: capturedSource.Id, targetId: destroyedUnit.Id, successful: true);
            nestedEntangle.Execute(capturedBattle!);
            _ = nestedEntangle.Release();
        });
        EngineFixture.Engine.GamePack.AbilityControl.RegisterAbility(probeAbility);
        summonedDefender.SetAbilitySet(probeAbility.AbilityId, value: 1);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit sourceUnit = FindCombatUnit(battle, troop: attacker)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: summonedDefender)!;
        capturedSource = sourceUnit;
        capturedBattle = battle;

        int experienceBefore = sourceUnit.Experience;
        DispelMagicCombatAction action = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = sourceUnit.Id,
            TargetId = targetUnit.Id,
        };
        action.EnchantmentIds.Add(enchantmentId);

        action.Execute(battle);
        _ = action.Release();

        Assert.True(callbackRan);
        Assert.False(enabledInCallback);
        Assert.Equal(0, nestedDoDamageResult);
        Assert.Equal(0, nestedDispelDamageResult);
        Assert.False(summonedDefender.GetAbilityEnabled(AbilityId.Entangled));
        Assert.Equal(experienceBefore + targetUnit.Level, sourceUnit.Experience);

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedDefender.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void FastBattleHighPrayerAndTerrorExcludeRetiredTroopsAndHealingSkipsRetiredTarget()
    {
        // Design section 7 item 1 class audit: FastBattleHighPrayerCombatAction.Generate and
        // FastBattleTerrorCombatAction.Generate exclude retired non-destroyed troops, and
        // HealingCombatAction.Execute skips healing a retired target.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (Army attackerArmy, Unit caster) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit retiredAlly = world.AddUnitToArmy(attackerArmy, player: PlayerId.Player1);
        (_, Unit retiredEnemy) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(caster.ExpandAbility(AbilityId.Healing));
        Assert.True(retiredAlly.ExpandAbility(AbilityId.Summoned));
        Assert.True(retiredEnemy.ExpandAbility(AbilityId.Summoned));
        retiredAlly.SetHitPoints(1);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();
        battle.Activate();

        CombatUnit casterUnit = FindCombatUnit(battle, troop: caster)!;
        CombatUnit retiredAllyUnit = FindCombatUnit(battle, troop: retiredAlly)!;
        CombatUnit retiredEnemyUnit = FindCombatUnit(battle, troop: retiredEnemy)!;

        Assert.True(retiredAlly.RemoveAbility(AbilityId.Summoned));
        Assert.True(retiredEnemy.RemoveAbility(AbilityId.Summoned));

        FastBattleHighPrayerCombatAction prayer = new(null!) { Holder = EngineFixture.Engine };
        prayer.Generate(casterUnit);
        Assert.Contains(casterUnit.Id, collection: prayer.TargetIds);
        Assert.DoesNotContain(retiredAllyUnit.Id, collection: prayer.TargetIds);
        _ = prayer.Release();

        FastBattleTerrorCombatAction terror = new(null!) { Holder = EngineFixture.Engine };
        terror.Generate(casterUnit);
        Assert.DoesNotContain(retiredEnemyUnit.Id, collection: terror.TargetIds);
        _ = terror.Release();

        HealingCombatAction heal = new(null!) { Holder = EngineFixture.Engine };
        heal.Initialize(sourceId: casterUnit.Id, targetId: retiredAllyUnit.Id);
        heal.Execute(battle);
        _ = heal.Release();
        Assert.Equal(1, retiredAlly.GetHitPoints());

        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(retiredAlly.IsDisposed);
        Assert.True(retiredEnemy.IsDisposed);
        Assert.False(caster.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ListOwnedRetiredUnitAndHeroDisposeOnceOnSetOwnerNull()
    {
        // Design section 7 item 2: a troop owned by a UnitUserList stays pinned inside Troop.SetOwner
        // and Hero.SetOwner across Owner.RemoveChild so SetOwner(null) finishes clearing Owner and
        // disposes the retired troop once when SetOwner exits.
        using DisposalWorld world = new();
        Unit unit = new(null) { Holder = EngineFixture.Engine };
        Hero unregisteredHero = new(null) { Holder = EngineFixture.Engine };
        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };

        unit.SetOwner(list);
        unregisteredHero.SetOwner(list);
        Assert.Same(list, unit.Owner);
        Assert.Same(list, unregisteredHero.Owner);

        int unitDestroyed = 0;
        int heroDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, unit))
            {
                unitDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, unregisteredHero))
            {
                heroDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            unit.Retire();
            unregisteredHero.Retire();
            Assert.False(unit.IsDisposed);
            Assert.False(unregisteredHero.IsDisposed);

            unit.SetOwner(null);
            unregisteredHero.SetOwner(null);

            Assert.True(unit.IsDisposed);
            Assert.True(unregisteredHero.IsDisposed);
            Assert.Null(unit.Owner);
            Assert.Null(unregisteredHero.Owner);
            Assert.Equal(1, unitDestroyed);
            Assert.Equal(1, heroDestroyed);
            Assert.Equal(0, list.GetCount());
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        (Army probeArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(unit, army: probeArmy);
        AssertDisposedTroopThrowsOnUse(unregisteredHero, army: probeArmy);
    }

    [Fact]
    public void SaveAndLoadAfterRealRemoveAbilityUnderOuterPinAndUnitUserList()
    {
        // Finding 3 (real path, no manual field clearing):
        // 1. A list-owned unit loses Summoned through RemoveAbility under an outer OperationPin.
        //    SummonedAbility.Remove retires, kills, and detaches it from list. While the outer pin
        //    still holds, writing and reading both the list (now empty) and the retired unit itself
        //    reloads the real persisted post-RemoveAbility fields as a fresh live counted unit.
        // 2. A non-owned unit in list loses Summoned through RemoveAbility. The list keeps holding
        //    its non-owned pin, TreeWriter omits it (NodeChildren.IsStored checks Owner == list),
        //    and Clear disposes the retired unit once.
        using DisposalWorld world = new();
        (_, Unit nonOwned) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Assert.True(nonOwned.ExpandAbility(AbilityId.Summoned));

        Unit listOwned = new(null) { Holder = EngineFixture.Engine, UnitId = 999, Player = PlayerId.Player1 };
        listOwned.SetUnitResource(nonOwned.UnitResource);
        listOwned.SetHitPoints(5);
        Assert.True(listOwned.ExpandAbility(AbilityId.Summoned));

        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(nonOwned));
        listOwned.SetOwner(list);

        int listOwnedDestroyed = 0;
        int nonOwnedDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, listOwned))
            {
                listOwnedDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, nonOwned))
            {
                nonOwnedDestroyed += 1;
            }
        }

        EnginePersistableFactory factory = new(EngineFixture.Engine);
        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            using (listOwned.PinOperation())
            {
                Assert.True(listOwned.RemoveAbility(AbilityId.Summoned));
                Assert.True(listOwned.IsRetired);
                Assert.False(listOwned.IsDisposed);
                Assert.Null(listOwned.Owner);
                Assert.True(listOwned.UnitStatus.Contains(UnitStatuses.Killed));
                Assert.Equal(0, listOwnedDestroyed);

                Assert.True(nonOwned.RemoveAbility(AbilityId.Summoned));
                Assert.True(nonOwned.IsRetired);
                Assert.False(nonOwned.IsDisposed);
                Assert.Null(nonOwned.Owner);
                Assert.Equal(1, list.GetCount());
                Assert.Equal(0, nonOwnedDestroyed);

                // Non-owned slot in list is omitted on save while waiting on list's holder pin.
                ObjectNode listTree = TreeWriter.Write(list, factory: factory);
                using UnitUserList reloadedList = new(null) { Holder = EngineFixture.Engine };
                TreeReader.Read(listTree, objectValue: reloadedList, factory: factory);
                Assert.Equal(0, reloadedList.GetCount());

                // Writing and reading listOwned itself while the outer pin holds preserves the real
                // post-RemoveAbility fields and resets runtime-only UnitStatus and Retired state.
                ObjectNode unitTree = TreeWriter.Write(listOwned, factory: factory);
                using Unit reloadedUnit = new(null) { Holder = EngineFixture.Engine };
                TreeReader.Read(unitTree, objectValue: reloadedUnit, factory: factory);
                Assert.Equal(999, reloadedUnit.UnitId);
                Assert.Null(reloadedUnit.Player);
                Assert.False(reloadedUnit.GetAbilityEnabled(AbilityId.Summoned));
                Assert.False(reloadedUnit.UnitStatus.Contains(UnitStatuses.Killed));
                Assert.False(reloadedUnit.IsRetired);
                Assert.False(reloadedUnit.IsDisposed);
            }

            // Outer pin exit disposes listOwned once, and list.Clear disposes nonOwned once.
            Assert.True(listOwned.IsDisposed);
            Assert.Equal(1, listOwnedDestroyed);
            Assert.False(nonOwned.IsDisposed);

            list.Clear();
            Assert.True(nonOwned.IsDisposed);
            Assert.Equal(1, nonOwnedDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        (Army probeArmy, _) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        AssertDisposedTroopThrowsOnUse(listOwned, army: probeArmy);
        AssertDisposedTroopThrowsOnUse(nonOwned, army: probeArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void SaveAndLoadCombatDataWhileMidBattleRetireeWaitsOnBattlePin()
    {
        // Finding 3 (battle pin save case): exercises the exact tree write/read path used by
        // CombatLogbook.SetFinalData while a troop retired mid-battle through RemoveAbility waits
        // on CombatUnit's battle pin before Battle.Finalize.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedDefender) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(summonedDefender.ExpandAbility(AbilityId.Summoned));

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: false));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit defenderUnit = FindCombatUnit(battle, troop: summonedDefender)!;

        // Real mid-battle retirement through RemoveAbility while CombatUnit holds the battle pin.
        Assert.True(summonedDefender.RemoveAbility(AbilityId.Summoned));
        Assert.True(summonedDefender.IsRetired);
        Assert.False(summonedDefender.IsDisposed);

        EnginePersistableFactory factory = new(EngineFixture.Engine);
        ObjectNode combatDataTree = TreeWriter.Write(battle.CombatData, factory: factory);
        using CombatData copiedData = new(null!) { Holder = EngineFixture.Engine };
        TreeReader.Read(combatDataTree, objectValue: copiedData, factory: factory);

        CombatUnit? copiedDefender = copiedData.FindId<CombatUnit>(defenderUnit.Id);
        Assert.NotNull(copiedDefender);
        Troop copiedTroop = Assert.IsType<Unit>(copiedDefender.Troop);
        Assert.NotSame(summonedDefender, copiedTroop);
        Assert.Equal(summonedDefender.UnitId, copiedTroop.UnitId);
        Assert.Null(copiedTroop.Player);
        Assert.False(copiedTroop.GetAbilityEnabled(AbilityId.Summoned));
        Assert.False(copiedTroop.IsRetired);
        Assert.False(copiedTroop.IsDisposed);

        // Disposing the copied logbook snapshot disposes only the copy, leaving the battle retiree pinned.
        copiedData.Dispose();
        Assert.True(copiedTroop.IsDisposed);
        Assert.False(summonedDefender.IsDisposed);

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.True(summonedDefender.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void UnitUserListClearAndSetUnitHandleReentrantWritesFromUnitDestroyedCallback()
    {
        // Finding 4: when a UnitDestroyed handler writes to the UnitUserList during Clear or SetUnit,
        // Clear drains the newly added troop with balanced pins and SetUnit drops the callback-placed
        // troop cleanly before writing the incoming troop.
        using DisposalWorld world = new();
        (_, Unit clearedRetiree) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit addedByClearCallback) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player1);
        (_, Unit replacedRetiree) = world.PlaceUnitArmy(x: 1, y: 2, player: PlayerId.Player1);
        (_, Unit placedBySetUnitCallback) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Unit incomingReplacement) = world.PlaceUnitArmy(x: 3, y: 2, player: PlayerId.Player1);

        using UnitUserList clearList = new(null) { Holder = EngineFixture.Engine };
        Assert.True(clearList.AddUnit(clearedRetiree));
        clearedRetiree.Retire();
        Assert.False(clearedRetiree.IsDisposed);

        using UnitUserList setUnitList = new(null) { Holder = EngineFixture.Engine };
        Assert.True(setUnitList.AddUnit(replacedRetiree));
        replacedRetiree.Retire();
        Assert.False(replacedRetiree.IsDisposed);

        bool clearCallbackRan = false;
        bool setUnitCallbackRan = false;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, clearedRetiree))
            {
                clearCallbackRan = true;
                _ = clearList.AddUnit(addedByClearCallback);
            }
            else if (ReferenceEquals(e.Troop, replacedRetiree))
            {
                setUnitCallbackRan = true;
                // SetUnit transfers a caller reference (Unit.PAS:2287), so take a ref before placing.
                _ = placedBySetUnitCallback.AddRef();
                setUnitList.SetUnit(0, troop: placedBySetUnitCallback);
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            clearList.Clear();
            Assert.True(clearCallbackRan);
            Assert.True(clearedRetiree.IsDisposed);
            Assert.Equal(0, clearList.Count);
            Assert.False(addedByClearCallback.IsDisposed);

            _ = incomingReplacement.AddRef();
            setUnitList.SetUnit(0, troop: incomingReplacement);
            Assert.True(setUnitCallbackRan);
            Assert.True(replacedRetiree.IsDisposed);
            Assert.Equal(1, setUnitList.Count);
            Assert.Same(incomingReplacement, setUnitList[0]);
            Assert.False(placedBySetUnitCallback.IsDisposed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        // Neither callback-touched troop leaked a holder pin: retiring each disposes it immediately.
        addedByClearCallback.Retire();
        Assert.True(addedByClearCallback.IsDisposed);
        placedBySetUnitCallback.Retire();
        Assert.True(placedBySetUnitCallback.IsDisposed);

        setUnitList.Clear();
        Assert.False(incomingReplacement.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void EditorAbilityPickerExcludesSummonedAndCrusaderAndEditingMapSavesCleanly()
    {
        // Finding 5 (design section 7 item 4): SummonedAbility and CrusaderAbility carry
        // SelectionTypes.None and never appear in the editor ability picker. Exercising army moves,
        // selectable ability removal, and tree serialization under HexSpriteMapStatuses.Editting
        // produces zero Troop.RemoveAbility retirements.
        using DisposalWorld world = new();
        Ability summonedAbility = EngineFixture.Engine.GamePack.AbilityControl[AbilityId.Summoned];
        Ability crusaderAbility = EngineFixture.Engine.GamePack.AbilityControl[AbilityId.Crusader];
        Assert.Equal(AbilitySelectionTypes.None, summonedAbility.SelectionTypes);
        Assert.Equal(AbilitySelectionTypes.None, crusaderAbility.SelectionTypes);

        DelphiStringList pickerList = [];
        EngineFixture.Engine.GamePack.AbilityControl.ListAbilities(pickerList, types: AbilitySelectionTypes.Editor | AbilitySelectionTypes.Unit);
        for (int i = 0; i < pickerList.Count; i++)
        {
            int listedId = IntegerObjects.ObjectToInt(pickerList.Objects[i]);
            Assert.NotEqual(AbilityId.Summoned.Value, listedId);
            Assert.NotEqual(AbilityId.Crusader.Value, listedId);
        }

        world.Map.Status |= HexSpriteMapStatuses.Editting;
        (Army firstArmy, Unit firstUnit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army secondArmy, Unit secondUnit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit editedUnit = world.AddUnitToArmy(firstArmy, player: PlayerId.Player1);
        Assert.True(editedUnit.ExpandAbility(AbilityId.TrueVision));

        // Move unit across armies and remove a selectable ability in editor mode.
        Assert.True(secondArmy.AddUnit(editedUnit));
        Assert.Same(secondArmy, editedUnit.Owner);
        Assert.True(editedUnit.RemoveAbility(AbilityId.TrueVision));
        Assert.False(editedUnit.IsRetired);
        Assert.False(editedUnit.IsDisposed);

        // Serialize the edited map through the tree persister while in editor mode.
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        ObjectNode mapTree = TreeWriter.Write(world.Map, factory: factory);
        Assert.NotNull(mapTree);

        Assert.False(firstUnit.IsRetired);
        Assert.False(firstUnit.IsDisposed);
        Assert.False(secondUnit.IsRetired);
        Assert.False(secondUnit.IsDisposed);
        Assert.False(editedUnit.IsRetired);
        Assert.False(editedUnit.IsDisposed);
    }

    [Fact]
    public void DispelMagicAbilityTokenEventRetiresAndDisposesSummonedAfterLocationRead()
    {
        // Kind 2 caller: DispelMagicAbilityTokenEvent.Execute dispels Summoned, reads
        // target.GetLocation() at line 83 while pinned, and disposes target once when the pin exits.
        using DisposalWorld world = new();
        (Army casterArmy, Unit caster) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit summonedTarget) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(caster.ExpandAbility(AbilityId.DispelMagic));
        Assert.True(summonedTarget.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = summonedTarget.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        summonedEnchantment.SetSource(PlayerId.Player2);
        summonedEnchantment.DispelResistance = 0;

        world.Map.DefendersSeed = 1;
        EngineFixture.Engine.Random.Seed = 1;

        DispelMagicAbilityTokenEvent tokenEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            SourceId = caster.UnitId,
            SourcePlayer = PlayerId.Player1,
            TargetId = summonedTarget.UnitId,
            TargetPlayer = PlayerId.Player2,
        };

        int destroyedNotifications = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, summonedTarget))
            {
                destroyedNotifications += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(tokenEvent);
            Assert.Equal(ExecuteResult.Done, result);
            Assert.True(summonedTarget.IsRetired);
            Assert.True(summonedTarget.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = tokenEvent.Release();
        }

        AssertDisposedTroopThrowsOnUse(summonedTarget, army: casterArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    private static IDisposable HoldDarkGift()
    {
        AbilityControl control = EngineFixture.Engine.GamePackOrNull?.AbilityControl
            ?? throw new InvalidOperationException("The pack has no ability control.");
        if (control[AbilityId.DarkGift] is not null)
        {
            return new ActionDisposable(static () => { });
        }

        DarkGiftEnchantment ability = new(null, holder: EngineFixture.Engine);
        control.RegisterAbility(ability);
        return new ActionDisposable(() => control.UnregisterAbility(ability));
    }

    private sealed class ActionDisposable(Action release) : IDisposable
    {
        private Action? _release = release;

        public void Dispose()
        {
            _release?.Invoke();
            _release = null;
        }
    }

    [Fact]
    public void KilledDetachesUnitEnchantmentsFromTheDeadTroop()
    {
        using DisposalWorld world = new();
        using IDisposable darkGift = HoldDarkGift();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        Hero unit = new(null) { Holder = EngineFixture.Engine, UnitId = 116, Player = PlayerId.Player1 };
        Assert.True(unit.ExpandAbility(AbilityId.DarkGift));
        UnitEnchantment enchantment = unit.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.DarkGift).Enchantment;
        enchantment.SetSource(PlayerId.Player1);

        unit.Killed();

        Assert.True(unit.GetAbilityEnabled(AbilityId.DarkGift));
        Assert.Equal(-1, enchantment.Source);
        Assert.Equal(-1, world.Map.Players[PlayerId.Player1].MagicControl.Enchantments.FindChildIndex(enchantment));
    }

    [Fact]
    public void EmulatingKilledKeepsUnitEnchantmentsOnTheDeadTroop()
    {
        using DisposalWorld world = new();
        using IDisposable darkGift = HoldDarkGift();
        using EmulatedOriginalBugs emulation = new(isOn: true);
        Hero unit = new(null) { Holder = EngineFixture.Engine, UnitId = 116, Player = PlayerId.Player1 };
        Assert.True(unit.ExpandAbility(AbilityId.DarkGift));
        UnitEnchantment enchantment = unit.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.DarkGift).Enchantment;
        enchantment.SetSource(PlayerId.Player1);

        unit.Killed();

        Assert.True(unit.GetAbilityEnabled(AbilityId.DarkGift));
        Assert.Equal(1, enchantment.Source);
        Assert.Equal(-1, world.Map.Players[PlayerId.Player1].MagicControl.Enchantments.FindChildIndex(enchantment));
    }

    [Fact]
    public void DisbandUnitTokenEventOnSummonedRetiresThroughRemoveEnchantmentsAndDisposesOnce()
    {
        // Kind 2 caller: DisbandUnitTokenEvent.Execute calls troop.Killed() and troop.RemoveEnchantments()
        // on a summoned unit. SummonedAbility.Remove retires it under DisbandUnitTokenEvent's pin, and
        // the troop disposes once when the pin block exits.
        using DisposalWorld world = new();
        (Army army, Unit summoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(summoned.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment summonedEnchantment = summoned.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        summonedEnchantment.SetSource(PlayerId.Player1);

        DisbandUnitTokenEvent tokenEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = summoned.UnitId,
            Player = PlayerId.Player1,
        };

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
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(tokenEvent);
            Assert.Equal(ExecuteResult.Done, result);
            Assert.True(summoned.IsRetired);
            Assert.True(summoned.IsDisposed);
            Assert.Equal(1, destroyedNotifications);
            Assert.False(keeper.IsDisposed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = tokenEvent.Release();
        }

        AssertDisposedTroopThrowsOnUse(summoned, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void PlayerMagicControlDispelAndUpkeepOverrideDisposeSummonedUnitAndThrowOnPostDisposeUse()
    {
        // Kind 2 callers: PlayerMagicControl.ExecuteDispelEnchantment, PlayerMagicControl.AIOverrideUpkeep,
        // and direct Troop.RemoveEnchantments each dispose a summoned unit once on RemoveAbility pin exit.
        using DisposalWorld world = new();
        (Army army, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit manualDispelUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit upkeepUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit removeEnchantmentsUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);

        Assert.True(manualDispelUnit.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment manualEnchantment = manualDispelUnit.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        manualEnchantment.SetSource(PlayerId.Player1);
        _ = world.Map.Players[PlayerId.Player1].MagicControl.RegisterEnchantment(manualEnchantment);

        Assert.True(upkeepUnit.ExpandAbility(AbilityId.Summoned));
        UnitEnchantment upkeepEnchantment = upkeepUnit.GetAbilityData<UnitEnchantmentAbilityData>(AbilityId.Summoned).Enchantment;
        upkeepEnchantment.SetSource(PlayerId.Player1);
        upkeepEnchantment.Upkeep = 5;
        _ = world.Map.Players[PlayerId.Player1].MagicControl.RegisterEnchantment(upkeepEnchantment);

        Assert.True(removeEnchantmentsUnit.ExpandAbility(AbilityId.Summoned));

        int manualIndex = world.Map.Players[PlayerId.Player1].MagicControl.Enchantments.IndexOfChild(manualEnchantment);
        Assert.True(world.Map.Players[PlayerId.Player1].MagicControl.ExecuteDispelEnchantment(manualIndex));
        Assert.True(manualDispelUnit.IsRetired);
        Assert.True(manualDispelUnit.IsDisposed);

        _ = world.Map.Players[PlayerId.Player1].MagicControl.AIOverrideUpkeep(priority: upkeepEnchantment.AIUpkeepPriority, amount: 5);
        Assert.True(upkeepUnit.IsRetired);
        Assert.True(upkeepUnit.IsDisposed);

        removeEnchantmentsUnit.RemoveEnchantments();
        Assert.True(removeEnchantmentsUnit.IsRetired);
        Assert.True(removeEnchantmentsUnit.IsDisposed);

        Assert.False(keeper.IsDisposed);
        AssertDisposedTroopThrowsOnUse(manualDispelUnit, army: army);
        AssertDisposedTroopThrowsOnUse(upkeepUnit, army: army);
        AssertDisposedTroopThrowsOnUse(removeEnchantmentsUnit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CrusaderAbilityRemoveAndNewDayWalkRetireAndDisposeOnce()
    {
        // Kind 2 callers for CrusaderAbility.Remove:
        // 1. Direct RemoveAbility(AbilityId.Crusader).
        // 2. The StartDay walk (0x20020001) on Day == 1 -> AbilityOwner.TriggerNewDay ->
        //    DurationAbility.NewDay -> CrusaderAbility.Remove. Troop.GuardWalk pins this and the
        //    after step skips NewDay() after retirement, so the unit disposes once at the pin's exit.
        using DisposalWorld world = new();
        (Army army, Unit keeper) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit directCrusader = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Unit dayOneCrusader = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(directCrusader.ExpandAbility(AbilityId.Crusader));
        Assert.True(dayOneCrusader.ExpandAbility(AbilityId.Crusader));

        int directDestroyed = 0;
        int dayOneDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, directCrusader))
            {
                directDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, dayOneCrusader))
            {
                dayOneDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            Assert.True(directCrusader.RemoveAbility(AbilityId.Crusader));
            Assert.True(directCrusader.IsRetired);
            Assert.True(directCrusader.IsDisposed);
            Assert.Equal(1, directDestroyed);

            world.Map.Day = 1;
            EngineWalk.Walk<ITurnCycle>(
                dayOneCrusader,
                notice: ITurnCycle.StartDayNotice,
                before: static receiver => receiver.StartDayBeforeChildren(),
                after: static receiver => receiver.StartDayAfterChildren());

            Assert.True(dayOneCrusader.IsRetired);
            Assert.True(dayOneCrusader.IsDisposed);
            Assert.Equal(1, dayOneDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.False(keeper.IsDisposed);
        AssertDisposedTroopThrowsOnUse(directCrusader, army: army);
        AssertDisposedTroopThrowsOnUse(dayOneCrusader, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void TroopRemoveAbilityKeepsRegisteredHeroAndScopeTemporaryAlive()
    {
        // Watch list item 2 and temporary guard: removing Summoned or Crusader from a registered hero
        // kills and detaches it without retiring or disposing it, and removing them from a scope
        // temporary (such as CampaignTransferSettings copies) does not throw or retire it.
        using DisposalWorld world = new();
        (Army army, Hero summonedHero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Hero crusaderHero) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit keeper = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(summonedHero.ExpandAbility(AbilityId.Summoned));
        Assert.True(crusaderHero.ExpandAbility(AbilityId.Crusader));

        Assert.True(summonedHero.RemoveAbility(AbilityId.Summoned));
        Assert.False(summonedHero.IsRetired);
        Assert.False(summonedHero.IsDisposed);
        Assert.True(summonedHero.HeroStatus.Contains(HeroStatuses.Died));

        Assert.True(crusaderHero.RemoveAbility(AbilityId.Crusader));
        Assert.False(crusaderHero.IsRetired);
        Assert.False(crusaderHero.IsDisposed);
        Assert.True(crusaderHero.HeroStatus.Contains(HeroStatuses.Died));
        Assert.False(keeper.IsDisposed);

        Unit scopeTemp = new(null) { Holder = EngineFixture.Engine, UnitId = 1_000 };
        scopeTemp.SetUnitResource(keeper.UnitResource);
        scopeTemp.MarkScopeTemporary();
        Assert.True(scopeTemp.ExpandAbility(AbilityId.Summoned));
        Assert.True(scopeTemp.ExpandAbility(AbilityId.Crusader));
        scopeTemp.RemoveEnchantments();
        Assert.True(scopeTemp.RemoveAbility(AbilityId.Crusader));
        Assert.False(scopeTemp.IsRetired);
        Assert.False(scopeTemp.IsDisposed);
        scopeTemp.DiscardScope();
        Assert.True(scopeTemp.IsDisposed);

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyViewHeroAndLeaderCopiesRetireAndDisposeOnClearWhileLiveHeroesStayAlive()
    {
        // Package 3 (Hero.SetOwner): ArmyView.Setup creates unregistered Hero and Leader copies
        // inside ArmyInfoEventLog and ArmyEventLog. Disposing those logs retires and disposes each
        // unregistered copy once (deferring while a holder pin exists), keeps live registered heroes
        // intact, and rejects post-dispose use with ObjectDisposedException.
        using DisposalWorld world = new();
        (Army army, Hero liveHero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Leader liveLeader = world.AddLeaderToArmy(army, player: PlayerId.Player1);

        ArmyInfoEventLog infoLog = new(null, holder: EngineFixture.Engine);
        infoLog.ArmyView.Setup(army, selection: 255);
        ArmyEventLog eventLog = new(null, holder: EngineFixture.Engine);
        eventLog.ArmyView.Setup(army, selection: 255);

        Hero infoHeroCopy = Assert.IsType<Hero>(infoLog.ArmyView.Units.GetUnit(0));
        Leader infoLeaderCopy = Assert.IsType<Leader>(infoLog.ArmyView.Units.GetUnit(1));
        Hero eventHeroCopy = Assert.IsType<Hero>(eventLog.ArmyView.Units.GetUnit(0));
        Leader eventLeaderCopy = Assert.IsType<Leader>(eventLog.ArmyView.Units.GetUnit(1));

        Assert.False(infoHeroCopy.Registered);
        Assert.False(infoLeaderCopy.Registered);
        Assert.False(eventHeroCopy.Registered);
        Assert.False(eventLeaderCopy.Registered);
        Assert.NotSame(liveHero, infoHeroCopy);
        Assert.NotSame(liveLeader, infoLeaderCopy);

        // Pin one copy in a UnitUserList to verify deferral across ArmyView.Dispose -> Army.Clear.
        using UnitUserList pinList = new(null) { Holder = EngineFixture.Engine };
        Assert.True(pinList.AddUnit(infoHeroCopy));

        int infoHeroDestroyed = 0;
        int infoLeaderDestroyed = 0;
        int eventHeroDestroyed = 0;
        int eventLeaderDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, infoHeroCopy))
            {
                infoHeroDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, infoLeaderCopy))
            {
                infoLeaderDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, eventHeroCopy))
            {
                eventHeroDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, eventLeaderCopy))
            {
                eventLeaderDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            infoLog.Dispose();
            eventLog.Dispose();

            // Unpinned copies disposed once with RefCount untouched (explicit Dispose, not zero).
            Assert.True(infoLeaderCopy.IsRetired);
            Assert.True(infoLeaderCopy.IsDisposed);
            Assert.Equal(1, infoLeaderDestroyed);

            Assert.True(eventHeroCopy.IsRetired);
            Assert.True(eventHeroCopy.IsDisposed);
            Assert.Equal(1, eventHeroDestroyed);

            Assert.True(eventLeaderCopy.IsRetired);
            Assert.True(eventLeaderCopy.IsDisposed);
            Assert.Equal(1, eventLeaderDestroyed);

            // Pinned copy stays retired and undisposed until pinList releases its holder pin.
            Assert.True(infoHeroCopy.IsRetired);
            Assert.False(infoHeroCopy.IsDisposed);
            Assert.Equal(0, infoHeroDestroyed);

            pinList.Clear();
            Assert.True(infoHeroCopy.IsDisposed);
            Assert.Equal(1, infoHeroDestroyed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.False(liveHero.IsRetired);
        Assert.False(liveHero.IsDisposed);
        Assert.True(liveHero.Registered);
        Assert.Same(army, liveHero.Owner);

        Assert.False(liveLeader.IsRetired);
        Assert.False(liveLeader.IsDisposed);
        Assert.True(liveLeader.Registered);
        Assert.Same(army, liveLeader.Owner);

        AssertDisposedTroopThrowsOnUse(infoHeroCopy, army: army);
        AssertDisposedTroopThrowsOnUse(infoLeaderCopy, army: army);
        AssertDisposedTroopThrowsOnUse(eventHeroCopy, army: army);
        AssertDisposedTroopThrowsOnUse(eventLeaderCopy, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CampaignTransferAndUnitListClearKeepTemporariesOnDiscardScopeAndRetireUnregisteredHeroes()
    {
        // Package 3 Section 7 item 3: CampaignTransferSettings.Retrieve and Clear discard scope
        // temporary Leader, Hero, and Unit copies through DiscardScope without reaching Retire.
        // UnitList.Clear and Army.Clear exclude all three temporary uses and registered heroes while
        // retiring unregistered non-temporary Hero and Leader copies once.
        using DisposalWorld world = new();
        (Army army, Hero liveHero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Leader liveLeader = world.AddLeaderToArmy(army, player: PlayerId.Player1);
        Unit liveUnit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.True(liveHero.ExpandAbility(AbilityId.Walking));
        Assert.True(liveLeader.ExpandAbility(AbilityId.Walking));

        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredCampaign = !EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredCampaign)
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }

        EngineFixture.Engine.NewCampaign(campaignClass.ClassId);
        try
        {
            using CampaignTransferSettings transfer = new(null) { Holder = EngineFixture.Engine };
            transfer.Retrieve();
            Leader transferLeader = Assert.IsType<Leader>(transfer.Leader);
            Hero transferHero = Assert.Single(transfer.Heroes);
            Unit transferUnit = Assert.IsType<Unit>(Assert.Single(transfer.Units));

            Assert.True(transferLeader.IsScopeTemporary);
            Assert.True(transferHero.IsScopeTemporary);
            Assert.True(transferUnit.IsScopeTemporary);

            transfer.Clear();

            Assert.True(transferLeader.IsDisposed);
            Assert.False(transferLeader.IsRetired);
            Assert.True(transferHero.IsDisposed);
            Assert.False(transferHero.IsRetired);
            Assert.True(transferUnit.IsDisposed);
            Assert.False(transferUnit.IsRetired);
        }
        finally
        {
            EngineFixture.Engine.CloseCampaign();
            if (registeredCampaign)
            {
                EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            }
        }

        // Direct UnitList.Clear: scope Hero/Leader keep DiscardScope, production and predictor
        // temporaries never reach Retire, registered Hero stays alive, and unregistered Hero/Leader
        // copies retire and dispose once.
        using UnitList unitList = new(null) { Holder = EngineFixture.Engine };
        Hero scopeHero = new(null) { Holder = EngineFixture.Engine };
        scopeHero.MarkScopeTemporary();
        Leader scopeLeader = new(null) { Holder = EngineFixture.Engine };
        scopeLeader.MarkScopeTemporary();
        Unit prodUnit = new(null) { Holder = EngineFixture.Engine };
        prodUnit.MarkProductionPrototype();
        Unit predUnit = new(null) { Holder = EngineFixture.Engine };
        predUnit.MarkPredictorOwned();
        Hero unregisteredHero = new(null) { Holder = EngineFixture.Engine };
        Leader unregisteredLeader = new(null) { Holder = EngineFixture.Engine };

        Assert.True(unitList.AddUnit(scopeHero));
        Assert.True(unitList.AddUnit(scopeLeader));
        Assert.True(unitList.AddUnit(prodUnit));
        Assert.True(unitList.AddUnit(predUnit));
        Assert.True(unitList.AddUnit(unregisteredHero));
        Assert.True(unitList.AddUnit(unregisteredLeader));
        _ = unregisteredHero.Release();
        _ = unregisteredLeader.Release();

        int heroDestroyed = 0;
        int leaderDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, unregisteredHero))
            {
                heroDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, unregisteredLeader))
            {
                leaderDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            unitList.Clear();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(scopeHero.IsDisposed);
        Assert.False(scopeHero.IsRetired);
        Assert.True(scopeLeader.IsDisposed);
        Assert.False(scopeLeader.IsRetired);
        Assert.False(prodUnit.IsDisposed);
        Assert.False(prodUnit.IsRetired);
        Assert.False(predUnit.IsDisposed);
        Assert.False(predUnit.IsRetired);
        prodUnit.Dispose();
        predUnit.Dispose();

        Assert.True(unregisteredHero.IsRetired);
        Assert.True(unregisteredHero.IsDisposed);
        Assert.Equal(1, heroDestroyed);
        Assert.True(unregisteredLeader.IsRetired);
        Assert.True(unregisteredLeader.IsDisposed);
        Assert.Equal(1, leaderDestroyed);

        Assert.False(liveHero.IsDisposed);
        Assert.False(liveLeader.IsDisposed);
        Assert.False(liveUnit.IsDisposed);

        AssertDisposedTroopThrowsOnUse(unregisteredHero, army: army);
        AssertDisposedTroopThrowsOnUse(unregisteredLeader, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void RegisteredHeroLeavingArmyAndDeadHeroForResurrectStayAliveWhileOwnedUnregisteredHeroKilledRetires()
    {
        // Watch list item 2 and Package 3 Hero.Killed: a registered hero transferring between armies,
        // cleared from an ArmyHexSprite, or dying via Hero.Killed stays alive and registered for
        // Resurrect. An owned unregistered hero killed via Hero.Killed retires and disposes once,
        // while an ownerless standalone unregistered hero stays alive.
        using DisposalWorld world = new();
        (Army firstArmy, Hero registeredHero) = world.PlaceHeroArmy(x: 2, y: 2, player: PlayerId.Player1);
        Assert.True(registeredHero.ExpandAbility(AbilityId.Walking));
        (Army secondArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        _ = world.AddUnitToArmy(firstArmy, player: PlayerId.Player1);

        // Transfer registered hero between armies.
        Assert.True(secondArmy.AddUnit(registeredHero));
        Assert.Same(secondArmy, registeredHero.Owner);
        Assert.False(registeredHero.IsRetired);
        Assert.False(registeredHero.IsDisposed);

        // Detach via ArmyHexSprite.Dispose -> Army.Dispose -> Army.Clear (registered hero stays alive).
        ArmyHexSprite sprite = Assert.IsType<ArmyHexSprite>(secondArmy.GetArmyHexSprite());
        sprite.Dispose();
        Assert.Null(registeredHero.Owner);
        Assert.True(registeredHero.Registered);
        Assert.False(registeredHero.IsRetired);
        Assert.False(registeredHero.IsDisposed);

        // Return to firstArmy and kill it: stays registered and resurrectable.
        Assert.True(firstArmy.AddUnit(registeredHero));
        registeredHero.Killed();
        Assert.Null(registeredHero.Owner);
        Assert.True(registeredHero.Registered);
        Assert.False(registeredHero.IsRetired);
        Assert.False(registeredHero.IsDisposed);
        Assert.True(registeredHero.HeroStatus.Contains(HeroStatuses.Died));

        using (HeroList deadHeroes = new(null) { Holder = EngineFixture.Engine })
        {
            world.Map.HeroControl.ListDeadHeroes(deadHeroes);
            Assert.Contains(registeredHero, collection: deadHeroes);
        }

        registeredHero.Resurrect();
        Assert.False(registeredHero.HeroStatus.Contains(HeroStatuses.Died));
        Assert.NotNull(registeredHero.Place(1, 1, L: 0, player: PlayerId.Player1, mode: UnitPlaceModes.None));
        Assert.False(registeredHero.IsDisposed);

        // Owned unregistered non-temporary hero killed via Hero.Killed retires and disposes once.
        using Army unactivatedArmy = new(null) { Holder = EngineFixture.Engine };
        Hero ownedUnregistered = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Assert.True(unactivatedArmy.AddUnit(ownedUnregistered));
        _ = ownedUnregistered.Release();

        int unregisteredDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, ownedUnregistered))
            {
                unregisteredDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            ownedUnregistered.Killed();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(ownedUnregistered.IsRetired);
        Assert.True(ownedUnregistered.IsDisposed);
        Assert.Equal(1, unregisteredDestroyed);
        AssertDisposedTroopThrowsOnUse(ownedUnregistered, army: firstArmy);

        // Standalone ownerless unregistered hero calling Killed stays alive for its caller.
        using Hero standaloneUnregistered = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        standaloneUnregistered.Killed();
        Assert.False(standaloneUnregistered.IsRetired);
        Assert.False(standaloneUnregistered.IsDisposed);
        Assert.True(standaloneUnregistered.HeroStatus.Contains(HeroStatuses.Died));

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void RemoveIndependentPlayersDetachesLeaderWithoutRetiringOrDisposing()
    {
        // Watch list item 2: SetupControl.RemoveIndependentPlayers hands an independent-typed
        // player's armies to PlayerId.Independent (reaching Leader.SetPlayer -> Hero.SetOwner(null))
        // and calls player.Leader.SetOwner(null). Both leaders stay registered and alive.
        using DisposalWorld world = new();
        (Army player2Army, _) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player2);
        Leader armyLeader = world.AddLeaderToArmy(player2Army, player: PlayerId.Player2);
        Player player2 = world.Map.Players[PlayerId.Player2];
        player2.PlayerType = PlayerType.Independent;

        Assert.Same(player2Army, armyLeader.Owner);
        Assert.Same(armyLeader, player2.Leader);
        Assert.True(armyLeader.Registered);

        using SetupEvents setupEvents = new(new UIContext(EngineFixture.Engine));
        using SetupControl setupControl = new(setupEvents);
        setupControl.RemoveIndependentPlayers();

        Assert.Equal(PlayerStatus.Terminated, player2.Status);
        Assert.Equal(PlayerId.Independent, player2Army.Player);
        Assert.Null(armyLeader.Owner);
        Assert.True(armyLeader.Registered);
        Assert.False(armyLeader.IsRetired);
        Assert.False(armyLeader.IsDisposed);
        Assert.Same(armyLeader, player2.Leader);
        Assert.Contains(armyLeader, collection: world.Map.HeroControl.Heroes);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateMissingPlayerBranchUnregistersRetiresAndDisposesOnce()
    {
        // Package 3 design correction: Leader.Activate runs base.Activate() (which registers the
        // leader in HeroControl) before checking Players.GetPlayers(Player). When no player matches
        // the leader's race, the missing-player branch unregisters, retires, detaches, and disposes
        // the leader once when the outermost pin exits (including when invoked via Army.AddChild).
        using DisposalWorld world = new();
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);

        // Case 1: direct Activate on an army-owned leader whose race matches no map player.
        using Army unactivatedArmy = new(null) { Holder = EngineFixture.Engine };
        Leader directLeader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "OrphanDirect",
        };
        directLeader.SetHeroResourceIndex(0);
        // Set Race to 99 (no player on the map has race 99, so RaceToPlayer returns -1 -> null).
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(directLeader, parameters: [99]);
        Assert.True(unactivatedArmy.AddUnit(directLeader));
        _ = directLeader.Release();

        // Case 2: Activate triggered inside Army.AddChild -> Troop.SetOwner -> Hero.SetOwner pins.
        (Army activatedArmy, _) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Independent);
        Leader addChildLeader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "OrphanAddChild",
        };
        addChildLeader.SetHeroResourceIndex(0);
        Assert.True(addChildLeader.ExpandAbility(AbilityId.Walking));
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(addChildLeader, parameters: [99]);

        int directDestroyed = 0;
        int addChildDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, directLeader))
            {
                directDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, addChildLeader))
            {
                addChildDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            directLeader.Activate();
            Assert.True(directLeader.IsRetired);
            Assert.True(directLeader.IsDisposed);
            Assert.False(directLeader.Registered);
            Assert.Equal(1, directDestroyed);
            Assert.Equal(-1, world.Map.HeroControl!.IndexOf(directLeader));

            // Army.AddUnit calls SetOwner(activatedArmy) -> Army.AddChild -> Activate -> SetPlayer,
            // keeping addChildLeader pinned until SetOwner exits and then disposing it once.
            Assert.False(activatedArmy.AddUnit(addChildLeader));
            Assert.True(addChildLeader.IsRetired);
            Assert.True(addChildLeader.IsDisposed);
            Assert.False(addChildLeader.Registered);
            Assert.Equal(1, addChildDestroyed);
            Assert.Equal(-1, world.Map.HeroControl!.IndexOf(addChildLeader));
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        AssertDisposedTroopThrowsOnUse(directLeader, army: survivorArmy);
        AssertDisposedTroopThrowsOnUse(addChildLeader, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void OwnedUnregisteredLeaderKilledRetiresAndDisposesOnce()
    {
        // Package 3 fold: Troop.Killed calls virtual SetPlayer, and Leader.SetPlayer detaches.
        // Hero.Killed retires an owned unregistered leader before that call. Killed then
        // disposes the leader once at pin exit, and later use throws.
        using DisposalWorld world = new();
        (Army survivorArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        // The army player matches the leader, so AddChild's SetPlayer does not detach.
        // A different player makes Leader.SetPlayer clear the owner before Killed.
        using Army unactivatedArmy = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Leader ownedUnregistered = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Assert.True(unactivatedArmy.AddUnit(ownedUnregistered));
        _ = ownedUnregistered.Release();

        int destroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, ownedUnregistered))
            {
                destroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            ownedUnregistered.Killed();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(ownedUnregistered.IsRetired);
        Assert.True(ownedUnregistered.IsDisposed);
        Assert.Equal(1, destroyed);
        AssertDisposedTroopThrowsOnUse(ownedUnregistered, army: survivorArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateMissingPlayerHoldBalancesWhenUnregisterHeroThrows()
    {
        // Package 3 fold 2, package 5 fold 2: the missing-player branch detaches, then unregisters.
        // HeroControl.Changed throws after the registry releases its hold.
        // The catch retires the leader. The branch pin exits before the throw is observed, so the leader is disposed too.
        using DisposalWorld world = new();
        using Army unactivatedArmy = new(null) { Holder = EngineFixture.Engine };
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "ThrowingUnregister",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        Assert.True(unactivatedArmy.AddUnit(leader));
        _ = leader.Release();

        HeroControl heroControl = world.Map.HeroControl!;
        void OnChanged(object? sender, EventArgs e)
        {
            if (!leader.Registered)
            {
                throw new InvalidOperationException("UnregisterHero changed.");
            }
        }

        heroControl.Changed += OnChanged;
        try
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
            Assert.Equal("UnregisterHero changed.", error.Message);
            Assert.True(leader.IsRetired);
            Assert.Null(leader.Owner);
            Assert.False(leader.Registered);
            Assert.True(leader.IsDisposed);
        }
        finally
        {
            heroControl.Changed -= OnChanged;
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateEndsALeaderThatLeftItsArmyWhenTheArmyUpdateThrows()
    {
        // Package 5 fold. SetOwner throws from the army update after the army drops the child. The owner field
        // follows the list (deviations.md section 260), so nobody holds the leader and it ends. The throw goes on.
        using DisposalWorld world = new();
        using Army army = new(null) { Holder = EngineFixture.Engine };
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "OwnedThrow",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        Assert.True(army.AddUnit(leader));
        _ = leader.Release();
        army.Status |= ArmyStatuses.Activated;
        int thrown = 0;
        army.SetUpdateHandler(_ =>
        {
            // One throw. A later update from Dispose must not hide that dispose.
            if (army.Units.IndexOf(leader) == -1 && thrown == 0)
            {
                thrown += 1;
                throw new InvalidOperationException("Army update.");
            }
        });

        try
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
            Assert.Equal("Army update.", error.Message);
            Assert.Equal(-1, army.Units.IndexOf(leader));
            Assert.True(leader.IsRetired);
        }
        finally
        {
            army.SetUpdateHandler(null);
            army.Status &= ~ArmyStatuses.Activated;
            if (!leader.IsDisposed)
            {
                leader.Dispose();
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateLeavesABattleHeldLeaderInPlayWhenUnregisterThrows()
    {
        // Package 5 fold. Unregister throws after detach while a battle unit still holds the leader.
        // The throw leaves that leader in play.
        using DisposalWorld world = new();
        using Army army = new(null) { Holder = EngineFixture.Engine };
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "BattleThrow",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        Assert.True(army.AddUnit(leader));
        _ = leader.Release();
        CombatUnit battleUnit = new(null) { Holder = EngineFixture.Engine };
        battleUnit.SetUnit(leader);
        Assert.True(leader.IsHeldByBattle);
        HeroControl heroControl = world.Map.HeroControl!;
        void OnChanged(object? sender, EventArgs e)
        {
            if (!leader.Registered)
            {
                throw new InvalidOperationException("UnregisterHero changed.");
            }
        }

        heroControl.Changed += OnChanged;
        try
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
            Assert.Equal("UnregisterHero changed.", error.Message);
            Assert.False(leader.IsRetired);
            Assert.False(leader.IsDisposed);
            Assert.Null(leader.Owner);
            Assert.True(leader.IsHeldByBattle);
            Assert.False(leader.Registered);
        }
        finally
        {
            heroControl.Changed -= OnChanged;
            battleUnit.Dispose();
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateLeavesAListHeldLeaderInPlayWhenUnregisterThrows()
    {
        // Package 5 fold. Unregister throws after detach while a unit list still pins the leader.
        // The throw leaves that leader in play.
        using DisposalWorld world = new();
        using Army army = new(null) { Holder = EngineFixture.Engine };
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "ListThrow",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        Assert.True(army.AddUnit(leader));
        _ = leader.Release();
        using UnitUserList hold = new(null) { Holder = EngineFixture.Engine };
        Assert.True(hold.AddUnit(leader));
        HeroControl heroControl = world.Map.HeroControl!;
        void OnChanged(object? sender, EventArgs e)
        {
            if (!leader.Registered)
            {
                throw new InvalidOperationException("UnregisterHero changed.");
            }
        }

        heroControl.Changed += OnChanged;
        try
        {
            InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
            Assert.Equal("UnregisterHero changed.", error.Message);
            Assert.False(leader.IsRetired);
            Assert.False(leader.IsDisposed);
            Assert.Null(leader.Owner);
            Assert.False(leader.IsHeldByBattle);
        }
        finally
        {
            heroControl.Changed -= OnChanged;
            if (!leader.IsDisposed)
            {
                leader.Dispose();
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LeaderActivateOwnerlessRegistryHoldRetiresAndDisposesOnce()
    {
        // Package 3 fold 2: a registered leader with no owner, held only by HeroControl, activates
        // when its race maps to no player. The hold stays across SetOwner(null) and UnregisterHero,
        // Retire runs while that hold still counts, and the pin exit disposes the leader once.
        using DisposalWorld world = new();
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "Ownerless",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        HeroControl heroControl = world.Map.HeroControl!;
        Assert.True(heroControl.RegisterHero(leader));
        _ = leader.Release();
        Assert.True(leader.Registered);
        Assert.Null(leader.Owner);

        int destroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, leader))
            {
                destroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            leader.Activate();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(leader.IsRetired);
        Assert.True(leader.IsDisposed);
        Assert.False(leader.Registered);
        Assert.Equal(1, destroyed);
        Assert.Equal(-1, heroControl.IndexOf(leader));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatViewerReplayGateMatchesLiveRunWhenAHeroDies()
    {
        // Package 3 fold 2: a logged strike that kills a hero, then the turn-done action FastBattle
        // logs for that hero. Hero.Killed does not retire a copy a CombatUnit still holds, so the
        // replay gate stays equal to the live gate.
        using DisposalWorld world = new();
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
        (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(hero.ExpandAbility(AbilityId.Walking));
        hero.SetHitPoints(1);
        Assert.True(hero.Registered);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: true));
        battle.AddAdjacentArmies();
        battle.Initialize();

        CombatUnit attackerUnit = FindCombatUnit(battle, troop: attacker)!;
        CombatUnit? heroUnit = FindCombatUnit(battle, troop: hero);
        Assert.NotNull(heroUnit);
        byte attackerId = attackerUnit.Id;
        byte heroId = heroUnit.Id;

        StrikeCombatAction strike = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = attackerId,
            TargetId = heroId,
            Damage = 10,
        };
        battle.ExecuteCombatAction(strike);
        _ = strike.Release();

        CombatObjectTurnDoneCombatAction turnDone = new(null!)
        {
            Holder = EngineFixture.Engine,
            CombatObjectId = heroId,
        };
        battle.ExecuteCombatAction(turnDone);
        _ = turnDone.Release();

        // SetPosition(Actions.Count) replays every action except the last one.
        NewCombatRoundCombatAction trailingRound = new(null!) { Holder = EngineFixture.Engine };
        battle.ExecuteCombatAction(trailingRound);
        _ = trailingRound.Release();

        Assert.True(heroUnit.Status.Contains(CombatObjectStatuses.Destroyed));
        Assert.False(hero.IsRetired);
        Assert.Equal(3, battle.Logbook!.Actions.Count);
        int liveStrikeGate = RecordedGate(battle.Logbook.Actions[0]);
        int liveTurnDoneGate = RecordedGate(battle.Logbook.Actions[1]);
        Assert.Equal(0, liveStrikeGate);
        Assert.Equal(0, liveTurnDoneGate);

        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(battle.Logbook);
        viewer.SetPosition(battle.Logbook.Actions.Count);

        CombatUnit replayHero = viewer.Combat.CombatData.FindId<CombatUnit>(heroId)!;
        Assert.NotNull(replayHero.TroopOrNull);
        Assert.Equal(liveStrikeGate, RecordedGate(battle.Logbook.Actions[0]));
        Assert.Equal(liveTurnDoneGate, RecordedGate(battle.Logbook.Actions[1]));
        Assert.False(replayHero.Troop.IsRetired);

        viewer.Finalize();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.False(hero.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BothAiCachesIgnorePinnedRetiredSummonedUnitFromTheNextReader()
    {
        // Package 3 fold 2: a summoned unit pinned by a holder stays retired and alive when
        // dispelled between AI frames. The next predictor reader and the next move-target reader
        // both treat it as gone.
        using DisposalWorld world = new();
        (Army friendlyArmy, Unit friendlySummoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit friendlyKeeper = world.AddUnitToArmy(friendlyArmy, player: PlayerId.Player1);
        (Army enemyArmy, Unit enemySummoned) = world.PlaceUnitArmy(x: 3, y: 2, player: PlayerId.Player2);
        Unit enemyKeeper = world.AddUnitToArmy(enemyArmy, player: PlayerId.Player2);
        Assert.True(friendlySummoned.ExpandAbility(AbilityId.Summoned));
        Assert.True(enemySummoned.ExpandAbility(AbilityId.Summoned));

        using UnitUserList pins = new(null) { Holder = EngineFixture.Engine };
        Assert.True(pins.AddUnit(friendlySummoned));
        Assert.True(pins.AddUnit(enemySummoned));

        NormalAIGroup group = new(null!)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
        };
        Assert.True(group.AddUnit(friendlySummoned));
        Assert.True(group.AddUnit(friendlyKeeper));

        using (AIGroupControl control = new(null!) { Holder = EngineFixture.Engine, Group = group })
        {
            control.CombatPredictor.AddUnit(friendlySummoned);
            control.CombatPredictor.AddUnit(friendlyKeeper);
            control.CombatPredictor.AddOpponent(enemySummoned, behindWall: 0);
            control.CombatPredictor.AddOpponent(enemyKeeper, behindWall: 0);

            using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
            Assert.True(selector.Activate(control));
            using AIMoveTargetSelector moveSelector = new(null) { Holder = EngineFixture.Engine };
            moveSelector.SetTransporter(friendlySummoned);

            Assert.True(friendlySummoned.RemoveAbility(AbilityId.Summoned));
            Assert.True(enemySummoned.RemoveAbility(AbilityId.Summoned));
            Assert.True(friendlySummoned.IsRetired);
            Assert.True(enemySummoned.IsRetired);
            Assert.False(friendlySummoned.IsDisposed);
            Assert.False(enemySummoned.IsDisposed);

            Assert.False(moveSelector.ProcessBufferedTransportTargets());
            FieldInfo? transporterField = typeof(AIMoveTargetSelector).GetField(
                "_transporter",
                bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(transporterField);
            Assert.Null(transporterField.GetValue(moveSelector));

            List<string> assertFailures = [];
            using (WithRecordingListener(assertFailures))
            {
                selector.Validate();
                _ = control.CombatPredictor.Execute();
                _ = control.CombatPredictor.GetEfficiency();
                _ = control.CombatPredictor.Usefullness(friendlyKeeper);
            }

            Assert.Empty(assertFailures);
            Assert.Same(friendlyKeeper, Assert.Single(control.CombatPredictor.Sides[0])!.Troop);
            Assert.Same(enemyKeeper, Assert.Single(control.CombatPredictor.Sides[1])!.Troop);
            Assert.False(friendlySummoned.IsDisposed);
            Assert.False(enemySummoned.IsDisposed);
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void AIGroupTargetSelectorValidatePrunesDisposedCombatPredictorUnitsAcrossSimultaneousFrames()
    {
        // Package 3 Section 7 item 7 (Class 3 CombatPredictor re-proof): in simultaneous turns,
        // DispelMagic can retire and dispose a summoned unit cached in GroupControl.CombatPredictor
        // while AIGroupTargetSelector yields across frames between cooperation, recruitment, and
        // production. AIGroupTargetSelector.Validate prunes disposed units before CombatPredictor
        // reads, keeping Execute, GetEfficiency, and Usefullness free of Debug asserts.
        using DisposalWorld world = new();
        (Army friendlyArmy, Unit friendlySummoned) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit friendlyKeeper = world.AddUnitToArmy(friendlyArmy, player: PlayerId.Player1);
        (Army enemyArmy, Unit enemySummoned) = world.PlaceUnitArmy(x: 3, y: 2, player: PlayerId.Player2);
        Unit enemyKeeper = world.AddUnitToArmy(enemyArmy, player: PlayerId.Player2);
        Assert.True(friendlySummoned.ExpandAbility(AbilityId.Summoned));
        Assert.True(enemySummoned.ExpandAbility(AbilityId.Summoned));

        NormalAIGroup group = new(null!)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
        };
        Assert.True(group.AddUnit(friendlySummoned));
        Assert.True(group.AddUnit(friendlyKeeper));

        using (AIGroupControl control = new(null!) { Holder = EngineFixture.Engine, Group = group })
        {
            control.CombatPredictor.AddUnit(friendlySummoned);
            control.CombatPredictor.AddUnit(friendlyKeeper);
            control.CombatPredictor.AddOpponent(enemySummoned, behindWall: 0);
            control.CombatPredictor.AddOpponent(enemyKeeper, behindWall: 0);

            using AIGroupTargetSelector selector = new(null) { Holder = EngineFixture.Engine };
            Assert.True(selector.Activate(control));

            // Simultaneous-turn DispelMagic retires and disposes both cached summoned units mid-search.
            Assert.True(friendlySummoned.RemoveAbility(AbilityId.Summoned));
            Assert.True(enemySummoned.RemoveAbility(AbilityId.Summoned));
            Assert.True(friendlySummoned.IsDisposed);
            Assert.True(enemySummoned.IsDisposed);

            List<string> assertFailures = [];
            using (WithRecordingListener(assertFailures))
            {
                selector.Validate();
                _ = control.CombatPredictor.Execute();
                _ = control.CombatPredictor.GetEfficiency();
                _ = control.CombatPredictor.Usefullness(friendlyKeeper);
            }

            Assert.Empty(assertFailures);
            Assert.Same(friendlyKeeper, Assert.Single(control.CombatPredictor.Sides[0])!.Troop);
            Assert.Same(enemyKeeper, Assert.Single(control.CombatPredictor.Sides[1])!.Troop);
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LogbookCopiesRetireAtTheirBattleUnitAndDisposeOnceWhenTheLogbookClears()
    {
        // Package 4: a CombatLogbook copy has one holder, its logbook battle unit. Clearing the
        // logbook retires each copy in CombatUnit.SetUnit, and the battle pin release disposes it once.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(hero.ExpandAbility(AbilityId.Walking));

        using FastBattle battle = SetUpFastBattle(logActions: true);
        battle.Initialize();

        List<Troop> copies = BattleTroops(battle.Logbook.InitialData);
        Assert.Equal(2, copies.Count);
        Hero heroCopy = Assert.IsType<Hero>(copies.Find(static copy => copy is Hero));
        Assert.False(heroCopy.Registered);
        foreach (Troop copy in copies)
        {
            Assert.NotSame(attacker, copy);
            Assert.NotSame(hero, copy);
            Assert.Null(copy.Owner);
            Assert.False(copy.IsRetired);
        }

        int[] destroyed = new int[copies.Count];
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            int index = copies.FindIndex(copy => ReferenceEquals(copy, e.Troop));
            if (index != -1)
            {
                destroyed[index] += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            battle.Logbook.Clear();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        for (int i = 0; i < copies.Count; i++)
        {
            Assert.True(copies[i].IsRetired);
            Assert.True(copies[i].IsDisposed);
            Assert.Equal(1, destroyed[i]);
            AssertDisposedTroopThrowsOnUse(copies[i], army: attackerArmy);
        }

        Assert.False(attacker.IsRetired);
        Assert.False(hero.IsRetired);
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.False(attacker.IsDisposed);
        Assert.False(hero.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BattleDeathsRetireWhenTheirBattleUnitLetsGoAndSurvivorsReturnCounted()
    {
        // Package 4: a troop killed in battle (KillUnit through DestroyObject, and Surrender) stays
        // counted and live while its battle unit holds it. Battle.Finalize disposes the unit, which
        // retires the troop it holds last and disposes it once. Survivors go back to map armies counted.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit killed) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit surrendered = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);
        Unit survivor = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatUnit killedUnit = FindCombatUnit(battle, troop: killed)!;
        CombatUnit surrenderedUnit = FindCombatUnit(battle, troop: surrendered)!;

        int killedDestroyed = 0;
        int surrenderedDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, killed))
            {
                killedDestroyed += 1;
            }
            else if (ReferenceEquals(e.Troop, surrendered))
            {
                surrenderedDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            killedUnit.DestroyObject();
            surrenderedUnit.Surrender();
            foreach (Unit dead in (Unit[])[killed, surrendered])
            {
                Assert.True(dead.UnitStatus.Contains(UnitStatuses.Killed));
                Assert.Null(dead.Owner);
                Assert.False(dead.IsRetired);
                Assert.False(dead.IsDisposed);
            }

            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(killed.IsRetired);
        Assert.True(killed.IsDisposed);
        Assert.Equal(1, killedDestroyed);
        Assert.True(surrendered.IsRetired);
        Assert.True(surrendered.IsDisposed);
        Assert.Equal(1, surrenderedDestroyed);
        foreach (Unit alive in (Unit[])[attacker, survivor])
        {
            Assert.False(alive.IsRetired);
            Assert.False(alive.IsDisposed);
            _ = Assert.IsType<Army>(alive.Owner);
        }

        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(killed, army: attackerArmy);
        AssertDisposedTroopThrowsOnUse(surrendered, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ReplacingADeadTroopRetiresItAtItsBattleUnitAndTheBattleBornTroopAtFinalize()
    {
        // Package 4: AnimateDead, RecallSpirit and PossessedAbility put a new troop into a battle unit
        // whose dead troop the unit holds last. SetUnit retires the dead troop and disposes it once.
        // The new troop is born in the battle and leaves play when Battle.Finalize disposes its unit.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit corpse) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit keeper = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatUnit corpseUnit = FindCombatUnit(battle, troop: corpse)!;
        corpseUnit.DestroyObject();
        Assert.False(corpse.IsRetired);

        int corpseDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, corpse))
            {
                corpseDestroyed += 1;
            }
        }

        Unit risen = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1, UnitResource = corpse.UnitResource };
        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            corpseUnit.SetUnit(risen);
            _ = risen.Release();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(corpse.IsRetired);
        Assert.True(corpse.IsDisposed);
        Assert.Equal(1, corpseDestroyed);
        Assert.Same(risen, corpseUnit.Troop);
        Assert.False(risen.IsRetired);

        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        Assert.True(risen.IsRetired);
        Assert.True(risen.IsDisposed);
        Assert.False(keeper.IsDisposed);
        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(corpse, army: attackerArmy);
        AssertDisposedTroopThrowsOnUse(risen, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void PossessionRetiresTheKilledSourceAtItsBattleUnitAndDisposesItAfterTheActionReadsIt()
    {
        // Package 4: PossessCombatAction kills the source troop and replaces it with the target's
        // troop. The source battle unit holds the killed troop last, retires it, and the action's
        // operation pin keeps it live for the experience read. The pin exit disposes it once.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit oldUnit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit newUnit) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(oldUnit.ExpandAbility(AbilityId.Possess));
        oldUnit.SetExperience(12);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatUnit sourceUnit = FindCombatUnit(battle, troop: oldUnit)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: newUnit)!;
        PossessCombatAction action = new(null!) { Holder = EngineFixture.Engine };
        action.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);

        int oldUnitDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, oldUnit))
            {
                oldUnitDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            action.Execute(battle);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = action.Release();
        }

        Assert.True(oldUnit.IsRetired);
        Assert.True(oldUnit.IsDisposed);
        Assert.Equal(1, oldUnitDestroyed);
        Assert.Same(newUnit, sourceUnit.Troop);
        Assert.Null(targetUnit.TroopOrNull);
        Assert.False(newUnit.IsRetired);
        Assert.True(newUnit.GetAbilityEnabled(AbilityId.Possessed));
        PossessedAbilityData data = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<PossessedAbility>(AbilityId.Possessed).GetData(newUnit)!;
        Assert.Equal(newUnit.UnitLevel + 12, data.SourceExperience);

        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.False(newUnit.IsDisposed);
        _ = Assert.IsType<Army>(newUnit.Owner);
        AssertDisposedTroopThrowsOnUse(oldUnit, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatViewerCopiesRetireWhenTheViewerLetsGoAndAKilledHeroCopyWaitsForItsBattleUnit()
    {
        // Package 4: viewer copies live only in the viewer's battle units. A replayed strike kills
        // the hero copy, and Hero.Killed does not retire it while its battle unit holds it, so the
        // replay gates stay equal to the live ones. Replacing the data and finalizing the viewer
        // retire every copy at its battle unit and dispose it once.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(hero.ExpandAbility(AbilityId.Walking));
        hero.SetHitPoints(1);

        using FastBattle battle = SetUpFastBattle(logActions: true);
        battle.Initialize();
        CombatUnit attackerUnit = FindCombatUnit(battle, troop: attacker)!;
        CombatUnit heroUnit = FindCombatUnit(battle, troop: hero)!;
        byte heroId = heroUnit.Id;
        StrikeCombatAction strike = new(null!)
        {
            Holder = EngineFixture.Engine,
            SourceId = attackerUnit.Id,
            TargetId = heroId,
            Damage = 10,
        };
        battle.ExecuteCombatAction(strike);
        _ = strike.Release();
        NewCombatRoundCombatAction trailingRound = new(null!) { Holder = EngineFixture.Engine };
        battle.ExecuteCombatAction(trailingRound);
        _ = trailingRound.Release();
        Assert.True(heroUnit.Status.Contains(CombatObjectStatuses.Destroyed));

        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(battle.Logbook);
        List<Troop> firstCopies = BattleTroops(viewer.Combat.CombatData);
        Assert.Equal(2, firstCopies.Count);

        // SetPosition reloads the initial data, so the first copies leave their battle units.
        viewer.SetPosition(battle.Logbook!.Actions.Count);
        foreach (Troop copy in firstCopies)
        {
            Assert.True(copy.IsRetired);
            Assert.True(copy.IsDisposed);
        }

        CombatUnit replayHeroUnit = viewer.Combat.CombatData.FindId<CombatUnit>(heroId)!;
        Hero replayHero = Assert.IsType<Hero>(replayHeroUnit.Troop);
        Assert.True(replayHeroUnit.Status.Contains(CombatObjectStatuses.Destroyed));
        Assert.True(replayHero.HeroStatus.Contains(HeroStatuses.Died));
        Assert.False(replayHero.IsRetired);
        Assert.False(replayHero.IsDisposed);
        List<Troop> replayCopies = BattleTroops(viewer.Combat.CombatData);

        viewer.Finalize();
        foreach (Troop copy in replayCopies)
        {
            Assert.True(copy.IsRetired);
            Assert.True(copy.IsDisposed);
            AssertDisposedTroopThrowsOnUse(copy, army: attackerArmy);
        }

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.False(hero.IsRetired);
        Assert.False(hero.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyClearLeavesABattleHeldHeroCopyToItsBattleUnit()
    {
        // Package 4 entry item 1: a party army clear detaches a hero copy that a battle unit holds and
        // does not retire it. The battle unit retires it when it lets go and disposes it once.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(hero.ExpandAbility(AbilityId.Walking));

        using FastBattle battle = SetUpFastBattle(logActions: true);
        battle.Initialize();
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(battle.Logbook);
        Hero heroCopy = Assert.IsType<Hero>(BattleTroops(viewer.Combat.CombatData).Find(static copy => copy is Hero));
        Army partyArmy = Assert.IsType<Army>(heroCopy.Owner);
        Assert.False(heroCopy.Registered);
        Assert.True(heroCopy.CanRetire);

        partyArmy.Clear();
        Assert.Null(heroCopy.Owner);
        Assert.False(heroCopy.IsRetired);
        Assert.False(heroCopy.IsDisposed);

        UnitList list = new(null) { Holder = EngineFixture.Engine };
        _ = list.AddUnit(heroCopy);
        list.Clear();
        Assert.False(heroCopy.IsRetired);
        Assert.False(heroCopy.IsDisposed);
        list.Dispose();

        viewer.Finalize();
        Assert.True(heroCopy.IsRetired);
        Assert.True(heroCopy.IsDisposed);
        AssertDisposedTroopThrowsOnUse(heroCopy, army: attackerArmy);

        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.False(hero.IsDisposed);
        Assert.False(attacker.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BattlePinUnderflowReleasesTheHolderPinBeforeItThrows()
    {
        // Package 4 entry item 2: a battle count underflow throws only after the battle unit gave
        // back the holder pin it took, so the troop keeps no pin from a unit that let go.
        using DisposalWorld world = new();
        (_, Hero hero) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        using CombatUnit combatUnit = new(null) { Holder = EngineFixture.Engine };
        combatUnit.SetUnit(hero);
        Assert.Equal(1, OperationPins(hero));

        FieldInfo? battlePins = typeof(Troop).GetField("_battlePins", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(battlePins);
        battlePins.SetValue(hero, value: 0);

        _ = Assert.Throws<InvalidOperationException>(() => combatUnit.SetUnit(null));
        Assert.Null(combatUnit.TroopOrNull);
        Assert.Equal(0, OperationPins(hero));
        Assert.False(hero.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BattleUnitsRaiseIsHeldByBattleForEveryTroopTheyHold()
    {
        // Package 4 entry items 2 and 4: the battle count lives on Troop next to the holder pin, and
        // CombatUnit.SetUnit raises and lowers both through one battle pin.
        using DisposalWorld world = new();
        (_, Unit unit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Hero hero) = world.PlaceHeroArmy(x: 2, y: 1, player: PlayerId.Player2);
        using Unit scopeTemp = new(null) { Holder = EngineFixture.Engine };
        scopeTemp.MarkScopeTemporary();
        using CombatUnit first = new(null) { Holder = EngineFixture.Engine };
        using CombatUnit second = new(null) { Holder = EngineFixture.Engine };

        foreach (Troop troop in (Troop[])[unit, hero, scopeTemp])
        {
            Assert.False(troop.IsHeldByBattle);
            first.SetUnit(troop);
            Assert.True(troop.IsHeldByBattle);
            second.SetUnit(troop);
            first.SetUnit(null);
            Assert.True(troop.IsHeldByBattle);
            second.SetUnit(null);
            Assert.False(troop.IsHeldByBattle);
            Assert.False(troop.IsDisposed);
        }

        Assert.Equal(0, OperationPins(unit));
        Assert.Equal(0, OperationPins(hero));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BattleUnitTakesItsPinBeforeThePartyArmyAdd()
    {
        // Section 7 item 5: CombatUnit.SetUnit takes the battle pin before party.Army.AddUnit, so a
        // retirement while the troop joins the party army waits for the battle unit to let go.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        _ = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        (_, Unit joining) = world.PlaceUnitArmy(x: 3, y: 3, player: PlayerId.Player1);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatParty party = battle.CombatData.Parties.GetParty((byte)(FindCombatUnit(battle, troop: attacker)!.Position >>> 4))!;
        CombatUnit probe = battle.CreateCombatUnit();
        probe.SetParty(party);

        void RetireOnJoin(object? sender, CollectionChangedEventArgs e)
        {
            if (ReferenceEquals(joining.Owner, party.Army) && !joining.IsRetired)
            {
                joining.Retire();
            }
        }

        int joiningDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, joining))
            {
                joiningDestroyed += 1;
            }
        }

        party.Army.CollectionChanged += RetireOnJoin;
        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            probe.SetUnit(joining);
            Assert.Same(joining, probe.Troop);
            Assert.True(joining.IsRetired);
            Assert.False(joining.IsDisposed);
            Assert.Equal(0, joiningDestroyed);
            party.Army.CollectionChanged -= RetireOnJoin;

            probe.SetUnit(null);
            Assert.True(joining.IsDisposed);
            Assert.Equal(1, joiningDestroyed);
        }
        finally
        {
            party.Army.CollectionChanged -= RetireOnJoin;
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        probe.Dispose();
        AssertDisposedTroopThrowsOnUse(joining, army: attackerArmy);
        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void BattleDeathRetiresEvenWhenAPredictorStillNamesIt()
    {
        // Package 5 shape (a). A battle death leaves play at the battle unit. A predictor that
        // still names the troop does not keep it. The slot drops the retired troop, and disposing
        // the predictor does not throw.
        using DisposalWorld world = new();
        DeclareWar(world);
        (Army attackerArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit killed) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        _ = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);
        CombatPredictor predictor = new(defenderArmy);
        predictor.AddUnit(killed);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        FindCombatUnit(battle, troop: killed)!.DestroyObject();
        battle.Deactivate();
        battle.UpdateStatus();
        battle.Finalize();
        battle.Dispose();

        Assert.True(killed.IsRetired);
        Assert.True(killed.IsDisposed);
        predictor.PruneDepartedUnits();
        Assert.Empty(predictor.Sides[0]);
        predictor.Dispose();
        AssertDisposedTroopThrowsOnUse(killed, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyClearDetachesAGroupedUnitBeforeDispose()
    {
        // Package 5. Army.Clear retires a grouped unit and drops it from the AI group first.
        // The group still holds a keeper, and clearing the group does not call the retired unit.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (Army keeperArmy, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(unit));
        Assert.True(group.AddUnit(keeper));

        army.Clear();

        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        Assert.Null(unit.Group);
        Assert.Equal(-1, group.Units.IndexOf(unit));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void UnitListClearDetachesAGroupedUnitBeforeDispose()
    {
        // Package 5. UnitList.Clear retires a grouped unit and drops it from the AI group first.
        using DisposalWorld world = new();
        (_, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        using UnitList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(unit));
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(unit));
        Assert.True(group.AddUnit(keeper));

        list.Clear();

        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        Assert.Null(unit.Group);
        Assert.Equal(-1, group.Units.IndexOf(unit));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyClearDetachesAGroupedUnregisteredHeroBeforeDispose()
    {
        // Package 5. Army.Clear of an unregistered hero drops its AI group before the retire.
        // JoinInPlay leaves the hero unregistered. AddUnit on an activated army registers it.
        using DisposalWorld world = new();
        (Army army, _) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Hero hero = world.JoinUnregisteredHero(army, unitId: 8_001);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(hero));
        Assert.True(group.AddUnit(keeper));

        army.Clear();

        Assert.True(hero.IsRetired);
        Assert.True(hero.IsDisposed);
        Assert.Null(hero.Group);
        Assert.Equal(-1, group.Units.IndexOf(hero));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroKillDetachesAGroupedUnregisteredHeroBeforeDispose()
    {
        // Package 5. Hero.Killed of an unregistered hero drops its AI group before the retire.
        // JoinInPlay leaves the hero unregistered. AddUnit on an activated army registers it.
        using DisposalWorld world = new();
        (Army army, Unit keeper) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Hero hero = world.JoinUnregisteredHero(army, unitId: 8_002);
        int index = army.Units.IndexOf(hero);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(hero));
        Assert.True(group.AddUnit(keeper));

        army.Kill(1 << index);

        Assert.True(hero.IsRetired);
        Assert.True(hero.IsDisposed);
        Assert.Null(hero.Group);
        Assert.Equal(-1, group.Units.IndexOf(hero));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ProductionSettingsClearLeavesAPlacedUnitInPlay()
    {
        // Package 5. Place and GroupProductionProduced already hold the unit when settings clear.
        // Clear drops the field and leaves the army and the group.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        (_, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(unit));
        Assert.True(group.AddUnit(keeper));
        using ProductionSettings settings = new(null) { Holder = EngineFixture.Engine, Unit = unit };

        settings.Clear();

        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        Assert.Null(settings.Unit);
        Assert.Same(army, unit.Owner);
        Assert.Same(group, unit.Group);
        Assert.NotEqual(-1, group.Units.IndexOf(unit));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ProductionSettingsClearRetiresAnUnplacedUnit()
    {
        // Package 5. A unit that never stayed in a holder ends when the settings drop it.
        // A group that still lists that ownerless unit is detached before the dispose.
        using DisposalWorld world = new();
        (Army army, Unit staying) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        Unit unit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        (_, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(unit));
        Assert.True(group.AddUnit(keeper));
        unit.SetOwner(null);
        Assert.Null(unit.Owner);
        Assert.False(unit.IsRetired);
        using ProductionSettings settings = new(null) { Holder = EngineFixture.Engine, Unit = unit };

        settings.Clear();

        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        Assert.Null(settings.Unit);
        Assert.Null(unit.Group);
        Assert.Equal(-1, group.Units.IndexOf(unit));
        Assert.False(staying.IsDisposed);
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void UnitUserListPinDefersDisposeAcrossArmyClear()
    {
        // Package 5. A UnitUserList pin keeps the unit alive across Army.Clear. The unit is retired
        // there and disposed when the list lets go.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        using UnitUserList list = new(null) { Holder = EngineFixture.Engine };
        Assert.True(list.AddUnit(unit));

        army.Clear();

        Assert.True(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        list.Clear();
        Assert.True(unit.IsDisposed);
        AssertDisposedTroopThrowsOnUse(unit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void PredictorSlotDropsAUnitKilledOutsideBattle()
    {
        // Package 5 shape (a). A unit killed outside battle leaves play even while a predictor names it.
        // The slot drops the retired unit, and disposing the predictor does not throw.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        CombatPredictor predictor = new(army);
        try
        {
            predictor.AddUnit(unit);
            unit.SetHitPoints(0);

            army.Validate();

            Assert.True(unit.IsRetired);
            Assert.True(unit.IsDisposed);
            predictor.PruneDepartedUnits();
            Assert.Empty(predictor.Sides[0]);
        }
        finally
        {
            predictor.Dispose();
        }

        AssertDisposedTroopThrowsOnUse(unit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyKillRetiresTheSelectedUnit()
    {
        // Package 5. Army.Kill retires the selected unit where it leaves play.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);

        army.Kill(1);

        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        AssertDisposedTroopThrowsOnUse(unit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyValidateRetiresAUnitWithNoHitPoints()
    {
        // Package 5. Army.Validate retires a unit whose hit points have reached 0.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        unit.SetHitPoints(0);

        army.Validate();

        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        AssertDisposedTroopThrowsOnUse(unit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyDeleteUnitTransfersALiveTroop()
    {
        // Package 5. DeleteUnit only detaches. The troop stays in play and joins another army.
        using DisposalWorld world = new();
        (Army source, Unit unit) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army destination, _) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);

        Assert.True(source.DeleteUnit(unit));

        Assert.Null(unit.Owner);
        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        Assert.True(destination.AddUnit(unit));
        Assert.Same(destination, unit.Owner);
        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void TwoBattleUnitsRetireAnOwnerlessTroopWhenTheLastLetsGo()
    {
        // Package 5. Two battle units hold one ownerless troop. The first to let go leaves it in play.
        // The last retires it. This end also holds on the base, where the last count retires the troop.
        using DisposalWorld world = new();
        (Army army, Unit unit) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        CombatUnit first = new(null) { Holder = EngineFixture.Engine };
        CombatUnit second = new(null) { Holder = EngineFixture.Engine };
        first.SetUnit(unit);
        second.SetUnit(unit);
        Assert.True(unit.IsHeldByBattle);

        army.Clear();

        Assert.Null(unit.Owner);
        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        first.SetUnit(null);
        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        second.SetUnit(null);
        Assert.True(unit.IsRetired);
        Assert.True(unit.IsDisposed);
        first.Dispose();
        second.Dispose();
        AssertDisposedTroopThrowsOnUse(unit, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroControlDisposeDetachesAGroupedHero()
    {
        // Package 5. A standalone HeroControl disposes its registered hero and drops the AI group first.
        // The map control is left alone so world teardown is not a second dispose of this control.
        using DisposalWorld world = new();
        (_, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Hero hero = NewUnregisteredHero(unitId: 8_003);
        HeroControl control = new(null) { Holder = EngineFixture.Engine };
        Assert.True(control.RegisterHero(hero));
        Assert.Null(hero.Owner);
        NormalAIGroup group = OpenGroup(PlayerId.Player1);
        Assert.True(group.AddUnit(hero));
        Assert.True(group.AddUnit(keeper));

        control.Dispose();

        Assert.True(hero.IsDisposed);
        Assert.Null(hero.Group);
        Assert.Equal(-1, group.Units.IndexOf(hero));
        Assert.False(keeper.IsDisposed);
        ClearHeldGroup(group);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroLibraryClearDisposesItsTemplates()
    {
        // Package 5. HeroLibrary.Clear disposes each template. The base reaches the same end through
        // the last release, so this test guards that end on both trees.
        using DisposalWorld world = new();
        using HeroLibrary library = new(null) { Holder = EngineFixture.Engine };
        Hero template = library.CreateHero();

        library.Clear();

        Assert.True(template.IsDisposed);
        Assert.Empty(library.Heroes);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroListLoadClearDisposesAnOwnerlessHeroOnce()
    {
        // Package 5 fold. A load clear of the hero registry disposes an ownerless hero once.
        // The same clear used to release the hero and leave it alive.
        using DisposalWorld world = new();
        Hero hero = NewUnregisteredHero(unitId: 8_010);
        HeroControl control = world.Map.HeroControl;
        Assert.True(control.RegisterHero(hero));
        _ = hero.Release();
        Assert.Null(hero.Owner);
        Assert.True(hero.Registered);
        int destroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, hero))
            {
                destroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            TreeReader.ReadObject(
                new ObjectNode(className: null, slot: null),
                objectValue: control.Heroes,
                factory: new EnginePersistableFactory(EngineFixture.Engine));
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(hero.IsDisposed);
        Assert.Equal(1, destroyed);
        Assert.False(hero.Registered);
        Assert.Equal(-1, control.IndexOf(hero));
        Assert.Empty(control.Heroes);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroListClearDropsAnOwnerlessHeroAfterDispose()
    {
        // Package 5 fold. A list that alone holds an ownerless hero disposes it and drops the link.
        // A later release of that hero is rejected.
        using DisposalWorld world = new();
        using HeroList list = new(null) { Holder = EngineFixture.Engine };
        Hero hero = NewUnregisteredHero(unitId: 8_011);
        _ = list.AddChild(hero);
        Assert.Null(hero.Owner);
        Assert.False(hero.Registered);
        int destroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, hero))
            {
                destroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            list.Clear();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.True(hero.IsDisposed);
        Assert.Equal(1, destroyed);
        Assert.Empty(list.Heroes);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ResurrectHeroListDisposesNoDeadHero()
    {
        // Package 5 fold. The resurrect list holds dead heroes the registry still lists.
        // Disposing that list disposes none of them.
        using DisposalWorld world = new();
        (_, Hero hero) = world.PlaceHeroArmy(x: 1, y: 1, player: PlayerId.Player1);
        Assert.True(hero.Registered);
        hero.Killed();
        Assert.True(hero.HeroStatus.Contains(HeroStatuses.Died));
        Assert.Null(hero.Owner);
        Assert.False(hero.IsDisposed);
        Assert.True(hero.Registered);
        HeroList resurrect = new(null) { Holder = EngineFixture.Engine };
        bool ended = false;
        try
        {
            world.Map.HeroControl.ListDeadHeroes(resurrect);
            Assert.True(resurrect.IndexOfChild(hero) >= 0);
            ended = true;
            resurrect.Dispose();
            Assert.False(hero.IsDisposed);
            Assert.False(hero.IsRetired);
            Assert.True(hero.Registered);
            Assert.True(world.Map.HeroControl.IndexOf(hero) >= 0);
            Assert.Empty(resurrect.Heroes);
        }
        finally
        {
            if (!ended)
            {
                resurrect.Dispose();
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void SummonSpellTokenEventRetiresWhenNoHexAcceptsTheSummon()
    {
        // Package 5. A summon that no hex accepts leaves play inside the spell. The source army is full
        // and every other hex belongs to another player, so Place returns no army.
        using DisposalWorld world = new();
        (Army source, Unit caster) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player2);
        while (source.Units.Count < source.MaxSize())
        {
            _ = world.AddUnitToArmy(source, player: PlayerId.Player2);
        }

        Assert.Equal(8, source.Units.Count);
        for (int x = 0; x < 5; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                if (x == 2 && y == 2)
                {
                    continue;
                }

                _ = world.PlaceUnitArmy(x, y, player: PlayerId.Player1);
            }
        }

        Unit? summoned = null;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (summoned is null && e.Troop is Unit unit && !ReferenceEquals(unit, caster))
            {
                summoned = unit;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        SummonSpellTokenEvent spell = new(null) { Holder = EngineFixture.Engine };
        spell.Initialize(SpellId.DispelMagic, playerIndex: PlayerId.Player2, sourceId: caster.UnitId, mana: 0);
        spell.UnitIndices.Items.Add(0);
        try
        {
            _ = spell.Process(caster, executeCount: 0);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = spell.Release();
        }

        Assert.NotNull(summoned);
        Assert.True(summoned.IsRetired);
        Assert.True(summoned.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void SummonSpellTokenEventRetiresAPlacedUnitBeyondRadiusTwo()
    {
        // Package 5 fold. Place finds the one open hex and the radius is past 2, so the summon leaves play.
        // The placed unit takes the caster player. A place that returns no army leaves the unit independent.
        using DisposalWorld world = new();
        (Army source, Unit caster) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player2);
        while (source.Units.Count < source.MaxSize())
        {
            _ = world.AddUnitToArmy(source, player: PlayerId.Player2);
        }

        Assert.Equal(8, source.Units.Count);
        for (int x = 0; x < 5; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                if ((x == 1 && y == 1) || (x == 3 && y == 3))
                {
                    continue;
                }

                _ = world.PlaceUnitArmy(x, y, player: PlayerId.Player1);
            }
        }

        Assert.Null(world.Field(3, 3).GetArmyHexSprite());
        Unit? summoned = null;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (summoned is null && e.Troop is Unit unit && !ReferenceEquals(unit, caster) && unit.Player == PlayerId.Player2)
            {
                summoned = unit;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        SummonSpellTokenEvent spell = new(null) { Holder = EngineFixture.Engine };
        spell.Initialize(SpellId.DispelMagic, playerIndex: PlayerId.Player2, sourceId: caster.UnitId, mana: 0);
        spell.UnitIndices.Items.Add(0);
        try
        {
            _ = spell.Process(caster, executeCount: 0);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = spell.Release();
        }

        Assert.NotNull(summoned);
        Assert.Equal(PlayerId.Player2, summoned.Player);
        Assert.True(summoned.IsRetired);
        Assert.True(summoned.IsDisposed);
        Assert.Null(summoned.Group);
        Assert.Equal(-1, source.Units.IndexOf(summoned));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void DisbandUnitTokenEventRetiresWhenPlaceFindsNoHex()
    {
        // Package 5. Disband of an independent unit with nowhere to stand retires it. A UnitUserList
        // pin defers the dispose until the list lets go.
        using DisposalWorld world = new();
        (Army host, Unit keeper) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        for (int x = 0; x < 5; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                if (x == 2 && y == 2)
                {
                    continue;
                }

                _ = world.PlaceUnitArmy(x, y, player: PlayerId.Player1);
            }
        }

        Unit independent = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            UnitId = 7_001,
        };
        independent.SetUnitResource(keeper.UnitResource);
        // JoinInPlay copies the army player. The property write puts Independent back without SetPlayer,
        // and the second unit forces the place branch. Every hex already belongs to Player1.
        world.JoinCounted(host, troop: independent);
        independent.Player = PlayerId.Independent;
        using UnitUserList hold = new(null) { Holder = EngineFixture.Engine };
        Assert.True(hold.AddUnit(independent));
        DisbandUnitTokenEvent tokenEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 7_001,
            Player = PlayerId.Independent,
        };

        try
        {
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(tokenEvent);
            Assert.Equal(ExecuteResult.Done, result);
            Assert.True(independent.IsRetired);
            Assert.False(independent.IsDisposed);
        }
        finally
        {
            _ = tokenEvent.Release();
        }

        hold.Clear();
        Assert.True(independent.IsDisposed);
        AssertDisposedTroopThrowsOnUse(independent, army: host);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void DisbandUnitTokenEventLeavesASingleUnitArmyWithNoSpriteInPlay()
    {
        // Package 5 fold. One unit, no structure and no army sprite, takes the independent branch.
        // The army keeps the unit. Retiring it here used to remove a troop that was still in play.
        using DisposalWorld world = new();
        Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        MapField field = world.Field(1, 1);
        army.Location = field.Location;
        army.Status |= ArmyStatuses.Activated;
        _ = world.Map.Players[PlayerId.Player1].Armies.AddChild(army);
        Unit unit = world.AddUnitToArmy(army, player: PlayerId.Player1);
        Assert.Equal(1, army.Count);
        Assert.Null(field.GetArmyHexSprite());
        Assert.Null(army.GetArmyHexSprite());
        DisbandUnitTokenEvent tokenEvent = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = unit.UnitId,
            Player = PlayerId.Player1,
        };

        try
        {
            ExecuteResult result = world.Map.TokenManager.TokenExecutor.ExecuteTokenEvent(tokenEvent);
            Assert.Equal(ExecuteResult.Done, result);
        }
        finally
        {
            _ = tokenEvent.Release();
        }

        Assert.False(unit.IsRetired);
        Assert.False(unit.IsDisposed);
        Assert.Same(army, unit.Owner);
        Assert.Equal(PlayerId.Independent, army.Player);
        Assert.Equal(PlayerId.Independent, unit.Player);
        Assert.Equal(1, army.Count);
    }

    [Fact]
    public void PlaceScanAreaPlacesTheTroopOnTheNextHexWhenTheFirstHexFails()
    {
        // Package 5 fold 2. The first hex accepts the troop and then PlaceHex fails. The troop
        // leaves that temporary army before the sprite is disposed, and the next hex places it.
        using DisposalWorld world = new();
        UnitResource resource = WalkingResource();
        FailFirstHexUnit unit = new()
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
            UnitId = 8_100,
        };
        unit.SetUnitResource(resource);
        unit.SetHitPoints(5);
        unit.SetMovePoints(16);

        ArmyHexSprite? sprite = unit.Place(2, 2, L: 0, player: PlayerId.Player1, mode: UnitPlaceModes.ScanArea);

        Assert.NotNull(sprite);
        Assert.False(unit.IsDisposed);
        Assert.False(unit.IsRetired);
        Assert.True(sprite.HexX != 2 || sprite.HexY != 2);
        Assert.Same(sprite.Army, unit.Owner);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void DropUnitEndsTheUnitWhenTheHexRefusesIt()
    {
        // Package 5 fold 2. An editor drop whose hex is off the map used to release the new unit
        // and leave it alive. The creator's hold ends that unit.
        using DisposalWorld world = new();
        UnitResource resource = WalkingResource();
        int ended = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (e.Troop is Unit)
            {
                ended += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            bool placed = resource.DropUnit(hexX: -1, hexY: -1, hexLevel: 0);
            Assert.False(placed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, ended);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void MasterySpellCastEndsTheUnitWhenNoHexAcceptsIt()
    {
        // Package 5 fold 2. Mastery creates a unit and places it with a scan. No hex accepts it,
        // so the creator's hold ends the unit.
        using DisposalWorld world = new();
        FillMasteryResource(world);
        for (int x = 0; x < 5; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                world.Field(x, y).SetTerrain(TerrainType.Border);
            }
        }

        int ended = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (e.Troop is Unit)
            {
                ended += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        LifeMasteryPlace place = new(null!) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        try
        {
            place.MasterySpellCast(PlayerId.Player1, sphere: MagicSphere.Life);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            place.Dispose();
        }

        Assert.Equal(1, ended);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ExecuteSelectionEndsCopiesNoHexAccepts()
    {
        // Package 5 fold 2. A transferred unit and hero that find no hex used to survive the
        // release. The creator's hold ends both, and the item the hero copy accepted ends with it.
        using DisposalWorld world = new();
        for (int x = 0; x < 5; x++)
        {
            for (int y = 0; y < 5; y++)
            {
                world.Field(x, y).SetTerrain(TerrainType.Border);
            }
        }

        using Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player2 };
        Leader leader = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player2, HeroName = "Transfer", UnitId = -1 };
        leader.SetHeroResourceIndex(0);
        leader.SetOwner(army);
        army.Location = new MapCoordinate(2, 2, 0);
        army.Status |= ArmyStatuses.Activated;
        world.Map.Players[PlayerId.Player2].Leader = leader;
        Assert.Same(army, leader.Owner);
        MapCoordinate leaderLocation = leader.GetLocation();
        Assert.Equal(2, leaderLocation.X);
        Assert.Equal(2, leaderLocation.Y);
        Assert.Equal(0, leaderLocation.MapLevel);

        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredCampaign = !EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredCampaign)
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }

        EngineFixture.Engine.NewCampaign(campaignClass.ClassId);
        Unit? endedUnit = null;
        Hero? endedHero = null;
        Item? copiedItem = null;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (e.Troop is Hero hero)
            {
                endedHero = hero;
                for (int positionOrdinal = (int)HeroItemPosition.AttackSlot; positionOrdinal <= (int)HeroItemPosition.RightRingSlot; positionOrdinal++)
                {
                    Item? worn = hero.HeroItems.GetPositionItem((HeroItemPosition)positionOrdinal);
                    if (worn is not null)
                    {
                        copiedItem = worn;
                    }
                }
            }
            else if (e.Troop is Unit unit)
            {
                endedUnit = unit;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            CampaignTransferSettings transfer = EngineFixture.Engine.Campaign!.TransferSettings;
            Unit source = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player2, UnitId = 8_200 };
            source.SetUnitResource(WalkingResource());
            source.SetHitPoints(5);
            source.SetMovePoints(16);
            Assert.True(transfer.Units.AddUnit(source));
            transfer.SelectedUnits.Add(0);

            Hero sourceHero = NewUnregisteredHero(unitId: 8_201);
            Assert.True(sourceHero.ExpandAbility(AbilityId.Walking));
            sourceHero.SetHitPoints(5);
            sourceHero.SetMovePoints(16);
            _ = transfer.Heroes.AddChild(sourceHero);
            transfer.SelectedHeroes.Add(0);
            Item sourceItem = new(null) { Holder = EngineFixture.Engine, ItemType = ItemType.Head, Name = "Transfer helm", ItemId = sourceHero.UnitId };
            sourceItem.SetOwner(transfer.Items);
            transfer.SelectedItems.Add(0);

            transfer.ExecuteSelection();

            Assert.NotNull(endedUnit);
            Assert.True(endedUnit.IsDisposed);
            Assert.True(endedUnit.IsRetired);
            Assert.False(source.IsDisposed);
            Assert.NotNull(endedHero);
            Assert.True(endedHero.IsDisposed);
            Assert.True(endedHero.IsRetired);
            Assert.False(sourceHero.IsDisposed);
            Assert.NotNull(copiedItem);
            Assert.True(copiedItem.IsDisposed);
            Assert.False(sourceItem.IsDisposed);
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            world.Map.Players[PlayerId.Player2].Leader = null;
            EngineFixture.Engine.CloseCampaign();
            if (registeredCampaign)
            {
                EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            }
        }
    }

    [Fact]
    public void CampaignTransferSettingsDisposesANonScopeLeaderItHolds()
    {
        // Package 5 fold 2. The settings own the leader they are handed. Clear and a replacing
        // SetLeader dispose a non-scope leader. A scope leader still ends at DiscardScope.
        using DisposalWorld world = new();
        using CampaignTransferSettings settings = new(null) { Holder = EngineFixture.Engine };
        Leader first = new(null) { Holder = EngineFixture.Engine, HeroName = "First" };
        first.SetHeroResourceIndex(0);
        Leader second = new(null) { Holder = EngineFixture.Engine, HeroName = "Second" };
        second.SetHeroResourceIndex(0);
        Leader scope = new(null) { Holder = EngineFixture.Engine, HeroName = "Scope" };
        scope.SetHeroResourceIndex(0);
        scope.MarkScopeTemporary();

        settings.SetLeader(first);
        settings.SetLeader(second);
        Assert.True(first.IsDisposed);
        Assert.False(second.IsDisposed);

        settings.SetLeader(scope);
        Assert.True(second.IsDisposed);
        Assert.False(scope.IsDisposed);
        Assert.False(scope.IsRetired);

        settings.Clear();
        Assert.True(scope.IsDisposed);
        Assert.False(scope.IsRetired);
        Assert.Null(settings.Leader);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CampaignJoinDialogDisposesALeaderItKeptAndLeavesOneItHandedOver()
    {
        // Package 5 fold 2. The dialog disposes a leader it still holds. A leader it handed to
        // the campaign settings stays for those settings to end.
        using DisposalWorld world = new();
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredCampaign = !EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredCampaign)
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }

        EngineFixture.Engine.NewCampaign(campaignClass.ClassId);
        try
        {
            UIContext ui = new(EngineFixture.Engine);
            CampaignJoinDialog keptDialog = new(ui);
            keptDialog.CampaignJoinDialogCreate();
            Leader kept = keptDialog.Leader;
            keptDialog.CampaignJoinDialogDestroy();
            Assert.True(kept.IsDisposed);

            CampaignJoinDialog handedDialog = new(ui);
            handedDialog.CampaignJoinDialogCreate();
            Leader handed = handedDialog.Leader;
            EngineFixture.Engine.Campaign!.TransferSettings.SetLeader(handed);
            handedDialog.CampaignJoinDialogDestroy();
            Assert.False(handed.IsDisposed);
            Assert.Same(handed, EngineFixture.Engine.Campaign.TransferSettings.Leader);
            EngineFixture.Engine.Campaign.TransferSettings.Clear();
            Assert.True(handed.IsDisposed);
            Assert.Null(EngineFixture.Engine.Campaign.TransferSettings.Leader);
        }
        finally
        {
            EngineFixture.Engine.CloseCampaign();
            if (registeredCampaign)
            {
                EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CampaignJoinDialogSecondDefaultHandOverKeepsBothLeadersLive()
    {
        // Package 5 fold 3. One dialog, a default hand-over, a settings clear, a reset, and a
        // second default hand-over. Both leaders are live at the end. The original holds the
        // one leader from the dialog create and again from the settings AddRef, so a settings
        // release leaves the dialog's hold. The port gives each leader one owner.
        using DisposalWorld world = new();
        EngineClass campaignClass = EngineClass.Of<WorldMapCampaign>();
        bool registeredCampaign = !EngineFixture.Engine.ClassTable.ContainsKey(campaignClass.ClassId);
        if (registeredCampaign)
        {
            EngineFixture.Engine.RegisterEngineClasses([campaignClass]);
        }

        EngineFixture.Engine.NewCampaign(campaignClass.ClassId);
        UIContext ui = new(EngineFixture.Engine);
        CampaignJoinDialog dialog = new(ui);
        try
        {
            dialog.CampaignJoinDialogCreate();
            PrepareCampaignJoinReset(ui, dialog);
            CampaignTransferSettings settings = EngineFixture.Engine.Campaign!.TransferSettings;
            dialog.HandOverDefaultLeader();
            Leader handed = settings.Leader!;
            settings.Clear();
            Assert.True(handed.IsDisposed);
            dialog.ResetCampaignJoin();
            Assert.False(dialog.Leader.IsDisposed);
            dialog.HandOverDefaultLeader();
            Assert.NotNull(settings.Leader);
            Assert.False(settings.Leader.IsDisposed);
            Assert.False(dialog.Leader.IsDisposed);
            Assert.NotSame(settings.Leader, dialog.Leader);
        }
        finally
        {
            if (dialog.Leader is not null && !dialog.Leader.IsDisposed && !ReferenceEquals(dialog.Leader, EngineFixture.Engine.Campaign?.TransferSettings.Leader))
            {
                dialog.Leader.Dispose();
            }

            EngineFixture.Engine.Campaign?.TransferSettings.Clear();
            EngineFixture.Engine.CloseCampaign();
            if (registeredCampaign)
            {
                EngineFixture.Engine.UnregisterEngineClasses([campaignClass]);
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void LiveHolderTestEndsATroopTheClearingListAloneHoldsAndDefersDisposeWhileAPinIsOpen()
    {
        // Package 5 fold 2. One holder test for HeroList.Clear, HeroControl.Dispose and the
        // Leader.Activate catch. The list being cleared is not a holder. An open operation pin
        // defers the dispose until that pin ends. An army that still owns the hero keeps it.
        using DisposalWorld world = new();
        using HeroList list = new(null!) { Holder = EngineFixture.Engine };
        using Army army = new(null) { Holder = EngineFixture.Engine, Player = PlayerId.Player1 };
        Hero kept = NewUnregisteredHero(unitId: 8_020);
        _ = list.AddChild(kept);
        kept.SetOwner(army);
        Assert.Same(army, kept.Owner);
        Assert.True(list.IndexOfChild(kept) >= 0);

        Hero listed = NewUnregisteredHero(unitId: 8_021);
        _ = list.AddChild(listed);
        MethodInfo setOwner = typeof(EngineObject).GetMethod(
            "SetOwnerWithoutNotify",
            bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!;
        _ = setOwner.Invoke(listed, parameters: [list]);
        Assert.Same(list, listed.Owner);
        using (listed.PinOperation())
        {
            list.Clear();
            Assert.True(listed.IsRetired);
            Assert.False(listed.IsDisposed);
            Assert.False(kept.IsDisposed);
            Assert.False(kept.IsRetired);
            Assert.Same(army, kept.Owner);
        }

        Assert.True(listed.IsDisposed);
        Assert.False(kept.IsDisposed);

        Hero controlHero = NewUnregisteredHero(unitId: 8_022);
        HeroControl control = new(null) { Holder = EngineFixture.Engine };
        Assert.True(control.RegisterHero(controlHero));
        using (controlHero.PinOperation())
        {
            control.Dispose();
            Assert.True(controlHero.IsRetired);
            Assert.False(controlHero.IsDisposed);
            Assert.False(controlHero.Registered);
        }

        Assert.True(controlHero.IsDisposed);

        using Army throwArmy = new(null) { Holder = EngineFixture.Engine };
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "PinnedThrow",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        Assert.True(throwArmy.AddUnit(leader));
        _ = leader.Release();
        HeroControl heroControl = world.Map.HeroControl!;
        void OnChanged(object? sender, EventArgs e)
        {
            if (!leader.Registered)
            {
                throw new InvalidOperationException("UnregisterHero changed.");
            }
        }

        heroControl.Changed += OnChanged;
        try
        {
            using (leader.PinOperation())
            {
                InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
                Assert.Equal("UnregisterHero changed.", error.Message);
                Assert.True(leader.IsRetired);
                Assert.False(leader.IsDisposed);
                Assert.Null(leader.Owner);
            }

            Assert.True(leader.IsDisposed);
        }
        finally
        {
            heroControl.Changed -= OnChanged;
            if (!leader.IsDisposed)
            {
                leader.Dispose();
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void HeroLibraryListingKeepsALeaderTheActivateCatchWouldRetire()
    {
        // Package 5 fold 3. A leader listed on the engine pack's system library, with no owner,
        // survives the Leader.Activate missing-player catch when unregister throws. The library
        // listing is a live holder. The list being cleared is null, so every library counts.
        using DisposalWorld world = new();
        HeroLibrary library = EngineFixture.Engine.GamePack.HeroLibraries.SystemLibrary;
        Leader leader = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            HeroName = "LibraryListed",
        };
        leader.SetHeroResourceIndex(0);
        _ = typeof(Hero).GetProperty(nameof(Hero.Race))!.GetSetMethod(nonPublic: true)!.Invoke(leader, parameters: [99]);
        int index = library.AddChild(leader);
        Assert.True(index >= 0);
        Assert.Null(leader.Owner);
        Assert.True(library.IndexOfChild(leader) >= 0);

        HeroControl heroControl = world.Map.HeroControl!;
        void OnChanged(object? sender, EventArgs e)
        {
            if (!leader.Registered)
            {
                throw new InvalidOperationException("UnregisterHero changed.");
            }
        }

        heroControl.Changed += OnChanged;
        try
        {
            using (leader.PinOperation())
            {
                InvalidOperationException error = Assert.Throws<InvalidOperationException>(leader.Activate);
                Assert.Equal("UnregisterHero changed.", error.Message);
                Assert.False(leader.IsRetired);
                Assert.False(leader.IsDisposed);
                Assert.Null(leader.Owner);
                Assert.True(library.IndexOfChild(leader) >= 0);
            }

            Assert.False(leader.IsRetired);
            Assert.False(leader.IsDisposed);
        }
        finally
        {
            heroControl.Changed -= OnChanged;
            if (library.IndexOfChild(leader) >= 0)
            {
                _ = leader.IsDisposed ? library.DropChild(leader) : library.RemoveChild(leader);
            }

            if (!leader.IsDisposed)
            {
                leader.Dispose();
            }
        }

        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void CombatPredictorPruneResetsCachedSuperiorityAndEfficiency()
    {
        // Package 4 entry item 3: a prune that removes a slot clears the cached superiority and
        // efficiency, so the next GetSuperiority or GetEfficiency does not count the departed unit.
        using DisposalWorld world = new();
        (Army attackerArmy, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit departing) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        using CombatPredictor predictor = new(attackerArmy);
        predictor.AddUnit(keeper);
        predictor.AddOpponent(departing, behindWall: 0);
        _ = predictor.Execute();
        _ = predictor.GetSuperiority();
        _ = predictor.GetEfficiency();
        Assert.NotEqual(-1, PredictorCache(predictor, name: "_superiority"));
        Assert.NotEqual(-1, PredictorCache(predictor, name: "_efficiency"));

        using UnitUserList pinned = new(null) { Holder = EngineFixture.Engine };
        _ = pinned.AddUnit(departing);
        departing.Retire();
        predictor.PruneDepartedUnits();
        Assert.Equal(-1, PredictorCache(predictor, name: "_superiority"));
        Assert.Equal(-1, PredictorCache(predictor, name: "_efficiency"));
        Assert.Empty(predictor.Sides[1]);

        pinned.Clear();
        Assert.True(departing.IsDisposed);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void WorldTeardownWithALiveBattleRetiresOnlyTheTroopsTheBattleHoldsLast()
    {
        // Watch list item 3: a world torn down with an executing battle finalizes the battle first,
        // while the map content still exists. Survivors return to map armies on the counted path.
        // Only the battle death and the logbook copies retire.
        DisposalWorld world = new();
        try
        {
            DeclareWar(world);
            (_, Unit attacker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
            (Army defenderArmy, Unit survivor) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
            Unit killed = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

            Battle battle = world.Map.CreateCombat(FastBattle.ClassId);
            Assert.True(battle.Setup(
                attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
                attackerRelation: 0,
                attackerX: 1,
                attackerY: 1,
                attackerL: 0,
                defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
                defenderRelation: 0,
                x: 2,
                y: 1,
                L: 0,
                logActions: true));
            battle.AddAdjacentArmies();
            battle.Initialize();
            battle.Activate();
            List<Troop> copies = BattleTroops(battle.Logbook!.InitialData);
            Assert.Equal(3, copies.Count);
            // While the battle is active, every troop belongs to its party army, not to its map army.
            foreach (Unit alive in (Unit[])[attacker, survivor])
            {
                Army owner = Assert.IsType<Army>(alive.Owner);
                Assert.Null(owner.Owner);
            }

            FindCombatUnit(battle, troop: killed)!.DestroyObject();
            Assert.Null(killed.Owner);

            world.Dispose();

            Assert.True(killed.IsRetired);
            Assert.True(killed.IsDisposed);
            foreach (Troop copy in copies)
            {
                Assert.True(copy.IsRetired);
                Assert.True(copy.IsDisposed);
            }

            // The battle placed the survivors back on map armies before the map content went, so
            // they never left play at a battle unit and stay on the counted path.
            foreach (Unit alive in (Unit[])[attacker, survivor])
            {
                Assert.False(alive.IsRetired);
                Assert.False(alive.IsHeldByBattle);
            }
        }
        finally
        {
            world.Dispose();
        }
    }

    [Fact]
    public void AnimateDeadOnADestroyedUnitRetiresTheCorpseAtTheSwapAndTheRisenTroopAtFinalize()
    {
        // Package 4 fold: a real AnimateDead action on a destroyed unit retires the corpse at the
        // swap and disposes it once there. The risen troop carries CombatResurrected and leaves
        // play when Finalize disposes its unit.
        using DisposalWorld world = new();
        DeclareWar(world);
        EnsureUnitResource(201);
        EngineFixture.Engine.GamePack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(
            AbilityId.CombatResurrected,
            name: "CombatResurrected",
            selectionTypes: AbilitySelectionTypes.Unit,
            engine: EngineFixture.Engine));
        (Army attackerArmy, Unit caster) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (Army defenderArmy, Unit corpse) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Unit keeper = world.AddUnitToArmy(defenderArmy, player: PlayerId.Player2);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatUnit sourceUnit = FindCombatUnit(battle, troop: caster)!;
        CombatUnit corpseUnit = FindCombatUnit(battle, troop: corpse)!;
        corpseUnit.DestroyObject();
        Assert.True(corpseUnit.Status.Contains(CombatObjectStatuses.Destroyed));
        Assert.False(corpse.IsRetired);
        Assert.False(corpse.IsDisposed);

        int corpseDestroyed = 0;
        int risenDestroyed = 0;
        Unit? risen = null;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, corpse))
            {
                corpseDestroyed += 1;
            }
            else if (risen is not null && ReferenceEquals(e.Troop, risen))
            {
                risenDestroyed += 1;
            }
        }

        using AnimateDead spell = new(null, holder: EngineFixture.Engine);
        CombatAction created = spell.CreateCombatAction(sourceUnit, target: corpseUnit, chargeMana: false);
        AnimateDeadCombatAction action = Assert.IsType<AnimateDeadCombatAction>(created);
        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            battle.ExecuteCombatAction(action);
            risen = Assert.IsType<Unit>(corpseUnit.Troop);
            Assert.True(corpse.IsRetired);
            Assert.True(corpse.IsDisposed);
            Assert.Equal(1, corpseDestroyed);
            Assert.False(corpseUnit.Status.Contains(CombatObjectStatuses.Destroyed));
            Assert.Equal(sourceUnit.CombatPlayer, corpseUnit.CombatPlayer);
            Assert.Equal(PlayerId.Player1, risen.Player);
            Assert.True(risen.GetAbilityEnabled(AbilityId.CombatResurrected));
            Assert.False(risen.IsRetired);
            Assert.False(risen.IsDisposed);

            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
            _ = action.Release();
        }

        Assert.Equal(1, corpseDestroyed);
        Assert.True(risen!.IsRetired);
        Assert.True(risen.IsDisposed);
        Assert.Equal(1, risenDestroyed);
        Assert.False(keeper.IsDisposed);
        Assert.False(caster.IsDisposed);
        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(corpse, army: attackerArmy);
        AssertDisposedTroopThrowsOnUse(risen, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void PossessedTroopWithDecayDisposesWhenTheCombatDonePinExits()
    {
        // Package 4 fold: a possessed troop with Decay dies in TriggerCombatDone during Finalize.
        // SetUnit retires it while the trigger pin is still up, and that pin's exit disposes it once.
        using DisposalWorld world = new();
        DeclareWar(world);
        EnsureUnitResource(152);
        (Army attackerArmy, Unit possessor) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit possessed) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        Assert.True(possessor.ExpandAbility(AbilityId.Possess));
        possessor.SetExperience(4);

        using FastBattle battle = SetUpFastBattle(logActions: false);
        battle.Initialize();
        battle.Activate();
        CombatUnit sourceUnit = FindCombatUnit(battle, troop: possessor)!;
        CombatUnit targetUnit = FindCombatUnit(battle, troop: possessed)!;
        PossessCombatAction possession = new(null!) { Holder = EngineFixture.Engine };
        possession.Initialize(sourceId: sourceUnit.Id, targetId: targetUnit.Id, successful: true);
        possession.Execute(battle);
        _ = possession.Release();
        Assert.Same(possessed, sourceUnit.Troop);
        Assert.True(possessed.GetAbilityEnabled(AbilityId.Possessed));
        Assert.True(possessed.ExpandAbility(AbilityId.Decay));
        Assert.False(possessed.IsRetired);
        Assert.False(possessed.IsDisposed);

        int possessedDestroyed = 0;
        Troop? heldAtDisposal = null;
        bool retiredAtDisposal = false;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (!ReferenceEquals(e.Troop, possessed))
            {
                return;
            }

            possessedDestroyed += 1;
            heldAtDisposal = sourceUnit.Troop;
            retiredAtDisposal = possessed.IsRetired;
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, possessedDestroyed);
        Assert.True(retiredAtDisposal);
        Unit returned = Assert.IsType<Unit>(heldAtDisposal);
        Assert.NotSame(possessed, returned);
        Assert.True(possessed.IsRetired);
        Assert.True(possessed.IsDisposed);
        Assert.False(returned.IsDisposed);
        Assert.False(returned.IsRetired);
        _ = Assert.IsType<Army>(returned.Owner);
        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(possessed, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ExplorationCombatExecutedKeepsOneSurvivorAndDisposesTheKilledDefender()
    {
        // Package 4 fold: an exploration battle with one surviving and one killed independent
        // defender reaches CombatExecuted the way ExecuteSearch does. The survivor goes back to
        // the site under the caller's hold. The killed defender disposes once.
        using ExplorationSiteResource siteResource = new(null!) { Holder = EngineFixture.Engine };
        using DisposalWorld world = new();
        (Army attackerArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        ArmyHexSprite attackerSprite = world.Field(1, 1).GetArmyHexSprite()!;
        ExplorationSite site = new(null!) { Holder = EngineFixture.Engine };
        site.SetResource(siteResource);
        SetStoredHex(site, x: 2, y: 1);
        site.SetOwner(world.Field(2, 1));
        DefendersArmy defenders = site.GetDefenders();
        Unit survivor = AddIndependentDefender(defenders, unitId: 40);
        Unit killed = AddIndependentDefender(defenders, unitId: 41);
        Assert.Equal(2, defenders.Units.Count);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        site.SetupCombat(battle, army: attackerSprite);
        battle.LockExecuted();
        battle.Initialize();
        battle.Activate();
        Assert.Empty(defenders.Units);
        CombatUnit killedUnit = FindCombatUnit(battle, troop: killed)!;
        killedUnit.DestroyObject();
        Assert.Null(killed.Owner);
        Assert.False(killed.IsRetired);
        Assert.False(survivor.IsRetired);
        _ = Assert.IsType<Army>(survivor.Owner);
        Assert.NotSame(defenders, survivor.Owner);

        int killedDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, killed))
            {
                killedDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();
            Assert.Equal(1, killedDestroyed);
            Assert.True(killed.IsRetired);
            Assert.True(killed.IsDisposed);
            Assert.DoesNotContain(defenders.Units, troop => ReferenceEquals(troop, survivor));

            battle.UnlockExecuted();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, killedDestroyed);
        Assert.Same(defenders, survivor.Owner);
        Assert.Contains(defenders.Units, troop => ReferenceEquals(troop, survivor));
        Assert.False(survivor.IsRetired);
        Assert.False(survivor.IsDisposed);
        Assert.False(survivor.IsHeldByBattle);
        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(killed, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ExplorationCombatExecutedRetiresADefenderTheSiteArmyRefuses()
    {
        // Package 5 fold 3. CombatExecuted retires an independent survivor the defenders army
        // refuses. The army is filled to its maximum and marked activated, so AddUnit returns
        // false. The success path still returns a survivor that fits.
        using ExplorationSiteResource siteResource = new(null!) { Holder = EngineFixture.Engine };
        using DisposalWorld world = new();
        (Army attackerArmy, _) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        ArmyHexSprite attackerSprite = world.Field(1, 1).GetArmyHexSprite()!;
        ExplorationSite site = new(null!) { Holder = EngineFixture.Engine };
        site.SetResource(siteResource);
        SetStoredHex(site, x: 2, y: 1);
        site.SetOwner(world.Field(2, 1));
        DefendersArmy defenders = site.GetDefenders();
        Unit refused = AddIndependentDefender(defenders, unitId: 42);

        using FastBattle battle = new(null!) { Holder = EngineFixture.Engine };
        site.SetupCombat(battle, army: attackerSprite);
        battle.LockExecuted();
        battle.Initialize();
        battle.Activate();
        Assert.Empty(defenders.Units);
        Assert.False(refused.IsRetired);

        for (int i = 0; i < 8; i++)
        {
            _ = AddIndependentDefender(defenders, unitId: 50 + i);
        }

        defenders.Status |= ArmyStatuses.Activated;
        Assert.Equal(8, defenders.Units.Count);
        Assert.False(defenders.CanAddUnit(refused));

        int refusedDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, refused))
            {
                refusedDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            battle.Deactivate();
            battle.UpdateStatus();
            battle.Finalize();
            battle.UnlockExecuted();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, refusedDestroyed);
        Assert.True(refused.IsRetired);
        Assert.True(refused.IsDisposed);
        Assert.DoesNotContain(defenders.Units, troop => ReferenceEquals(troop, refused));
        Assert.Equal(8, defenders.Units.Count);
        battle.Dispose();
        AssertDisposedTroopThrowsOnUse(refused, army: attackerArmy);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void AddUnitSelectionRetiresATransporterTheActivatedArmyRefuses()
    {
        // Package 5 fold 4. CanAddUnitSelection's transporter branch tests capacity only.
        // An activated army on ice with ooze still refuses a sailing transporter. That cell's
        // swimming cost is -1 and its walking cost is 8. The walker in the same selection joins.
        // The refused boat ends with one destroyed notice. Town Gate merges a boat stack into
        // a garrison through this method.
        using DisposalWorld world = new();
        (Army destination, Unit garrison) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        MapField field = world.Field(2, 2);
        field.SetTerrain(TerrainType.Ice);
        field.OverlayType = OverlayType.Ooze;
        (Army source, Unit walker) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        Unit boat = CreateSailingTransporter(source, world);

        int terrain = field.TerrainNumber;
        int overlay = field.OverlayType.ToOriginal();
        Assert.True(boat.GetTransporter());
        Assert.Equal(MoveTypes.None, boat.GetMoveTypes() & MoveTypes.Walking);
        Assert.Equal(MoveTypes.Swimming, boat.GetMoveTypes() & MoveTypes.Swimming);
        Assert.False(boat.ValidTerrain(terrain, overlayType: overlay));
        Assert.True(walker.ValidTerrain(terrain, overlayType: overlay));
        Assert.False(destination.CanAddUnit(boat));
        Assert.True(destination.CanAddUnit(walker));
        Assert.Equal(AddUnitsResult.Ok, destination.CanAddUnitSelection(source.Units, selection: 255));

        int boatDestroyed = 0;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, boat))
            {
                boatDestroyed += 1;
            }
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            Assert.Equal(AddUnitsResult.Ok, destination.AddUnitSelection(source.Units, selection: 255));
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, boatDestroyed);
        Assert.True(boat.IsRetired);
        Assert.True(boat.IsDisposed);
        Assert.Same(destination, walker.Owner);
        Assert.False(walker.IsRetired);
        Assert.False(walker.IsDisposed);
        Assert.False(garrison.IsRetired);
        Assert.Contains(destination.Units, troop => ReferenceEquals(troop, walker));
        Assert.Contains(destination.Units, troop => ReferenceEquals(troop, garrison));
        Assert.DoesNotContain(destination.Units, troop => ReferenceEquals(troop, boat));
        // The source army lost both troops, so the sprite disposes that empty army.
        Assert.True(source.IsDisposed);
        AssertDisposedTroopThrowsOnUse(boat, army: destination);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    [Fact]
    public void ArmyValidateRetiresAPossessedReplacementTheArmyRefuses()
    {
        // Package 5 fold 4. Validate builds the resource 152 replacement after Killed removes
        // the dead troop. An activated army on water refuses that walker. The replacement ends
        // with one destroyed notice. The dead troop's own end is a separate notice.
        using DisposalWorld world = new();
        EnsureUnitResource(152);
        (Army army, Unit possessed) = world.PlaceUnitArmy(x: 2, y: 2, player: PlayerId.Player1);
        MapField field = world.Field(2, 2);
        field.SetTerrain(TerrainType.Water);
        Assert.True(possessed.ExpandAbility(AbilityId.Possessed));
        possessed.SetHitPoints(0);
        UnitResource replacementResource = EngineFixture.Engine.GamePack.UnitResources.GetUnitResource(152);
        Unit probe = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
            UnitId = 9_002,
        };
        probe.SetUnitResource(replacementResource);
        int terrain = field.TerrainNumber;
        int overlay = field.OverlayType.ToOriginal();
        Assert.False(probe.ValidTerrain(terrain, overlayType: overlay));
        Assert.False(army.CanAddUnit(probe));
        probe.RetireForLeavePlay();
        Assert.True(probe.IsRetired);
        Assert.True(probe.IsDisposed);

        int replacementDestroyed = 0;
        Unit? replacement = null;
        void OnUnitDestroyed(object? sender, TroopEventArgs e)
        {
            if (ReferenceEquals(e.Troop, possessed) || e.Troop is not Unit unit)
            {
                return;
            }

            replacementDestroyed += 1;
            replacement = unit;
        }

        world.Map.UnitDestroyed += OnUnitDestroyed;
        try
        {
            army.Validate();
        }
        finally
        {
            world.Map.UnitDestroyed -= OnUnitDestroyed;
        }

        Assert.Equal(1, replacementDestroyed);
        Assert.NotNull(replacement);
        Assert.True(replacement.IsRetired);
        Assert.True(replacement.IsDisposed);
        Assert.True(possessed.IsRetired);
        Assert.True(possessed.IsDisposed);
        // The last unit left a live map army, so the sprite disposes the army. The replacement
        // is not a member of that disposed army.
        Assert.True(army.IsDisposed);
        AssertDisposedTroopThrowsOnUse(replacement, army: army);
        AssertDisposedTroopThrowsOnUse(possessed, army: army);
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    private static Unit CreateSailingTransporter(Army source, DisposalWorld world)
    {
        EngineFixture.Engine.GamePack.AbilityControl.RegisterAbility(PassiveAbilities.CreateMovementAbility(
            AbilityId.Sailing,
            name: "Sailing",
            moveTypes: MoveTypes.Swimming,
            engine: EngineFixture.Engine));
        UnitResource resource = new(null)
        {
            Holder = EngineFixture.Engine,
            Level = 1,
            Race = -1,
        };
        AbilityOwner abilities = resource.Abilities[(int)Unit.Rank.None];
        Assert.True(abilities.ExpandAbility(AbilityId.Sailing));
        for (int level = 0; level < 4; level++)
        {
            Assert.True(abilities.ExpandAbility(AbilityId.Transport));
        }

        Assert.Equal(4, resource.GetTransportCapacity());
        Unit boat = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
            UnitId = 9_001,
        };
        boat.SetUnitResource(resource);
        boat.SetHitPoints(5);
        boat.SetMovePoints(16);
        world.JoinCounted(source, troop: boat);
        return boat;
    }

    private static void PrepareCampaignJoinReset(UIContext ui, CampaignJoinDialog dialog)
    {
        Panel characterPanel = new(null);
        Panel leaderPanel = new(null);
        UserDrawBox scrollView = new(null!);
        Window mainWindow = new(null);
        typeof(CampaignJoinDialog).GetProperty(nameof(CampaignJoinDialog.CharacterGenerationPanel))!.SetValue(dialog, value: characterPanel);
        typeof(CampaignJoinDialog).GetProperty(nameof(CampaignJoinDialog.LeaderTypePanel))!.SetValue(dialog, value: leaderPanel);
        typeof(CampaignJoinDialog).GetProperty(nameof(CampaignJoinDialog.ScrollTextView))!.SetValue(dialog, value: scrollView);
        TitleWindow title = new(ui);
        typeof(TitleWindow).GetProperty(nameof(TitleWindow.MainWindow))!.SetValue(title, value: mainWindow);
        _ = ui.Add(title);
    }

    private static Unit AddIndependentDefender(DefendersArmy defenders, int unitId)
    {
        Unit unit = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Independent,
            UnitId = unitId,
        };
        unit.SetUnitResource(EngineFixture.Engine.GamePack.UnitResources.GetUnitResource(0));
        unit.SetHitPoints(5);
        unit.SetMovePoints(16);
        Assert.True(defenders.AddUnit(unit));
        _ = unit.Release();
        return unit;
    }

    private static void EnsureUnitResource(int index)
    {
        UnitResourceList resources = EngineFixture.Engine.GamePack.UnitResources;
        while (resources.Count <= index)
        {
            UnitResource added = new(null)
            {
                Holder = EngineFixture.Engine,
                Level = 1,
                Race = -1,
            };
            added.SetOwner(resources);
        }

        UnitResource resource = resources.GetUnitResource(index);
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
    }

    private static void SetStoredHex(ExplorationSite site, int x, int y)
    {
        PropertyInfo? hexX = typeof(MultiHexMapObject).GetProperty(
            "StoredHexX",
            bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        PropertyInfo? hexY = typeof(MultiHexMapObject).GetProperty(
            "StoredHexY",
            bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.NotNull(hexX);
        Assert.NotNull(hexY);
        hexX.SetValue(site, value: x);
        hexY.SetValue(site, value: y);
    }

    private static void DeclareWar(DisposalWorld world)
    {
        world.Map.Players[PlayerId.Player1].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player2, value: DiplomaticRelation.War);
        world.Map.Players[PlayerId.Player2].DiplomaticRelations.SetDiplomaticRelation(PlayerId.Player1, value: DiplomaticRelation.War);
    }

    // A fast battle at (2, 1) with Player1 attacking from (1, 1), and every adjacent army added.
    private static FastBattle SetUpFastBattle(bool logActions)
    {
        FastBattle battle = new(null) { Holder = EngineFixture.Engine };
        Assert.True(battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player1),
            attackerRelation: 0,
            attackerX: 1,
            attackerY: 1,
            attackerL: 0,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(PlayerId.Player2),
            defenderRelation: 0,
            x: 2,
            y: 1,
            L: 0,
            logActions: logActions));
        battle.AddAdjacentArmies();
        return battle;
    }

    private static List<Troop> BattleTroops(CombatData data)
    {
        List<Troop> troops = [];
        for (int i = 0; i < data.GetCount(); i++)
        {
            if (data.GetObjects(i) is CombatUnit { Troop: { } troop })
            {
                troops.Add(troop);
            }
        }

        return troops;
    }

    private static NormalAIGroup OpenGroup(PlayerId player) => new(null)
    {
        Holder = EngineFixture.Engine,
        Player = player,
    };

    // The group's own last release disposes it from inside Clear. The extra hold lets Clear finish,
    // and the matching release disposes the empty group once.
    private static void ClearHeldGroup(NormalAIGroup group)
    {
        _ = group.AddRef();
        group.Clear();
        _ = group.Release();
    }

    private static UnitResource WalkingResource()
    {
        UnitResource resource = new(null) { Holder = EngineFixture.Engine };
        _ = resource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
        return resource;
    }

    private static void FillMasteryResource(DisposalWorld world)
    {
        Assert.NotNull(world.Map);
        UnitResourceList list = EngineFixture.Engine.GamePack.UnitResources;
        while (list.Count <= 216)
        {
            UnitResource added = new(null) { Holder = EngineFixture.Engine };
            if (list.Count == 216)
            {
                _ = added.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Walking);
            }

            added.SetOwner(list);
        }
    }

    private static Hero NewUnregisteredHero(int unitId)
    {
        Hero hero = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = PlayerId.Player1,
            UnitId = unitId,
            HeroName = "GroupedHero",
        };
        hero.SetHeroResourceIndex(0);
        return hero;
    }

    private static int OperationPins(Troop troop)
    {
        FieldInfo? field = typeof(Troop).GetField("_operationPins", bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return (int)field.GetValue(troop)!;
    }

    private static int PredictorCache(CombatPredictor predictor, string name)
    {
        FieldInfo? field = typeof(CombatPredictor).GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return (int)field.GetValue(predictor)!;
    }

    [Fact]
    public void CombatPredictorAddUnitRefusesARetiredTroop()
    {
        // Package 4 entry item 5: a retired troop is gone for the AI, so AddUnit adds no slot and
        // no strength for it. A disposed troop still throws on its strength read.
        using DisposalWorld world = new();
        (Army attackerArmy, Unit keeper) = world.PlaceUnitArmy(x: 1, y: 1, player: PlayerId.Player1);
        (_, Unit departing) = world.PlaceUnitArmy(x: 2, y: 1, player: PlayerId.Player2);
        using CombatPredictor predictor = new(attackerArmy);
        predictor.AddUnit(keeper);
        int[] strengthBefore = [.. predictor.Sides[1].Strength];

        using UnitUserList pinned = new(null) { Holder = EngineFixture.Engine };
        _ = pinned.AddUnit(departing);
        departing.Retire();
        Assert.Null(predictor.AddUnit(departing, side: 1, behindWall: 0));
        Assert.Empty(predictor.Sides[1]);
        Assert.Equal(strengthBefore, predictor.Sides[1].Strength);

        pinned.Clear();
        Assert.True(departing.IsDisposed);
        _ = Assert.Throws<ObjectDisposedException>(() => predictor.AddOpponent(departing, behindWall: 0));
        Assert.Empty(InvariantChecks.Check(world.Invariants));
    }

    private static int RecordedGate(CombatAction action)
    {
        FieldInfo? field = typeof(CombatAction).GetField(
            "_recordedGate",
            bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Convert.ToInt32(field.GetValue(action), provider: System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void SetMoveTargetSelectorState(AIMoveTargetSelector selector, int state)
    {
        FieldInfo? stateField = typeof(AIMoveTargetSelector).GetField(
            "_state",
            bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(stateField);
        stateField.SetValue(selector, value: state);
    }

    private static CombatUnit? FindCombatUnit(Battle battle, Troop troop)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit candidate && ReferenceEquals(candidate.Troop, troop))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IDisposable WithRecordingListener(List<string> failures) => TraceListenerRestore.Install(failures.Add);

    private sealed class ProbeDestroyedCallbackAbility : Ability
    {
        private readonly Action<CombatObject> _onDestroyed;

        internal ProbeDestroyedCallbackAbility(EngineObject holder, Action<CombatObject> onDestroyed) : base(null, holder: holder, abilityId: AbilityId.CauseFear)
        {
            SelectionTypes = AbilitySelectionTypes.None;
            _onDestroyed = onDestroyed;
        }

        public override void CombatObjectDestroyed(CombatObject combatObject) => _onDestroyed(combatObject);
    }

    // The first CanActivate call is the failed hex. The next call lets the scan place the troop.
    private sealed class FailFirstHexUnit : Unit
    {
        private int _activationChecks;

        public FailFirstHexUnit() : base(null)
        {
        }

        public override bool CanActivate()
        {
            _activationChecks += 1;
            return _activationChecks > 1;
        }
    }

    private sealed class LifeMasteryPlace(CustomNode owner) : ProductionPlace(owner)
    {
        public override MagicSphere GetMagicSphere() => MagicSphere.Life;

        // Stored hex 0,0 is border in this test. HexLevel otherwise requires an owner.
        public override sbyte HexLevel => 0;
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
            EngineWalk.Walk<ITurnCycle>(
                disposed,
                notice: ITurnCycle.CompleteTurnStartNotice,
                before: static receiver => receiver.CompleteTurnStartBeforeChildren(null),
                after: static receiver => receiver.CompleteTurnStartAfterChildren(null));
        });
        _ = Assert.Throws<ObjectDisposedException>(() =>
        {
            using Troop.OperationPin pin = disposed.PinOperation();
        });
        _ = Assert.Throws<ObjectDisposedException>(disposed.Retire);
    }

    private sealed class DisposalWorld : IDisposable
    {
        private readonly IDisposable? _packScope;
        private readonly IDisposable? _mapScope;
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
            _previousSettings = RtlHost.Settings;
            _previousRegistry = EngineFixture.Engine.Registry;
            try
            {
                AudioHost.SoundSystem = null;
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
                _ = _pack.UnitGraphicsResources.AddChild(unitGraphics);
                _heroResourceIndex = _pack.HeroResources.AddChild(_heroResource);
                _pack.AbilityControl.RegisterAbility(PassiveAbilities.CreateMovementAbility(AbilityId.Walking, name: "Walking", moveTypes: MoveTypes.Walking, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new LeadershipAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new TransportAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new VisionAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.TrueVision, name: "TrueVision", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new SpellCastingAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new SummonedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new CrusaderAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new DispelMagicAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new BlessedEnchantment(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new StunnedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new SeduceAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new SeducedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new DominateAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new DominatedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new CharmAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new CharmedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new DecayAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new PossessAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new PossessedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new HealingAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new EntangleAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new EntangledAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new WebAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new WebbedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new SlowEnchantmentAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new TurnUndeadAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new TurnedUndeadAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new BurningAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new PanickedAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(new HighPrayerBlessingAbility(null, holder: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Resurrected, name: "Resurrected", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Animated, name: "Animated", selectionTypes: AbilitySelectionTypes.Unit, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Cursed, name: "Cursed", selectionTypes: AbilitySelectionTypes.None, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.Vertigo, name: "Vertigo", selectionTypes: AbilitySelectionTypes.None, engine: EngineFixture.Engine));
                _pack.AbilityControl.RegisterAbility(AbilityRules.CreateEnhancementAbility(AbilityId.HolyFear, name: "HolyFear", selectionTypes: AbilitySelectionTypes.None, engine: EngineFixture.Engine));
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
                IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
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
                Map.TurnOrder.Add(0);
                Map.TurnOrder.Add(1);
                Map.TurnOrder.Add(2);
                PlayerCommunicationControl localComm = new(EngineFixture.Engine);
                _ = localComm.Setup(Map.Players.Count);
                _ = Map.PlayerCommunicator.ActivatePlayerCommunicationControl(localComm);
                localComm.Release();
                Map.TokenManager.Initialize(Map.PlayerCommunicator);
                Map.SetupPlayerControl(PlayMode.Turn, connection: PlayerConnectionType.Local);
                Map.Players.Update();
                Map.CurrentPlayer = PlayerId.Player1;
                Map.SeatedPlayer = PlayerId.Player1;
                Map.TokenManager.TokenExecutor.ActivateTokenControl(1);
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        internal MapField Field(int x, int y)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            return Map.MapContainer.GetField(x, y, level: 0);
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
            _ = Map.HeroControl.RegisterHero(hero);
            _ = Map.Players[player].Heroes.AddChild(hero);
            return (army, hero);
        }

        internal Leader AddLeaderToArmy(Army army, PlayerId player)
        {
            ObjectDisposedException.ThrowIf(IsDisposed, instance: this);
            Leader leader = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = player,
                UnitId = _nextUnitId++,
                HeroName = "TestLeader",
            };
            leader.SetHeroResourceIndex(_heroResourceIndex);
            leader.SetHitPoints(12);
            leader.SetMovePoints(40);
            JoinInPlay(army, troop: leader);
            _ = Map.HeroControl.RegisterHero(leader);
            _ = Map.Players[player].Heroes.AddChild(leader);
            Map.Players[player].SetLeader(leader);
            return leader;
        }

        private Army CreateArmy(int x, int y, PlayerId player)
        {
            MapField field = Field(x, y);
            ArmyHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
            sprite.SetOwner(field);
            sprite.Connect();
            Army army = sprite.Army;
            army.Player = player;
            army.Location = field.Location;
            army.Status |= ArmyStatuses.Activated;
            army.SetUpdateHandler(sprite.ArmyUpdated);
            _ = Map.Players[player].Armies.AddChild(army);
            field.UpdateMapField();
            return army;
        }

        internal Hero JoinUnregisteredHero(Army army, int unitId)
        {
            Hero hero = new(null)
            {
                Holder = EngineFixture.Engine,
                Player = army.Player,
                UnitId = unitId,
                HeroName = "GroupedHero",
            };
            hero.SetHeroResourceIndex(_heroResourceIndex);
            hero.SetHitPoints(10);
            hero.SetMovePoints(40);
            JoinInPlay(army, troop: hero);
            return hero;
        }

        internal void JoinCounted(Army army, Troop troop) => JoinInPlay(army, troop);

        private void JoinInPlay(Army army, Troop troop)
        {
            ArmyStatuses previous = army.Status;
            army.Status = previous & ~ArmyStatuses.Activated;
            _ = army.AddChild(troop);
            troop.SetOwnerWithoutNotify(army);
            army.Status = previous;
            // The army owns the troop. Release does not end it.
            _ = troop.Release();
            troop.UnitStatus |= UnitStatuses.Registered | UnitStatuses.Activated;
            Map.UnitControl.UnitTable.Add(troop.UnitId, value: troop);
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
                Map?.Dispose();
                _pack?.Dispose();
            }
            finally
            {
                IsDisposed = true;
                EngineFixture.Engine.Registry = _previousRegistry;
                RtlHost.Settings = _previousSettings;
                AudioHost.SoundSystem = _previousSound;
                try
                {
                    _mapScope?.Dispose();
                }
                finally
                {
                    _packScope?.Dispose();
                }
            }
        }
    }
}
