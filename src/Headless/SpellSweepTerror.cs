using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Headless;

internal static partial class SpellSweep
{
    private const int TerrorTryCap = 8;

    // Cast Terror through the player path and through the same ranged call the battle AI uses.
    // Each try is a fresh battle. A miss of the eligible unit tries the next seed. A wrong panic stops.
    public static void RunTerror(StrategicMap map)
    {
        s_casterHome = MapCoordinate.None;
        HeadlessHooks.SuppressAI = true;
        if (!TryPrepare(map, player: out Player? player, hero: out Hero? hero, reason: out string? prepareReason))
        {
            Line($"terror throw seat=setup tries=0 reason={OneLine(prepareReason ?? "the fixture has no caster")}");
            return;
        }

        Spell? spell = Engine(map).GamePack.SpellControl[SpellId.Terror];
        if (spell is null)
        {
            Line("terror throw seat=setup tries=0 reason=Terror is not registered");
            return;
        }

        MapCoordinate home = hero.GetLocation();
        Settle(map, player: player);
        CastTerrorSeat(map, player: player, hero: hero, home: home, spell: spell, seat: "player", ai: false);
        CastTerrorSeat(map, player: player, hero: hero, home: home, spell: spell, seat: "ai", ai: true);
        Line("done");
    }

    private static void CastTerrorSeat(StrategicMap map, Player player, Hero hero, MapCoordinate home, Spell spell, string seat, bool ai)
    {
        for (int attempt = 1; attempt <= TerrorTryCap; attempt++)
        {
            bool report = false;
            TerrorMarks marks = default;
            try
            {
                if (!Tokens(map).PlayerReady(player.PlayerIndex))
                {
                    // Leftover tokens from the previous battle are drained while no battle is open.
                    // Draining them after the next battle starts removes the caster.
                    Drain(map, player: player);
                }

                string? opened = OpenTerrorBattle(map, hero: hero, home: home, player: player.PlayerIndex, battle: out Battle? battle);
                if (opened is not null || battle is null)
                {
                    Line($"terror throw seat={seat} tries={attempt.ToString(CultureInfo.InvariantCulture)} reason={OneLine(opened ?? "the battle did not open")}");
                    return;
                }

                string? prepared = PrepareTerrorBoard(map, battle: battle, hero: hero, board: out TerrorBoard? board);
                if (prepared is not null || board is null)
                {
                    Line($"terror throw seat={seat} tries={attempt.ToString(CultureInfo.InvariantCulture)} reason={OneLine(prepared ?? "the terror board is empty")}");
                    return;
                }

                string? cast = CastTerror(map, player: player, hero: hero, spell: spell, ai: ai, board: board, attempt: attempt);
                if (cast is not null)
                {
                    Line($"terror throw seat={seat} tries={attempt.ToString(CultureInfo.InvariantCulture)} reason={OneLine(cast)}");
                    return;
                }

                marks = ReadTerrorMarks(board);
                bool broken = marks.FearlessPanicked || marks.DeathPanicked || marks.MachinePanicked || !marks.AlreadyPanicked || marks.AlreadyHit;
                report = broken || marks.EligiblePanicked || attempt == TerrorTryCap;
            }
            catch (Exception error)
            {
                Line($"terror throw seat={seat} tries={attempt.ToString(CultureInfo.InvariantCulture)} reason={OneLine(error.GetType().Name + " " + error.Message)}");
                return;
            }
            finally
            {
                CloseBattle(map);
            }

            if (report)
            {
                PrintTerror(seat, tries: attempt, marks: marks);
                return;
            }
        }
    }

    private static string? OpenTerrorBattle(StrategicMap map, Hero hero, MapCoordinate home, PlayerId? player, out Battle? battle)
    {
        battle = null;
        string? army = EnsureCasterArmy(map, hero: hero, home: home, player: player);
        if (army is not null)
        {
            return army;
        }

        battle = TryOpenBattle(map, hero: hero, reason: out string? battleReason);
        if (battle is null || FindCasterUnit(battle, hero: hero) is null)
        {
            battle = null;
            return battleReason ?? "the caster has no combat unit";
        }

        return null;
    }

