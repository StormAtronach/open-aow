using Aow.Formats;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Saves;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Platform;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 415: whole tactical battles at a walled city that no attacking unit can breach or pass,
/// on a battle map the game generates from the installed data. The battle AI plays both sides.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SiegeBattleTests(ITestOutputHelper output)
{
    // A battle that ends takes a few thousand frames. The cap stops a stalled battle.
    internal const int FrameLimit = 200_000;

    internal sealed record SiegeOutcome(CombatResult Result, int Frames, bool HasMeleeFled, bool HasShooterFled, int DefenderHitPointsLost, string State, bool IsCityTaken)
    {
        // The rounds of an auto-resolved battle.
        public int Rounds { get; init; }

        // The round in which the melee unit reached a flee location, or 0.
        public int MeleeFledRound { get; init; }

        // The first plan of the attacker's battle AI (phase 4 done, AoWTC.pas:1993-2003): the melee unit's
        // own flee flag after its damage evaluation, and whether it got a flee move.
        public bool? MeleeCanFleeInFirstPlan { get; init; }

        public bool HasMeleeFleeMoveInFirstPlan { get; init; }

        // Whether the shooter stays in the first plan (BattleAI.IsSiegeShooter), and the plan's round.
        public bool IsShooterStayingInFirstPlan { get; init; }

        public int FirstPlanRound { get; init; }

        // Executed action types and participants for the switch-on and switch-off choice census.
        public string ChoiceTrace { get; init; } = "";

        public bool EmulatesOriginalBugs { get; init; }
    }

    internal sealed class Siege : IDisposable
    {
        private readonly InvariantFlowTests.InstalledSession _session = new();
        private readonly bool _wasTactical = HeadlessHooks.Tactical;
        private readonly int _tacticalBattles = HeadlessHooks.TacticalBattles;
        private readonly int _tacticalSelections = HeadlessHooks.TacticalSelections;
        private readonly int _tacticalExecutions = HeadlessHooks.TacticalExecutions;
        private readonly bool _wasDrivingHumanSeats = HeadlessHooks.DriveHumanSeats;

        // Dispose restores every hook to its value from before construction and disposes the
        // session, so a throw here runs it before it rethrows.
        public Siege()
        {
            try
            {
                HeadlessHooks.Tactical = true;
                HeadlessHooks.TacticalBattles = 0;
                HeadlessHooks.TacticalSelections = 0;
                HeadlessHooks.TacticalExecutions = 0;
                HeadlessHooks.DriveHumanSeats = true;
                // As the headless host's TacticalInput does: the viewer shows the battle, and the turn banner
                // ends at once, so the battle AI takes each turn (TTBWindow.TCTurnButtonAnimDone).
                Map.CombatMapCreated += (_, _) =>
                {
                    CombatMap combat = Map.CombatMap!;
                    _session.Viewer.HexSpriteMap = combat;
                    combat.TurnChanged += (_, _) => combat.EndTurnPending = true;
                };
                Map.CombatMapDestroyed += (_, _) => _session.Viewer.HexSpriteMap = Map;
            }
            catch
            {
                ConstructionUndo.Call(Dispose);
                throw;
            }
        }

        public StrategicMap Map => _session.Map;

        // Called before each frame of a tactical battle.
        public Action<CombatMap>? BeforeFrame { get; init; }

        // The terrain the attacked city stands on, or null for the city's own.
        public TerrainType? CityTerrain { get; set; }

        public void Dispose()
        {
            HeadlessHooks.Tactical = _wasTactical;
            HeadlessHooks.TacticalBattles = _tacticalBattles;
            HeadlessHooks.TacticalSelections = _tacticalSelections;
            HeadlessHooks.TacticalExecutions = _tacticalExecutions;
            HeadlessHooks.DriveHumanSeats = _wasDrivingHumanSeats;
            _session.Dispose();
        }

        public Unit NewUnit(Func<Unit, bool> isWanted, Comparison<Unit> preference)
        {
            List<Unit> candidates = [];
            UnitResourceList resources = Map.GetEngine().GamePack.UnitResources;
            for (int i = 0; i < resources.Count; i++)
            {
                if (resources.GetUnitResource(i) is { } resource)
                {
                    Unit candidate = new(null) { Holder = Map.GetEngine() };
                    candidate.SetUnitResource(resource);
                    if (isWanted(candidate))
                    {
                        candidates.Add(candidate);
                    }
                }
            }

            candidates.Sort(preference);
            return candidates.Count != 0 ? candidates[0] : throw new InvalidOperationException("No unit resource fits.");
        }

        public SiegeOutcome Attack(IReadOnlyList<Troop> attackers, Unit defender, Unit? melee, Unit? shooter, Action? afterPlacing = null) => Attack(attackers, defender: defender, melee: melee, shooter: shooter, isTactical: true, afterPlacing: afterPlacing);

        // An auto-resolved attack: the game's fast battle, with no forced tactical battle.
        public (bool IsCityTaken, int DefenderHitPointsLost, CombatResult Result, int Rounds, string ChoiceTrace, bool EmulatesOriginalBugs) AutoResolve(IReadOnlyList<Troop> attackers, Unit defender)
        {
            HeadlessHooks.Tactical = false;
            SiegeOutcome outcome = Attack(attackers, defender: defender, melee: null, shooter: null, isTactical: false, afterPlacing: null);
            return (outcome.IsCityTaken, outcome.DefenderHitPointsLost, outcome.Result, outcome.Rounds, outcome.ChoiceTrace, outcome.EmulatesOriginalBugs);
        }

        private SiegeOutcome Attack(IReadOnlyList<Troop> attackers, Unit defender, Unit? melee, Unit? shooter, bool isTactical, Action? afterPlacing)
        {
            (City city, MapCoordinate from) = FindQuietCity();
            PlayerId attackingPlayer = attackers[0] is Hero { Player: { } heroPlayer } ? heroPlayer : PlayerId.Player1;
            PlayerId defendingPlayer = attackingPlayer == PlayerId.Player2 ? PlayerId.Player1 : PlayerId.Player2;
            Map.Players.GetPlayers(attackingPlayer)!.Status = PlayerStatus.Playing;
            Map.Players.GetPlayers(defendingPlayer)!.Status = PlayerStatus.Playing;
            Map.Players.SetDiplomaticRelation(attackingPlayer, otherPlayer: defendingPlayer, relation: DiplomaticRelation.War);
            city.SetPlayer(defendingPlayer);
            city.WallType = (int)WallType.Wood;
            MapCoordinate location = city.MapCoordinate;
            MapField cityField = Map.MapContainer!.GetField(location.X, location.Y, location.MapLevel);
            if (CityTerrain is { } terrain)
            {
                // A structure answers its own terrain (Structur.PAS:1281), and the battle takes the city
                // hex's terrain (Battle.Setup) and copies it to the city on the battle map.
                typeof(ImageLibraryTerrainMapObject).GetProperty(nameof(ImageLibraryTerrainMapObject.TerrainType))!.SetValue(city, value: (int)terrain);
                cityField.SetTerrain(terrain);
                cityField.UpdateMapField();
                Assert.Equal((int)terrain, cityField.TerrainNumber);
            }

            Assert.Equal(WallType.Wood, cityField.GetWallType());
            _ = Place(defendingPlayer, field: cityField, units: [defender]);
            ArmyHexSprite attackingSprite = Place(attackingPlayer, field: Map.MapContainer.GetField(from.X, from.Y, from.MapLevel), units: attackers);
            afterPlacing?.Invoke();
            int defenderHitPoints = defender.GetHitPoints();

            MovePath path = [];
            _ = path.AddMapCoordinate(location.X, location.Y, mapLevel: location.MapLevel);
            _ = path.AddMapCoordinate(from.X, from.Y, mapLevel: from.MapLevel);
            ArmyCombatMoveTokenEvent tokenEvent = new(null) { Holder = Map.GetEngine() };
            Assert.True(tokenEvent.Setup(attackingSprite, selection: (1 << attackers.Count) - 1, path: path, mode: ArmyMoveModes.None));
            MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(tokenEvent, value: CombatType.Fast);
            // A played turn is synchronized. The combat log refuses an event on a map that is not.
            Map.SynchronizeBegin();
            tokenEvent.ExecuteCombat();
            if (!isTactical)
            {
                _session.DrainPlayer(attackingPlayer);
                Map.SynchronizeEnd();
                // The fast battle's result and rounds, from the attacker's combat event log.
                EventLogbook logbook = Map.Players.GetPlayers(attackingPlayer)!.EventLogbook;
                CombatData? data = logbook.GetCount() > 0 && logbook[logbook.GetCount() - 1] is CombatEventLog { LogbookOrNull: { } combatLogbook } ? combatLogbook.FinalData : null;
                CombatLogbook? actionLogbook = logbook.GetCount() > 0 && logbook[logbook.GetCount() - 1] is CombatEventLog { LogbookOrNull: { } actions } ? actions : null;
                return new SiegeOutcome((CombatResult)(data?.CombatResult ?? 0), Frames: 0, HasMeleeFled: false, HasShooterFled: false, DefenderHitPointsLost: DefenderHitPointsLost(defender, defenderHitPoints), State: "fast", IsCityTaken: city.Player == attackingPlayer)
                {
                    Rounds = data?.Round ?? -1,
                    ChoiceTrace = ChoiceTrace(actionLogbook),
                    EmulatesOriginalBugs = GateSwitches.EmulateOriginalBugs,
                };
            }

            if (Map.Combat is null && GateSwitches.EmulateOriginalBugs)
            {
                Map.SynchronizeEnd();
                EventLogbook logbook = Map.Players.GetPlayers(attackingPlayer)!.EventLogbook;
                CombatLogbook? actionLogbook = logbook.GetCount() > 0 && logbook[logbook.GetCount() - 1] is CombatEventLog { LogbookOrNull: { } actions } ? actions : null;
                return new SiegeOutcome(CombatResult.CannotBreachWall, Frames: 0, HasMeleeFled: false, HasShooterFled: false, DefenderHitPointsLost: 0, State: "refused", IsCityTaken: false)
                {
                    ChoiceTrace = ChoiceTrace(actionLogbook),
                    EmulatesOriginalBugs = true,
                };
            }

            Battle battle = Map.Combat ?? throw new InvalidOperationException("No battle started.");
            _ = Assert.IsType<TacticalBattle>(battle);
            Assert.Equal((int)WallType.Wood, battle.CombatData.WallType);
            TacticalBattleUnit? meleeObject = Find(battle, troop: melee);
            TacticalBattleUnit? shooterObject = Find(battle, troop: shooter);

            bool hasMeleeFled = false;
            bool hasShooterFled = false;
            int frames = 0;
            bool? meleeCanFleeInFirstPlan = null;
            bool isShooterStayingInFirstPlan = false;
            int firstPlanRound = 0;
            bool hasMeleeFleeMoveInFirstPlan = false;
            int meleeFledRound = 0;
            while (Map.CombatMap is not null && frames < FrameLimit)
            {
                CombatMap combatMap = Map.CombatMap;
                BeforeFrame?.Invoke(combatMap);
                Map.NewFrame();
                frames++;
                if (meleeCanFleeInFirstPlan is null && (meleeObject ?? shooterObject) is not null && Map.CombatMap == combatMap && (int)MemberNames.Field(typeof(BattleAI), name: "_currentMove")!.GetValue(combatMap.AI)! == 5)
                {
                    isShooterStayingInFirstPlan = shooterObject is not null && combatMap.AI.IsSiegeShooter(shooterObject);
                    firstPlanRound = combatMap.Round;
                    // A flee move is valued 110,000,000 less ten times the distance (AoWTC.pas:2001).
                    List<BattleAIMove> moves = (List<BattleAIMove>)MemberNames.Field(typeof(BattleAI), name: "_moves")!.GetValue(combatMap.AI)!;
                    meleeCanFleeInFirstPlan = meleeObject?.CanFlee ?? false;
                    hasMeleeFleeMoveInFirstPlan = moves.Any(move => move.UnitHexSprite?.Unit == meleeObject && move.MoveType == BattleAIMoveType.Move && move.Value > 100_000_000);
                }

                if (meleeFledRound == 0 && meleeObject?.Status.Contains(CombatObjectStatuses.Fled) == true)
                {
                    meleeFledRound = combatMap.Round;
                }
                hasMeleeFled |= meleeObject?.Status.Contains(CombatObjectStatuses.Fled) == true;
                hasShooterFled |= shooterObject?.Status.Contains(CombatObjectStatuses.Fled) == true;
            }

            Map.SynchronizeEnd();
            string state = Map.CombatMap is { } open
                ? $"round {open.Round}, player {open.CurrentCombatPlayer}, end pending {open.EndTurnPending}, AI {open.AI.Status}, effects {open.Effects.Count}, ready {Map.TokenManager!.PlayerReady(open.CurrentPlayer)}, status {open.Status}"
                : "closed";
            return new SiegeOutcome(battle.CombatResult, Frames: frames, HasMeleeFled: hasMeleeFled, HasShooterFled: hasShooterFled, DefenderHitPointsLost: DefenderHitPointsLost(defender, defenderHitPoints), State: state, IsCityTaken: city.Player == attackingPlayer)
            {
                MeleeFledRound = meleeFledRound,
                MeleeCanFleeInFirstPlan = meleeCanFleeInFirstPlan,
                HasMeleeFleeMoveInFirstPlan = hasMeleeFleeMoveInFirstPlan,
                IsShooterStayingInFirstPlan = isShooterStayingInFirstPlan,
                FirstPlanRound = firstPlanRound,
                ChoiceTrace = ChoiceTrace(battle.Logbook),
                EmulatesOriginalBugs = GateSwitches.EmulateOriginalBugs,
            };
        }

        private static string ChoiceTrace(CombatLogbook? logbook)
            => logbook is null ? "" : string.Join("|", values: logbook.Actions.Actions.Select(static action => action switch
            {
                SingleTargetCombatAction single => $"{action.GetType().Name}:{single.SourceId}>{single.TargetId}",
                FleeCombatAction flee => $"{action.GetType().Name}:{flee.ObjectId}",
                MoveWallCombatAction move => $"{action.GetType().Name}:{move.CombatObjectId}",
                CombatObjectTurnDoneCombatAction done => $"{action.GetType().Name}:{done.CombatObjectId}",
                _ => action.GetType().Name,
            }));

        private static int DefenderHitPointsLost(Unit defender, int defenderHitPoints)
            => defender.IsDisposed || defender.IsRetired ? defenderHitPoints : defenderHitPoints - defender.GetHitPoints();

        private static TacticalBattleUnit? Find(Battle battle, Troop? troop)
        {
            for (int i = 0; troop is not null && i < battle.CombatData.GetCount(); i++)
            {
                if (battle.CombatData.GetObjects(i) is TacticalBattleUnit unit && unit.Troop == troop)
                {
                    return unit;
                }
            }

            return null;
        }

        private ArmyHexSprite Place(PlayerId player, MapField field, IReadOnlyList<Troop> units)
        {
            ArmyHexSprite sprite = new(null) { Holder = Map.GetEngine() };
            Army army = sprite.Army ?? throw new InvalidOperationException("The army is missing.");
            army.SetPlayer(player);
            foreach (Troop unit in units)
            {
                Assert.True(army.AddUnit(unit), userMessage: $"{unit.GetType().Name} owner {unit.Owner?.GetType().Name} retired {unit.IsRetired} army status {army.Status} count {army.Units.Count}");
                unit.SetMovePoints(unit.Moves);
            }

            sprite.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(sprite, hexNumber: 0);
            field.UpdateMapField();
            return sprite;
        }

        // A hero from the shipped save whose only damage over a wall is a spell: spell casting, no ranged
        // attack, nothing that breaches or passes a wall. In the shipped save that is a leader, so it
        // attacks for its own player. That player knows one combat spell of reach 8 or more with no wall
        // damage, so the hero is no siege object (AIGroup.pas:6803).
        public Hero SpellOnlyHero(int mana = 1_000)
        {
            GamePack pack = Map.GetEngine()!.GamePack;
            foreach (Troop troop in Map.UnitControl!.Units)
            {
                if (troop is Hero { Owner: Army } hero && hero.GetAbilityEnabled(AbilityId.SpellCasting) && hero.GetCastingPointsMax() > 0 && !HasRangedAttack(hero)
                    && (hero.GetWallCombatFeatures() & (WallCombatFeatures.WallBreaching | WallCombatFeatures.WallPassing)) == WallCombatFeatures.None)
                {
                    foreach (CatalogSlot<Spell?> spellRow in CatalogSequence.Range(pack.SpellControl.RegisteredSpells, first: 0, last: 130))
                    {
                        int i = spellRow.Slot;
                        if (pack.SpellControl[SpellId.FromInt32(i)] is CombatSpell spell
                            && spell.SpellControlTypes.Contains(SpellControlTypes.Combat)
                            && spell.CombatInfo.Damage > 0
                            && spell.CombatInfo.Range is -1 or >= 8
                            && !spell.CombatInfo.DamageTypes.Contains(DamageTypes.Wall)
                            && spell.BaseManaCost <= hero.GetCastingPointsMax())
                        {
                            PlayerMagicControl magic = Map.Players.GetPlayers(hero.Player)!.MagicControl;
                            magic.Spells.Clear();
                            magic.Spells.Add(i);
                            // A cast spends the hero's casting points and the player's mana.
                            magic.SetMana(mana);
                            hero.SetCastingPoints(hero.GetCastingPointsMax());
                            Assert.True(((Army)hero.Owner!).DeleteUnit(hero));
                            return hero;
                        }
                    }
                }
            }

            throw new InvalidOperationException("No spell-only hero fits.");
        }

        // A city whose hex and neighbours hold no army, with a grass neighbour free of structures.
        internal (City City, MapCoordinate From) FindQuietCity()
        {
            for (int i = 0; i < Map.Players.GetCount(); i++)
            {
                if (Map.Players.GetPlayers(i) is not { } player)
                {
                    continue;
                }

                foreach (PlayerStructure structure in player.Structures)
                {
                    if (structure is City city && city.Owner is not null && QuietFrom(city) is { } from)
                    {
                        return (city, from);
                    }
                }
            }

            throw new InvalidOperationException("No quiet city was found.");
        }

        private MapCoordinate? QuietFrom(City city)
        {
            MapContainer container = Map.MapContainer;
            MapCoordinate location = city.MapCoordinate;
            if (container.GetField(location.X, location.Y, location.MapLevel).GetArmyHexSprite() is not null)
            {
                return null;
            }

            MapCoordinate? from = null;
            for (int direction = 1; direction <= 6; direction++)
            {
                int x = 0;
                int y = 0;
                HexGeometry.CenterHexNumberToHex(location.X, location.Y, hexNumber: direction, ref x, ref y);
                if (x < 0 || y < 0 || x >= container.Width || y >= container.Height)
                {
                    return null;
                }

                MapField field = container.GetField(x, y, location.MapLevel);
                if (field.GetArmyHexSprite() is not null)
                {
                    return null;
                }

                if (from is null && field.TerrainNumber == (int)TerrainType.Grass && field.FindNoneTransparentHexSprite<PlayerStructure>() is null)
                {
                    from = new MapCoordinate((sbyte)x, (sbyte)y, location.MapLevel);
                }
            }

            return from;
        }

        // A bad user-layer copy of the city's tactical file. The attack runs on the installed map,
        // the load refuses, and the move ends with the city still held.
        internal RefusedTacticalAttack AttackWhenTheTacticalFileIsRefused(Unit attacker, Unit defender)
        {
            (City city, MapCoordinate from) = FindQuietCity();
            PlayerId attackingPlayer = Map.SeatedPlayer is PlayerId seated && seated != PlayerId.Independent ? seated : PlayerId.Player1;
            Map.SeatedPlayer = attackingPlayer;
            PlayerId defendingPlayer = attackingPlayer == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1;
            Map.Players.GetPlayers(attackingPlayer)!.Status = PlayerStatus.Playing;
            Map.Players.GetPlayers(defendingPlayer)!.Status = PlayerStatus.Playing;
            Map.Players.SetDiplomaticRelation(attackingPlayer, otherPlayer: defendingPlayer, relation: DiplomaticRelation.War);
            city.SetPlayer(defendingPlayer);
            city.WallType = (int)WallType.Wood;
            MapCoordinate location = city.MapCoordinate;
            MapField cityField = Map.MapContainer!.GetField(location.X, location.Y, location.MapLevel);
            int neighborX = 0;
            int neighborY = 0;
            CombatMapSite site = new(false, randomTerrain: true, neighborHolds: (direction, kind) =>
            {
                HexGeometry.CenterHexNumberToHex(location.X, location.Y, hexNumber: direction, ref neighborX, ref neighborY);
                return Map.MapContainer!.GetField(neighborX, neighborY, location.MapLevel).FindNoneTransparentHexSprite(kind) is not null;
            });
            string stem = city.CombatMapName(site);
            _ = Place(defendingPlayer, field: cityField, units: [defender]);
            ArmyHexSprite attackingSprite = Place(attackingPlayer, field: Map.MapContainer!.GetField(from.X, from.Y, from.MapLevel), units: [attacker]);
            DirectoryInfo user = Directory.CreateTempSubdirectory("openaow-f469-tcmap-");
            IFileSystem savedFiles = RtlHost.Files;
            bool turnHold = Map.TokenManager!.TokenExecutor.HoldTokenControl;
            try
            {
                LayeredFileSystem layered = new(InstalledSave.Root, userDirectory: user.FullName);
                _ = layered.SetCurrentDirectory(InstalledSave.Root);
                RtlHost.Files = layered;
                string logicalFileName = Map.GetEngine()!.StartupDirectory + @"TCMaps\" + stem + ".HSM";
                string chosenFileName = FileBoundary.ReadName(logicalFileName);
                // Plant through the layered store. A host path relative to the install root does not
                // name the same file once the startup directory is a Delphi path.
                using (Stream planted = layered.Open(chosenFileName, mode: FileOpenMode.Create))
                {
                    planted.Write([1, 2, 3, 4]);
                }
                MovePath path = [];
                _ = path.AddMapCoordinate(location.X, location.Y, mapLevel: location.MapLevel);
                _ = path.AddMapCoordinate(from.X, from.Y, mapLevel: from.MapLevel);
                ArmyCombatMoveTokenEvent tokenEvent = new(null) { Holder = Map.GetEngine() };
                Assert.True(tokenEvent.Setup(attackingSprite, selection: 1, path: path, mode: ArmyMoveModes.None));
                MemberNames.Field(typeof(ArmyCombatMoveTokenEvent), name: "_combatType")!.SetValue(tokenEvent, value: CombatType.Fast);
                Map.SynchronizeBegin();
                int executionsBefore = HeadlessHooks.TacticalExecutions;
                // Turn setup sets the hold. Clear it before the move. A refused tactical
                // file does not set the hold, so the fact checks that it stays clear.
                Map.TokenManager.TokenExecutor.HoldTokenControl = false;
                FileLogRecord? previousFailure = FileBoundary.LastFailure;
                Exception? error = Record.Exception(tokenEvent.ExecuteCombat);
                // LastFailure is process state. This attack has a failure only when it creates a new record.
                string failure = FileBoundary.LastFailure is { } record && !ReferenceEquals(record, previousFailure) ? record.Path + " " + record : "";
                return new RefusedTacticalAttack(
                    error,
                    Hold: Map.TokenManager.TokenExecutor.HoldTokenControl,
                    CityPlayer: city.Player ?? PlayerId.Independent,
                    Defender: defendingPlayer,
                    Failure: failure,
                    Executions: HeadlessHooks.TacticalExecutions - executionsBefore,
                    CombatMapIsOpen: Map.CombatMap is not null,
                    Stem: stem,
                    PlayMode: Map.PlayMode);
            }
            finally
            {
                Map.TokenManager!.TokenExecutor.HoldTokenControl = turnHold;
                RtlHost.Files = savedFiles;
                user.Delete(recursive: true);
            }
        }
    }

    internal readonly record struct RefusedTacticalAttack(Exception? Error, bool Hold, PlayerId CityPlayer, PlayerId Defender, string Failure, int Executions, bool CombatMapIsOpen, string Stem, PlayMode PlayMode);

    internal static bool IsShooter(Unit unit)
        => unit.GetAbilityEnabled(AbilityId.Archery) && IsWalker(unit);

    internal static bool IsMeleeOnly(Unit unit)
        => unit.GetAbilityEnabled(AbilityId.Strike) && !unit.GetAbilityEnabled(AbilityId.Archery) && IsWalker(unit)
            && !HasRangedAttack(unit);

    // Walks on the ground and has no feature that breaches or passes a wall, and no spell casting.
    private static bool IsWalker(Troop unit)
        => (unit.GetWallCombatFeatures() & (WallCombatFeatures.WallBreaching | WallCombatFeatures.WallPassing)) == WallCombatFeatures.None
            && !unit.GetAbilityEnabled(AbilityId.SpellCasting);

    private static bool HasRangedAttack(Troop unit)
    {
        foreach (CatalogSlot<Ability?> abilityRow in CatalogSequence.Range(unit.GetEngine().GamePack.AbilityControl.Abilities, first: 22, last: 169))
        {
            int i = abilityRow.Slot;
            AbilityId ability = AbilityId.FromInt32(i);
            if (unit.GetAbilityEnabled(ability) && TacticalTables.AbilityTypes[i] is not (BattleEffectType.None or BattleEffectType.Touch))
            {
                return true;
            }
        }

        return false;
    }

    // The strongest shooter, so that it kills a weak defender in a few rounds.
    internal static int StrongestFirst(Unit first, Unit second) => (second.GetHits() * 10) + second.GetAttack() - ((first.GetHits() * 10) + first.GetAttack());

    internal static int WeakestFirst(Unit first, Unit second) => first.GetHits() - second.GetHits();

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ARangedAttackerAtAnUnbreachableWallShootsAndTheBattleEnds(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit shooter = siege.NewUnit(IsShooter, preference: StrongestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);

        SiegeOutcome outcome = siege.Attack([shooter], defender, melee: null, shooter: shooter);
        output.WriteLine($"shooter {shooter.GetName()}, defender {defender.GetName()}: {outcome}");

        Assert.True(outcome.Frames < FrameLimit, userMessage: $"The battle did not end in {FrameLimit} frames: {outcome}.");
        Assert.False(outcome.HasShooterFled, userMessage: outcome.ToString());
        Assert.NotEqual(CombatResult.Busy, outcome.Result);
        if (emulatesOriginalBugs)
        {
            // The original refuses a tactical battle when no siege object can cross the wall.
            Assert.Equal(CombatResult.CannotBreachWall, outcome.Result);
            Assert.Equal(0, outcome.DefenderHitPointsLost);
        }
        else
        {
            Assert.True(outcome.DefenderHitPointsLost > 0, userMessage: $"The shooter never hit the defender: {outcome}.");
        }
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AMixedArmyAtAnUnbreachableWallSendsTheMeleeUnitHomeAndShoots(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit shooter = siege.NewUnit(IsShooter, preference: StrongestFirst);
        Unit melee = siege.NewUnit(IsMeleeOnly, preference: StrongestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);

        SiegeOutcome outcome = siege.Attack([shooter, melee], defender, melee: melee, shooter: shooter);
        output.WriteLine($"shooter {shooter.GetName()}, melee {melee.GetName()}, defender {defender.GetName()}: {outcome}");

        Assert.True(outcome.Frames < FrameLimit, userMessage: $"The battle did not end in {FrameLimit} frames: {outcome}.");
        Assert.False(outcome.HasShooterFled, userMessage: outcome.ToString());
        Assert.NotEqual(CombatResult.Busy, outcome.Result);
        if (emulatesOriginalBugs)
        {
            // The original refuses the battle before the melee unit can receive a flee move.
            Assert.Equal(CombatResult.CannotBreachWall, outcome.Result);
            Assert.Equal(0, outcome.DefenderHitPointsLost);
            Assert.False(outcome.HasMeleeFled);
        }
        else
        {
            Assert.True(outcome.HasMeleeFled, userMessage: $"The melee unit did not flee: {outcome}.");
            // The melee unit's evaluation found the defender behind the wall (CheckUnit clears its own flee
            // flag, AoWTC.pas:1185), so only the side-wide flag gives it the flee move in the first plan. The
            // shooter keeps its stay without taking that flee move from the melee unit (review finding 1).
            Assert.False(outcome.MeleeCanFleeInFirstPlan, userMessage: outcome.ToString());
            Assert.True(outcome.HasMeleeFleeMoveInFirstPlan, userMessage: $"The melee unit had no flee move in round 1: {outcome}.");
            Assert.True(outcome.DefenderHitPointsLost > 0, userMessage: $"The shooter never hit the defender: {outcome}.");
        }
    }

    // Issue 409: Wind Walking gives a unit the flying move type (Ability.PAS:1886), and the city wall
    // lets a flying move type onto it where the wall column of the move point table is filled: terrains 0
    // to 5, so grass and not Dirt, the underground floor (CityWall.pas:155-176). The original battle AI's
    // list of wall passers left Wind Walking out (AoWTC.pas:1750, 1859), so this army fled in round 1,
    // and the gate's emulation keeps that.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(TerrainType.Grass, false, true)]
    [InlineData(TerrainType.Dirt, false, false)]
    [InlineData(TerrainType.Dirt, true, false)]
    [InlineData(TerrainType.Grass, true, false)]
    public void AWindWalkingMeleeArmyCrossesAWallOnlyWhereTheWallLetsItOn(TerrainType terrain, bool emulatesOriginalBugs, bool crosses)
    {
        using Siege siege = new() { CityTerrain = terrain };
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit walker = siege.NewUnit(IsMeleeOnly, preference: StrongestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);

        // As the Wind Walking spell enchants a unit on the map (UnitSpells.pas:715).
        SiegeOutcome outcome = siege.Attack([walker], defender, melee: walker, shooter: null, afterPlacing: () =>
        {
            // An enchantment names its unit by id, so the unit is registered first (Unit.PAS:48).
            walker.UnitId = -1;
            siege.Map.UnitControl.RegisterUnit(walker);
            Assert.True(walker.ExpandAbility(AbilityId.WindWalking));
            Assert.Equal(terrain != TerrainType.Dirt, actual: CityWall.CanCross(walker, terrainNumber: (int)terrain));
        });
        output.WriteLine($"walker {walker.GetName()} on {terrain}, emulation {emulatesOriginalBugs}, defender {defender.GetName()}: {outcome}");

        Assert.True(outcome.Frames < FrameLimit, userMessage: $"The battle did not end in {FrameLimit} frames: {outcome}.");
        if (crosses)
        {
            Assert.False(outcome.HasMeleeFled, userMessage: outcome.ToString());
            Assert.Equal(CombatResult.Victory, outcome.Result);
        }
        else
        {
            Assert.True(outcome.HasMeleeFled, userMessage: outcome.ToString());
            Assert.Equal(0, outcome.DefenderHitPointsLost);
        }
    }

    // Issue 415 item 4 (owner's ruling of 2026-12-02): auto-resolve fights on while an attacker can
    // damage a defender behind the wall, and keeps CannotBreachWall for an army that cannot.
    // Under the gate's emulation switch the original's rule stands: no siege object, no battle.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoResolvedRangedAttackAtAnUnbreachableWallIsFought(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit shooter = siege.NewUnit(IsShooter, preference: StrongestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);

        (bool isCityTaken, int defenderHitPointsLost, CombatResult result, int rounds, string choiceTrace, bool emulationState) = siege.AutoResolve([shooter], defender);
        output.WriteLine($"shooter {shooter.GetName()}, defender {defender.GetName()}: taken {isCityTaken}, lost {defenderHitPointsLost}, result {result}, rounds {rounds}, choices {choiceTrace}, emulation {emulationState}");

        Assert.True(emulatesOriginalBugs ? defenderHitPointsLost == 0 : defenderHitPointsLost > 0, userMessage: $"Defender hit points lost {defenderHitPointsLost}, city taken {isCityTaken}.");
    }

    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoResolvedMeleeAttackAtAnUnbreachableWallCannotBreachIt(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit melee = siege.NewUnit(IsMeleeOnly, preference: StrongestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);

        (bool isCityTaken, int defenderHitPointsLost, CombatResult result, int rounds, string choiceTrace, bool emulationState) = siege.AutoResolve([melee], defender);
        output.WriteLine($"melee {melee.GetName()}, defender {defender.GetName()}: taken {isCityTaken}, lost {defenderHitPointsLost}, result {result}, rounds {rounds}, choices {choiceTrace}, emulation {emulationState}");

        Assert.Equal(0, defenderHitPointsLost);
        Assert.False(isCityTaken);
    }

    // The spell arm of the same ruling: a hero whose only damage behind the wall is a castable spell.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoResolvedSpellOnlyHeroAtAnUnbreachableWallIsFought(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Hero hero = siege.SpellOnlyHero();
        // The fast battle casts only while its side is not twice as strong as the other, or the caster is
        // hurt (SpellCastingAbility.FastBattlePrefetchCombatCommands, AoWAb.PAS:4588). A strong defender
        // keeps the hero casting.
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: StrongestFirst);

        (bool isCityTaken, int defenderHitPointsLost, CombatResult result, int rounds, string choiceTrace, bool emulationState) = siege.AutoResolve([hero], defender);
        output.WriteLine($"hero {hero.GetName()} spells {string.Join(",", values: siege.Map.Players.GetPlayers(hero.Player).MagicControl.Spells)}, defender {defender.GetName()}: taken {isCityTaken}, lost {defenderHitPointsLost}, result {result}, rounds {rounds}, choices {choiceTrace}, emulation {emulationState}");

        Assert.True(emulatesOriginalBugs ? defenderHitPointsLost == 0 : defenderHitPointsLost > 0, userMessage: $"Defender hit points lost {defenderHitPointsLost}, city taken {isCityTaken}.");
    }

    // The spell counts only when the hero can cast it now. With no mana the hero casts nothing, so the army
    // is refused as an army with only melee is (review finding 1).
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAutoResolvedSpellOnlyHeroWithNoManaCannotBreachTheWall(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Hero hero = siege.SpellOnlyHero(mana: 0);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: StrongestFirst);

        (bool isCityTaken, int defenderHitPointsLost, CombatResult result, int rounds, string choiceTrace, bool emulationState) = siege.AutoResolve([hero], defender);
        output.WriteLine($"hero {hero.GetName()} without mana, defender {defender.GetName()}: taken {isCityTaken}, lost {defenderHitPointsLost}, result {result}, rounds {rounds}, choices {choiceTrace}, emulation {emulationState}");

        Assert.Equal(CombatResult.CannotBreachWall, result);
        Assert.Equal(0, defenderHitPointsLost);
    }

    // A failure that an earlier test left behind is not the failure of this attack.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedTacticalFileIgnoresAnEarlierFailure(bool emulatesOriginalBugs)
    {
        FileLogRecord? previousFailure = FileBoundary.LastFailure;
        try
        {
            string missing = Path.Combine(EngineFixture.Root, "planted-missing.hsm");
            Assert.Null(FileBoundary.Load(missing, profile: GameProfile.TacticalMap));
            Assert.NotNull(FileBoundary.LastFailure);
            ARefusedTacticalFileCancelsTheAttack(emulatesOriginalBugs);
        }
        finally
        {
            typeof(FileBoundary).GetProperty(nameof(FileBoundary.LastFailure))!.SetValue(null, value: previousFailure);
        }
    }

    // A refused tactical file on the installed map. The move does not throw, the hold stays clear,
    // and the city stays with the defender.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void ARefusedTacticalFileCancelsTheAttack(bool emulatesOriginalBugs)
    {
        using Siege siege = new();
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        Unit attacker = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);
        Unit defender = siege.NewUnit(IsMeleeOnly, preference: WeakestFirst);
        RefusedTacticalAttack attack = siege.AttackWhenTheTacticalFileIsRefused(attacker, defender);
        output.WriteLine($"{attack.PlayMode} hold {attack.Hold} {attack.Failure}");
        Assert.True(attack.Error is null, userMessage: attack.Error?.ToString() ?? "");
        Assert.False(attack.CombatMapIsOpen);
        Assert.False(attack.Hold);
        Assert.Equal(attack.Defender, attack.CityPlayer);
        if (GateSwitches.EmulateOriginalBugs)
        {
            // The original refuses this melee attack before it asks for a tactical file.
            Assert.Empty(attack.Failure);
            return;
        }

        Assert.Equal(1, attack.Executions);
        Assert.Contains(attack.Stem, attack.Failure, comparisonType: StringComparison.OrdinalIgnoreCase);
    }
}
