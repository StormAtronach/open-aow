using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Platform;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 676 in the whole game with a display that shows nothing. A storm takes the lock of the event windows and
/// gives it back however its event ends. Each test runs in its own process, so the engine stays off the shared
/// fixture.
/// </summary>
public sealed class StormFinish676Tests(ITestOutputHelper output)
{
    private const string CaseVariable = "AOW_STORM676_CASE";

    // A dead hero stays registered, so the event still finds him and the storm runs to its end.
    [InstalledCreateFact]
    public Task AFireStormThatKillsItsCasterEnds() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        Cast(map, caster, spellId: SpellId.FireStorm, target: caster.GetLocation());
        RunStorm(form, report, caster);
        Assert.True(caster.HasLeftGame, userMessage: report.ToString());
        AssertWindowsOpen(form, report);
    });

    // The player of the caster loses the game with the leader, and the caster becomes independent.
    [InstalledCreateFact]
    public Task AStormThatKillsTheLeaderOfItsCasterEnds() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        Hero caster = PlaceCaster(map);
        Leader leader = map.Players.GetPlayers(human).Leader!;
        MapCoordinate place = leader.GetLocation();
        _ = report.AppendLine($"leader at {place}");
        leader.SetHitPoints(1);
        Cast(map, caster, spellId: SpellId.FireStorm, target: place with { MapLevel = 0 });
        if (place.MapLevel != 0)
        {
            Assert.Fail("The leader is underground.");
        }

        RunStorm(form, report, caster);
        Assert.True(leader.HasLeftGame, userMessage: report.ToString());
        Note(form, report, label: $"status {map.Players.GetPlayers(human).GameOverStatus}, game {map.GameStatus}, caster of {caster.Player}");
        Assert.Equal(0, actual: CountStorms(map));
    });

    [InstalledCreateFact]
    public Task ALeaderWhoDiesOfHisOwnStormEndsTheGame() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        map.Players.GetPlayers(human).MagicControl.CheatEnabled = true;
        Leader leader = map.Players.GetPlayers(human).Leader!;
        leader.SetHitPoints(1);
        Cast(map, caster: leader, spellId: SpellId.FireStorm, target: leader.GetLocation());
        RunStorm(form, report, caster: leader);
        Assert.True(leader.HasLeftGame, userMessage: report.ToString());
        Run(form, count: 5);
        Note(form, report, label: $"status {map.Players.GetPlayers(human).GameOverStatus}, game {map.GameStatus}");
        Assert.Equal(0, actual: CountStorms(map));
    });

    // The game catches a failure inside an event, shows it and goes on.
    [InstalledCreateFact]
    public Task AStormThatFailsGivesTheWindowsBack() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        MapCoordinate place = caster.GetLocation();
        FailingTarget failing = new() { Holder = map };
        Assert.True(map.PlaceHex(failing, place.X, place.Y, L: 0));
        Cast(map, caster, spellId: SpellId.IceStorm, target: place);
        RunStorm(form, report, caster);
        failing.Dispose();
        Assert.Equal(1, actual: failing.FailureCount);
        AssertWindowsOpen(form, report);
    });

    [InstalledCreateFact]
    public Task ACancelledSecondTargetLeavesTheStormOfTheAltar() => RunAlone(static (form, report) => PlayAltar(form, report, clicks: false));

    [InstalledCreateFact]
    public Task ASecondTargetOfTheAltarLeavesTheStorm() => RunAlone(static (form, report) => PlayAltar(form, report, clicks: true));

    // Every kind of storm ends before its start, after it, in the middle and after its end, and it can end twice.
    [InstalledCreateFact]
    public Task AStormGivesTheLockAndTheImagesBackOnce() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        MapCoordinate place = caster.GetLocation();
        foreach (SpellId spellId in new[] { SpellId.FireStorm, SpellId.IceStorm, SpellId.DeathStorm, SpellId.DivineStorm, SpellId.LightningStorm, SpellId.Pestilence })
        {
            foreach (int frameCount in new[] { -1, 0, 5, 100 })
            {
                int linkCount = CountAllImageLinks(ui);
                int lockCount = map.AILockCount;
                Storm storm = ui.Engine.GamePack.SpellControl.GetSpell<StormSpell>(spellId).CreateStorm();
                if (frameCount >= 0)
                {
                    storm.InitializeStorm(caster.Player, place.X, place.Y, mapLevel: 0);
                    Assert.Equal(lockCount + 1, actual: map.AILockCount);
                }

                bool isOver = false;
                for (int i = 0; i < frameCount && !isOver; i++)
                {
                    isOver = !storm.UpdateStorm();
                }

                Assert.Equal(frameCount == 100, actual: isOver);
                if (isOver)
                {
                    storm.FinalizeStorm();
                }

                storm.Dispose();
                storm.Dispose();
                _ = report.AppendLine($"{spellId} after {frameCount} frames: locks={map.AILockCount}, links {linkCount} to {CountAllImageLinks(ui)}");
                Assert.Equal(lockCount, actual: map.AILockCount);
                Assert.Equal(linkCount, actual: CountAllImageLinks(ui));
                Assert.Equal(0, actual: CountStorms(map));
                CloseAllWindows(form);
            }
        }

        MissingStorm missing = new() { Holder = map };
        _ = Assert.ThrowsAny<Exception>(() => missing.InitializeStorm(caster.Player, place.X, place.Y, mapLevel: 0));
        missing.Dispose();
        AssertWindowsOpen(form, report);
    });

    private sealed class MissingStorm() : IceStorm(null)
    {
        public override string StormFileName() => "EFFECTS\\MISSING.ILB";
    }

    private static int CountAllImageLinks(UIContext ui)
    {
        ImageLibraryManagerList libraries = ui.Engine.GamePack.ImageLibraryManager.DiskList;
        return Enumerable.Range(0, count: libraries.Count).Sum(index => libraries.Objects[index]?.RefCount ?? 0);
    }

    [InstalledCreateFact]
    public Task AMapThatClosesInAStormGivesTheImagesBack() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        int linkCount = CountImageLinks(ui);
        Cast(map, caster, spellId: SpellId.IceStorm, target: caster.GetLocation());
        Run(form, count: 5);
        QueueWindow(map, reported: static () => { });
        Note(form, report, label: $"in the storm, links {linkCount} to {CountImageLinks(ui)}");
        Assert.Equal(1, actual: CountStorms(map));
        Assert.True(map.HasPendingEventLogs);
        map.ExecutingEventLog += (_, _) => report.AppendLine("a window opened");

        string name = SaveName(ui);
        ui.Engine.SaveHsm(name, progress: null, profile: GameProfile.WorldMap);
        Load(ui, name: name);
        Note(form, report, label: $"loaded, links {CountImageLinks(ui)}");
        Assert.NotSame(map, ui.Engine.StrategicMap);
        Assert.DoesNotContain("a window opened", report.ToString(), comparisonType: StringComparison.Ordinal);
        Assert.Equal(linkCount, actual: CountImageLinks(ui));
        AssertWindowsOpen(form, report);
    });

    // A storm that nothing runs any more stood on the map after the fault. No save stores it.
    [InstalledCreateFact]
    public Task ASaveWithAStormOnTheMapLoadsWithoutIt() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        MapCoordinate place = caster.GetLocation();
        foreach (SpellId spellId in new[] { SpellId.FireStorm, SpellId.IceStorm, SpellId.DeathStorm, SpellId.DivineStorm, SpellId.LightningStorm, SpellId.Pestilence })
        {
            Storm storm = ui.Engine.GamePack.SpellControl.GetSpell<StormSpell>(spellId).CreateStorm();
            storm.InitializeStorm(caster.Player, place.X, place.Y, mapLevel: 0);
            for (int i = 0; i < 5; i++)
            {
                Assert.True(storm.UpdateStorm());
            }
        }

        Note(form, report, label: "left on the map");
        Assert.Equal(6, actual: CountStorms(map));
        string name = SaveName(ui);
        ui.Engine.SaveHsm(name, progress: null, profile: GameProfile.WorldMap);
        Load(ui, name: name);
        Note(form, report, label: "loaded");
        Assert.Equal(0, actual: CountStorms(ui.Engine.StrategicMap));
        AssertWindowsOpen(form, report);
    });

    // The mana goes while the event of the altar waits. The event refuses without an error, and the next choice of the altar
    // is no storm.
    [InstalledCreateFact]
    public Task AnAltarThatCannotPayLeavesItsNextTarget() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        (AltarOfIce altar, ArmyHexSprite army, WaitingEvent waiting) = WaitWithATarget(form, report);
        _ = altar.Target();
        map.Players.GetPlayers(altar.Player).MagicControl.SetMana(0);
        waiting.IsDone = true;
        Run(form, count: 60);
        Note(form, report, label: $"refused, second choice open={altar.Targeting}, hit points {CountHitPoints(army)}");
        Assert.DoesNotContain("Exception", actualString: report.ToString());
        Assert.True(altar.Targeting, userMessage: report.ToString());
        map.TargetSelection.Deactivate();
        AssertWindowsOpen(form, report);
    });

    // The second choice opens when the altar is charged and its storm is free. The first storm takes the charge, so the
    // choice closes, and no click pays the full price.
    [InstalledCreateFact]
    public Task AFreeChoiceOfTheAltarClosesWhenItsStormStarts() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        (AltarOfIce altar, ArmyHexSprite army, WaitingEvent waiting) = WaitWithATarget(form, report, isCharged: true);
        MapCoordinate target = army.Location;
        int mana = map.Players.GetPlayers(altar.Player).MagicControl.Mana;
        Assert.Equal(0, actual: altar.TargetMana());
        _ = altar.Target();
        Assert.True(altar.Targeting);
        waiting.IsDone = true;
        AwaitStorm(form);
        Note(form, report, label: $"the storm runs, choice open={altar.Targeting}, price {altar.TargetMana()}");
        Assert.False(altar.Targeting);
        RunStorm(form, report, caster: null);
        AssertWindowsOpen(form, report);
        Assert.Equal(mana, actual: map.Players.GetPlayers(altar.Player).MagicControl.Mana);

        _ = altar.Target();
        Assert.True(altar.Targeting);
        Click(map, target);
        AwaitStorm(form);
        RunStorm(form, report, caster: null);
        Assert.Equal(mana - 500, actual: map.Players.GetPlayers(altar.Player).MagicControl.Mana);
    });

    // A click while the event of the player still waits is refused. The choice stays, and a later click counts.
    [InstalledCreateFact]
    public Task ARefusedTargetOfTheAltarKeepsTheChoice() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        (AltarOfIce altar, ArmyHexSprite army, WaitingEvent waiting) = WaitWithATarget(form, report);
        MapCoordinate target = army.Location;
        _ = altar.Target();
        Click(map, target);
        waiting.IsDone = true;
        AwaitStorm(form);
        RunStorm(form, report, caster: null);
        int hitPoints = CountHitPoints(army);
        CloseAllWindows(form);
        Click(map, target);
        AwaitStorm(form);
        Note(form, report, label: $"clicked again, choice open={map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated)}");
        Assert.Equal(1, actual: CountStorms(map));
        RunStorm(form, report, caster: null);
        Assert.True(CountHitPoints(army) < hitPoints, userMessage: report.ToString());
        AssertWindowsOpen(form, report);
    });

    [InstalledCreateFact]
    public Task ARefusedTargetOfASpellKeepsTheChoice() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlaySimultaneously(form);
        Hero caster = PlaceCaster(map);
        MapCoordinate target = caster.GetLocation();
        caster.SetHitPoints(100);
        WaitingEvent waiting = AddWaitingEvent(form);
        StormSpell spell = map.GetEngine().GamePack.SpellControl.GetSpell<StormSpell>(SpellId.LightningStorm);
        Assert.True(spell.Activate(caster));
        Click(map, target);
        Assert.False(map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated));
        Assert.True(spell.Activate(caster));
        Click(map, target);
        waiting.IsDone = true;
        AwaitStorm(form);
        RunStorm(form, report, caster);
        CloseAllWindows(form);
        Click(map, target);
        AwaitStorm(form);
        Note(form, report, label: $"clicked again, choice open={map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated)}");
        Assert.Equal(1, actual: CountStorms(map));
        RunStorm(form, report, caster);
        AssertWindowsOpen(form, report);
    });

    // A move that fails on its way frees the army, and the next army that comes to its hex joins it.
    [InstalledCreateFact]
    public Task AMoveThatFailsFreesItsArmy() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
        MapCoordinate start = army.Location;
        MapCoordinate next = start with { X = (sbyte)(start.X + 1) };
        FailingMove failing = new() { Holder = map };
        Move(map, army, move: failing, start, target: next);
        Run(form, count: 60);
        _ = report.AppendLine($"failed {failing.FailureCount} times, army at {army.Location}, mode {army.Army.Mode}, moving {army.Moving()}");
        Assert.Equal(1, actual: failing.FailureCount);

        ArmyHexSprite other = new(null) { Holder = map };
        other.Army.SetPlayer(human);
        Assert.True(other.Army.AddUnit(NewWalker(map, player: human)));
        Assert.True(map.PlaceHex(other, next.X, next.Y, L: 0));
        Move(map, army: other, move: new MoveArmyTokenEvent(null) { Holder = map }, start: next, target: start);
        Run(form, count: 60);
        int armyCount = map.MapContainer.GetField(start.X, start.Y, start.MapLevel).HexSpriteList.OfType<ArmyHexSprite>().Distinct().Count();
        _ = report.AppendLine($"armies on the hex {armyCount}, units {map.MapContainer.GetField(start.X, start.Y, start.MapLevel).GetArmyHexSprite()?.Army.Units.Count}");
        Assert.Equal(1, actual: armyCount);
        Assert.False(army.Moving());
    });

    // The move splits the army on its hex before it starts. The units that move join the others again when it fails.
    [InstalledCreateFact]
    public Task AMoveThatFailsJoinsItsSplitArmyAgain() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
        Assert.True(army.Army.AddUnit(NewWalker(map, player: human)));
        MapCoordinate start = army.Location;
        MapCoordinate next = start with { X = (sbyte)(start.X + 1) };
        FailingMove failing = new() { Holder = map };
        Move(map, army, move: failing, start, target: next, selection: 1);
        Run(form, count: 60);
        Assert.Equal(1, actual: failing.FailureCount);
        ArmyHexSprite[] armies = [.. ArmiesOn(map, location: start)];
        _ = report.AppendLine($"units of the armies on the hex: {string.Join(", ", values: armies.Select(static sprite => $"{sprite.Army.Units.Count} mode {sprite.Army.Mode}"))}");
        ArmyHexSprite joined = Assert.Single(armies);
        Assert.Equal(2, actual: joined.Army.Units.Count);
        Assert.False(joined.Army.Mode.Contains(ArmyModes.Moving));

        Move(map, army: joined, move: new MoveArmyTokenEvent(null) { Holder = map }, start, target: next);
        Run(form, count: 60);
        Assert.Empty(ArmiesOn(map, location: start));
        Assert.Equal(2, actual: Assert.Single(ArmiesOn(map, location: next)).Army.Units.Count);
    });

    // An army crosses the hex of an ally and fails there. The two never become one army, also when the alliance ends
    // on the way or when the units of the ally become independent. A hex has room for one army, so the mover goes back.
    [InstalledCreateFact]
    public Task AMoveThatFailsOnTheHexOfAnotherPlayerTakesNoArmy() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId other = OtherPlayer(map);
        List<string> results = [];
        List<string> expected = [];
        foreach ((string label, PlayerId? owner, DiplomaticRelation relation) in new (string, PlayerId?, DiplomaticRelation)[] { ("ally", other, DiplomaticRelation.Alliance), ("enemy", other, DiplomaticRelation.War), ("independent", PlayerId.Independent, DiplomaticRelation.Alliance) })
        {
            map.Players.SetDiplomaticRelation(human, otherPlayer: other, relation: DiplomaticRelation.Alliance);
            ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
            (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
            ArmyHexSprite resting = PlaceArmyAt(map, player: other, place: middle);
            CrossingMove move = new()
            {
                Holder = map,
                OnTheWay = () =>
                {
                    map.Players.SetDiplomaticRelation(human, otherPlayer: other, relation: relation);
                    resting.Army.SetPlayer(owner);
                    throw new InvalidOperationException("no move");
                },
            };
            Cross(map, army, move: move, start, middle, target);
            Run(form, count: 100);
            results.Add($"{label}: {move.StopCount} start {Describe(map, location: start)} middle {Describe(map, location: middle)}");
            expected.Add($"{label}: 1 start {human}/1/None middle {owner}/1/None");
            _ = report.AppendLine(results[^1]);
            foreach (ArmyHexSprite left in ArmiesOn(map, location: start).Concat(ArmiesOn(map, location: middle)).ToList())
            {
                left.Dispose();
            }
        }

        Assert.Equal(expected, actual: results);
    });

    // Afterwards both armies obey as before, and the mover can cross the hex of the ally.
    [InstalledCreateFact]
    public Task ArmiesMoveAgainAfterAFailureOnTheHexOfAnAlly() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId ally = OtherPlayer(map);
        map.Players.SetDiplomaticRelation(human, otherPlayer: ally, relation: DiplomaticRelation.Alliance);
        ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
        Assert.True(army.Army.AddUnit(NewWalker(map, player: human)));
        (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
        _ = PlaceArmyAt(map, player: ally, place: middle);
        CrossingMove failing = new() { Holder = map, OnTheWay = static () => throw new InvalidOperationException("no move") };
        Cross(map, army, move: failing, start, middle, target, selection: 1);
        Run(form, count: 100);
        _ = report.AppendLine($"after the failure: start {Describe(map, location: start)} middle {Describe(map, location: middle)}");
        Assert.Equal(1, actual: failing.StopCount);
        Assert.Equal($"{human}/2/None", actual: Describe(map, location: start));
        Assert.Equal($"{ally}/1/None", actual: Describe(map, location: middle));

        Cross(map, army: Assert.Single(ArmiesOn(map, location: start)), move: new ArmyCombatMoveTokenEvent(null) { Holder = map }, start, middle, target);
        Run(form, count: 100);
        _ = report.AppendLine($"after the crossing: start {Describe(map, location: start)} middle {Describe(map, location: middle)} target {Describe(map, location: target)}");
        Assert.Equal($"{human}/2/None", actual: Describe(map, location: target));
        Assert.Equal($"{ally}/1/None", actual: Describe(map, location: middle));

        MoveArmyTokenEvent move = new(null) { Holder = map };
        Assert.True(move.Setup(Assert.Single(ArmiesOn(map, location: middle)), selection: 255, path: [new PathStep(Location: start, MoveCost: 0), new PathStep(Location: middle, MoveCost: 0)], mode: ArmyMoveModes.None));
        map.TokenManager.TokenExecutor.AddSystemEvent(move);
        Run(form, count: 100);
        Assert.Equal($"{ally}/1/None", actual: Describe(map, location: start));
        Assert.Equal("", actual: Describe(map, location: middle));
    });

    // Eight units are a full army. A ninth one that fails on their hex stays its own army, and a save has them all.
    [InstalledCreateFact]
    public Task AMoveThatFailsOnTheHexOfAFullArmyGoesBack() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
        (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
        ArmyHexSprite full = PlaceArmyAt(map, player: human, place: middle);
        while (full.Army.Units.Count < 8)
        {
            Assert.True(full.Army.AddUnit(NewWalker(map, player: human)));
        }

        CrossingMove failing = new() { Holder = map, OnTheWay = static () => throw new InvalidOperationException("no move") };
        Cross(map, army, move: failing, start, middle, target);
        Run(form, count: 100);
        string before = $"start {Describe(map, location: start)} middle {Describe(map, location: middle)}";
        string name = SaveName(ui);
        ui.Engine.SaveHsm(name, progress: null, profile: GameProfile.WorldMap);
        Load(ui, name: name);
        string after = $"start {Describe(ui.Engine.StrategicMap, location: start)} middle {Describe(ui.Engine.StrategicMap, location: middle)}";
        _ = report.AppendLine($"before the save: {before}, loaded: {after}");
        Assert.Equal(1, actual: failing.StopCount);
        Assert.Equal($"start {human}/1/None middle {human}/8/None", actual: before);
        Assert.Equal(before, actual: after);
    });

    // The way back passes a fire. The army goes on to the hex behind it. Only a way with nothing but fire ends in one.
    [InstalledCreateFact]
    public Task AWayBackAvoidsFire() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId ally = OtherPlayer(map);
        map.Players.SetDiplomaticRelation(human, otherPlayer: ally, relation: DiplomaticRelation.Alliance);
        (int x, int y) = FindFreeGrass(map);
        MapCoordinate center = new((sbyte)x, (sbyte)y, 0);
        MapCoordinate[] way = [center with { X = (sbyte)(x - 1) }, center, center with { X = (sbyte)(x + 1) }, center with { X = (sbyte)(x + 2) }];
        ArmyHexSprite army = PlaceArmyAt(map, player: human, place: way[0]);
        Troop walker = army.Army.Units.GetUnit(0);
        _ = PlaceArmyAt(map, player: ally, place: way[2]);
        List<string> results = [];
        foreach (MapCoordinate[] burning in new[] { new[] { way[1] }, [way[0], way[1]] })
        {
            int hitPoints = walker.GetHitPoints();
            CrossingMove failing = new()
            {
                Holder = map,
                OnTheWay = () =>
                {
                    foreach (MapCoordinate place in burning)
                    {
                        Assert.NotNull(map.GetEngine().GamePack.FireControl.PlaceFire(place.X, place.Y, L: place.MapLevel, fireType: FireType.Large));
                    }

                    throw new InvalidOperationException("no move");
                },
            };
            Cross(map, army, move: failing, way: way);
            Run(form, count: 150);
            Assert.Equal(1, actual: failing.StopCount);
            results.Add($"{burning.Length} fires: {string.Join(", ", values: way.Select(place => $"[{Describe(map, location: place)}]"))}");
            _ = report.AppendLine($"{results[^1]}, hit points {hitPoints} to {walker.GetHitPoints()}");
            if (burning.Length == 1)
            {
                Assert.Equal(hitPoints, actual: walker.GetHitPoints());
                map.MapContainer.GetField(center.X, center.Y, center.MapLevel).HexSpriteList.OfType<Fire>().First().Dispose();
            }
        }

        Assert.Equal([$"1 fires: [{human}/1/None], [], [{ally}/1/None], []", $"2 fires: [], [{human}/1/None], [{ally}/1/None], []"], actual: results);
    });

    // The player leaves the game while an army is on its way over the hex of another one, and saves (issue 688).
    [InstalledCreateFact]
    public Task TheSaveOfTheExitKeepsAnArmyOnTheHexOfAnotherOne() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        PlayerId human = ui.Engine.StrategicMap.SeatedPlayer!.Value;
        PlayerId other = OtherPlayer(ui.Engine.StrategicMap);
        List<string> failures = [];
        foreach ((string label, PlayerId mover, int moverCount, int selection, PlayerId resting, int restingCount, int stopIndex) in new[]
        {
            ("the hex of an ally", human, 1, 255, other, 1, 1),
            ("the hex of an ally, a part of the army", human, 3, 1, other, 8, 1),
            ("an ally on the hex of the player", other, 2, 255, human, 3, 1),
            ("an own army with room", human, 2, 255, human, 3, 1),
            ("a full own army", human, 1, 255, human, 8, 1),
            ("a part of an army over an own army", human, 3, 1, human, 2, 1),
            ("a part of an army beside the rest", human, 3, 1, other, 1, 2),
            ("independent armies", PlayerId.Independent, 2, 255, PlayerId.Independent, 8, 1),
        })
        {
            StrategicMap map = ui.Engine.StrategicMap;
            map.Players.SetDiplomaticRelation(human, otherPlayer: other, relation: DiplomaticRelation.Alliance);
            ArmyHexSprite army = PlaceArmy(map, player: mover, troop: null);
            (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
            Fill(army, count: moverCount);
            Fill(PlaceArmyAt(map, player: resting, place: middle), count: restingCount);
            WaitingMove move = new(stopIndex) { Holder = map };
            Cross(map, army, move: move, way: [start, middle, target], selection: selection);
            Run(form, count: 100);
            string places = $"start [{Describe(map, location: start)}] middle [{Describe(map, location: middle)}]";
            Dictionary<int, string> before = ListUnits(map);

            // The question of the exit, answered with yes. The game has a name, so the save asks no more.
            map.FileName = SaveName(ui);
            MessageEventLog yes = new(null, holder: map);
            _ = yes.Yes();
            map.PlayerControl.SaveGameOnExitCallback(yes);
            Assert.True(map.ExitPending);
            Load(ui, name: map.FileName);
            map = ui.Engine.StrategicMap;
            Dictionary<int, string> after = ListUnits(map);
            List<ArmyHexSprite> armies = [.. ListArmies(map)];
            List<ArmyHexSprite> beside = [.. armies.Where(sprite => HexGeometry.DeltaHexToRadius(sprite.HexX, sprite.HexY, middle.X, middle.Y) <= 2 && sprite.HexLevel == 0)];
            _ = report.AppendLine($"{label}: {places}, {before.Count} units, loaded {string.Join(", ", values: beside.Select(sprite => $"{sprite.HexX - start.X},{sprite.HexY - start.Y} [{sprite.Army.Player}/{sprite.Army.Units.Count}/{sprite.Army.Mode}]"))}, {after.Count} units");
            if (!move.IsWaiting || ArmiesOn(map, location: middle).Count() > 1)
            {
                failures.Add($"{label}: the move is not in the middle, or two armies share a hex after the load");
            }

            failures.AddRange(before.Where(unit => !after.TryGetValue(unit.Key, out string? player) || player != unit.Value).Select(unit => $"{label}: unit {unit.Key} of player {unit.Value} is lost"));
            if (armies.GroupBy(static sprite => sprite.Owner).Any(static group => group.Count() > 1))
            {
                failures.Add($"{label}: a hex has two armies");
            }

            foreach (ArmyHexSprite sprite in beside)
            {
                sprite.Dispose();
            }
        }

        Assert.Empty(failures);

        void Fill(ArmyHexSprite army, int count)
        {
            while (army.Army.Units.Count < count)
            {
                Assert.True(army.Army.AddUnit(NewWalker(ui.Engine.StrategicMap, player: army.Army.Player!.Value)));
            }
        }
    });

    private static IEnumerable<ArmyHexSprite> ListArmies(StrategicMap map)
    {
        for (int levelIndex = 0; levelIndex < map.MapContainer.LevelCount; levelIndex++)
        {
            MapLevel level = map.MapContainer.GetMapLevel(levelIndex);
            for (int y = 0; y < level.Height; y++)
            {
                for (int x = 0; x < level.Width; x++)
                {
                    MapField field = level.GetField(x, y);
                    foreach (ArmyHexSprite army in field.HexSpriteList.OfType<ArmyHexSprite>().Where(army => army.Owner == field).Distinct())
                    {
                        yield return army;
                    }
                }
            }
        }
    }

    // The player of every unit in an army on the map.
    private static Dictionary<int, string> ListUnits(StrategicMap map)
        => ListArmies(map).SelectMany(static army => army.Army.Units.Select(unit => (unit.UnitId, Player: $"{army.Army.Player}"))).ToDictionary(static unit => unit.UnitId, elementSelector: static unit => unit.Player);

    // The hex that the army left has another army by now, so it takes the nearest free one.
    [InstalledCreateFact]
    public Task AMoveThatFailsWithoutAWayBackTakesAFreeHex() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId ally = OtherPlayer(map);
        map.Players.SetDiplomaticRelation(human, otherPlayer: ally, relation: DiplomaticRelation.Alliance);
        ArmyHexSprite army = PlaceArmy(map, player: human, troop: null);
        Troop walker = army.Army.Units.GetUnit(0);
        (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
        _ = PlaceArmyAt(map, player: ally, place: middle);
        CrossingMove failing = new()
        {
            Holder = map,
            OnTheWay = () =>
            {
                _ = PlaceArmyAt(map, player: ally, place: start);
                throw new InvalidOperationException("no move");
            },
        };
        Cross(map, army, move: failing, start, middle, target);
        Run(form, count: 100);
        MapCoordinate place = walker.GetLocation();
        _ = report.AppendLine($"start {Describe(map, location: start)} middle {Describe(map, location: middle)} walker at {place} {Describe(map, location: place)}");
        Assert.Equal(1, actual: failing.StopCount);
        Assert.Equal($"{ally}/1/None", actual: Describe(map, location: start));
        Assert.Equal($"{ally}/1/None", actual: Describe(map, location: middle));
        Assert.Equal($"{human}/1/None", actual: Describe(map, location: place));
        Assert.Equal(1, actual: HexGeometry.DeltaHexToRadius(middle.X, middle.Y, place.X, place.Y));
    });

    // A guard. The test puts an enemy on the free hex behind the ally, and the move ends early without an error.
    [InstalledCreateFact]
    public Task AMoveThatIsBlockedOnTheHexOfAnAllyTakesNoArmy() => RunAlone(static (form, report) => PlayBlocked(form, report, isCombat: false));

    // The same guard for a move that can fight. No path of the game attacks from the hex of an ally.
    [InstalledCreateFact]
    public Task ABattleFromTheHexOfAnAllyTakesNoArmy() => RunAlone(static (form, report) => PlayBlocked(form, report, isCombat: true));

    private static void PlayBlocked(MainForm form, StringBuilder report, bool isCombat)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId human = map.SeatedPlayer!.Value;
        PlayerId mover = OtherPlayer(map);
        map.Players.SetDiplomaticRelation(human, otherPlayer: mover, relation: DiplomaticRelation.Alliance);
        ArmyHexSprite army = PlaceArmy(map, player: mover, troop: null);
        (MapCoordinate start, MapCoordinate middle, MapCoordinate target) = Line(army);
        Troop allied = PlaceArmyAt(map, player: human, place: middle).Army.Units.GetUnit(0);
        int stopCount = 0;
        void Block()
        {
            stopCount++;
            _ = PlaceArmyAt(map, player: PlayerId.Independent, place: target);
        }

        map.GetEngine().Registry.SetCombatResolveMode(GameSettings.CombatResolveMode.AlwaysFastBattle);
        MoveArmyTokenEvent move = isCombat ? new CrossingCombatMove() { Holder = map, OnTheWay = Block } : new CrossingMove() { Holder = map, OnTheWay = Block };
        Cross(map, army, move: move, start, middle, target);
        Run(form, count: 200);
        _ = report.AppendLine($"stops {stopCount}, start {Describe(map, location: start)} middle {Describe(map, location: middle)} target {Describe(map, location: target)}, the unit of the ally belongs to {(allied.Owner as Army)?.Player}");
        Assert.Equal(1, actual: stopCount);
        Assert.Equal($"{human}/1/None", actual: Describe(map, location: middle));
        Assert.Equal($"{mover}/1/None", actual: Describe(map, location: start));
        Assert.Equal($"{PlayerId.Independent}/1/None", actual: Describe(map, location: target));
    }

    private static PlayerId OtherPlayer(StrategicMap map)
        => Enumerable.Range(1, count: map.Players.Count - 1).Select(static index => PlayerId.FromInt32(index)).First(player => player != map.SeatedPlayer && map.Players.GetPlayers(player).Status == PlayerStatus.Playing);

    // The hex of the army and the next two to the east.
    private static (MapCoordinate Start, MapCoordinate Middle, MapCoordinate Target) Line(ArmyHexSprite army)
    {
        MapCoordinate start = army.Location;
        return (start, start with { X = (sbyte)(start.X + 1) }, start with { X = (sbyte)(start.X + 2) });
    }

    private static ArmyHexSprite PlaceArmyAt(StrategicMap map, PlayerId player, MapCoordinate place)
    {
        ArmyHexSprite army = new(null) { Holder = map };
        army.Army.SetPlayer(player);
        Assert.True(army.Army.AddUnit(NewWalker(map, player)));
        Assert.True(map.PlaceHex(army, place.X, place.Y, L: place.MapLevel));
        return army;
    }

    private static void Cross(StrategicMap map, ArmyHexSprite army, MoveArmyTokenEvent move, MapCoordinate start, MapCoordinate middle, MapCoordinate target, int selection = 255)
        => Cross(map, army, move: move, way: [start, middle, target], selection: selection);

    // The way has the hexes from the start to the target.
    private static void Cross(StrategicMap map, ArmyHexSprite army, MoveArmyTokenEvent move, MapCoordinate[] way, int selection = 255)
    {
        // The event refuses a path whose first steps have another price than the map gives them.
        MoveControlSettings settings = new(null) { Holder = map, MovePointsMax = 100 };
        settings.SetupArmy(army, selection);
        settings.Mode |= MoveModes.AI;
        map.MoveControl.ProcessMove(settings);
        MovePath path = [];
        for (int i = way.Length - 1; i >= 0; i--)
        {
            bool isBetween = i > 0 && i < way.Length - 1;
            int moveCost = isBetween ? CountPoints(way[i]) - (i == 1 ? 0 : CountPoints(way[i - 1])) : 0;
            _ = path.Add(new PathStep(Location: way[i], MoveCost: (sbyte)moveCost));
        }

        Assert.True(move.Setup(army, selection: selection, path: path, mode: ArmyMoveModes.None));
        // The player of the army does not have to be the one whose turn it is.
        map.TokenManager.TokenExecutor.AddSystemEvent(move);

        int CountPoints(MapCoordinate place) => settings.GetMovePoints(place.X, place.Y, place.MapLevel);
    }

    // Player, number of units and mode of every army on the hex.
    private static string Describe(StrategicMap map, MapCoordinate location)
        => string.Join(" + ", values: ArmiesOn(map, location: location).Select(static sprite => $"{sprite.Army.Player}/{sprite.Army.Units.Count}/{sprite.Army.Mode}"));

    // Something happens when the army stands on the hex in the middle of its way.
    private sealed class CrossingMove() : MoveArmyTokenEvent(null)
    {
        public required Action OnTheWay { get; init; }
        public int StopCount { get; private set; }

        public override MoveStatus ProcessMove()
        {
            if (MoveIndex == 1 && StopCount == 0)
            {
                StopCount++;
                OnTheWay();
            }

            return base.ProcessMove();
        }
    }

    // A move that stays between two frames, as every move does while its army walks.
    private sealed class WaitingMove(int stopIndex) : MoveArmyTokenEvent(null)
    {
        public bool IsWaiting { get; private set; }

        public override MoveStatus ProcessMove()
        {
            if (MoveIndex == stopIndex)
            {
                IsWaiting = true;
                return MoveStatus.Moving;
            }

            return base.ProcessMove();
        }
    }

    private sealed class CrossingCombatMove() : ArmyCombatMoveTokenEvent(null)
    {
        private bool _hasStopped;

        public required Action OnTheWay { get; init; }

        public override MoveStatus ProcessMove()
        {
            if (MoveIndex == 1 && !_hasStopped)
            {
                _hasStopped = true;
                OnTheWay();
            }

            return base.ProcessMove();
        }
    }

    // The army is gone when its move fails. The error of the move leaves, and not one of the cleanup.
    [InstalledCreateFact]
    public Task AMoveThatFailsWithoutItsArmyKeepsItsError() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        ArmyHexSprite army = PlaceArmy(map, player: map.SeatedPlayer!.Value, troop: null);
        MapCoordinate start = army.Location;
        FailingMove failing = new() { Holder = map, RemovedArmy = army };
        Move(map, army, move: failing, start, target: start with { X = (sbyte)(start.X + 1) });
        Run(form, count: 60);
        _ = report.AppendLine($"error: {failing.Error}");
        Assert.Equal(1, actual: failing.FailureCount);
        Assert.Equal("no move", actual: failing.Error?.Message);
    });

    // The quake is over when the game goes on from a save. An older save can have it in the mode of the city.
    [InstalledCreateFact]
    public Task ASaveInATownQuakeLoadsWithTheCityAtRest() => RunAlone(static (form, report) =>
    {
        UIContext ui = form.UI;
        StrategicMap map = ui.Engine.StrategicMap;
        City city = map.Players.GetPlayers(map.SeatedPlayer!.Value).Structures.OfType<City>().First(static city => city.Owner is not null);
        City.Modes modeAtRest = city.Mode;
        MapCoordinate place = new(city.HexX, city.HexY, city.HexLevel);
        EnginePersistableFactory factory = new(ui.Engine);
        city.Mode |= City.Modes.WarMode;
        ObjectNode tree = TreeWriter.WriteObject(city, factory: factory);
        city.Mode = modeAtRest;
        ObjectNode stored = new(tree.ClassName, slot: tree.Slot);
        foreach ((string name, TreeValue value) in tree.Members)
        {
            stored.Add(name, value: name == "Mode" && value is SetNode mode ? new SetNode(mode.TypeName, width: mode.Width, mask: mode.Mask | (ulong)City.Modes.TownQuake) : value);
        }

        Assert.Equal((ulong)(modeAtRest | City.Modes.WarMode | City.Modes.TownQuake), actual: Assert.IsType<SetNode>(stored.Find("Mode")).Mask);
        City older = new(null, holder: map);
        TreeReader.ReadObject(stored, objectValue: older, factory: factory);
        _ = report.AppendLine($"mode of an older save: {older.Mode}");

        city.StartTownQuake();
        string name676 = SaveName(ui);
        ui.Engine.SaveHsm(name676, progress: null, profile: GameProfile.WorldMap);
        Assert.Equal(modeAtRest | City.Modes.TownQuake, actual: city.Mode);
        Load(ui, name: name676);
        City loaded = ui.Engine.StrategicMap.Players.GetPlayers(ui.Engine.StrategicMap.SeatedPlayer!.Value).Structures.OfType<City>().Single(city => new MapCoordinate(city.HexX, city.HexY, city.HexLevel) == place);
        _ = report.AppendLine($"mode of a new save: {loaded.Mode}");
        Assert.Equal(modeAtRest | City.Modes.WarMode, actual: older.Mode);
        Assert.Equal(modeAtRest, actual: loaded.Mode);
    });

    // Tremors and the insect swarm play a looped sound until their event ends. A battle that closes before that ends
    // the event too.
    [InstalledCreateFact]
    public Task ABattleSpellThatIsClosedStopsItsLoopedSound() => RunAlone(static (form, report) =>
    {
        SampleData data = SampleData.Create("Storm676");
        Sample sound = Sample.Create(data);
        CombatAbilityRangedTokenEvent tokenEvent = new(null) { Holder = form.UI.Engine.StrategicMap };
        Sound(tokenEvent) = sound;
        Assert.Contains(sound, collection: AudioHost.SampleList!);
        _ = tokenEvent.Release();
        bool isPlaying = AudioHost.SampleList!.Contains(sound);
        _ = report.AppendLine($"sound after the event: {isPlaying}");
        Assert.False(isPlaying);
    });

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_sound")]
    private static extern ref object? Sound(CombatAbilityRangedTokenEvent tokenEvent);

    // Three spells keep one picture from the first frame of their event to the last. The game drops an event that fails.
    [InstalledCreateFact]
    public Task ASpellThatIsDroppedTakesItsPicture() => RunAlone(static (form, report) =>
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        Hero caster = PlaceCaster(map);
        MapCoordinate location = caster.GetLocation();
        (GlobalTargetSpellTokenEvent TokenEvent, SpellId SpellId)[] spells =
        [
            (new TornadoTokenEvent(null) { Holder = map }, SpellId.Tornado),
            (new VortexTokenEvent(null) { Holder = map }, SpellId.Vortex),
            (new HealingShowersTokenEvent(null) { Holder = map }, SpellId.HealingShowers),
        ];
        int countBefore = map.DynamicFixedVisibleHexSprite.Count;
        foreach ((GlobalTargetSpellTokenEvent tokenEvent, SpellId spellId) in spells)
        {
            tokenEvent.Initialize(spellId, playerIndex: caster.Player, sourceId: caster.UnitId, mana: 0);
            tokenEvent.SetLocation(location);
            Assert.True(tokenEvent.Process(caster, executeCount: 0));
            Assert.True(map.DynamicFixedVisibleHexSprite.Count > countBefore);
            _ = tokenEvent.Release();
            _ = report.AppendLine($"{spellId}: pictures {countBefore} before, {map.DynamicFixedVisibleHexSprite.Count} after");
        }

        Assert.Equal(countBefore, actual: map.DynamicFixedVisibleHexSprite.Count);
    });

    private static IEnumerable<ArmyHexSprite> ArmiesOn(StrategicMap map, MapCoordinate location)
    {
        // An army also shows on the hexes next to its own.
        MapField field = map.MapContainer.GetField(location.X, location.Y, location.MapLevel);
        return field.HexSpriteList.OfType<ArmyHexSprite>().Where(army => army.Owner == field).Distinct();
    }

    private static void Move(StrategicMap map, ArmyHexSprite army, MoveArmyTokenEvent move, MapCoordinate start, MapCoordinate target, int selection = 255)
    {
        MovePath path = [new PathStep(Location: target, MoveCost: 0), new PathStep(Location: start, MoveCost: 0)];
        Assert.True(move.Setup(army, selection: selection, path: path, mode: ArmyMoveModes.None));
        map.TokenManager.GetTokenControl(army.Army.Player).AddEvent(move);
    }

    // The first target waits while another player of a simultaneous game moves. The altar is free for a second choice
    // in that time, and the storm of the first one runs before the second one ends.
    private static void PlayAltar(MainForm form, StringBuilder report, bool clicks)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        (AltarOfIce altar, ArmyHexSprite army, WaitingEvent waiting) = WaitWithATarget(form, report);
        int hitPoints = CountHitPoints(army);
        _ = altar.Target();
        bool isSecondOpen = altar.Targeting;
        waiting.IsDone = true;
        AwaitStorm(form);
        Run(form, count: 3);
        Note(form, report, label: $"storm of the altar runs, second choice open={isSecondOpen}");
        Assert.Equal(1, actual: CountStorms(map));
        if (clicks)
        {
            Click(map, target: army.Location);
        }

        map.TargetSelection.Deactivate();
        RunStorm(form, report, caster: null);
        int hitPointsAfter = CountHitPoints(army);
        Note(form, report, label: $"hit points {hitPoints} to {hitPointsAfter}, mana {map.Players.GetPlayers(altar.Player).MagicControl.Mana}, recharged {altar.RechargeDays}");
        Assert.True(hitPointsAfter < hitPoints, userMessage: report.ToString());
        AssertWindowsOpen(form, report);
        _ = altar.Target();
        Assert.True(altar.Targeting);
        map.TargetSelection.Deactivate();
    }

    // The altar has a target, and its event waits for the event of another player.
    private static (AltarOfIce Altar, ArmyHexSprite Army, WaitingEvent Waiting) WaitWithATarget(MainForm form, StringBuilder report, bool isCharged = false)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlaySimultaneously(form);
        PlayerId human = map.SeatedPlayer!.Value;
        map.Players.GetPlayers(human).MagicControl.SetMana(2_000);
        AltarOfIce altar = PlaceAltar(map);
        map.SynchronizeBegin();
        altar.SetPlayer(human);
        map.SynchronizeEnd();
        while (isCharged && altar.TargetMana() > 0)
        {
            altar.NewDay();
        }

        ArmyHexSprite army = PlaceArmy(map, player: PlayerId.Independent, troop: null, near: altar.Location);
        for (int i = 0; i < 4; i++)
        {
            _ = army.Army.AddUnit(NewWalker(map, player: PlayerId.Independent));
        }

        for (int i = 0; i < army.Army.Units.Count; i++)
        {
            army.Army.Units.GetUnit(i).SetHitPoints(100);
        }

        WaitingEvent waiting = AddWaitingEvent(form);
        _ = altar.Target();
        Click(map, target: army.Location);
        Assert.False(map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated), userMessage: report.ToString());
        Run(form, count: 2);
        Assert.False(map.TokenManager.PlayerReady(human));
        return (altar, army, waiting);
    }

    // The save is a game with turns. The game goes on with simultaneous turns, as a load of such a game does.
    private static void PlaySimultaneously(MainForm form)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId? human = map.SeatedPlayer;
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        ((SimultaneousPlayerControl)map.PlayerControl).ContinueLoadedMap();
        Run(form, count: 5);
        CloseWindows(form);
        Assert.Equal(human, actual: map.SeatedPlayer);
    }

    private static WaitingEvent AddWaitingEvent(MainForm form)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        PlayerId other = Enumerable.Range(1, count: map.Players.Count - 1).Select(static index => PlayerId.FromInt32(index)).First(player => player != map.SeatedPlayer && map.Players.GetPlayers(player).Status == PlayerStatus.Playing);
        WaitingEvent waiting = new() { Holder = map };
        map.TokenManager.GetTokenControl(other).AddEvent(waiting);
        Run(form, count: 2);
        Assert.Same(waiting, actual: map.TokenManager.TokenExecutor.ExecutingTokenEvent);
        return waiting;
    }

    private static void AwaitStorm(MainForm form)
    {
        for (int i = 0; i < 50 && CountStorms(form.UI.Engine.StrategicMap) == 0; i++)
        {
            Run(form, count: 1);
        }
    }

    // The first visible hex that takes the pad of the altar and has free grass in its range.
    private static AltarOfIce PlaceAltar(StrategicMap map)
    {
        AltarOfIce.Resource resource = map.GetEngine().GamePack.MapObjectResourceList.FindChild<AltarOfIce.Resource>(AltarOfIce.Resource.ClassId)!;
        MapLevel level = map.MapContainer.GetMapLevel(0);
        (int grassX, int grassY) = FindFreeGrass(map);
        for (int y = 6; y < level.Height - 6; y++)
        {
            for (int x = 6; x < level.Width - 6; x++)
            {
                if (HexGeometry.DeltaHexToRadius(grassX, grassY, x, y) is > 4 and <= 10 && resource.PlaceResourceUser<AltarOfIce>(map, x, y, hexLevel: 0) is { } altar)
                {
                    return altar;
                }
            }
        }

        throw new InvalidOperationException("The map has no place for an altar.");
    }

    private static int CountHitPoints(ArmyHexSprite army)
    {
        int sum = 0;
        for (int i = 0; i < (army.ArmyOrNull?.Units.Count ?? 0); i++)
        {
            sum += army.Army.Units.GetUnit(i).GetHitPoints();
        }

        return sum;
    }

    private static void Click(StrategicMap map, MapCoordinate target)
    {
        HexGeometry.HexToPixel(target.X, target.Y, out int x, out int y);
        map.CenterViewTo(target.X, target.Y, hexLevel: target.MapLevel);
        int viewX = x + 16 - map.ViewPixelX;
        int viewY = y + 16 - map.ViewPixelY;
        map.Mouse.Move(shift: default, viewX, viewY);
        Assert.Equal((target.X, target.Y), actual: (map.TargetSelection.Target.X, map.TargetSelection.Target.Y));
        map.Mouse.Down(MouseButton.Left, shift: default, viewX, viewY);
    }

    // The storm libraries that a storm links to and gives back.
    private static int CountImageLinks(UIContext ui)
    {
        ImageLibraryManagerList libraries = ui.Engine.GamePack.ImageLibraryManager.DiskList;
        return libraries.Objects[libraries.IndexOf("EFFECTS\\STORM1.ILB")]!.RefCount;
    }

    private static string SaveName(UIContext ui) => FileBoundary.WriteName($"{ui.Engine.StartupDirectory}Save\\Storm676.asg");

    // The load of the file dialog.
    private static void Load(UIContext ui, string name)
    {
        Assert.True(General.LoadGame(ui.General, name: name), userMessage: FileBoundary.LastFailure?.ToString());
        General.StartGame(ui.General);
    }

    private static void RunStorm(MainForm form, StringBuilder report, Hero? caster)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        int frame = 0;
        do
        {
            Run(form, count: 1);
            frame++;
        }
        while (frame < 300 && map.TokenManager.TokenExecutor.State.Contains(TokenExecutorStates.Executing));

        Note(form, report, label: $"event over after {frame} frames, caster dead={caster?.HasLeftGame} registered={caster is null || map.UnitControl.FindUnit(caster.UnitId) == caster}");
    }

    private sealed class WaitingEvent() : TokenEvent(null)
    {
        public bool IsDone { get; set; }

        public override ExecuteResult Execute(TokenExecutor executor) => IsDone ? ExecuteResult.Done : ExecuteResult.Retry;
    }

    // A move that fails in its second frame.
    private sealed class FailingMove() : MoveArmyTokenEvent(null)
    {
        public int FailureCount { get; private set; }
        public ArmyHexSprite? RemovedArmy { get; init; }
        public Exception? Error { get; private set; }

        public override ExecuteResult Execute(TokenExecutor executor)
        {
            try
            {
                return base.Execute(executor);
            }
            catch (Exception error)
            {
                Error = error;
                throw;
            }
        }

        public override MoveStatus ProcessMove()
        {
            FailureCount++;
            RemovedArmy?.Dispose();
            throw new InvalidOperationException("no move");
        }
    }

    // A sprite whose damage fails.
    private sealed class FailingTarget() : SingleHexSprite(null), IStormTarget
    {
        public int FailureCount { get; private set; }

        public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
        {
        }

        public override int Level => 26;

        public override int GetShowPriority() => 0;

        void IStormTarget.TakeStorm(StormType storm, int distance, PlayerId? player, MapFieldVisit visit)
        {
            FailureCount++;
            throw new InvalidOperationException("no damage");
        }
    }

    private static Hero PlaceCaster(StrategicMap map)
    {
        PlayerId human = map.SeatedPlayer!.Value;
        map.Players.GetPlayers(human).MagicControl.CheatEnabled = true;
        Hero hero = new(null) { Holder = map, Player = human, HeroName = "Caster" };
        hero.SetHeroResourceIndex(Enumerable.Range(1, count: 50).First(index => map.GetEngine().GamePack.HeroResources.GetHeroResource(index) is not null));
        _ = PlaceArmy(map, player: human, troop: hero);
        hero.SetHitPoints(1);
        return hero;
    }

    private static void Cast(StrategicMap map, Hero caster, SpellId spellId, MapCoordinate target)
    {
        StormSpell spell = map.GetEngine().GamePack.SpellControl.GetSpell<StormSpell>(spellId);
        Assert.True(spell.ExecuteStormSpell(caster, target.X, target.Y, mapLevel: target.MapLevel));
    }

    private static int CountStorms(StrategicMap map)
    {
        HashSet<Storm> storms = [];
        for (int mapLevel = 0; mapLevel < map.MapContainer.LevelCount; mapLevel++)
        {
            MapLevel level = map.MapContainer.GetMapLevel(mapLevel);
            for (int y = 0; y < level.Height; y++)
            {
                for (int x = 0; x < level.Width; x++)
                {
                    MapField field = level.GetField(x, y);
                    storms.UnionWith(field.HexSpriteList.Take(field.StoredCount).OfType<Storm>());
                }
            }
        }

        return storms.Count;
    }

    private static void Note(MainForm form, StringBuilder report, string label)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        IEnumerable<string> open = form.UI.General.Manager.Children.OfType<WindowControl>().Where(static window => window.Visible && window.Modal).Select(static window => $"{window.Owner?.GetType().Name}.{window.Name}");
        _ = report.AppendLine($"{label}: locks={map.AILockCount} storms={CountStorms(map)} queued={map.HasPendingEventLogs} open=[{string.Join(", ", values: open)}]");
    }

    private static void QueueWindow(StrategicMap map, Action reported)
    {
        ArmyHexSprite army = PlaceArmy(map, player: map.SeatedPlayer!.Value, troop: null);
        ArmyEventLog log = new(null, holder: map) { ArmyText = "After", Player = army.Army.Player, ArmyIcon = 2 };
        log.ArmyView.Setup(army.Army, selection: 255);
        log.DamageValues.Add(1);
        log.DamageTypes.Add(7);
        _ = log.Execute(immediate: false, trigger: ExecuteTrigger.User, done: _ => reported());
        _ = log.Release();
    }

    private static void CloseWindows(MainForm form)
    {
        foreach (WindowControl window in form.UI.General.Manager.Children.OfType<WindowControl>().Where(window => window.Visible && window.Modal && window != form.UI.MapWindow.MainWindow).ToList())
        {
            window.Visible = false;
        }

        Run(form, count: 5);
    }

    private static void CloseAllWindows(MainForm form)
    {
        for (int i = 0; i < 20 && form.UI.Engine.StrategicMap.HasPendingEventLogs; i++)
        {
            CloseWindows(form);
        }
    }

    // Every window of the queue opens and closes, and the queue has no lock at the end.
    private static void AssertWindowsOpen(MainForm form, StringBuilder report)
    {
        StrategicMap map = form.UI.Engine.StrategicMap;
        Run(form, count: 5);
        CloseAllWindows(form);
        Note(form, report, label: "after the windows so far");
        bool isDone = false;
        QueueWindow(map, reported: () => isDone = true);
        Run(form, count: 5);
        bool isOpen = form.UI.ArmyEventDialog.ArmyEventWindow.Visible;
        CloseWindows(form);
        int frameCount = 0;
        for (; frameCount < 50 && map.AILockCount != 0; frameCount++)
        {
            Run(form, count: 1);
        }

        Note(form, report, label: $"a new window opened={isOpen} done={isDone}, {frameCount} more frames");
        Assert.True(isOpen, userMessage: report.ToString());
        Assert.True(isDone, userMessage: report.ToString());
        Assert.Equal(0, actual: map.AILockCount);
        Assert.Equal(0, actual: CountStorms(map));
    }

    // A new army on free grass, with the given unit or a new unit that walks.
    private static ArmyHexSprite PlaceArmy(StrategicMap map, PlayerId player, Troop? troop, MapCoordinate? near = null)
    {
        (int x, int y) = FindFreeGrass(map, near);
        ArmyHexSprite army = new(null) { Holder = map };
        army.Army.SetPlayer(player);
        Assert.True(army.Army.AddUnit(troop ?? NewWalker(map, player)));
        Assert.True(map.PlaceHex(army, x, y, L: 0));
        return army;
    }

    private static Unit NewWalker(StrategicMap map, PlayerId player)
    {
        UnitResourceList resources = map.GetEngine().GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            if (resources.GetUnitResourceOrNull(i) is { } resource)
            {
                Unit unit = new(null) { Holder = map, Player = player };
                unit.SetUnitResource(resource);
                if (unit.GetMoveTypes() == MoveTypes.Walking)
                {
                    return unit;
                }
            }
        }

        throw new InvalidOperationException("No unit walks.");
    }

    // A hex of grass that the human sees, with no army or structure on it or next to it.
    private static (int X, int Y) FindFreeGrass(StrategicMap map, MapCoordinate? near = null)
    {
        MapLevel level = map.MapContainer.GetMapLevel(0);
        for (int y = 6; y < level.Height - 6; y++)
        {
            for (int x = 6; x < level.Width - 6; x++)
            {
                bool isFree = !map.FoggedForPlayer(x, y, L: 0, player: map.SeatedPlayer!.Value) && (near is not { } center || HexGeometry.DeltaHexToRadius(center.X, center.Y, x, y) <= 10);
                for (int hexNumber = 0; isFree && hexNumber < 19; hexNumber++)
                {
                    int nextX = 0;
                    int nextY = 0;
                    HexGeometry.CenterHexNumberToHex(x, y, hexNumber: hexNumber, ref nextX, ref nextY);
                    MapField field = level.GetField(nextX, nextY);
                    isFree = field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Grass && field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite<Structure>() is null;
                }

                if (isFree)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("The map has no free grass.");
    }

    private static void Run(MainForm form, int count)
    {
        for (int i = 0; i < count; i++)
        {
            form.Run((int)form.Display.PresentedFrames + 1);
        }
    }

    private async Task RunAlone(Action<MainForm, StringBuilder> play, [CallerMemberName] string name = "")
    {
        if (Environment.GetEnvironmentVariable(CaseVariable) == name)
        {
            Play(play);
            return;
        }

        ProcessStartInfo start = new("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("vstest");
        start.ArgumentList.Add(typeof(StormFinish676Tests).Assembly.Location);
        start.ArgumentList.Add($"/TestCaseFilter:FullyQualifiedName~{nameof(StormFinish676Tests)}.{name}");
        start.ArgumentList.Add("/logger:console;verbosity=detailed");
        start.Environment[CaseVariable] = name;
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(240));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        string log = await stdout + await stderr;
        output.WriteLine(log);
        Assert.True(process.ExitCode == 0, userMessage: log);
    }

    private static void Play(Action<MainForm, StringBuilder> play)
    {
        DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-o676-");
        StringBuilder report = new();
        try
        {
            LayeredFileSystem files = new(InstalledSave.Root, userDirectory: user.FullName);
            RtlHost.InstallHost(new QuietHost(InstalledSave.Root, files));
            HeadlessDisplayHost display = new(user.FullName, width: 640, height: 480) { CaptureWhen = static () => false };
            using MainForm form = MainForm.Create(display, argument: InstalledSave.Stage(user.FullName), mute: true, audioOutput: false);
            LegacyApplication.MessageHandler = text => report.AppendLine($"message: {text}");
            Run(form, count: 10);
            HeadlessHooks.SuppressAI = true;
            form.UI.NewTurnDialog.Window.Visible = false;
            Run(form, count: 5);
            play(form, report);
        }
        finally
        {
            Console.WriteLine(report);
            user.Delete(recursive: true);
        }
    }

    private sealed class QuietHost(string gameRoot, LayeredFileSystem files) : IRtlHost, IDialogService, IClock
    {
        public IFileSystem Files => files;
        public IDialogService Dialogs => this;
        public IClock Clock => this;
        public ISettingsStore Settings { get; } = Quiet();
        public string ExecutableName { get; } = files.ExpandPath(Path.Combine(gameRoot, "AoW.exe"));
        public string GameRoot { get; } = gameRoot;
        public DateTime Now => new(year: 2020, month: 1, day: 2, hour: 3, minute: 4, second: 5, kind: DateTimeKind.Utc);
        public uint TickCount => 0;
        public double ElapsedMilliseconds => 0;

        public void WaitMilliseconds(int milliseconds) => ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        public int Show(DialogRequest request) => request.DefaultResult;

        private static MemorySettingsStore Quiet()
        {
            MemorySettingsStore settings = new();
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\General\Skip Intro", value: true);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Music Enabled", value: false);
            settings.Write(@"\Software\Triumph Studios\Age of Wonders\Sound\Sound Effects Enabled", value: false);
            return settings;
        }
    }
}