    // A killed leader has no army. Resurrection puts the caster back on the last live hex, and the next battle can open.
    private static string? EnsureCasterArmy(StrategicMap map, Hero hero, MapCoordinate home, PlayerId? player)
    {
        if (hero.UnitStatus.Contains(UnitStatuses.Killed) || hero.HeroStatus.Contains(HeroStatuses.Died))
        {
            hero.Resurrect();
            if (player is not null)
            {
                hero.SetPlayer(player);
            }

            int hits = hero.GetHits();
            if (hits > 0 && hero.GetHitPoints() < hits)
            {
                hero.SetHitPoints((sbyte)hits);
            }
        }

        if (hero.ArmyOwner is not null)
        {
            return null;
        }

        if (home.MapLevel < 0)
        {
            return "the caster has no home hex";
        }

        ArmyHexSprite? placed = null;
        InSynchronizedPlay(map, () => placed = hero.Place(home.X, Y: home.Y, L: home.MapLevel, player: player ?? hero.Player, mode: UnitPlaceModes.ScanArea));
        return placed is null ? "the caster has no army" : null;
    }

    private static string? CastTerror(StrategicMap map, Player player, Hero hero, Spell spell, bool ai, TerrorBoard board, int attempt)
    {
        PrepareCast(map, player: player, hero: hero);
        Refill(player, hero: hero, mana: ManaBudget(map));
        ReleaseSphereDoubling(map);
        CoverCost(hero);
        SustainCaster(hero, spell: spell);
        PresentationRandom.Restart();
        if (attempt > 1)
        {
            ApplyCombatRollSeed(map, seed: HostRequest.ShippedSeed + attempt);
        }

        if (FindCasterUnit(board.Battle, hero: hero) is not TacticalBattleUnit caster)
        {
            return "the caster has no combat unit";
        }

        string? casterHex = EnsureCasterSprite(map, caster: caster);
        if (casterHex is not null)
        {
            return casterHex;
        }

        if (ai)
        {
            if (caster.UnitHexSprite is not { } sprite)
            {
                return "the caster has no combat hex";
            }

            // BattleAI.cs ranged case. The three assignments are the cast. The battle AI itself stays suppressed.
            sprite.SelectedAbility = AbilityIdExtensions.ToOriginal(AbilityId.SpellCasting);
            sprite.SelectedSpell = spell.SpellId.Value;
            if (!sprite.AbilityRangedTacticalBattle(0, 0))
            {
                return "the ranged token was not queued";
            }
        }
        else
        {
            if (Engine(map).LocalInput is not SpellSweepPlayerInput input)
            {
                return "the terror check needs the sweep player input";
            }

            input.LastRefusal = null;
            string reason = "";
            if (!hero.CastCombatSpell(spell.SpellId, reason: ref reason))
            {
                return reason.Length == 0 ? "the cast was refused" : reason;
            }

            if (input.LastRefusal is string refusal)
            {
                return refusal;
            }
        }

        if (!Tokens(map).PlayerReady(player.PlayerIndex))
        {
            Drain(map, player: player, advanceCombatClock: true, clockSpell: spell, sample: board.Sample);
        }

        return null;
    }

