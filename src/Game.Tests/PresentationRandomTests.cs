using System.Globalization;
using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game.AI;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Platform;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 457. Picture draws use <see cref="PresentationRandom"/>. Port mode leaves the game seed
/// where the call found it. Under the emulation switch the same calls draw from that seed.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PresentationRandomTests
{
    private static readonly Lazy<PresentationSeedScan.Model> s_model = new(() => PresentationSeedScan.Read(AppContext.BaseDirectory));

    [Fact]
    public void APortDrawLeavesRandSeedAloneAndRepeatsAfterARestart()
    {
        EngineFixture.Engine.Random.Seed = 12_345;
        PresentationRandom.Restart();
        int[] first = Draws(32);
        Assert.Equal(12_345, EngineFixture.Engine.Random.Seed);
        PresentationRandom.Restart();
        Assert.Equal(first, Draws(32));
        Assert.All(first, draw => Assert.InRange(draw, low: 0, high: 6));
        Assert.True(first.Distinct().Count() > 1);
    }

    [Fact]
    public void AnEmulatedDrawMatchesTheGameGenerator()
    {
        EngineFixture.Engine.Random.Seed = 12_345;
        int expected = EngineFixture.Engine.Random.Next(7);
        int after = EngineFixture.Engine.Random.Seed;
        EngineFixture.Engine.Random.Seed = 12_345;
        Assert.Equal(expected, PresentationRandom.Draw(7, emulate: true));
        Assert.Equal(after, EngineFixture.Engine.Random.Seed);
        PresentationRandom.SetSeed(99, emulate: true);
        Assert.Equal(99, EngineFixture.Engine.Random.Seed);
    }

    [Fact]
    public void EveryGameSeedSiteIsOnTheRuleList()
    {
        PresentationSeedScan.Model model = s_model.Value;
        HashSet<string> listed = [.. PresentationSeedRules.Sites.Select(entry => entry.Site)];
        List<string> missing = [.. model.Sites.Where(site => !listed.Contains(site))];
        List<string> stale = [.. listed.Where(site => !model.Sites.Contains(site))];
        Assert.True(missing.Count == 0 && stale.Count == 0,
            userMessage: "Missing rule sites:" + Environment.NewLine + string.Join(Environment.NewLine, values: missing)
            + Environment.NewLine + "Stale rule entries: " + string.Join(", ", values: stale));
    }

    [Fact]
    public void PresentationEntryPointsAreScanRoots()
    {
        PresentationSeedScan.Model model = s_model.Value;
        string[] expected =
        [
            "FileDialogWindow.InitializeComponent",
            "MapEvents.TheMapArmySelected",
            "TurnButton.CheckMouseDown",
            "GameMapMouse.Down",
            "MainForm.MouseDown",
            "HexSpriteMapViewer.SetSceneL",
            "ClassRegistry.Register",
            "WorldMap.SpheresDone",
            "CampaignJoinDialog.LeaderCustomized",
            "FileDialogWindow.CampaignMapProgress",
            "General.LoadGame",
            "MainForm.Resize",
            "MainForm.CloseRequested",
            "MainForm.DesktopChanged",
            "MainForm.FocusChanged",
            "MainForm.DisplayUpdateFrame",
        ];
        string[] missing = [.. expected.Where(root => !model.Roots.Contains(root))];
        Assert.True(missing.Length == 0, userMessage: "Missing presentation roots: " + string.Join(", ", values: missing));
    }

    [Fact]
    public void PictureRootsReachNoUnguardedRuleDraw()
    {
        PresentationSeedScan.Model model = s_model.Value;
        Assert.Contains("CityScreen.ShowCity", collection: model.Roots);
        Assert.Contains("ProductionScreen.ShowPlace", collection: model.Roots);
        Assert.Contains("BattleEffectSprite.NewFrame", collection: model.Roots);
        Assert.Contains("WorldEffectHexSprite.NewFrame", collection: model.Roots);
        HashSet<string> rules = [.. PresentationSeedRules.Sites.Select(entry => entry.Site)];
        IReadOnlyList<string> reached = model.UnguardedReaches(rules);
        IReadOnlyList<string> paths = model.UnguardedPaths(rules);
        HashSet<string> allowed = [.. PresentationSeedRules.AnimationReaches.Select(entry => entry.Site)];
        List<string> missing = [.. reached.Where(site => !allowed.Contains(site))];
        List<string> stale = [.. allowed.Where(site => !reached.Contains(site))];
        Assert.True(missing.Count == 0 && stale.Count == 0,
            userMessage: "Unguarded rule draws:" + Environment.NewLine + string.Join(Environment.NewLine, values: missing)
            + Environment.NewLine + "Stale animation reaches: " + string.Join(", ", values: stale)
            + Environment.NewLine + "Paths: " + string.Join(Environment.NewLine, values: paths));
        Assert.DoesNotContain(paths, path => path.StartsWith("RandomBattleMapGenerator.RandomMap :: CityScreen.ShowCity >", comparisonType: StringComparison.Ordinal));
        Assert.DoesNotContain(paths, path => path.StartsWith("RandomBattleMapGenerator.RandomMap :: ProductionScreen.ShowPlace >", comparisonType: StringComparison.Ordinal));
    }

    [Fact]
    public void PictureRootsReachNoUnallowedSynchronizedDraw()
    {
        PresentationSeedScan.Model model = s_model.Value;
        IReadOnlyList<string> reached = model.SynchronizedReaches();
        HashSet<string> allowed = [.. PresentationSeedRules.SynchronizedReaches.Select(entry => entry.Site)];
        List<string> missing = [.. reached.Where(site => !allowed.Contains(site))];
        List<string> stale = [.. allowed.Where(site => !reached.Contains(site))];
        Assert.True(missing.Count == 0 && stale.Count == 0,
            userMessage: "Synchronized draws:" + Environment.NewLine + string.Join(Environment.NewLine, values: missing)
            + Environment.NewLine + "Stale synchronized entries: " + string.Join(", ", values: stale)
            + Environment.NewLine + "Paths: " + string.Join(Environment.NewLine, values: model.SynchronizedPaths()));
        Assert.True(model.ChecksSynchronization("TerrainMapObject.TerrainResourcePick"),
            userMessage: "TerrainMapObject.TerrainResourcePick holds no Synchronized check, so its allow entry names no check in the code.");
        Assert.NotNull(model.SynchronizedPathFrom(root: "CityScreen.ShowCity", site: "TerrainMapObject.TerrainResourcePick"));
    }

    [Fact]
    public void ListedMethodsKeepTheirGameOpCount()
    {
        PresentationSeedScan.Model model = s_model.Value;
        Assert.True(model.FoldCollisions.Count == 0,
            userMessage: "Folded names that are more than one method:" + Environment.NewLine + string.Join(Environment.NewLine, values: model.FoldCollisions));
        List<string> mismatch = [];
        foreach ((string site, _) in PresentationSeedRules.Sites)
        {
            int actual = model.GameOpCounts.GetValueOrDefault(site);
            int expected = PresentationSeedRules.GameOps.GetValueOrDefault(site);
            if (expected != actual)
            {
                mismatch.Add(site + " expected " + expected.ToString(CultureInfo.InvariantCulture) + " actual " + actual.ToString(CultureInfo.InvariantCulture));
            }
        }

        Assert.True(mismatch.Count == 0, userMessage: string.Join(Environment.NewLine, values: mismatch));
    }

    [Fact]
    public void ListedMethodsKeepTheirSynchronizedOpCount()
    {
        PresentationSeedScan.Model model = s_model.Value;
        List<string> mismatch = [];
        foreach ((string site, _) in PresentationSeedRules.Sites)
        {
            int actual = model.SynchronizedOpCounts.GetValueOrDefault(site);
            int expected = PresentationSeedRules.SynchronizedOps.GetValueOrDefault(site);
            if (expected != actual)
            {
                mismatch.Add(site + " expected " + expected.ToString(CultureInfo.InvariantCulture) + " actual " + actual.ToString(CultureInfo.InvariantCulture));
            }
        }

        Assert.True(mismatch.Count == 0, userMessage: string.Join(Environment.NewLine, values: mismatch));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TremorsFramesLeaveTheGameSeedToTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        CombatMap combat = new(null, holder: EngineFixture.Engine);
        using IDisposable combatScope = EngineFixture.UseCombatMap(combat);
        const int seed = 42_000;
        int shortSeed = SeedAfterTremors(frames: 2, seed);
        int longSeed = SeedAfterTremors(frames: 6, seed);
        if (emulate)
        {
            Assert.NotEqual(seed, shortSeed);
            Assert.NotEqual(shortSeed, longSeed);
        }
        else
        {
            Assert.Equal(seed, shortSeed);
            Assert.Equal(seed, longSeed);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AViewSpriteWritesThePictureSeed(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        BirdsViewHexSprite sprite = new(null) { Holder = EngineFixture.Engine };
        int level = scope.Map.ViewMapLevel;
        SetField(sprite, "_layer", level);
        SetField(sprite, "_frame", -2);
        const int seed = 9_001;
        EngineFixture.Engine.Random.Seed = seed;
        sprite.Show(pixelXSurface: 0, pixelYSurface: 0, lockedSurface: default);
        if (emulate)
        {
            Assert.NotEqual(seed, EngineFixture.Engine.Random.Seed);
        }
        else
        {
            Assert.Equal(seed, EngineFixture.Engine.Random.Seed);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMasteryShowWritesThePictureSeed(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        scope.Map.ExplorationEnabled = false;
        SetField(scope.Map, "ViewWidthHex", 1);
        SetField(scope.Map, "ViewHeightHex", 1);
        scope.Level.GetField(0, 0).SetTerrain(TerrainType.Grass);
        FireMastery spell = new(null, holder: EngineFixture.Engine);
        spell.CastImages?.Dispose();
        spell.CastImages = CastImages();
        Animation animation = new(null) { FrameCounter = 100 };
        const int seed = 9_002;
        EngineFixture.Engine.Random.Seed = seed;
        try
        {
            spell.ShowAnimation(animation, pixelXSurface: 0, pixelYSurface: 0, surface: default);
            if (emulate)
            {
                Assert.NotEqual(seed, EngineFixture.Engine.Random.Seed);
            }
            else
            {
                Assert.Equal(seed, EngineFixture.Engine.Random.Seed);
            }
        }
        finally
        {
            spell.CastImages?.Dispose();
        }
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ACityPreviewLeavesTheNextRuleDrawToTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using SaveSession session = new();
        const int seed = 4_321;
        const int defenders = 9_999;
        session.Engine.Random.Seed = seed;
        int bare = session.Engine.Random.Next(97);
        session.Engine.Random.Seed = seed;
        session.Map.DefendersSeed = defenders;
        RandomBattleMapGenerator generator = new(session.Engine);
        CombatMap? preview = generator.BuildGuardedPreview(hexX: 1, hexY: 1, hexLevel: 0);
        Assert.NotNull(preview);
        int after = session.Engine.Random.Next(97);
        if (emulate)
        {
            Assert.NotEqual(bare, after);
        }
        else
        {
            Assert.Equal(bare, after);
            Assert.Equal(defenders, session.Map.DefendersSeed);
        }
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void PreviewsOutsideSynchronizationShowNoInvalidRandomMessage(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using SaveSession session = new();
        Assert.False(session.Map.Synchronized);
        List<string> messages = [];
        Action<string> savedHandler = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = messages.Add;
        try
        {
            RandomBattleMapGenerator generator = new(session.Engine);
            int previewCount = 0;
            int placedOverviewUnitCount = 0;
            int cityCount = 0;
            int productionPlaceCount = 0;
            int bridgeCount = 0;
            HashSet<(int HexX, int HexY, int HexLevel)> previewTargets = [];
            MapContainer container = session.Map.MapContainer ?? throw new InvalidOperationException("The save loaded no map.");
            for (int levelIndex = 0; levelIndex < container.LevelCount; levelIndex++)
            {
                foreach (MapField field in container.GetMapLevel(levelIndex).Fields)
                {
                    for (int spriteIndex = 0; spriteIndex < field.Count; spriteIndex++)
                    {
                        object? sprite = field.GetChild(spriteIndex);
                        (int hexX, int hexY, int hexLevel) target = sprite switch
                        {
                            City city => (city.HexX, city.HexY, city.HexLevel),
                            ProductionPlace place => (place.HexX, place.HexY, place.HexLevel),
                            Structure structure => (structure.HexX, structure.HexY, structure.HexLevel),
                            HexBridge bridge => (bridge.HexX, bridge.HexY, bridge.HexLevel),
                            _ => (-1, -1, -1),
                        };
                        if (target.hexLevel < 0 || !previewTargets.Add(target))
                        {
                            continue;
                        }

                        switch (sprite)
                        {
                            case City:
                                cityCount += 1;
                                break;
                            case ProductionPlace:
                                productionPlaceCount += 1;
                                break;
                            case HexBridge:
                                bridgeCount += 1;
                                break;
                            default:
                                break;
                        }

                        int gameSeedBeforePreview = session.Engine.Random.Seed;
                        int defendersSeedBeforePreview = session.Map.DefendersSeed;
                        using CombatMap? preview = generator.BuildGuardedPreview(hexX: target.hexX, hexY: target.hexY, hexLevel: target.hexLevel);
                        previewCount += 1;
                        if (!emulate)
                        {
                            Assert.Equal(gameSeedBeforePreview, session.Engine.Random.Seed);
                            Assert.Equal(defendersSeedBeforePreview, session.Map.DefendersSeed);
                        }

                        if (preview is not null)
                        {
                            placedOverviewUnitCount += PlaceOverviewUnits(session.Engine, sprite, preview);
                        }
                    }
                }
            }

            Assert.True(cityCount > 0);
            Assert.True(productionPlaceCount > 0);
            Assert.True(bridgeCount > 0);
            Assert.True(placedOverviewUnitCount > 0);
            Assert.True(previewCount >= cityCount + productionPlaceCount + bridgeCount);
            Assert.True(messages.Count == 0, userMessage: string.Join(Environment.NewLine, values: messages));
        }
        finally
        {
            LegacyApplication.MessageHandler = savedHandler;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CombatReplayLeavesTheLiveRuleSeedsToTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        using CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
        using RandomCombatAction first = new() { Holder = EngineFixture.Engine };
        using RandomCombatAction second = new() { Holder = EngineFixture.Engine };
        using NewCombatRoundCombatAction trailing = new(null) { Holder = EngineFixture.Engine };
        _ = logbook.Actions.AddChild(first);
        _ = logbook.Actions.AddChild(second);
        _ = logbook.Actions.AddChild(trailing);
        const int gameSeed = 123_456;
        const int defendersSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        int expectedFirst = EngineFixture.Engine.Random.Next(100);
        int expectedSecond = EngineFixture.Engine.Random.Next(100);
        int expectedThird = EngineFixture.Engine.Random.Next(100);
        int expectedFourth = EngineFixture.Engine.Random.Next(100);
        EngineFixture.Engine.Random.Seed = gameSeed;
        scope.Map.DefendersSeed = defendersSeed;
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(logbook);
        List<string> messages = [];
        Action<string> savedHandler = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = messages.Add;
        try
        {
            viewer.SetPosition(3);
            if (!emulate)
            {
                Assert.Equal(expectedFirst, first.Result);
                Assert.Equal(expectedSecond, second.Result);
            }

            viewer.SetPosition(0);
            viewer.Play();
            for (int i = 0; i < 8 && viewer.Position < 3; i++)
            {
                viewer.Update();
            }
        }
        finally
        {
            LegacyApplication.MessageHandler = savedHandler;
        }

        Assert.Equal(3, viewer.Position);
        Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
        if (emulate)
        {
            Assert.Equal(4, messages.Count);
            Assert.Equal(0, first.Result);
            Assert.Equal(0, second.Result);
        }
        else
        {
            Assert.Empty(messages);
            Assert.Equal(expectedThird, first.Result);
            Assert.Equal(expectedFourth, second.Result);
        }
    }

    [Fact]
    public void SlowCombatActionsAcrossTicksDrawOneSequenceAndLeaveLiveSeeds()
    {
        using EmulatedOriginalBugs emulation = new(false);
        using MapScope scope = new();
        using CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
        using SlowCombatAction first = new() { Holder = EngineFixture.Engine };
        using SlowCombatAction second = new() { Holder = EngineFixture.Engine };
        using NewCombatRoundCombatAction trailing = new(null) { Holder = EngineFixture.Engine };
        _ = logbook.Actions.AddChild(first);
        _ = logbook.Actions.AddChild(second);
        _ = logbook.Actions.AddChild(trailing);
        const int gameSeed = 123_456;
        const int defendersSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        int expectedFirst = EngineFixture.Engine.Random.Next(100);
        int expectedSecond = EngineFixture.Engine.Random.Next(100);
        EngineFixture.Engine.Random.Seed = gameSeed;
        scope.Map.DefendersSeed = defendersSeed;
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(logbook);
        viewer.Play();
        for (int i = 0; i < 80 && viewer.Position < 3; i++)
        {
            viewer.Update();
            Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
            Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
        }

        Assert.Equal(3, viewer.Position);
        Assert.Equal(expectedFirst, first.Result);
        Assert.Equal(expectedSecond, second.Result);
    }

    [Fact]
    public void MixedDirectAndMapDrawsUseOneReplaySequence()
    {
        using EmulatedOriginalBugs emulation = new(false);
        using MapScope scope = new();
        using CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
        using DirectDrawCombatAction first = new() { Holder = EngineFixture.Engine };
        using RandomCombatAction second = new() { Holder = EngineFixture.Engine };
        using NewCombatRoundCombatAction trailing = new(null) { Holder = EngineFixture.Engine };
        _ = logbook.Actions.AddChild(first);
        _ = logbook.Actions.AddChild(second);
        _ = logbook.Actions.AddChild(trailing);
        const int gameSeed = 123_456;
        const int defendersSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        int expectedFirst = EngineFixture.Engine.Random.Next(100);
        int expectedSecond = EngineFixture.Engine.Random.Next(100);
        EngineFixture.Engine.Random.Seed = gameSeed;
        scope.Map.DefendersSeed = defendersSeed;
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(logbook);
        viewer.SetPosition(3);
        Assert.Equal(expectedFirst, first.Result);
        Assert.Equal(expectedSecond, second.Result);
        Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
    }

    [Fact]
    public void SetPositionFollowedByUpdateContinuesOneReplaySequence()
    {
        using EmulatedOriginalBugs emulation = new(false);
        using MapScope scope = new();
        using CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
        using DirectDrawCombatAction first = new() { Holder = EngineFixture.Engine };
        using SlowCombatAction second = new() { Holder = EngineFixture.Engine };
        using NewCombatRoundCombatAction trailing = new(null) { Holder = EngineFixture.Engine };
        _ = logbook.Actions.AddChild(first);
        _ = logbook.Actions.AddChild(second);
        _ = logbook.Actions.AddChild(trailing);
        const int gameSeed = 123_456;
        const int defendersSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        int expectedFirst = EngineFixture.Engine.Random.Next(100);
        int expectedSecond = EngineFixture.Engine.Random.Next(100);
        EngineFixture.Engine.Random.Seed = gameSeed;
        scope.Map.DefendersSeed = defendersSeed;
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(logbook);
        viewer.SetPosition(2);
        Assert.Equal(expectedFirst, first.Result);
        Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
        viewer.Play();
        for (int i = 0; i < 80 && viewer.Position < 3; i++)
        {
            viewer.Update();
            Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
            Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
        }

        Assert.Equal(3, viewer.Position);
        Assert.Equal(expectedSecond, second.Result);
    }

    [Fact]
    public void ReplayExceptionRestoresLiveSeeds()
    {
        using EmulatedOriginalBugs emulation = new(false);
        using MapScope scope = new();
        using CombatLogbook logbook = new(null) { Holder = EngineFixture.Engine };
        using ThrowingCombatAction first = new() { Holder = EngineFixture.Engine };
        using NewCombatRoundCombatAction trailing = new(null) { Holder = EngineFixture.Engine };
        _ = logbook.Actions.AddChild(first);
        _ = logbook.Actions.AddChild(trailing);
        const int gameSeed = 123_456;
        const int defendersSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        scope.Map.DefendersSeed = defendersSeed;
        using CombatViewer viewer = new(EngineFixture.Engine);
        viewer.Initialize(logbook);
        _ = Assert.Throws<InvalidOperationException>(() => viewer.SetPosition(2));
        Assert.Equal(gameSeed, EngineFixture.Engine.Random.Seed);
        Assert.Equal(defendersSeed, scope.Map.DefendersSeed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RazePredictionLeavesRandSeedToTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        using AIExecutor executor = new(null) { Holder = EngineFixture.Engine };
        scope.Map.AIExecutor = executor;
        using RazePredictionStructure structure = new() { Holder = EngineFixture.Engine };
        const int gameSeed = 56_789;
        const int predictionSeed = 98_765;
        EngineFixture.Engine.Random.Seed = gameSeed;
        string reason = "";
        _ = structure.CanRaze(PlayerId.Player1, reason: ref reason);
        Assert.Equal(emulate ? predictionSeed : gameSeed, EngineFixture.Engine.Random.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DamageBloodDrawsFromThePictureGenerator(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        CombatMap combatMap = new(null, holder: EngineFixture.Engine);
        _ = AttachLevel(combatMap, width: 8, height: 8);
        using IDisposable combatScope = EngineFixture.UseCombatMap(combatMap);
        Battle battle = new(null) { Holder = EngineFixture.Engine };
        BloodlessTroop troop = new(null) { Holder = EngineFixture.Engine };
        troop.SetHitPoints(1);
        DecayUnit unit = new(null) { Holder = EngineFixture.Engine, Combat = battle };
        unit.SetUnit(troop);
        PlacedUnitHexSprite sprite = new(null, hexX: 2, hexY: 2) { Holder = EngineFixture.Engine };
        sprite.Initialize(unit);
        // Vertical speed sets the arc point count, so it draws RandSeed. Ten comets of eleven
        // segments are 110 calls of Random(25). Horizontal speed, angle and blood stay on the
        // picture seed. This troop has no blood.
        const int seed = 77_777;
        const int verticalDraws = 110;
        EngineFixture.Engine.Random.Seed = seed;
        for (int i = 0; i < verticalDraws; i++)
        {
            _ = EngineFixture.Engine.Random.Next(25);
        }

        int verticalSeed = EngineFixture.Engine.Random.Seed;
        EngineFixture.Engine.Random.Seed = seed;
        _ = unit.ExecuteDamage(damage: 10);
        if (emulate)
        {
            Assert.NotEqual(seed, EngineFixture.Engine.Random.Seed);
            Assert.NotEqual(verticalSeed, EngineFixture.Engine.Random.Seed);
        }
        else
        {
            Assert.Equal(verticalSeed, EngineFixture.Engine.Random.Seed);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GroupBehaviorAfterHatredFramesFollowsTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        scope.Map.SynchronizeBegin();
        Player player = new(null) { Holder = EngineFixture.Engine };
        const int seed = 80_000;
        Action<RandomTraceEvent>? previous = EngineFixture.Engine.Random.Trace;
        try
        {
            RandomTraceEvent one = BehaviorAfter(scope.Map, player, frames: 1, seed);
            RandomTraceEvent four = BehaviorAfter(scope.Map, player, frames: 4, seed);
            Assert.NotEqual(one.Before, one.After);
            Assert.Equal("random", one.Kind);
            Assert.Equal(10, one.Argument);
            if (emulate)
            {
                Assert.NotEqual(one.Result, four.Result);
            }
            else
            {
                Assert.Equal(one.Result, four.Result);
                Assert.Equal(one.After, four.After);
            }
        }
        finally
        {
            EngineFixture.Engine.Random.Trace = previous;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindTerrainResourceDrawFollowsTheSwitch(bool emulate)
        => AssertStoredDraw(emulate, draw: terrain => terrain.FindTerrainResource(3));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindCompatibleResourceDrawFollowsTheSwitch(bool emulate)
        => AssertStoredDraw(emulate, draw: terrain => terrain.FindCompatibleResource(terrainType: 3, overlayType: 1, decorationType: -1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindTerrainResourceOutsideASynchronizedStepDrawsTheGameSeed(bool emulate)
        => AssertUnsynchronizedDraw(emulate, draw: terrain => terrain.FindTerrainResource(3));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindCompatibleResourceOutsideASynchronizedStepDrawsTheGameSeed(bool emulate)
        => AssertUnsynchronizedDraw(emulate, draw: terrain => terrain.FindCompatibleResource(terrainType: 3, overlayType: 1, decorationType: -1));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GroupBehaviorDrawFollowsTheSwitch(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        scope.Map.SynchronizeBegin();
        Player player = new(null) { Holder = EngineFixture.Engine };
        const int defenders = 81_000;
        const int rand = 12_345;
        scope.Map.DefendersSeed = defenders;
        EngineFixture.Engine.Random.Seed = rand;
        _ = player.AIControl.GetRandomGroupBehavior();
        AssertSeedMoved(emulate, defendersSeed: scope.Map.DefendersSeed, defenders: defenders, rand: rand);
    }

    private static void AssertStoredDraw(bool emulate, Action<TerrainMapObject> draw)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        scope.Map.SynchronizeBegin();
        TerrainMapObject terrain = TerrainWithTwoResources();
        const int defenders = 82_000;
        const int rand = 12_345;
        scope.Map.DefendersSeed = defenders;
        EngineFixture.Engine.Random.Seed = rand;
        draw(terrain);
        AssertSeedMoved(emulate, defendersSeed: scope.Map.DefendersSeed, defenders: defenders, rand: rand);
    }

    // The overview placement of CityScreen.ShowCity and ProductionScreen.ShowPlace, after the guard.
    private static int PlaceOverviewUnits(GameEngine engine, object? sprite, CombatMap preview)
    {
        int placedUnitCount = 0;
        switch (sprite)
        {
            case City city:
                {
                    using ArmyHSList armies = new(null) { Holder = engine };
                    _ = city.ListArmies(armies);
                    for (int armyIndex = 0; armyIndex < armies.GetCount(); armyIndex++)
                    {
                        ArmyHexSprite army = armies[armyIndex];
                        int direction = HexGeometry.DeltaHexToHexNumber(city.HexX, city.HexY, army.HexX, army.HexY);
                        for (int unitIndex = 0; unitIndex < army.Army.Units.Count; unitIndex++)
                        {
                            placedUnitCount += CombatMap.PlaceOverviewUnit(unit: army.Army.Units.GetUnit(unitIndex), map: preview, position: direction, index: unitIndex) ? 1 : 0;
                        }
                    }

                    break;
                }

            case ProductionPlace place:
                {
                    ArmyHexSprite? army = place.Owner.GetArmyHexSprite();
                    if (army is not null)
                    {
                        for (int unitIndex = 0; unitIndex < army.Army.Units.Count; unitIndex++)
                        {
                            placedUnitCount += CombatMap.PlaceOverviewUnit(unit: army.Army.Units.GetUnit(unitIndex), map: preview, position: 0, index: unitIndex) ? 1 : 0;
                        }
                    }

                    break;
                }

            default:
                break;
        }

        return placedUnitCount;
    }

    private static void AssertUnsynchronizedDraw(bool emulate, Action<TerrainMapObject> draw)
    {
        using EmulatedOriginalBugs emulation = new(emulate);
        using MapScope scope = new();
        Assert.False(scope.Map.Synchronized);
        TerrainMapObject terrain = TerrainWithTwoResources();
        const int defenders = 83_000;
        const int rand = 12_345;
        scope.Map.DefendersSeed = defenders;
        EngineFixture.Engine.Random.Seed = rand;
        List<string> messages = [];
        Action<string> savedHandler = LegacyApplication.MessageHandler;
        LegacyApplication.MessageHandler = messages.Add;
        try
        {
            draw(terrain);
        }
        finally
        {
            LegacyApplication.MessageHandler = savedHandler;
        }

        Assert.Empty(messages);
        Assert.Equal(defenders, scope.Map.DefendersSeed);
        Assert.NotEqual(rand, EngineFixture.Engine.Random.Seed);
    }

    private static void AssertSeedMoved(bool emulate, int defendersSeed, int defenders, int rand)
    {
        if (emulate)
        {
            Assert.Equal(defenders, defendersSeed);
            Assert.NotEqual(rand, EngineFixture.Engine.Random.Seed);
        }
        else
        {
            Assert.NotEqual(defenders, defendersSeed);
            Assert.Equal(defendersSeed, EngineFixture.Engine.Random.Seed);
        }
    }

    private static TerrainMapObject TerrainWithTwoResources()
    {
        MapObjectResourceList list = new(null);
        TerrainMapObjectResource own = ListedResource(terrainType: 3);
        TerrainMapObjectResource other = ListedResource(terrainType: 3);
        own.AttachToEngineAfterChildren(EngineFixture.Engine);
        _ = list.AddChild(own);
        _ = list.AddChild(other);
        FixedListTerrain terrain = new(list);
        terrain.SetResource(own);
        return terrain;
    }

    private static TerrainMapObjectResource ListedResource(int terrainType)
    {
        TerrainMapObjectResource resource = new(null) { Holder = EngineFixture.Engine, TerrainType = terrainType, DecorationType = -1 };
        return resource;
    }

    private sealed class FixedListTerrain(MapObjectResourceList resources) : TerrainMapObject(null)
    {
        public override MapObjectResourceList GetResourceList(GameEngine engine) => resources;
    }

    // Two loads of one save in one engine, with picture draws between them. The load restarts the
    // picture seed, so the hex sides, the water frames and the frame-table image indexes match.
    [InstalledManifestFact(playedSave: true)]
    public void TwoLoadsOfOneSaveBuildTheSamePictures()
    {
        using EmulatedOriginalBugs emulation = new(false);
        using SaveSession session = new();
        PictureSnapshot first = Snapshot(session.Map, pack: session.Engine.GamePack);
        PresentationRandom.SetSeed(51_000, emulate: false);
        for (int i = 0; i < 13; i++)
        {
            _ = PresentationRandom.Draw(9);
        }

        // The engine skips a scenario set it already holds. Clearing the held name makes the second
        // load read that set again, so the image indexes are draws of this load.
        SetField(session.Engine, name: "HssFileName", value: "");
        session.Reload();
        PictureSnapshot second = Snapshot(session.Map, pack: session.Engine.GamePack);
        Assert.NotEmpty(first.Sides);
        Assert.NotEmpty(first.WaterFrames);
        Assert.NotEmpty(first.ImageIndexes);
        Assert.Equal(first.Sides, second.Sides);
        Assert.Equal(first.WaterFrames, second.WaterFrames);
        Assert.Equal(first.ImageIndexes, second.ImageIndexes);
    }

    private static int[] Draws(int count)
    {
        int[] draws = new int[count];
        for (int i = 0; i < count; i++)
        {
            draws[i] = PresentationRandom.Draw(7, emulate: false);
        }

        return draws;
    }

    private static int SeedAfterTremors(int frames, int seed)
    {
        BattleEffectSprite sprite = new(null) { Holder = EngineFixture.Engine, EffectType = BattleEffectType.Tremors };
        EngineFixture.Engine.Random.Seed = seed;
        for (int i = 0; i < frames; i++)
        {
            sprite.NewFrame(sender: null, e: EventArgs.Empty);
        }

        return EngineFixture.Engine.Random.Seed;
    }

    private static RandomTraceEvent BehaviorAfter(StrategicMap map, Player player, int frames, int seed)
    {
        EngineFixture.Engine.Random.Seed = seed;
        map.DefendersSeed = seed;
        PresentationRandom.Restart();
        WorldEffectHexSprite effect = map.AddEffect(WorldEffectType.Hatred);
        for (int i = 0; i < frames; i++)
        {
            effect.NewFrame(sender: null, e: EventArgs.Empty);
        }

        List<RandomTraceEvent> events = [];
        EngineFixture.Engine.Random.Trace = events.Add;
        _ = player.AIControl.GetRandomGroupBehavior();
        EngineFixture.Engine.Random.Trace = null;
        return Assert.Single(events, candidate => candidate.Kind == "random");
    }

    private static ImageSequenceList CastImages()
    {
        RecordingImage recorder = new();
        CustomImageLibrary library = new(null);
        CustomImageLibrary.ImageItem[] images = new CustomImageLibrary.ImageItem[8];
        for (int i = 0; i < images.Length; i++)
        {
            images[i] = new() { Image = recorder, Reference = -1 };
        }

        SetField(library, "Images", images);
        SetField(library, "_count", images.Length);
        ImageSequence sequence = new(null);
        SetField(sequence, "ImageLibrary", library);
        sequence.SequenceMode = SequenceMode.Up;
        ImageSequenceList cast = new(null, imageLibrary: null);
        _ = cast.Add(sequence);
        return cast;
    }

    private static MapLevel AttachLevel(GameMap map, int width, int height)
    {
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(width, height);
        container.Width = width;
        container.Height = height;
        container.LevelCount = 1;
        map.MapContainer = container;
        return level;
    }

    private static void SetField(object target, string name, object? value)
        => (MemberNames.Field(target.GetType(), name) ?? throw new MissingFieldException(name)).SetValue(target, value);

    private static readonly FieldInfo s_waterFrame = MemberNames.Field(typeof(WaterHex), name: "_animationFrame")
        ?? throw new MissingFieldException(className: nameof(WaterHex), fieldName: "_animationFrame");

    private static PictureSnapshot Snapshot(StrategicMap map, GamePack pack)
    {
        List<int> sides = [];
        List<int> waterFrames = [];
        MapContainer container = map.MapContainer ?? throw new InvalidOperationException("The save loaded no map.");
        for (int levelIndex = 0; levelIndex < container.LevelCount; levelIndex++)
        {
            foreach (MapField field in container.GetMapLevel(levelIndex).Fields)
            {
                for (int spriteIndex = 0; spriteIndex < field.Count; spriteIndex++)
                {
                    switch (field.GetChild(spriteIndex))
                    {
                        case WaterHex water:
                            sides.Add(water.Sides);
                            waterFrames.Add((int)(s_waterFrame.GetValue(water) ?? throw new InvalidOperationException("A water hex has no animation frame.")));
                            break;
                        case IsometricHex hex:
                            sides.Add(hex.Sides);
                            break;
                        default:
                            break;
                    }
                }
            }
        }

        List<int> imageIndexes = [];
        CollectResources(pack.MapObjectResourceList, indexes: imageIndexes);
        CollectResources(pack.CombatResources, indexes: imageIndexes);
        CollectSequences(pack.ImageSequences, indexes: imageIndexes);
        return new PictureSnapshot(sides, WaterFrames: waterFrames, ImageIndexes: imageIndexes);
    }

    private static void CollectResources(MapObjectResourceList? resources, List<int> indexes)
    {
        if (resources is null)
        {
            return;
        }

        foreach (CatalogSlot<MapObjectResource> resourceRow in CatalogSequence.Forward<MapObjectResource>(resources))
        {
            CollectSequences(resourceRow.Entry.ImageSequenceList, indexes: indexes);
        }
    }

    private static void CollectSequences(ImageSequenceList? sequences, List<int> indexes)
    {
        if (sequences is null)
        {
            return;
        }

        for (int i = 0; i < sequences.Count; i++)
        {
            for (ImageSequence? sequence = sequences.GetImageSequence(i); sequence is not null; sequence = sequence.Next)
            {
                if (sequence.SequenceMode is SequenceMode.FrameTable or SequenceMode.RandomFrameTable)
                {
                    indexes.Add(sequence.ImageIndex);
                }
            }
        }
    }

    private readonly record struct PictureSnapshot(List<int> Sides, List<int> WaterFrames, List<int> ImageIndexes);

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
            MapContainer container = new(null) { Holder = EngineFixture.Engine };
            Level = new MapLevel(container);
            Level.CreateMapFieldList(7, 7);
            container.Map = Map;
            container.Width = 7;
            container.Height = 7;
            container.LevelCount = 1;
            Map.MapContainer = container;
        }

        public StrategicMap Map { get; }

        public MapLevel Level { get; }

        public void Dispose() => _previous.Dispose();
    }

    private sealed class PlacedUnitHexSprite(CustomNode? owner, sbyte hexX, sbyte hexY) : TacticalBattleUnitHexSprite(owner)
    {
        public override sbyte HexX => hexX;

        public override sbyte HexY => hexY;

        public override sbyte HexLevel => 0;

        public override void Deactivate()
        {
        }
    }

    private sealed class DecayUnit(CustomNode? owner) : TacticalBattleUnit(owner)
    {
        public override bool GetAbilityEnabled(AbilityId ability) => ability == AbilityId.Decay;

        public override void KillUnit()
        {
        }
    }

    private sealed class BloodlessTroop(CustomNode? owner) : Troop(owner)
    {
        private int _hitPoints = 5;

        public override BloodType BloodType => BloodType.None;

        public override int GetHitPoints() => _hitPoints;

        public override void SetHitPoints(sbyte value) => _hitPoints = value;
    }

    private sealed class RandomCombatAction() : CombatAction(null!)
    {
        public int Result { get; private set; }

        protected override void ExecuteCore(Battle combat) => Result = combat.GetEngine().StrategicMap.Random(100);

        public override bool Play(CombatViewer viewer)
        {
            Execute(viewer.Combat);
            return false;
        }
    }

    private sealed class DirectDrawCombatAction() : CombatAction(null!)
    {
        public int Result { get; private set; }

        protected override void ExecuteCore(Battle combat) => Result = GetEngine().Random.Next(100);
    }

    private sealed class SlowCombatAction() : CombatAction(null!)
    {
        public int Result { get; private set; }

        protected override void ExecuteCore(Battle combat) => Result = combat.GetEngine().StrategicMap.Random(100);

        public override bool Play(CombatViewer viewer)
        {
            if (viewer.Time == viewer.Delay)
            {
                Execute(viewer.Combat);
            }

            return viewer.Delay * 2 > viewer.Time;
        }
    }

    private sealed class ThrowingCombatAction() : CombatAction(null!)
    {
        protected override void ExecuteCore(Battle combat)
        {
            _ = GetEngine().Random.Next(100);
            throw new InvalidOperationException("replay");
        }
    }

    private sealed class RazePredictionStructure() : Structure(null)
    {
        public override bool Razeable => true;

        public override int ListUnits(UnitUserList list) => 0;

        public override bool GenerateRazeDefenders(PlayerId? player, UnitList units)
        {
            GetEngine().Random.Seed = 98_765;
            return false;
        }
    }

    private sealed class RecordingImage() : LibraryImage(null!)
    {
        public override void Show(int x, int y, in LockedSurface surface)
        {
        }
    }

    // One engine, the shipped save, and the host state that load replaces.
    private sealed class SaveSession : IDisposable
    {
        private readonly IFileSystem _savedFiles = RtlHost.Files;
        private readonly string _savedCurrentDirectory = Directory.GetCurrentDirectory();
        private readonly string _savedExeName = LegacyApplication.Application.ExeName;
        private readonly string _savedImagePath = ImageLibraries.BaseImageLibraryPath;
        private readonly string _savedSoundPath = AudioHost.BaseSoundEnginePath;
        private readonly string _savedLocalizationDirectory = LocalizationRuntime.StartupDirectory;
        private readonly StrategicMap? _savedEngineMap = EngineFixture.Engine.StrategicMap;
        private readonly GamePack? _savedEnginePack = EngineFixture.Engine.GamePack;
        private readonly CombatMap? _savedEngineCombatMap = EngineFixture.Engine.CombatMap;
        private readonly GameEngine? _engine;
        private readonly InstalledGameGuard _guard = new(InstalledSave.Root);
        private readonly DirectoryInfo _userDirectory = Directory.CreateTempSubdirectory("openaow-presentation-");
        private bool _disposed;

        public StrategicMap Map { get; private set; }

        public SaveSession()
        {
            try
            {
                // The InstalledSession shape: the installed root reads, and
                // every write lands in a temporary user directory, with the
                // guard over the install.
                LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: _userDirectory.FullName);
                _ = layered.SetCurrentDirectory(InstalledSave.Root);
                RtlHost.Files = layered;
                LegacyApplication.Application.ExeName = Path.Combine(InstalledSave.Root, path2: "AoW.exe");
                Startup.InitializeAll();
                _engine = Startup.CreateEngine(PlayerInput.Unattended);
                CombatClasses.Register(Engine);
                Engine.Registry.SetAutoSave(false);
                Map = ReadSave();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public GameEngine Engine => _engine ?? throw new InvalidOperationException("The save engine is gone.");

        public void Reload() => Map = ReadSave();

        private StrategicMap ReadSave()
        {
            Engine.LoadHsm(InstalledSave.Stage(_userDirectory.FullName), edit: false, progress: null, profile: GameProfile.WorldMap);
            return Assert.IsType<StrategicMap>(Engine.HexSpriteMap);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _engine?.Dispose();
                _guard.Verify();
            }
            finally
            {
                // The restores run even when the engine disposal or the guard
                // throws, so a failed session leaves no host state behind.
                Directory.Delete(_userDirectory.FullName, recursive: true);
                Directory.SetCurrentDirectory(_savedCurrentDirectory);
                RtlHost.Files = _savedFiles;
                LegacyApplication.Application.ExeName = _savedExeName;
                ImageLibraries.BaseImageLibraryPath = _savedImagePath;
                AudioHost.BaseSoundEnginePath = _savedSoundPath;
                LocalizationRuntime.StartupDirectory = _savedLocalizationDirectory;
                EngineFixture.Engine.StrategicMap = _savedEngineMap;
                EngineFixture.Engine.GamePack = _savedEnginePack;
                EngineFixture.Engine.CombatMap = _savedEngineCombatMap;
            }
        }
    }
}
