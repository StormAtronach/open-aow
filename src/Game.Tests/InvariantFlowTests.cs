using System.Globalization;
using Aow.Formats;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.Events;
using Aow.Game.Invariants;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Platform;
using Aow.Rtl.Localize;

namespace Aow.Game.Tests;

/// <summary>
/// Headless token-event tests for the human-only flows of issue 404: accepting a hero offer,
/// disbanding a unit and an army, splitting and merging armies, a unit deserting and simultaneous
/// turns. Each test loads the shipped save into an unattended engine, runs the flow through its
/// token event and asserts that the invariant checker ran and reported nothing.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class InvariantFlowTests
{
    // The stored set name takes the Delphi form on every platform, as the
    // startup directory does, and the install guard passes over the session.
    [InstalledManifestFact(playedSave: true)]
    public void InstalledSessionStoresTheSetNameInDelphiForm()
    {
        using InstalledSession session = new();
        Assert.Equal("release\\release.hss", session.Engine.HssFileName[^19..].ToLowerInvariant());
        Assert.DoesNotContain(expected: '/', collection: session.Engine.HssFileName);
    }

    [InstalledManifestFact(playedSave: true)]
    public void AcceptingAHeroOfferThroughNegotiateTokenEventKeepsAllInvariants()
    {
        using InstalledSession session = new();
        StrategicMap map = session.Map;
        PlayerId buyerId = PlayerId.Player1;
        Player buyer = map.Players[buyerId];
        buyer.SetGems(10_000);

        map.SynchronizeBegin();
        HeroEmergeEventLog? offer;
        try
        {
            buyer.MakeHeroEmerge(Player.HeroEmergeMode.Normal);
            offer = FindHeroEmergeLog(buyer);
            if (offer is null)
            {
                buyer.MakeHeroEmerge(Player.HeroEmergeMode.FirstHero);
                offer = FindHeroEmergeLog(buyer);
            }
        }
        finally
        {
            map.SynchronizeEnd();
        }

        Assert.NotNull(offer);
        Hero? hero = map.UnitControl.FindUnit<Hero>(offer.UnitId);
        Assert.NotNull(hero);
        Assert.Equal(PlayerId.Independent, hero.Player);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        int gemsBefore = buyer.Gems;
        long checksBefore = InvariantChecks.CheckCount;
        HeroJoinEventLog? joinLog = offer.CreateHeroJoinEventLog();
        Assert.NotNull(joinLog);
        string errorText = "";
        bool isAccepted = joinLog.Accept(ref errorText);
        _ = joinLog.Release();
        Assert.True(isAccepted, userMessage: errorText);

        session.DrainPlayer(buyerId);

        Assert.Equal(buyerId, hero.Player);
        Assert.Contains(hero, collection: HeroesOf(buyer));
        Assert.True(buyer.Gems <= gemsBefore);
        Assert.True(InvariantChecks.CheckCount > checksBefore);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Negative control: dropping the joined hero from the player's hero list breaks player-heroes.
        AssertDetectsBreak(
            map,
            expectedRule: "player-heroes",
            breakState: () => _ = buyer.Heroes.RemoveChild(hero),
            restoreState: () => _ = buyer.Heroes.AddChild(hero));
    }

    [InstalledManifestFact(playedSave: true)]
    public void DisbandingAUnitAndAnArmyThroughDisbandUnitTokenEventKeepsAllInvariants()
    {
        using InstalledSession session = new();
        StrategicMap map = session.Map;
        PlayerId playerId = PlayerId.Player1;
        Player player = map.Players[playerId];

        (Army multiArmy, Troop unitToDisband) = FindMultiUnitArmyWithNonLeader(player);
        int countBefore = multiArmy.Count;
        long checksBeforeUnit = InvariantChecks.CheckCount;

        EnqueueDisband(session.Engine, map: map, player: playerId, unitId: unitToDisband.UnitId);
        session.DrainPlayer(playerId);

        Assert.Equal(PlayerId.Independent, unitToDisband.Player);
        Assert.False(ReferenceEquals(unitToDisband.Owner, multiArmy));
        Assert.Equal(countBefore - 1, multiArmy.Count);
        Assert.True(InvariantChecks.CheckCount > checksBeforeUnit);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Disband the sole unit of a single-unit army not on a player structure so the army
        // itself transfers to Independent (DisbandUnitTokenEvent.cs:66).
        (Army singleArmy, Troop lastUnit) = PrepareSingleUnitArmyOffStructure(session, player: player, playerId: playerId);
        long checksBeforeArmy = InvariantChecks.CheckCount;

        EnqueueDisband(session.Engine, map: map, player: playerId, unitId: lastUnit.UnitId);
        session.DrainPlayer(playerId);

        Assert.Equal(PlayerId.Independent, lastUnit.Player);
        Assert.DoesNotContain(singleArmy, collection: ArmiesOf(player));
        Assert.True(InvariantChecks.CheckCount > checksBeforeArmy);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Negative control: leaving the disbanded army in the former player's army list breaks player-armies.
        AssertDetectsBreak(
            map,
            expectedRule: "player-armies",
            breakState: () => _ = player.Armies.AddChild(singleArmy),
            restoreState: () => _ = player.Armies.RemoveChild(singleArmy));
    }

    [InstalledManifestFact(playedSave: true)]
    public void SplittingAndMergingArmiesThroughMoveTokenEventsKeepsAllInvariants()
    {
        using InstalledSession session = new();
        StrategicMap map = session.Map;
        PlayerId playerId = PlayerId.Player1;
        Player player = map.Players[playerId];

        (ArmyHexSprite originSprite, int unitIndex, MapCoordinate neighbor) = FindSplittableArmyAndEmptyNeighbor(map, player: player);
        MapCoordinate origin = originSprite.Army.Location;
        int originalCount = originSprite.Army.Count;
        Troop splitTroop = originSprite.Army.Units[unitIndex];
        int selectionMask = 1 << unitIndex;
        splitTroop.SetMovePoints(splitTroop.Moves);

        long checksBeforeSplit = InvariantChecks.CheckCount;
        Assert.True(ArmyHexSprite.MoveArmyMapCoordinate(originSprite, selection: selectionMask, x: neighbor.X, y: neighbor.Y, mapLevel: neighbor.MapLevel, force: false));
        session.DrainPlayer(playerId);

        ArmyHexSprite? remainingSprite = map.MapContainer.GetField(origin.X, origin.Y, origin.MapLevel).GetArmyHexSprite();
        ArmyHexSprite? splitSprite = map.MapContainer.GetField(neighbor.X, neighbor.Y, neighbor.MapLevel).GetArmyHexSprite();
        Assert.NotNull(remainingSprite?.Army);
        Assert.NotNull(splitSprite?.Army);
        Assert.Equal(originalCount - 1, remainingSprite.Army.Count);
        Assert.Equal(1, splitSprite.Army.Count);
        Assert.Same(splitTroop, splitSprite.Army.Units[0]);
        Assert.True(InvariantChecks.CheckCount > checksBeforeSplit);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        splitTroop.SetMovePoints(splitTroop.Moves);
        long checksBeforeMerge = InvariantChecks.CheckCount;
        Assert.True(ArmyHexSprite.MoveArmyMapCoordinate(splitSprite, selection: 0xFF, x: origin.X, y: origin.Y, mapLevel: origin.MapLevel, force: false));
        session.DrainPlayer(playerId);

        Assert.Null(map.MapContainer.GetField(neighbor.X, neighbor.Y, neighbor.MapLevel).GetArmyHexSprite());
        ArmyHexSprite? mergedSprite = map.MapContainer.GetField(origin.X, origin.Y, origin.MapLevel).GetArmyHexSprite();
        Assert.NotNull(mergedSprite?.Army);
        Assert.Equal(originalCount, mergedSprite.Army.Count);
        Assert.True(InvariantChecks.CheckCount > checksBeforeMerge);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Negative control: pointing the merged army's stored location away from its field breaks army-location.
        Army mergedArmy = mergedSprite.Army;
        AssertDetectsBreak(
            map,
            expectedRule: "army-location",
            breakState: () => mergedArmy.Location = neighbor,
            restoreState: () => mergedArmy.Location = origin);
    }

    [InstalledManifestFact(playedSave: true)]
    public void AUnitDesertingThroughEndTurnTokenEventKeepsAllInvariants()
    {
        using InstalledSession session = new();
        StrategicMap map = session.Map;
        PlayerId playerId = PlayerId.Player1;
        Player player = map.Players[playerId];

        // Split one non-leader unit into a solo army so no leader masks its low morale.
        (Army soloArmy, Troop soloUnit) = PrepareSingleUnitArmyOffStructure(session, player: player, playerId: playerId);
        int race = soloUnit.GetRace();
        Assert.True(race >= 0);
        map.Races.GetRace(race).SetPlayerRelationValue(playerId, value: 0);
        _ = soloUnit.UpdateMoraleValue();
        Assert.Equal(Army.PartyStatus.Unruly, soloArmy.GetPartyStatus(255));

        map.DefendersSeed = 1;
        long checksBefore = InvariantChecks.CheckCount;
        for (int round = 0; round < 6 && soloUnit.Player == playerId; round++)
        {
            for (int step = 0; step < map.Players.Count && soloUnit.Player == playerId; step++)
            {
                PlayerId current = map.CurrentPlayer ?? PlayerId.Player1;
                EnqueueEndTurn(session.Engine, map: map, player: current, day: map.Day, mode: EndTurnTokenEventMode.EndTurn);
                session.DrainPlayer(current);
            }
        }

        Assert.Equal(PlayerId.Independent, soloUnit.Player);
        Assert.True(InvariantChecks.CheckCount > checksBefore);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Negative control: keeping the deserted unit assigned to its former player inside the Independent army breaks army-troops.
        AssertDetectsBreak(
            map,
            expectedRule: "army-troops",
            breakState: () => soloUnit.Player = playerId,
            restoreState: () => soloUnit.Player = PlayerId.Independent);
    }

    [InstalledManifestFact(playedSave: true)]
    public void SimultaneousTurnsThroughEndTurnTokenEventsKeepAllInvariants()
    {
        using InstalledSession session = new();
        StrategicMap map = session.Map;
        map.SetupPlayerControl(PlayMode.Simultaneous, connection: PlayerConnectionType.Local);
        _ = Assert.IsType<SimultaneousPlayerControl>(map.PlayerControl);

        int startDay = map.Day;
        List<PlayerId> playing = [];
        for (int slot = 1; slot < map.Players.Count; slot++)
        {
            Player player = map.Players[slot];
            if (player.Status == PlayerStatus.Playing)
            {
                PlayerId id = PlayerId.FromInt32(slot);
                playing.Add(id);
                map.TokenManager.CreatePlayer(id);
                map.TokenManager.GetTokenControl(id).Active = true;
            }
        }

        Assert.True(playing.Count >= 2);
        PlayerId first = playing[0];
        long checksBefore = InvariantChecks.CheckCount;

        // End turn then cancel end turn for the first player before every playing player finishes the day.
        EnqueueEndTurn(session.Engine, map: map, player: first, day: startDay, mode: EndTurnTokenEventMode.EndTurn);
        session.DrainPlayer(first);
        Assert.True(map.Players[first].SingleProcessCycle);
        Assert.Equal(startDay, map.Day);

        EnqueueEndTurn(session.Engine, map: map, player: first, day: startDay, mode: EndTurnTokenEventMode.CancelEndTurn);
        session.DrainPlayer(first);
        Assert.False(map.Players[first].SingleProcessCycle);
        Assert.Equal(startDay, map.Day);

        foreach (PlayerId playerId in playing)
        {
            EnqueueEndTurn(session.Engine, map: map, player: playerId, day: startDay, mode: EndTurnTokenEventMode.EndTurn);
            session.DrainPlayer(playerId);
        }

        Assert.Equal(startDay + 1, map.Day);
        Assert.True(InvariantChecks.CheckCount > checksBefore);
        Assert.Empty(session.Reported);
        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));

        // Negative control: duplicating a player slot in the turn order breaks player-slots.
        AssertDetectsBreak(
            map,
            expectedRule: "player-slots",
            breakState: () => map.TurnOrder.Add(1),
            restoreState: () => map.TurnOrder.RemoveAt(map.TurnOrder.Count - 1));
    }

    private static void AssertDetectsBreak(StrategicMap map, string expectedRule, Action breakState, Action restoreState)
    {
        breakState();
        try
        {
            IReadOnlyList<InvariantViolation> violations = InvariantChecks.Check(InvariantWorld.Of(map));
            Assert.Contains(violations, violation => violation.Rule == expectedRule);
        }
        finally
        {
            restoreState();
        }

        Assert.Empty(InvariantChecks.Check(InvariantWorld.Of(map)));
    }

    private static void EnqueueDisband(GameEngine engine, StrategicMap map, PlayerId player, int unitId)
    {
        DisbandUnitTokenEvent tokenEvent = new(null)
        {
            Holder = engine,
            Player = player,
            UnitId = unitId,
        };
        map.TokenManager.GetTokenControl(player).AddEvent(tokenEvent);
        _ = tokenEvent.Release();
    }

    private static void EnqueueEndTurn(GameEngine engine, StrategicMap map, PlayerId player, int day, EndTurnTokenEventMode mode)
    {
        EndTurnTokenEvent tokenEvent = new(null)
        {
            Holder = engine,
            Player = player,
            Day = day,
            Mode = mode,
        };
        map.TokenManager.GetTokenControl(player).AddEvent(tokenEvent);
        _ = tokenEvent.Release();
    }

    private static HeroEmergeEventLog? FindHeroEmergeLog(Player player)
    {
        for (int i = player.EventLogbook.GetCount() - 1; i >= 0; i--)
        {
            if (player.EventLogbook[i] is HeroEmergeEventLog log)
            {
                return log;
            }
        }

        return null;
    }

    private static List<Hero> HeroesOf(Player player)
    {
        List<Hero> result = [];
        for (int i = 0; i < player.Heroes.GetCount(); i++)
        {
            if (player.Heroes.GetChild(i) is Hero hero)
            {
                result.Add(hero);
            }
        }

        return result;
    }

    private static List<Army> ArmiesOf(Player player)
    {
        List<Army> result = [];
        ArmyList list = player.Armies.Holder;
        for (int i = 0; i < list.GetCount(); i++)
        {
            if (list.GetChild(i) is Army army)
            {
                result.Add(army);
            }
        }

        return result;
    }

    private static (Army Army, Troop Unit) FindMultiUnitArmyWithNonLeader(Player player)
    {
        foreach (Army army in ArmiesOf(player))
        {
            if (army.Count < 2 || army.Location == MapCoordinate.None)
            {
                continue;
            }

            for (int i = 0; i < army.Units.Count; i++)
            {
                Troop troop = army.Units[i];
                if (troop is not Leader && !troop.GetAbilityEnabled(AbilityId.Summoned))
                {
                    return (army, troop);
                }
            }
        }

        throw new InvalidOperationException("No multi-unit army with a non-leader unit was found.");
    }

    private static (Army Army, Troop Unit) PrepareSingleUnitArmyOffStructure(InstalledSession session, Player player, PlayerId playerId)
    {
        StrategicMap map = session.Map;
        foreach (Army army in ArmiesOf(player))
        {
            if (army.Count == 1 && army.Location != MapCoordinate.None)
            {
                Troop troop = army.Units[0];
                MapField field = map.MapContainer.GetField(army.Location.X, army.Location.Y, army.Location.MapLevel);
                if (troop is not Leader && !troop.GetAbilityEnabled(AbilityId.Summoned) && field.FindNoneTransparentHexSprite<PlayerStructure>() is null)
                {
                    return (army, troop);
                }
            }
        }

        // Split one non-leader unit onto an empty non-structure neighbor so we have a clean 1-unit army.
        (ArmyHexSprite originSprite, int unitIndex, MapCoordinate neighbor) = FindSplittableArmyAndEmptyNeighbor(map, player: player, isNonLeaderRequired: true);
        Troop splitTroop = originSprite.Army.Units[unitIndex];
        splitTroop.SetMovePoints(splitTroop.Moves);
        Assert.True(ArmyHexSprite.MoveArmyMapCoordinate(originSprite, selection: 1 << unitIndex, x: neighbor.X, y: neighbor.Y, mapLevel: neighbor.MapLevel, force: false));
        session.DrainPlayer(playerId);

        ArmyHexSprite? singleSprite = map.MapContainer.GetField(neighbor.X, neighbor.Y, neighbor.MapLevel).GetArmyHexSprite();
        Assert.NotNull(singleSprite?.Army);
        return (singleSprite.Army, singleSprite.Army.Units[0]);
    }

    private static (ArmyHexSprite Sprite, int UnitIndex, MapCoordinate Neighbor) FindSplittableArmyAndEmptyNeighbor(StrategicMap map, Player player, bool isNonLeaderRequired = false)
    {
        foreach (Army army in ArmiesOf(player))
        {
            if (army.Count < 2 || army.Location == MapCoordinate.None)
            {
                continue;
            }

            ArmyHexSprite? sprite = army.GetArmyHexSprite();
            if (sprite is null)
            {
                continue;
            }

            for (int unitIndex = 0; unitIndex < army.Units.Count; unitIndex++)
            {
                Troop candidate = army.Units[unitIndex];
                if (isNonLeaderRequired && (candidate is Leader || candidate.GetAbilityEnabled(AbilityId.Summoned) || candidate.GetUnitType() == UnitType.Machine || candidate.GetRace() < 0))
                {
                    continue;
                }

                int selection = 1 << unitIndex;
                int savedMoves = candidate.GetMovePoints();
                candidate.SetMovePoints(candidate.Moves);
                try
                {
                    for (int direction = 1; direction <= 6; direction++)
                    {
                        int neighborX = 0;
                        int neighborY = 0;
                        HexGeometry.CenterHexNumberToHex(army.Location.X, army.Location.Y, hexNumber: direction, ref neighborX, ref neighborY);
                        if (neighborX < 0 || neighborY < 0 || neighborX >= map.MapContainer.Width || neighborY >= map.MapContainer.Height)
                        {
                            continue;
                        }

                        MapField field = map.MapContainer.GetField(neighborX, neighborY, army.Location.MapLevel);
                        if (field.GetArmyHexSprite() is not null)
                        {
                            continue;
                        }

                        if (isNonLeaderRequired && field.FindNoneTransparentHexSprite<PlayerStructure>() is not null)
                        {
                            continue;
                        }

                        MoveControlSettings settings = new(null) { Holder = sprite };
                        settings.SetSourcePosition(sprite.HexX, sprite.HexY, sprite.HexLevel);
                        settings.Player = army.Player;
                        settings.ArmyHexSprite = sprite;
                        settings.Selection = selection;
                        settings.SetDestinationPosition(neighborX, neighborY, army.Location.MapLevel);
                        settings.MovePointTable = army.CreateMovePointTable(selection);
                        map.MoveControl.ProcessMove(settings);
                        bool isPathFound = settings.Path.Count == 2;
                        _ = settings.Release();
                        if (isPathFound)
                        {
                            return (sprite, unitIndex, new MapCoordinate((sbyte)neighborX, (sbyte)neighborY, army.Location.MapLevel));
                        }
                    }
                }
                finally
                {
                    candidate.SetMovePoints(savedMoves);
                }
            }
        }

        throw new InvalidOperationException("No splittable army with an empty passable neighbor was found.");
    }

    internal sealed class InstalledSession : IDisposable
    {
        private readonly IFileSystem _savedFiles;
        private readonly string _savedCurrentDirectory;
        private readonly string _savedExeName;
        private readonly string _savedImagePath;
        private readonly string _savedSoundPath;
        private readonly string _savedLocalizationDirectory;
        private readonly StrategicMap? _savedGlobalMap;
        private readonly GamePack? _savedGlobalPack;
        private readonly CombatMap? _savedGlobalCombatMap;
        private readonly StrategicMap? _savedEngineMap;
        private readonly GamePack? _savedEnginePack;
        private readonly CombatMap? _savedEngineCombatMap;
        private readonly bool _wasRandomizeSuppressed;
        private readonly int _savedRandSeed;
        private readonly DirectoryInfo _userDirectory;
        private readonly InstalledGameGuard _guard;

        public InstalledSession()
        {
            _savedFiles = RtlHost.Files;
            _savedCurrentDirectory = Directory.GetCurrentDirectory();
            _savedExeName = LegacyApplication.Application.ExeName;
            _savedImagePath = ImageLibraries.BaseImageLibraryPath;
            _savedSoundPath = AudioHost.BaseSoundEnginePath;
            _savedLocalizationDirectory = LocalizationRuntime.StartupDirectory;
            _savedGlobalMap = EngineFixture.GlobalMap;
            _savedGlobalPack = EngineFixture.GlobalPack;
            _savedGlobalCombatMap = EngineFixture.GlobalCombatMap;
            _savedEngineMap = EngineFixture.Engine.StrategicMap;
            _savedEnginePack = EngineFixture.Engine.GamePack;
            _savedEngineCombatMap = EngineFixture.Engine.CombatMap;
            _wasRandomizeSuppressed = DelphiRandom.SuppressRandomize;
            _savedRandSeed = DelphiRandom.RandSeed;

            _guard = new InstalledGameGuard(InstalledSave.Root);
            // The same shape as every real host: the installed root reads, and
            // every write lands in a temporary user directory.
            _userDirectory = Directory.CreateTempSubdirectory("openaow-installed-");
            try
            {
                LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: _userDirectory.FullName);
                _ = layered.SetCurrentDirectory(InstalledSave.Root);
                RtlHost.Files = layered;
                LegacyApplication.Application.ExeName = Path.Combine(InstalledSave.Root, "AoW.exe");
                Startup.InitializeAll();
                Engine = Startup.CreateEngine(PlayerInput.Unattended);
                CombatClasses.Register(Engine);
                Engine.Registry.SetAutoSave(false);
                Engine.LoadHsm(InstalledSave.Stage(_userDirectory.FullName), edit: false, progress: null!, profile: GameProfile.WorldMap);
                Map = (StrategicMap)Engine.HexSpriteMap!;
                Viewer = new HexSpriteMapViewer(null) { HexSpriteMap = Map, SceneWidth = 1024, SceneHeight = 768 };
                Map.ExecutingEventLog += (_, e) =>
                {
                    if (e.Info.Log is MessageEventLog message)
                    {
                        _ = message.Ok();
                    }

                    e.Info.Done?.Invoke(e.Info.Log);
                };
                InvariantChecks.Violated += OnViolation;
                Map.Activate();
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        public GameEngine Engine { get; }

        public StrategicMap Map { get; }

        public HexSpriteMapViewer Viewer { get; }

        public List<InvariantViolation> Reported { get; } = [];

        public void DrainPlayer(PlayerId player)
        {
            for (int step = 0; step < 500; step++)
            {
                Map.TokenManager.Process();
                if (Map.TokenManager.PlayerReady(player))
                {
                    return;
                }
            }

            throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, handler: $"Token queue for player {player} did not drain."));
        }

        private void OnViolation(object? sender, InvariantViolationEventArgs e) => Reported.Add(e.Violation);

        public void Dispose()
        {
            // Each restore runs in its own step, so a failed engine disposal or guard check
            // leaves no host state behind.
            RestoreSteps.Run(
                static _ => { },
                ("violations", () => InvariantChecks.Violated -= OnViolation),
                ("viewer", () => Viewer?.Dispose()),
                ("engine", () => Engine?.Dispose()),
                ("guard", _guard.Verify),
                ("user directory", () => Directory.Delete(_userDirectory.FullName, recursive: true)),
                ("randomize", () => DelphiRandom.SuppressRandomize = _wasRandomizeSuppressed),
                ("rand seed", () => DelphiRandom.RandSeed = _savedRandSeed),
                ("current directory", () => Directory.SetCurrentDirectory(_savedCurrentDirectory)),
                ("files", () => RtlHost.Files = _savedFiles),
                ("executable", () => LegacyApplication.Application.ExeName = _savedExeName),
                ("image path", () => ImageLibraries.BaseImageLibraryPath = _savedImagePath),
                ("sound path", () => AudioHost.BaseSoundEnginePath = _savedSoundPath),
                ("localization", () => LocalizationRuntime.StartupDirectory = _savedLocalizationDirectory),
                ("engine map", () => EngineFixture.Engine.StrategicMap = _savedEngineMap!),
                ("map", () => StrategicMap.Current = _savedGlobalMap!),
                ("engine pack", () => EngineFixture.Engine.GamePack = _savedEnginePack!),
                ("pack", () => GamePack.Current = _savedGlobalPack!),
                ("engine combat map", () => EngineFixture.Engine.CombatMap = _savedEngineCombatMap!),
                ("combat map", () => CombatMap.Current = _savedGlobalCombatMap!));
        }
    }
}