    private static string? PrepareTerrorBoard(StrategicMap map, Battle battle, Hero hero, out TerrorBoard? board)
    {
        board = null;
        if (FindCasterUnit(battle, hero: hero) is not TacticalBattleUnit caster)
        {
            return "the caster has no combat unit";
        }

        string? bodies = EnsureTerrorBodies(map, battle: battle, caster: caster);
        if (bodies is not null)
        {
            return bodies;
        }

        List<TacticalBattleUnit> machines = [];
        List<TacticalBattleUnit> people = [];
        CollectTerrorEnemies(battle, caster: caster, machines: machines, people: people);
        TacticalBattleUnit? eligible = null;
        TacticalBattleUnit? fearless = null;
        TacticalBattleUnit? death = null;
        TacticalBattleUnit? already = null;
        for (int i = 0; i < people.Count; i++)
        {
            TacticalBattleUnit unit = people[i];
            if (eligible is null && ApplyTerrorRole(unit, role: TerrorRole.Eligible))
            {
                eligible = unit;
                continue;
            }

            if (fearless is null && ApplyTerrorRole(unit, role: TerrorRole.Fearless))
            {
                fearless = unit;
                continue;
            }

            if (death is null && ApplyTerrorRole(unit, role: TerrorRole.Death))
            {
                death = unit;
                continue;
            }

            if (already is null && ApplyTerrorRole(unit, role: TerrorRole.Already))
            {
                already = unit;
            }
        }

        if (eligible is null || fearless is null || death is null || already is null)
        {
            return "the terror marks did not stick";
        }

        TacticalBattleUnit? machine = null;
        for (int i = 0; i < machines.Count; i++)
        {
            if (ApplyTerrorRole(machines[i], role: TerrorRole.Machine))
            {
                machine = machines[i];
                break;
            }
        }

        if (machine is null)
        {
            return "the machine mark did not stick";
        }

        board = new TerrorBoard
        {
            Battle = battle,
            Eligible = eligible,
            Fearless = fearless,
            Death = death,
            Machine = machine,
            Already = already,
        };
        return null;
    }

    private static string? EnsureTerrorBodies(StrategicMap map, Battle battle, TacticalBattleUnit caster)
    {
        List<TacticalBattleUnit> machines = [];
        List<TacticalBattleUnit> people = [];
        CollectTerrorEnemies(battle, caster: caster, machines: machines, people: people);
        int placedPeople = 0;
        string lastPeople = "none";
        while (people.Count < 4 && placedPeople < TerrorTryCap)
        {
            UnitResource? resource = NonMachineResource(map, skip: placedPeople);
            TacticalBattleUnit? placed = resource is null
                ? null
                : PlaceTerrorEnemy(map, battle: battle, caster: caster, resource: resource, neighborIndex: placedPeople);
            placedPeople++;
            if (resource is null || placed is null)
            {
                lastPeople = resource is null ? "no unit resource" : "place returned null";
                continue;
            }

            lastPeople = DescribePlaced(placed);
            if (RejectPlacedEnemy(placed, caster: caster) is not null)
            {
                continue;
            }

            machines.Clear();
            people.Clear();
            CollectTerrorEnemies(battle, caster: caster, machines: machines, people: people);
        }

        int placedMachines = 0;
        while (machines.Count < 1 && placedMachines < TerrorTryCap)
        {
            UnitResource? resource = MachineResource(map, skip: placedMachines);
            if (resource is null)
            {
                return "the fixture has no machine unit";
            }

            if (PlaceTerrorEnemy(map, battle: battle, caster: caster, resource: resource, neighborIndex: placedPeople + placedMachines) is not null)
            {
                machines.Clear();
                people.Clear();
                CollectTerrorEnemies(battle, caster: caster, machines: machines, people: people);
            }

            placedMachines++;
        }

        return people.Count < 4
            ? "the fixture battle has fewer than four living enemies people="
                + people.Count.ToString(CultureInfo.InvariantCulture)
                + " machines="
                + machines.Count.ToString(CultureInfo.InvariantCulture)
                + " "
                + lastPeople
            : machines.Count < 1
                ? "the fixture battle has no machine"
                : null;
    }

    private static string? RejectPlacedEnemy(TacticalBattleUnit unit, TacticalBattleUnit caster)
        => ReferenceEquals(unit, caster)
            ? "the placed enemy is the caster"
            : unit.Side == caster.Side
                ? "the placed enemy stayed on the caster side"
                : unit.Side == CombatSideIndex.Neutral
                    ? "the placed enemy is neutral"
                    : !unit.GetEnabled()
                        ? "the placed enemy is disabled"
                        : unit.UnitHexSprite is null
                            ? "the placed enemy has no sprite"
                            : unit.Troop is null
                                ? "the placed enemy has no troop"
                                : null;

    private static string DescribePlaced(TacticalBattleUnit unit)
    {
        string type = unit.Troop is Troop troop ? troop.GetUnitType().ToString() : "none";
        int hits = unit.Troop is Troop counted ? counted.GetHits() : 0;
        string sprite = unit.UnitHexSprite is null ? "no" : "yes";
        string marked = unit.Disabled ? "yes" : "no";
        return "side=" + unit.Side
            + " enabled=" + (unit.GetEnabled() ? "yes" : "no")
            + " marked=" + marked
            + " status=" + unit.Status
            + " hp=" + unit.HitPoints.ToString(CultureInfo.InvariantCulture)
            + " hits=" + hits.ToString(CultureInfo.InvariantCulture)
            + " sprite=" + sprite
            + " type=" + type
            + " player=" + unit.CombatPlayer.ToString(CultureInfo.InvariantCulture);
    }

    private static void CollectTerrorEnemies(Battle battle, TacticalBattleUnit caster, List<TacticalBattleUnit> machines, List<TacticalBattleUnit> people)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not TacticalBattleUnit unit
                || ReferenceEquals(unit, caster)
                || unit.Side == caster.Side
                || unit.Side == CombatSideIndex.Neutral
                || !unit.GetEnabled()
                || unit.UnitHexSprite is null
                || unit.Troop is not Troop troop)
            {
                continue;
            }

            if (troop.GetUnitType() == UnitType.Machine)
            {
                machines.Add(unit);
            }
            else
            {
                people.Add(unit);
            }
        }
    }

    private static UnitResource? NonMachineResource(StrategicMap map, int skip)
    {
        UnitResourceList resources = Engine(map).GamePack.UnitResources;
        int seen = 0;
        UnitResource? preferred = resources.GetUnitResource(222);
        if (preferred is not null && preferred.UnitType != UnitType.Machine)
        {
            if (seen == skip)
            {
                return preferred;
            }

            seen++;
        }

        for (int i = 0; i < resources.Count; i++)
        {
            UnitResource? resource = resources.GetUnitResource(i);
            if (resource is null || resource.UnitType == UnitType.Machine || ReferenceEquals(resource, preferred))
            {
                continue;
            }

            if (seen == skip)
            {
                return resource;
            }

            seen++;
        }

        return null;
    }

    private static UnitResource? MachineResource(StrategicMap map, int skip)
    {
        UnitResourceList resources = Engine(map).GamePack.UnitResources;
        int seen = 0;
        for (int i = 0; i < resources.Count; i++)
        {
            UnitResource? resource = resources.GetUnitResource(i);
            if (resource is null || resource.UnitType != UnitType.Machine)
            {
                continue;
            }

            if (seen == skip)
            {
                return resource;
            }

            seen++;
        }

        return null;
    }

    // A second battle can admit the caster with no sprite. The ranged call needs that sprite.
    private static string? EnsureCasterSprite(StrategicMap map, TacticalBattleUnit caster)
    {
        if (caster.UnitHexSprite is not null)
        {
            return null;
        }

        if (map.CombatMap is not CombatMap combatMap || combatMap.MapContainer is not MapContainer container || container.LevelCount == 0)
        {
            return "the caster has no combat hex";
        }

        TacticalBattleUnitHexSprite sprite = new(null) { Holder = Engine(map) };
        sprite.Initialize(caster);
        MapLevel level = container.GetMapLevel(0);
        for (int y = 0; y < level.Height; y++)
        {
            for (int x = 0; x < level.Width; x++)
            {
                if (level.GetField(x, y: y).FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is not null)
                {
                    continue;
                }

                if (combatMap.PlaceHex(sprite, hexX: x, hexY: y, L: 0))
                {
                    return caster.UnitHexSprite is null ? "the caster has no combat hex" : null;
                }
            }
        }

        caster.UnitHexSprite = null;
        return "the caster has no combat hex";
    }

    private static TacticalBattleUnit? EnemyAnchor(Battle battle, TacticalBattleUnit caster)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is TacticalBattleUnit unit
                && !ReferenceEquals(unit, caster)
                && unit.Side != caster.Side
                && unit.Side != CombatSideIndex.Neutral
                && unit.CombatPlayer >= 0)
            {
                return unit;
            }
        }

        return null;
    }

    private static TacticalBattleUnit? PlaceTerrorEnemy(StrategicMap map, Battle battle, TacticalBattleUnit caster, UnitResource resource, int neighborIndex)
    {
        if (map.CombatMap is not CombatMap combatMap)
        {
            return null;
        }

        CombatParty? party = DefenderParty(battle, caster: caster);
        TacticalBattleUnit? anchor = EnemyAnchor(battle, caster: caster);
        int slot = party is null ? 16 : NextPartySlot(battle, partyPosition: party.Position);
        if (party is null || slot > 15 || battle.CreateCombatUnit() is not TacticalBattleUnit unit)
        {
            return null;
        }

        if (caster.UnitHexSprite is not { } casterSprite)
        {
            return null;
        }

        byte combatPlayerIndex = anchor is not null && anchor.CombatPlayer >= 0 ? (byte)anchor.CombatPlayer : party.PlayerIndex;
        Unit recruit = new(null) { Holder = Engine(map) };
        recruit.SetUnitResource(resource);
        using (recruit.PinOperation())
        {
            // EndCreationHold retires a troop that no battle unit holds. Setup takes that hold first.
            unit.Setup(
                id: battle.CreateUniqueCombatObjectId(),
                side: (int)CombatSideIndex.Defender,
                troop: recruit,
                position: (byte)((party.Position << 4) + slot),
                combatPlayerIndex: combatPlayerIndex);
            int hits = recruit.GetHits();
            if (hits is > 0 and <= 127 && recruit.GetHitPoints() < hits)
            {
                recruit.SetHitPoints((sbyte)hits);
            }

            battle.CombatData.AddObject(unit);
            if (!unit.Status.Contains(CombatObjectStatuses.Activated))
            {
                unit.Activate(battle);
            }

            unit.Disabled = false;
            if (anchor is not null && anchor.CombatPlayer >= 0 && (unit.Side == caster.Side || unit.Side == CombatSideIndex.Neutral))
            {
                unit.SetCombatPlayer((byte)anchor.CombatPlayer);
            }

            recruit.EndCreationHold();
        }

        if (!TryCombatNeighbor(combatMap, originX: casterSprite.HexX, originY: casterSprite.HexY, neighborIndex: neighborIndex, hexX: out int hexX, hexY: out int hexY))
        {
            return null;
        }

        TacticalBattleUnitHexSprite sprite = new(null) { Holder = Engine(map) };
        sprite.Initialize(unit);
        if (!combatMap.PlaceHex(sprite, hexX: hexX, hexY: hexY, L: 0))
        {
            unit.UnitHexSprite = null;
            return null;
        }

        return unit.UnitHexSprite is null ? null : unit;
    }

    private static bool ApplyTerrorRole(TacticalBattleUnit unit, TerrorRole role)
    {
        if (unit.Troop is not Troop troop || troop.GetUnitType() == UnitType.Machine != (role == TerrorRole.Machine))
        {
            return false;
        }

        SetTerrorAbility(troop, ability: AbilityId.Panicked, enabled: role == TerrorRole.Already);
        SetTerrorAbility(troop, ability: AbilityId.Fearless, enabled: role == TerrorRole.Fearless);
        SetTerrorAbility(troop, ability: AbilityId.DeathImmunity, enabled: role == TerrorRole.Death);
        bool panicked = unit.GetAbilityEnabled(AbilityId.Panicked);
        bool fearless = unit.GetAbilityEnabled(AbilityId.Fearless);
        bool death = unit.GetImmunityTypes().Contains(DamageTypes.Death);
        bool machine = troop.GetUnitType() == UnitType.Machine;
        return role switch
        {
            TerrorRole.Eligible => !panicked && !fearless && !death && !machine,
            TerrorRole.Fearless => fearless && !panicked,
            TerrorRole.Death => death && !panicked && !fearless,
            TerrorRole.Already => panicked && !fearless && !death && !machine,
            TerrorRole.Machine => machine && !panicked && !fearless,
            _ => false,
        };
    }

    private static void SetTerrorAbility(Troop troop, AbilityId ability, bool enabled)
    {
        bool present = troop.GetAbilityEnabled(ability);
        if (enabled == present)
        {
            return;
        }

        _ = enabled ? troop.ExpandAbility(ability) : troop.RemoveAbility(ability);
    }

    private static TerrorMarks ReadTerrorMarks(TerrorBoard board)
        => new(
            EligiblePanicked: board.Eligible.GetAbilityEnabled(AbilityId.Panicked),
            EligibleHit: board.EligibleHit,
            FearlessPanicked: board.Fearless.GetAbilityEnabled(AbilityId.Panicked),
            DeathPanicked: board.Death.GetAbilityEnabled(AbilityId.Panicked),
            MachinePanicked: board.Machine.GetAbilityEnabled(AbilityId.Panicked),
            AlreadyPanicked: board.Already.GetAbilityEnabled(AbilityId.Panicked),
            AlreadyHit: board.AlreadyHit);

    private static void PrintTerror(string seat, int tries, TerrorMarks marks)
        => Line($"terror seat={seat} tries={tries.ToString(CultureInfo.InvariantCulture)} eligible={YesNo(marks.EligiblePanicked)} hit={YesNo(marks.EligibleHit)} fearless={YesNo(marks.FearlessPanicked)} death={YesNo(marks.DeathPanicked)} machine={YesNo(marks.MachinePanicked)} already={YesNo(marks.AlreadyPanicked)} already-hit={YesNo(marks.AlreadyHit)}");

    private static string YesNo(bool value) => value ? "yes" : "no";

    private enum TerrorRole
    {
        Eligible,
        Fearless,
        Death,
        Already,
        Machine,
    }

    private readonly record struct TerrorMarks(
        bool EligiblePanicked,
        bool EligibleHit,
        bool FearlessPanicked,
        bool DeathPanicked,
        bool MachinePanicked,
        bool AlreadyPanicked,
        bool AlreadyHit);

    // EligibleHit records a Hit pose that a later combat frame returns to Move.
    private sealed class TerrorBoard
    {
        public required Battle Battle { get; init; }

        public required TacticalBattleUnit Eligible { get; init; }

        public required TacticalBattleUnit Fearless { get; init; }

        public required TacticalBattleUnit Death { get; init; }

        public required TacticalBattleUnit Machine { get; init; }

        public required TacticalBattleUnit Already { get; init; }

        public bool EligibleHit { get; private set; }

        public bool AlreadyHit { get; private set; }

        public void Sample()
        {
            if (IsHit(Eligible))
            {
                EligibleHit = true;
            }

            if (IsHit(Already))
            {
                AlreadyHit = true;
            }
        }

        private static bool IsHit(TacticalBattleUnit unit)
            => unit.UnitHexSprite is { Action: TacticalBattleUnitHexSprite.SpriteAction.Hit };
    }
}
