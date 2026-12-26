using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using Aow.Game;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Draw.Animations;
using Aow.Game.Draw.Images;
using Aow.Game.Invariants;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;
using Aow.Rtl;

namespace Aow.Headless;

// Casts every registered spell through the path a player uses. A hang stays inside this process.
// The supervising test kills the held process when a cast passes the time limit.
internal static partial class SpellSweep
{
    // Spell Casting V stores 50 points. Air Mastery costs 720 and a doubled cost is 1_440, which is 29 caster turns at that rate.
    private const int ChannelTurnCap = 40;

    private const int ManaReserve = 50_000;

    // Bird's View and Conceal Area both walk a radius 14 disk around the caster.
    private const int ViewDiskRadius = 14;

    // RejuvenateTokenEvent asks ChangeTerrain for grass inside this radius.
    private const int RejuvenateRadius = 2;

    // Day 0 is a scenario that has not started. Every player past seat 0 becomes CPU type 1
    // before activation. Seat 0 stays as stored. The play mode becomes turn based when it
    // is not already. The host writes the shipped seed on its own. A later day is left unchanged.
    public static void ApplyPreparedStart(StrategicMap map)
    {
        if (map.Day != 0)
        {
            return;
        }

        for (int i = 0; i < map.Players.Count; i++)
        {
            if (i == 0)
            {
                continue;
            }

            Player? player = map.Players.GetPlayers(i);
            if (player is null)
            {
                continue;
            }

            player.PlayerType = PlayerType.Cpu1;
        }

        // SetupPlayerControl is the call that stores the mode. Mountain Clash already stores
        // turn based play, so this start leaves that control to activation.
        if (map.PlayMode != PlayMode.Turn)
        {
            map.SetupPlayerControl(PlayMode.Turn, connection: map.ConnectionType);
        }
    }

    public static void Run(StrategicMap map, int fromIndex)
    {
        s_casterHome = MapCoordinate.None;
        // The host's gameplay flag is already true here. This watch still has to span the whole run,
        // because the per-cast watch starts later and ends before the battle closes.
        // Both watches share the gate, so the handoff and a handler cannot pass each other.
        Lock watchGate = new();
        CastWatch runWatch = new(watchGate);
        AppDomain.CurrentDomain.FirstChanceException += runWatch.OnFirstChance;
        try
        {
            if (Engine(map).LocalInput is not SpellSweepPlayerInput input)
            {
                throw new InvalidOperationException("The spell sweep needs its own player input.");
            }

            List<CastEntry> casts = ListCasts(map);
            PrintCounts(casts);
            ReportCoverage(map, casts: casts);
            if (!TryPrepare(map, player: out Player? player, hero: out Hero? hero, reason: out string? prepareReason))
            {
                Line($"no-target index=-1 id=0 kind=setup name=setup reason={OneLine(prepareReason ?? "the fixture has no caster")}");
                FinishRun(runWatch);
                return;
            }

            MapCoordinate casterLocation = hero.GetLocation();
            Line($"caster player={PlayerIdExtensions.ToOriginal(player.PlayerIndex).ToString(CultureInfo.InvariantCulture)} points={hero.GetCastingPoints().ToString(CultureInfo.InvariantCulture)} max={hero.GetCastingPointsMax().ToString(CultureInfo.InvariantCulture)} mode={map.PlayMode} day={map.Day.ToString(CultureInfo.InvariantCulture)} seats={map.TurnOrder.Count.ToString(CultureInfo.InvariantCulture)} x={casterLocation.X.ToString(CultureInfo.InvariantCulture)} y={casterLocation.Y.ToString(CultureInfo.InvariantCulture)} level={casterLocation.MapLevel.ToString(CultureInfo.InvariantCulture)} name={OneLine(hero.HeroName)}");
            Settle(map, player: player);
            int mana = ManaBudget(map);
            for (int index = fromIndex; index < casts.Count; index++)
            {
                // A handler that missed the previous snapshot lands here. It belongs to no open cast, so it is outside.
                List<Exception> missedExceptions;
                lock (watchGate)
                {
                    missedExceptions = runWatch.CopyHeld();
                    if (missedExceptions.Count > 0)
                    {
                        runWatch.RemoveHeld(missedExceptions);
                    }
                }

                ReportOutside(missedExceptions);
                CastEntry entry = casts[index];
                Line($"start index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={entry.Spell.SpellId.Value.ToString(CultureInfo.InvariantCulture)} kind={entry.Kind} name={OneLine(entry.Spell.SpellName)}");
                Stopwatch watch = Stopwatch.StartNew();
                CastWatch castWatch = new(watchGate);
                AppDomain.CurrentDomain.FirstChanceException += castWatch.OnFirstChance;
                TokenExecutor.TokenEventExecuted += castWatch.OnExecuted;
                try
                {
                    if (entry.Tactical)
                    {
                        CastBattle(map, player: player, hero: hero, entry: entry, input: input, mana: mana, watch: watch, castWatch: castWatch);
                    }
                    else
                    {
                        CastWorld(map, player: player, hero: hero, entry: entry, input: input, mana: mana, watch: watch, castWatch: castWatch);
                    }
                }
                catch (Exception error)
                {
                    watch.Stop();
                    castWatch.Add(error);
                    ReportThrow(entry, watch: watch, errors: castWatch.Errors(), recordedWatch: castWatch);
                }
                finally
                {
                    // Unsubscribe first. A handler already inside the gate then adds before the snapshot,
                    // and a handler that arrives afterwards sees the watch closed.
                    AppDomain.CurrentDomain.FirstChanceException -= castWatch.OnFirstChance;
                    TokenExecutor.TokenEventExecuted -= castWatch.OnExecuted;
                    List<Exception> pending;
                    lock (watchGate)
                    {
                        List<Exception> recorded = castWatch.StopAndCopy();
                        pending = castWatch.UnreportedHeld();
                        runWatch.RemoveHeld(recorded);
                        List<Exception> lateExceptions = runWatch.CopyHeld();
                        _ = lateExceptions.RemoveAll(recorded.Contains);
                        if (lateExceptions.Count > 0)
                        {
                            runWatch.RemoveHeld(lateExceptions);
                            pending.AddRange(lateExceptions);
                        }
                    }

                    if (pending.Count > 0)
                    {
                        if (watch.IsRunning)
                        {
                            watch.Stop();
                        }

                        ReportThrow(entry, watch: watch, errors: pending, recordedWatch: castWatch);
                    }
                }
            }

            FinishRun(runWatch);
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= runWatch.OnFirstChance;
        }
    }

    // An exception here was outside every cast window. The parent records index -1 as a problem.
    private static void FinishRun(CastWatch runWatch)
    {
        ReportOutside(runWatch.Errors());
        Line("done");
    }

    private static void ReportOutside(List<Exception> outside)
    {
        if (outside.Count == 0)
        {
            return;
        }

        Line("throw index=-1 id=0 kind=outside ms=0 name=outside");
        foreach (Exception error in outside)
        {
            foreach (string stackLine in error.ToString().Split('\n'))
            {
                Line("stack|" + OneLine(stackLine));
            }
        }
    }

    private static void CastWorld(StrategicMap map, Player player, Hero hero, CastEntry entry, SpellSweepPlayerInput input, int mana, Stopwatch watch, CastWatch castWatch)
    {
        input.LastRefusal = null;
        PrepareCast(map, player: player, hero: hero);
        Refill(player, hero: hero, mana: mana);
        // Earlier mastery casts leave DoubleSphereManaCount set. That count doubles this cost, and the cost chooses channeling.
        // The tactical path clears the same count. The mastery enchantments stay. The next cast clears the count again.
        ReleaseSphereDoubling(map);
        CoverCost(hero);
        if (!hero.UnitStatus.Contains(UnitStatuses.Killed) && !Tokens(map).PlayerReady(player.PlayerIndex))
        {
            Drain(map, player: player);
        }

        DeactivateSelection(map);
        if (entry.Spell.SpellId == SpellId.Disjunction)
        {
            EnsureForeignEnchantment(map, hero: hero);
        }

        PrepareSubject(map, player: player, hero: hero, entry: entry);
        int cost = hero.CastingMana(entry.Spell);
        bool channels = cost > hero.GetCastingPoints();
        EffectDigest before = default;
        int manaBefore = 0;
        if (!channels)
        {
            before = Digest(map);
            manaBefore = ManaTotal(map);
        }

        string reason = "";
        bool accepted = hero.CastSpell(entry.Spell.SpellId, reason: ref reason);
        if (!accepted)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: DescribeRefusal(hero, player: player, spell: entry.Spell, reason: reason), cost: cost);
            return;
        }

        if (channels)
        {
            if (!Tokens(map).PlayerReady(player.PlayerIndex))
            {
                Drain(map, player: player);
            }

            bool started = hero.GetCastingSpellId() == entry.Spell.SpellId;
            bool ready = started && CompleteChannel(map, hero: hero, spellId: entry.Spell.SpellId);
            if (!ready)
            {
                string channelReason = started ? "channel turn cap" : "channel did not start";
                Line($"halt index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} cost={cost.ToString(CultureInfo.InvariantCulture)} points={hero.GetCastingPoints().ToString(CultureInfo.InvariantCulture)} casting={CastingId(hero).ToString(CultureInfo.InvariantCulture)} progress={hero.CastingManaValue.ToString(CultureInfo.InvariantCulture)} day={map.Day.ToString(CultureInfo.InvariantCulture)} mode={map.PlayMode} reason={channelReason} name={OneLine(entry.Spell.SpellName)}");
                before = Digest(map);
                manaBefore = ManaTotal(map);
                FinishCast(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, before: before, manaBefore: manaBefore, cost: cost, alreadyHalted: true);
                return;
            }

            PrepareCastHex(map, player: player, hero: hero, spell: entry.Spell);
            before = Digest(map);
            manaBefore = ManaTotal(map);
            string resolveReason = "";
            bool resolved = hero.CastSpell(entry.Spell.SpellId, reason: ref resolveReason);
            if (!resolved)
            {
                FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: DescribeRefusal(hero, player: player, spell: entry.Spell, reason: resolveReason), cost: cost);
                return;
            }
        }

        if (SelectionActive(map))
        {
            bool landed = ClickFirstValid(map);
            if (SelectionActive(map))
            {
                DeactivateSelection(map);
                FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: input.LastRefusal ?? (landed ? "no selected hex completed the cast" : "no hex passed the spell target check"), cost: cost);
                return;
            }
        }

        if (input.LastRefusal is string refusal)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: refusal, cost: cost);
            return;
        }

        // Vortex rolls its damage in AbilityRules.ExecuteDamageRole. Seed 29 makes that roll a critical hit, and the saved seed comes back so later spells keep the stream.
        // Anarchy rolls the rebellion in City.CheckRebellion on the token tick that reaches execute count 50. Seed 0 draws a success, and both saved seeds come back.
        // Dispel Magic, Disjunction and Tornado roll their own chance inside the token. Seed 0 succeeds for each of them.
        // Tornado then draws the warp destination from the stream that chance left. That destination draw is a second forced draw of the same spell.
        Drain(map, player: player, forceDamageCrit: entry.Spell.SpellId == SpellId.Vortex, forceRebellion: entry.Spell.SpellId == SpellId.Anarchy, forceTokenRoll: RollsOnToken(entry.Spell));
        FinishCast(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, before: before, manaBefore: manaBefore, cost: cost);
    }

    // Each combat spell opens its own battle, casts, compares and closes. A roll that leaves the map
    // unchanged opens another battle with the next seed. Eight tries is the cap.
    private static void CastBattle(StrategicMap map, Player player, Hero hero, CastEntry entry, SpellSweepPlayerInput input, int mana, Stopwatch watch, CastWatch castWatch)
    {
        input.LastRefusal = null;
        MapCoordinate home = CasterHome(hero);
        int rollCap = CanMiss(entry.Spell) ? CombatRollCap : 1;
        for (int attempt = 1; attempt <= rollCap; attempt++)
        {
            bool armed = false;
            int savedRandomSeed = 0;
            int savedDefenders = 0;
            bool again = false;
            try
            {
                again = CastOneBattle(map, player: player, hero: hero, entry: entry, input: input, mana: mana, watch: watch, castWatch: castWatch, home: home, attempt: attempt, rollCap: rollCap, savedRandomSeed: ref savedRandomSeed, savedDefenders: ref savedDefenders, armed: ref armed);
            }
            finally
            {
                CloseBattle(map);
                if (armed)
                {
                    ApplyCombatRollSeed(map, seed: savedRandomSeed);
                    map.DefendersSeed = savedDefenders;
                }
            }

            if (!again)
            {
                return;
            }
        }
    }

    private static bool CastOneBattle(StrategicMap map, Player player, Hero hero, CastEntry entry, SpellSweepPlayerInput input, int mana, Stopwatch watch, CastWatch castWatch, MapCoordinate home, int attempt, int rollCap, ref int savedRandomSeed, ref int savedDefenders, ref bool armed)
    {
        PrepareCast(map, player: player, hero: hero);
        Refill(player, hero: hero, mana: mana);
        // Earth Mastery and the other sphere masteries stay in place. Their doubling is what pushes a 44-point spell past the 50 points Spell Casting V can pay in one combat cast.
        ReleaseSphereDoubling(map);
        CoverCost(hero);
        SustainCaster(hero, spell: entry.Spell);
        // Leftover tokens from the previous battle are drained while no battle is open.
        // Draining them after the next battle starts removes that battle.
        if (!Tokens(map).PlayerReady(player.PlayerIndex))
        {
            Drain(map, player: player);
        }

        string? army = EnsureCasterArmy(map, hero: hero, home: home, player: player.PlayerIndex);
        if (army is not null)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: army, cost: hero.CastingMana(entry.Spell));
            return false;
        }

        // The enemy leader stays out of the fight, and both seats keep an army outside it.
        // A battle that kills the leader, or a seat's only army, ends the scenario.
        KeepCasterInPlay(map, hero: hero);
        KeepEnemyInPlay(map, hero: hero);
        Battle? battle = TryOpenBattle(map, hero: hero, reason: out string? battleReason);
        if (battle is null || FindCasterUnit(battle, hero: hero) is null)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: battleReason ?? "the caster has no combat unit", cost: hero.CastingMana(entry.Spell));
            return false;
        }

        PrepareBattleSubject(map, battle: battle, hero: hero, spell: entry.Spell);
        EnsureLivingStrikeTarget(map, battle: battle, hero: hero);
        bool corpseSpell = entry.Spell is AnimateDead or RecallSpirit;
        // The corpse falls on the hex the living enemy already occupies. A later move treats that hex as empty.
        DrawEnemiesClose(map, battle: battle, hero: hero, heal: !corpseSpell);
        if (corpseSpell)
        {
            string? corpseReason = EnsureCorpse(map, battle: battle, hero: hero);
            if (corpseReason is not null)
            {
                FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: corpseReason, cost: hero.CastingMana(entry.Spell));
                return false;
            }
        }

        // UpdateEnchanted writes the enchanted bit from the type-4 abilities still on the troop.
        // A later Changed call writes that same bit, so a cast that adds no ability leaves status alone.
        // Haste comes off a friend first, because a friend that already has it is not a valid target.
        if (entry.Spell.SpellId == SpellId.Haste)
        {
            ClearFriendHaste(battle, hero: hero);
        }

        ClearCombatEnchantedBit(battle);
        // Normalize and the battle setup run after the first health refill. This one is the health the blow sees.
        SustainCaster(hero, spell: entry.Spell);

        // Blood on the combat map draws from the presentation seed. Earlier pictures move that seed.
        // Each cast starts it at 0, so the blood this spell places does not follow earlier casts.
        PresentationRandom.Restart();
        if (attempt > 1)
        {
            savedRandomSeed = map.GetEngine().Random.Seed;
            savedDefenders = map.DefendersSeed;
            armed = true;
            ApplyCombatRollSeed(map, seed: HostRequest.ShippedSeed + attempt);
        }

        int cost = hero.CastingMana(entry.Spell);
        EffectDigest before = Digest(map);
        int manaBefore = ManaTotal(map);
        string reason = "";
        bool accepted = hero.CastCombatSpell(entry.Spell.SpellId, reason: ref reason);
        if (!accepted)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: DescribeRefusal(hero, player: player, spell: entry.Spell, reason: reason), cost: cost);
            return false;
        }

        if (input.LastRefusal is string refusal)
        {
            FinishRefused(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, reason: refusal, cost: cost);
            return false;
        }

        if (!Tokens(map).PlayerReady(player.PlayerIndex))
        {
            // The token stays Retry until the battle effect reports Done. CombatMap.NewFrame is the clock that effect uses.
            Drain(map, player: player, advanceCombatClock: true, clockSpell: entry.Spell);
        }

        EffectDigest after = Digest(map);
        bool missed = Promised(entry.Spell, tactical: entry.Tactical) && after.Equals(before);
        if (missed && attempt < rollCap)
        {
            return true;
        }

        FinishCast(map, hero: hero, entry: entry, watch: watch, castWatch: castWatch, before: before, manaBefore: manaBefore, cost: cost, tries: attempt);
        return false;
    }

    // The last live hex of the caster. A death clears the location, and the next battle places the caster on this hex.
    private static MapCoordinate s_casterHome = MapCoordinate.None;

    private static MapCoordinate CasterHome(Hero hero)
    {
        MapCoordinate location = hero.GetLocation();
        if (location.MapLevel >= 0)
        {
            s_casterHome = location;
        }

        return s_casterHome;
    }

    // The caster keeps a second army outside the battle. Losing the stack in the fight then leaves one army, and the seat stays in the game.
    private static void KeepCasterInPlay(StrategicMap map, Hero hero)
    {
        Player? caster = map.Players.GetPlayers(hero.Player);
        if (caster is null || caster.Armies.Count > 1)
        {
            return;
        }

        if (TryParkHex(map, hero: hero, hexX: out int hexX, hexY: out int hexY, level: out int level))
        {
            _ = PlaceNeighbor(map, at: new MapCoordinate((sbyte)hexX, (sbyte)hexY, MapLevel: (sbyte)level), owner: caster.PlayerIndex);
        }
    }

    // The enemy leader stays outside the battle disk. A second army stays out there too, so the stack in the fight is not the last one.
    private static void KeepEnemyInPlay(StrategicMap map, Hero hero)
    {
        Player? caster = map.Players.GetPlayers(hero.Player);
        Player? foreign = caster is null ? null : ForeignPlayer(map, player: caster);
        MapCoordinate origin = hero.GetLocation();
        if (foreign is null || origin.MapLevel < 0)
        {
            return;
        }

        for (int i = 0; i < foreign.Armies.Count; i++)
        {
            Army army = foreign.Armies[i];
            if (army.GetArmyHexSprite() is not ArmyHexSprite sprite || !ArmyHasHero(army))
            {
                continue;
            }

            MapCoordinate location = army.GetLocation();
            if (location.MapLevel == origin.MapLevel && HexGeometry.DeltaHexToRadius(origin.X, origin.Y, location.X, location.Y) <= 2)
            {
                MoveOutsideDisk(map, army: sprite, hexX: origin.X, hexY: origin.Y, level: origin.MapLevel, hero: hero, diskRadius: 4);
            }
        }

        for (int i = 0; i < foreign.Armies.Count; i++)
        {
            Army army = foreign.Armies[i];
            MapCoordinate location = army.GetLocation();
            if (location.MapLevel == origin.MapLevel && HexGeometry.DeltaHexToRadius(origin.X, origin.Y, location.X, location.Y) > 2)
            {
                return;
            }
        }

        if (TryParkHex(map, hero: hero, hexX: out int hexX, hexY: out int hexY, level: out int level))
        {
            _ = PlaceNeighbor(map, at: new MapCoordinate((sbyte)hexX, (sbyte)hexY, MapLevel: (sbyte)level), owner: foreign.PlayerIndex);
        }
    }

    private static bool ArmyHasHero(Army army)
    {
        for (int i = 0; i < army.Units.Count; i++)
        {
            if (army.Units.GetUnit(i) is Hero)
            {
                return true;
            }
        }

        return false;
    }

    // Dispel Magic, a strike and an attack check can leave the digest unchanged. Ooze, Recall Spirits and Animate Dead do not roll.
    private static bool CanMiss(Spell spell)
    {
        if (spell.SpellId == SpellId.Ooze || spell is RecallSpirit or AnimateDead)
        {
            return false;
        }

        SpellCombatInfo info = default;
        spell.GetCombatInfo(source: null, info: ref info);
        return spell.SpellId == SpellId.DispelMagic || info.Attack > 0 || info.Damage > 0;
    }

    private static void FinishRefused(StrategicMap map, Hero hero, CastEntry entry, Stopwatch watch, CastWatch castWatch, string reason, int cost)
    {
        NoteHalts(hero, entry: entry, castWatch: castWatch, cost: cost, alreadyHalted: false);
        string invariant = InvariantText(map);
        watch.Stop();
        if (invariant.Length > 0)
        {
            Line($"invariant index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} detail={OneLine(invariant)} name={OneLine(entry.Spell.SpellName)}");
        }

        if (castWatch.Errors().Count > 0)
        {
            ReportThrow(entry, watch: watch, errors: castWatch.Errors(), recordedWatch: castWatch);
            return;
        }

        Line($"no-target index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} ms={watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} cost={cost.ToString(CultureInfo.InvariantCulture)} points={hero.GetCastingPoints().ToString(CultureInfo.InvariantCulture)} casting={CastingId(hero).ToString(CultureInfo.InvariantCulture)} reason={OneLine(reason)} name={OneLine(entry.Spell.SpellName)}");
    }

    private static void FinishCast(StrategicMap map, Hero hero, CastEntry entry, Stopwatch watch, CastWatch castWatch, EffectDigest before, int manaBefore, int cost, bool alreadyHalted = false, int? tries = null)
    {
        EffectDigest after = Digest(map);
        int spent = manaBefore - ManaTotal(map);
        NoteHalts(hero, entry: entry, castWatch: castWatch, cost: cost, alreadyHalted: alreadyHalted);
        bool changed = !after.Equals(before);
        bool promised = Promised(entry.Spell, tactical: entry.Tactical);
        string effect = !promised ? "open" : changed ? "yes" : "no";
        string triesText = tries is int tryCount ? $" tries={tryCount.ToString(CultureInfo.InvariantCulture)}" : "";
        string invariant = InvariantText(map);
        watch.Stop();
        if (invariant.Length > 0)
        {
            Line($"invariant index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} detail={OneLine(invariant)} name={OneLine(entry.Spell.SpellName)}");
        }

        if (castWatch.Errors().Count > 0)
        {
            ReportThrow(entry, watch: watch, errors: castWatch.Errors(), recordedWatch: castWatch);
            return;
        }

        Line($"end index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} ms={watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} effect={effect}{triesText} changed={ChangedFields(before, after: after)} cost={cost.ToString(CultureInfo.InvariantCulture)} points={hero.GetCastingPoints().ToString(CultureInfo.InvariantCulture)} casting={CastingId(hero).ToString(CultureInfo.InvariantCulture)} spent={spent.ToString(CultureInfo.InvariantCulture)} name={OneLine(entry.Spell.SpellName)}");
    }

    private static void ReportThrow(CastEntry entry, Stopwatch watch, List<Exception> errors, CastWatch? recordedWatch = null)
    {
        recordedWatch?.MarkReported(errors);
        Line($"throw index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} ms={watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} name={OneLine(entry.Spell.SpellName)}");
        foreach (Exception error in errors)
        {
            foreach (string stackLine in error.ToString().Split('\n'))
            {
                Line("stack|" + OneLine(stackLine));
            }
        }

        Line($"throw-end index={entry.Index.ToString(CultureInfo.InvariantCulture)}");
    }

    // One line per spell. A channel that already printed its cap is that line. A channel's DoneHalt is the same wait.
    private static void NoteHalts(Hero hero, CastEntry entry, CastWatch castWatch, int cost, bool alreadyHalted)
    {
        if (alreadyHalted)
        {
            return;
        }

        int points = hero.GetCastingPoints();
        int casting = CastingId(hero);
        if (hero.GetCastingSpellId() == entry.Spell.SpellId)
        {
            Line($"halt index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} cost={cost.ToString(CultureInfo.InvariantCulture)} points={points.ToString(CultureInfo.InvariantCulture)} casting={casting.ToString(CultureInfo.InvariantCulture)} reason=still casting name={OneLine(entry.Spell.SpellName)}");
            return;
        }

        List<int> haltIds = castWatch.HaltIds();
        if (haltIds.Count == 0)
        {
            return;
        }

        List<string> tokenTexts = [];
        foreach (int tokenId in haltIds)
        {
            tokenTexts.Add(tokenId.ToString(CultureInfo.InvariantCulture));
        }

        Line($"halt index={entry.Index.ToString(CultureInfo.InvariantCulture)} id={Id(entry)} kind={entry.Kind} token={string.Join(",", values: tokenTexts)} cost={cost.ToString(CultureInfo.InvariantCulture)} points={points.ToString(CultureInfo.InvariantCulture)} casting={casting.ToString(CultureInfo.InvariantCulture)} reason=the spell token ended DoneHalt name={OneLine(entry.Spell.SpellName)}");
    }

    // The battle start loads a combat map. EndCombat queues the terminate token, and this runs that token before the next spell.
    private static void CloseBattle(StrategicMap map)
    {
        if (map.Combat is null && map.CombatMap is null)
        {
            return;
        }

        // Finalize ends the game for every leader listed on the battle. The blow already landed. The list is empty before that token runs.
        ReleaseDefeatedLeaders(map);
        if (map.Combat is Battle battle)
        {
            battle.Terminate();
        }

        if (map.CombatMap is CombatMap combatMap)
        {
            combatMap.EndCombat();
            TokenExecutor executor = Tokens(map).TokenExecutor;
            int stepCount = 0;
            while (map.Combat is not null && stepCount < 8 && executor.ProcessSystemTokenEvents())
            {
                stepCount++;
            }
        }

        if (map.Combat is not null)
        {
            map.DestroyCombat();
        }

        if (map.Combat is not null || map.CombatMap is not null)
        {
            Line("battle-open index=-1 id=0 kind=tactical name=close");
        }

        string invariant = InvariantText(map);
        if (invariant.Length > 0)
        {
            Line($"invariant index=-1 id=0 kind=tactical detail={OneLine(invariant)} name=close");
        }
    }

    // Spell Casting V is the ability maximum. A cost above those points channels across turns.
    private static void CoverCost(Hero hero)
    {
        AbilityOwner owner = hero.GetSuperlativeAbilityOwner(AbilityId.SpellCasting) ?? hero;
        // Expand increments while the stored level is not the max. A stored level above Spell Casting V keeps climbing, so this stops at the max.
        RaiseToCastingMax(owner);
        if (!ReferenceEquals(owner, hero))
        {
            RaiseToCastingMax(hero);
        }

        hero.SetCastingPoints(hero.GetCastingPointsMax());
    }

    // Expand returns false only when the stored level equals the max. Stay at or below that max here.
    private static void RaiseToCastingMax(AbilityOwner owner)
    {
        int maxLevel = owner.GetEngine()?.GamePack.AbilityControl[AbilityId.SpellCasting] is SpellCastingAbility casting
            ? casting.MaxLevel
            : 5;
        int attemptCount = 0;
        while (attemptCount < 8 && CastingLevel(owner) < maxLevel && owner.ExpandAbility(AbilityId.SpellCasting))
        {
            attemptCount++;
        }
    }

    private static int CastingLevel(AbilityOwner owner)
        => owner.GetAbilityData(AbilityId.SpellCasting) is MultiLevelAbilityData data ? data.Level : 0;

    // The casting button runs once the channel is ready. End the current player's turn, the same token the button and the AI use, until that happens.
    private static bool CompleteChannel(StrategicMap map, Hero hero, SpellId spellId)
    {
        if (hero.GetCastingSpellId() == spellId && hero.CastingReady())
        {
            return true;
        }

        int castingMana = hero.CastingManaValue;
        int idleCount = 0;
        int casterTurnCount = 0;
        int seatCount = map.TurnOrder.Count > 0 ? map.TurnOrder.Count : map.Players.Count;
        while (hero.GetCastingSpellId() == spellId && !hero.CastingReady() && casterTurnCount < ChannelTurnCap)
        {
            if (map.CurrentPlayer is not PlayerId current || !EnqueueEndTurn(map, player: current))
            {
                return false;
            }

            DrainPlayer(map, player: current);
            if (hero.GetCastingSpellId() != spellId)
            {
                return false;
            }

            if (hero.CastingReady() || hero.CastingManaValue != castingMana)
            {
                castingMana = hero.CastingManaValue;
                casterTurnCount++;
                idleCount = 0;
                continue;
            }

            idleCount++;
            if (idleCount > seatCount)
            {
                return false;
            }
        }

        return hero.GetCastingSpellId() == spellId && hero.CastingReady();
    }

    private static bool EnqueueEndTurn(StrategicMap map, PlayerId player)
    {
        TokenControl? control = Tokens(map).GetTokenControl(player);
        if (control is null)
        {
            return false;
        }

        EndTurnTokenEvent tokenEvent = new(null)
        {
            Holder = Engine(map),
            Player = player,
            Day = map.Day,
            Mode = EndTurnTokenEventMode.EndTurn,
        };
        try
        {
            control.AddEvent(tokenEvent);
        }
        finally
        {
            _ = tokenEvent.Release();
        }

        return true;
    }

    private static int CastingId(Hero hero) => hero.GetCastingSpellId() is SpellId spellId ? spellId.Value : -1;

    private static int ManaTotal(StrategicMap map)
    {
        int manaTotal = 0;
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? player = map.Players.GetPlayers(i);
            if (player is null)
            {
                continue;
            }

            manaTotal += player.MagicControl.Mana;
        }

        return manaTotal;
    }

    private static void ReportCoverage(StrategicMap map, List<CastEntry> casts)
    {
        HashSet<int> listedIds = [];
        foreach (CastEntry entry in casts)
        {
            _ = listedIds.Add(entry.Spell.SpellId.Value);
        }

        int registeredCount = 0;
        foreach (Spell? spell in Engine(map).GamePack.SpellControl.RegisteredSpells)
        {
            if (spell is null)
            {
                continue;
            }

            registeredCount++;
            if (!listedIds.Contains(spell.SpellId.Value))
            {
                Line($"unlisted id={spell.SpellId.Value.ToString(CultureInfo.InvariantCulture)} name={OneLine(spell.SpellName)}");
            }
        }

        Line($"coverage registered={registeredCount.ToString(CultureInfo.InvariantCulture)} distinct={listedIds.Count.ToString(CultureInfo.InvariantCulture)}");
    }

    private static bool Promised(Spell spell, bool tactical)
    {
        if (!spell.Enabled)
        {
            return false;
        }

        if (spell.BaseManaCost > 0 || spell.ManaUpkeep != 0)
        {
            return true;
        }

        if (!tactical)
        {
            return false;
        }

        SpellCombatInfo info = default;
        spell.GetCombatInfo(source: null, info: ref info);
        return info.Damage > 0 || info.Attack > 0 || spell is UnitSpell;
    }

    private static string InvariantText(StrategicMap map)
    {
        // The product checker skips a battle, a day-0 map and an editor map. Those states are intermediate.
        // This sweep uses that same gate, so an open battle is not reported as a broken map.
        if (map.Day == 0 || map.Combat is not null || map.CombatMap is not null
            || map.Status.Contains(HexSpriteMapStatuses.Editting)
            || map.Status.Contains(HexSpriteMapStatuses.Destroying))
        {
            return "";
        }

        List<string> found = [];
        void OnViolated(object? sender, InvariantViolationEventArgs args)
        {
            string text = args.Violation.ToString() ?? "";
            if (!found.Contains(text))
            {
                found.Add(text);
            }
        }

        InvariantChecks.Violated += OnViolated;
        try
        {
            foreach (InvariantViolation violation in InvariantChecks.Check(InvariantWorld.Of(map)))
            {
                string text = violation.ToString() ?? "";
                if (!found.Contains(text))
                {
                    found.Add(text);
                }
            }
        }
        finally
        {
            InvariantChecks.Violated -= OnViolated;
        }

        return string.Join(" | ", values: found);
    }

    // A repeated combat cast writes this once, before the token, so the next roll is a different seed.
    // The drain below still saves both seeds and writes them back when it forced a roll.
    private static void ReleaseDefeatedLeaders(StrategicMap map)
    {
        if (map.Combat is Battle battle)
        {
            battle.CombatData.DefeatedLeaders.Clear();
        }
    }

    private static void ApplyCombatRollSeed(StrategicMap map, int seed)
    {
        map.GetEngine().Random.Seed = seed;
        map.DefendersSeed = seed;
    }

    private static void Drain(StrategicMap map, Player player, bool forceDamageCrit = false, bool forceRebellion = false, bool forceTokenRoll = false, bool advanceCombatClock = false, Spell? clockSpell = null, Action? sample = null)
    {
        if (player.PlayerIndex is PlayerId playerId)
        {
            DrainPlayer(map, player: playerId, forceDamageCrit: forceDamageCrit, forceRebellion: forceRebellion, forceTokenRoll: forceTokenRoll, advanceCombatClock: advanceCombatClock, clockSpell: clockSpell, sample: sample);
        }
    }

    // These three read StrategicMap.Random inside the token. Seed 0 draws 0.
    // A unit dispel chance is at least 10, so the draw removes the enchantment.
    // Disjunction removes its enchantment when the draw is under the chance, and 0 is under the chance it casts with.
    // Tornado keeps a unit when the draw is not over the keep chance, and 0 is not over it.
    // The keep draw then leaves RandSeed for Tornado.CalculateWarpLocation, so the destination draw is forced too.
    private static bool RollsOnToken(Spell spell)
        => spell.SpellId == SpellId.DispelMagic || spell.SpellId == SpellId.Disjunction || spell.SpellId == SpellId.Tornado;

    // A combat effect finishes in well under this many frames. Past the cap the token is stuck and the cast is a throw.
    private const int CombatClockCap = 50_000;

    // A rolling combat spell that misses opens a fresh battle. Eight tries is the cap.
    private const int CombatRollCap = 8;

    private static void DrainPlayer(StrategicMap map, PlayerId player, bool forceDamageCrit = false, bool forceRebellion = false, bool forceTokenRoll = false, bool advanceCombatClock = false, Spell? clockSpell = null, Action? sample = null)
    {
        if (Tokens(map).GetTokenControl(player) is null)
        {
            return;
        }

        TokenExecutor executor = Tokens(map).TokenExecutor;
        bool held = executor.HoldTokenControl;
        executor.HoldTokenControl = true;
        int savedSeed = map.GetEngine().Random.Seed;
        int savedDefendersSeed = map.DefendersSeed;
        bool holdDefenders = forceRebellion || forceTokenRoll;
        int savedViewX = 0;
        int savedViewY = 0;
        int savedViewLevel = 0;
        int savedViewWidth = 0;
        int savedViewHeight = 0;
        bool restoreView = false;
        if (map.CombatMap is CombatMap entryMap)
        {
            savedViewX = entryMap.ViewPixelX;
            savedViewY = entryMap.ViewPixelY;
            savedViewLevel = entryMap.ViewMapLevel;
            savedViewWidth = entryMap.ViewWidth;
            savedViewHeight = entryMap.ViewHeight;
            restoreView = true;
        }

        try
        {
            int index = PlayerIdExtensions.ToOriginal(player);
            if (executor.ActiveTokenControl is null || executor.ActiveTokenControlIndex != index)
            {
                executor.ActivateTokenControl(index);
            }

            int frameCount = 0;
            // The ranged token stays Retry until the battle effect reports Done.
            // PlayerReady stays false while that token or a system token remains.
            while (!Tokens(map).PlayerReady(player))
            {
                if (forceDamageCrit)
                {
                    map.GetEngine().Random.Seed = 29;
                }

                if (holdDefenders)
                {
                    // StrategicMap.Random copies DefendersSeed onto RandSeed while a token runs, then writes RandSeed back.
                    // Seed 0 makes the first Random(100) draw 0. The callers above accept that draw.
                    map.DefendersSeed = 0;
                }

                // The battle-end token runs on the next pass. An empty leader list keeps Finalize from ending the scenario.
                ReleaseDefeatedLeaders(map);
                Tokens(map).Process();
                // The pose is set inside the token and a later frame can return the sprite to Move.
                sample?.Invoke();
                // A combat cast advances the effect. A frame that never reports Done ends at the cap, and the spell name is on that throw.
                if (!advanceCombatClock)
                {
                    continue;
                }

                // StrategicMap.NewFrame also ticks world enchantment pictures that loop for the whole game.
                // The battle effect listens to the combat map frame, and the game processes the token before that frame.
                AdvanceCombatFrame(map);
                sample?.Invoke();
                frameCount++;
                if (frameCount > CombatClockCap)
                {
                    string unfinished = clockSpell is null
                        ? "The combat effect did not finish."
                        : $"The combat effect did not finish ({clockSpell.SpellName}).";
                    throw new InvalidOperationException(unfinished);
                }
            }
        }
        finally
        {
            // Either force writes RandSeed. The saved value comes back on both paths, with the defenders seed on its own path.
            if (forceDamageCrit || holdDefenders)
            {
                map.GetEngine().Random.Seed = savedSeed;
            }

            if (holdDefenders)
            {
                map.DefendersSeed = savedDefendersSeed;
            }

            if (restoreView && map.CombatMap is CombatMap openMap)
            {
                _ = openMap.SetViewPort(savedViewX, pixelY: savedViewY, mapLevel: savedViewLevel, width: savedViewWidth, height: savedViewHeight);
            }

            executor.HoldTokenControl = held;
        }
    }

    // Sacred Wrath and the comets it launches report Done from Show. NewFrame leaves both running.
    // The draw uses a memory surface the size of the combat view. No window opens.
    private static void AdvanceCombatFrame(StrategicMap map)
    {
        if (map.CombatMap is not CombatMap combatMap)
        {
            return;
        }

        combatMap.NewFrame();
        if (!NeedsShownCompletion(combatMap))
        {
            return;
        }

        EnsureCombatView(combatMap);
        LockedSurface surface = CombatViewSurface(combatMap);
        int count = combatMap.Effects.Count;
        for (int i = 0; i < count && i < combatMap.Effects.Count; i++)
        {
            BattleEffectSprite effect = combatMap.Effects[i];
            if (effect.Done || effect.EffectType is not (BattleEffectType.SacredWrath or BattleEffectType.SWComet))
            {
                continue;
            }

            effect.Show(combatMap.ViewPixelX, pixelYSurface: combatMap.ViewPixelY, lockedSurface: surface);
        }
    }

    private static bool NeedsShownCompletion(CombatMap combatMap)
    {
        for (int i = 0; i < combatMap.Effects.Count; i++)
        {
            BattleEffectSprite effect = combatMap.Effects[i];
            if (!effect.Done && effect.EffectType is BattleEffectType.SacredWrath or BattleEffectType.SWComet)
            {
                return true;
            }
        }

        return false;
    }

    // The headless host has no map viewer, so CenterViewTo leaves the combat view at 0 by 0.
    // Show places the comet path at the center of that view. The host viewport is the one the sweep already uses.
    private static void EnsureCombatView(CombatMap combatMap)
    {
        if (combatMap.ViewWidth > 0 && combatMap.ViewHeight > 0)
        {
            return;
        }

        const int width = 1_600;
        const int height = 937;
        HexGeometry.HexToPixel(32, 29, out int centerX, out int centerY);
        _ = combatMap.SetViewPort(centerX - (width / 2), pixelY: centerY - (height / 2), mapLevel: 0, width: width, height: height);
    }

    private static LockedSurface CombatViewSurface(CombatMap combatMap)
    {
        int width = combatMap.ViewWidth;
        int height = combatMap.ViewHeight;
        int pitch = width * 2;
        return new LockedSurface
        {
            Width = width,
            Height = height,
            BitCount = 16,
            Pitch = pitch,
            PixelFormatId = PixelFormat.Rgb555,
            Data = new byte[pitch * height],
            ClipRectangle = new Rect(0, top: 0, right: width, bottom: height),
        };
    }

    private static void Settle(StrategicMap map, Player player)
    {
        if (!Tokens(map).PlayerReady(player.PlayerIndex))
        {
            Line("settle");
            Drain(map, player: player);
            Line("settle-end");
        }
    }

    private static bool ClickFirstValid(StrategicMap map)
    {
        TargetSelectionControl selection = map.TargetSelection;
        bool landed = false;
        for (int level = 0; level < Container(map).LevelCount && SelectionActive(map); level++)
        {
            MapLevel mapLevel = Container(map).GetMapLevel(level);
            for (int y = 0; y < mapLevel.Height && SelectionActive(map); y++)
            {
                for (int x = 0; x < mapLevel.Width && SelectionActive(map); x++)
                {
                    if (!selection.ValidTarget(x, y: y, mapLevel: level))
                    {
                        continue;
                    }

                    ClickHex(map, x: x, y: y, level: level);
                    landed = true;
                }
            }
        }

        return landed;
    }

    private static void ClickHex(StrategicMap map, int x, int y, int level)
    {
        if (!MouseLands(map, x: x, y: y, level: level, mouseX: out int mouseX, mouseY: out int mouseY))
        {
            return;
        }

        map.Mouse.Down(MouseButton.Left, shift: ShiftStates.None, viewX: mouseX, viewY: mouseY);
    }

    // ClickHex leaves a hex alone when the mouse hex does not match the pixel. Preparation uses the same test, so the subject sits on the hex the click uses.
    private static bool MouseLands(StrategicMap map, int x, int y, int level, out int mouseX, out int mouseY)
    {
        HexGeometry.HexToPixel(x, y, out int pixelX, out int pixelY);
        int viewX = Math.Max(0, pixelX - 64);
        int viewY = Math.Max(0, pixelY - 64);
        _ = map.SetViewPort(viewX, viewY, mapLevel: level, width: 1_600, height: 937);
        mouseX = pixelX - map.ViewPixelX;
        mouseY = pixelY - map.ViewPixelY;
        if (mouseX < 0 || mouseY < 0)
        {
            return false;
        }

        map.Mouse.Move(ShiftStates.None, viewX: mouseX, viewY: mouseY);
        return map.Mouse.HexX == x && map.Mouse.HexY == y;
    }

    private static bool SelectionActive(StrategicMap map) => map.TargetSelection.Status.Contains(TargetSelectionStatuses.Activated);

    private static void DeactivateSelection(StrategicMap map)
    {
        if (SelectionActive(map))
        {
            map.TargetSelection.Deactivate();
        }
    }

    private static Battle? TryOpenBattle(StrategicMap map, Hero hero, out string? reason)
    {
        reason = null;
        if (map.Combat is Battle open && FindCasterUnit(open, hero: hero) is not null)
        {
            return open;
        }

        if (hero.ArmyOwner is not Army casterArmy)
        {
            reason = "the caster has no army";
            return null;
        }

        if (map.Combat is not null)
        {
            map.DestroyCombat();
        }

        // World casts summon into this army and enchant the hero. A run that starts at the
        // tactical section has neither, so the extras are parked off the battle and the enchantments come off.
        NormalizeCasterForBattle(map, hero: hero);

        // Earlier casts move armies and leave extra neighbors. The battle then admits those
        // neighbors and leaves the caster out. One fresh enemy and no other neighbor opens
        // the same battle a run that starts at this cast opens.
        Player? casterPlayer = map.Players.GetPlayers(hero.Player);
        IsolateBattleNeighbors(map, player: casterPlayer, hero: hero, casterArmy: casterArmy);
        Army? enemy = FootingEnemy(map, casterArmy: casterArmy, hero: hero);
        if (enemy is null)
        {
            reason = "the fixture has no enemy army next to the caster";
            return null;
        }

        for (int i = 0; i < enemy.Units.Count; i++)
        {
            if (enemy.Units.GetUnit(i) is Troop troop)
            {
                troop.UpdateEnchanted();
            }
        }

        Battle battle = map.CreateCombat(TacticalBattle.ClassId);
        MapField enemyField = Container(map).GetField(enemy.Location.X, y: enemy.Location.Y, level: enemy.Location.MapLevel);
        // The attacker is the hero's own seat. Setup takes that seat and the army's relation.
        // A neutral relation leaves the caster out of the battle.
        bool ready = battle.Setup(
            attackerPlayerNumber: (byte)PlayerIdExtensions.ToOriginal(hero.Player),
            attackerRelation: casterArmy.IndependentRelation,
            attackerX: casterArmy.Location.X,
            attackerY: casterArmy.Location.Y,
            attackerL: casterArmy.Location.MapLevel,
            defenderPlayer: (byte)PlayerIdExtensions.ToOriginal(enemy.Player),
            defenderRelation: enemyField.GetIndependentRelation(),
            x: enemy.Location.X,
            y: enemy.Location.Y,
            L: enemy.Location.MapLevel,
            logActions: true);
        if (!ready)
        {
            map.DestroyCombat();
            reason = "the battle setup was refused";
            return null;
        }

        _ = StackAlly(map, army: casterArmy, wound: true);
        // Holy Champion expands only on a pure, good or unaligned troop. The wounded ally above is not one.
        _ = StackGoodFriend(map, army: casterArmy);
        EnsureSecondEnemy(map, enemy: enemy);
        Player? marker = map.Players.GetPlayers(hero.Player);
        if (marker is not null)
        {
            MarkArmy(map, army: enemy, caster: marker);
        }

        battle.InitializeDefaultArmies(army: casterArmy, x: casterArmy.Location.X, y: casterArmy.Location.Y, L: casterArmy.Location.MapLevel);
        if (FindCasterUnit(battle, hero: hero) is null && !ArmyEntered(battle, army: casterArmy))
        {
            // The neighbor scan skips an army whose sprite is not on the hex. Add the caster army itself.
            _ = battle.AddArmy(casterArmy, side: CombatSideIndex.Attacker, x: casterArmy.Location.X, y: casterArmy.Location.Y, L: casterArmy.Location.MapLevel);
        }

        if (FindCasterUnit(battle, hero: hero) is null)
        {
            ReportFooting(map, hero: hero, casterArmy: casterArmy, enemy: enemy);
            map.DestroyCombat();
            reason = "the caster has no combat unit";
            return null;
        }

        battle.Initialize();
        battle.Activate();
        CombatResult combatResult = battle.Execute();
        if (combatResult != CombatResult.Busy || map.CombatMap is null)
        {
            battle.Deactivate();
            battle.Finalize();
            if (map.Combat is not null)
            {
                map.DestroyCombat();
            }

            reason = combatResult == CombatResult.Idle
                ? "the combat map file was refused"
                : $"the battle start returned {combatResult}";
            return null;
        }

        return battle;
    }

    private static void ReportFooting(StrategicMap map, Hero hero, Army casterArmy, Army enemy)
    {
        MapField field = Container(map).GetField(enemy.Location.X, y: enemy.Location.Y, level: enemy.Location.MapLevel);
        int terrain = field.TryGetTerrain(out TerrainType terrainType) ? terrainType.ToOriginal() : -1;
        int overlay = field.OverlayType.ToOriginal();
        bool member = false;
        for (int i = 0; i < casterArmy.Units.Count; i++)
        {
            if (ReferenceEquals(casterArmy.Units.GetUnit(i), hero))
            {
                member = true;
                break;
            }
        }

        Line($"footing moves={hero.Moves.ToString(CultureInfo.InvariantCulture)} mask={((byte)hero.GetMoveTypes()).ToString(CultureInfo.InvariantCulture)} member={(member ? "yes" : "no")} units={casterArmy.Units.Count.ToString(CultureInfo.InvariantCulture)} enemy={enemy.Location.X.ToString(CultureInfo.InvariantCulture)},{enemy.Location.Y.ToString(CultureInfo.InvariantCulture)} terrain={terrain.ToString(CultureInfo.InvariantCulture)} overlay={overlay.ToString(CultureInfo.InvariantCulture)} valid={(hero.ValidTerrain(terrain, overlayType: overlay) ? "yes" : "no")} relation={casterArmy.IndependentRelation.ToString(CultureInfo.InvariantCulture)}");
    }

    // Dispel looks at another unit's foreign enchantment. Remedy and Healing Water look at a wounded friend.
    // The caster himself is not a target of those checks.
    private static void PrepareBattleSubject(StrategicMap map, Battle battle, Hero hero, Spell spell)
    {
        // Turn Undead damages an animated target. The mark stays off every other cast.
        if (spell.SpellId != SpellId.TurnUndead)
        {
            ClearEnemyAbility(battle, hero: hero, ability: AbilityId.Animated);
        }

        // These three land only when the target lacks the ability and, for Entangle, is not flying.
        // An earlier cast can leave the ability on the unit. Take it off before this cast.
        if (spell.SpellId == SpellId.MindDecay)
        {
            ClearEnemyAbility(battle, hero: hero, ability: AbilityId.Decay);
        }

        if (spell.SpellId == SpellId.Slow)
        {
            ClearEnemyAbility(battle, hero: hero, ability: AbilityId.Slow);
        }

        if (spell.SpellId == SpellId.Entangle)
        {
            ClearEnemyAbility(battle, hero: hero, ability: AbilityId.Entangled);
            ClearEnemyAbility(battle, hero: hero, ability: AbilityId.Flying);
        }

        if (spell is AnimateDead or RecallSpirit)
        {
            return;
        }

        if (spell.SpellId == SpellId.DispelMagic)
        {
            Player? caster = map.Players.GetPlayers(hero.Player);
            if (caster is not null)
            {
                MarkBattle(map, battle: battle, hero: hero, caster: caster);
            }

            return;
        }

        if (spell.SpellId == SpellId.Remedy || spell.SpellId == SpellId.HealingWater)
        {
            WoundAlly(battle, hero: hero);
        }

        if (spell.SpellId == SpellId.StoneSkin)
        {
            ClearFriendAbility(battle, hero: hero, ability: AbilityId.StoneSkin);
        }

        if (spell.SpellId == SpellId.Bless)
        {
            ClearFriendAbility(battle, hero: hero, ability: AbilityId.Blessed);
        }

        if (spell.SpellId == SpellId.TurnUndead)
        {
            MarkAnimatedEnemy(battle, hero: hero);
        }
    }

    // ExpandAbility is the animated mark. Troop.Animate also sets the player to independent and the hit points to 1.
    private static void MarkAnimatedEnemy(Battle battle, Hero hero)
    {
        if (EnemyTroop(battle, hero: hero) is Troop troop)
        {
            _ = troop.ExpandAbility(AbilityId.Animated);
        }
    }

    private static void ClearEnemyAbility(Battle battle, Hero hero, AbilityId ability)
    {
        if (EnemyTroop(battle, hero: hero) is Troop troop && troop.GetAbilityEnabled(ability))
        {
            _ = troop.RemoveAbility(ability);
        }
    }

    private static Troop? EnemyTroop(Battle battle, Hero hero)
    {
        CombatUnit? source = FindCasterUnit(battle, hero: hero);
        if (source is null)
        {
            return null;
        }

        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit
                || ReferenceEquals(unit, source)
                || unit.Side == source.Side
                || unit.Side == CombatSideIndex.Neutral
                || unit.Status.Contains(CombatObjectStatuses.Destroyed)
                || unit.Troop is not Troop troop)
            {
                continue;
            }

            return troop;
        }

        return null;
    }

    private static void MarkBattle(StrategicMap map, Battle battle, Hero hero, Player caster)
    {
        CombatUnit? source = FindCasterUnit(battle, hero: hero);
        if (source is null)
        {
            return;
        }

        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit unit && unit.Troop is Troop troop && unit.Side != source.Side && unit.Side != CombatSideIndex.Neutral)
            {
                MarkTroop(map, troop: troop, caster: caster);
            }
        }
    }

    private static void MarkArmy(StrategicMap map, Army army, Player caster)
    {
        for (int i = 0; i < army.Units.Count; i++)
        {
            if (army.Units.GetUnit(i) is Troop troop)
            {
                MarkTroop(map, troop: troop, caster: caster);
            }
        }
    }

    private static void MarkTroop(StrategicMap map, Troop troop, Player caster)
    {
        if (troop.CanDispelEnchantment(caster.PlayerIndex))
        {
            return;
        }

        Player? foreign = ForeignPlayer(map, player: caster);
        if (foreign is not null && troop.ExpandAbility(AbilityId.StoneSkin)
            && troop.GetAbilityData(AbilityId.StoneSkin) is UnitEnchantmentAbilityData data
            && data.Enchantment is { } enchantment)
        {
            // Stone Skin is already on the unit. SetSource retargets it to a foreign player. No foreign unit casts it.
            enchantment.SetSource(foreign.PlayerIndex);
        }
    }

    private static string? EnsureCorpse(StrategicMap map, Battle battle, Hero hero)
    {
        if (FindCasterUnit(battle, hero: hero) is not CombatUnit source)
        {
            return "the caster has no combat unit";
        }

        TacticalBattleUnit? spare = null;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not TacticalBattleUnit unit || ReferenceEquals(unit, source))
            {
                continue;
            }

            if (unit.Status.Contains(CombatObjectStatuses.Destroyed)
                || unit.Side == source.Side
                || unit.Side == CombatSideIndex.Neutral
                || unit.UnitHexSprite is null
                || unit.Troop is not Troop troop
                || troop.GetUnitType() == UnitType.Machine
                || unit.GetAbilityEnabled(AbilityId.Decay))
            {
                continue;
            }

            spare = unit;
            break;
        }

        if (spare is null)
        {
            return "no living enemy to fell";
        }

        // ExecuteDamage rejects a value of 50 or more. Repeat a legal blow until the unit dies.
        // The killing blow places the corpse sprite. DestroyObject leaves the unit sprite and no corpse.
        int guard = 0;
        while (spare.GetEnabled() && spare.HitPoints > 0 && guard < 40)
        {
            int blow = spare.HitPoints;
            if (blow > 49)
            {
                blow = 49;
            }

            _ = spare.ExecuteDamage(blow);
            guard++;
        }

        return spare.GetEnabled() && spare.HitPoints > 0
            ? "the blow left the unit alive"
            : CorpseHexState(map, unit: spare);
    }

    // A clear corpse hex has the corpse sprite and no unit sprite. The raise refuses a hex that still holds a unit.
    private static string? CorpseHexState(StrategicMap map, TacticalBattleUnit unit)
    {
        if (map.CombatMap is not CombatMap combatMap || combatMap.MapContainer is not MapContainer container || container.LevelCount == 0)
        {
            return "the killing blow left no corpse";
        }

        MapLevel level = container.GetMapLevel(0);
        for (int y = 0; y < level.Height; y++)
        {
            for (int x = 0; x < level.Width; x++)
            {
                MapField field = level.GetField(x, y: y);
                if (field.FindOwnedChild(TacticalBattleCorpseHexSprite.ClassId) is not TacticalBattleCorpseHexSprite corpse || !ReferenceEquals(corpse.Unit, unit))
                {
                    continue;
                }

                return field.FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null
                    ? null
                    : "the corpse hex still holds a unit";
            }
        }

        return "the killing blow left no corpse";
    }

    private static void WoundAlly(Battle battle, Hero hero)
    {
        CombatUnit? source = FindCasterUnit(battle, hero: hero);
        if (source is null)
        {
            return;
        }

        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit || ReferenceEquals(unit, source) || unit.Side != source.Side || unit.Troop is not Troop troop)
            {
                continue;
            }

            if (troop.GetHits() > 1 && troop.GetHitPoints() == troop.GetHits())
            {
                troop.SetHitPoints(1);
            }

            return;
        }
    }

    // Summons and enchantments from earlier casts enter the battle with the hero.
    // Parking keeps the unit registered under a new army, away from the battle hex.
    private static void NormalizeCasterForBattle(StrategicMap map, Hero hero)
    {
        if (hero.ArmyOwner is not Army army)
        {
            return;
        }

        List<Troop> extras = [];
        for (int i = 0; i < army.Units.Count; i++)
        {
            if (army.Units.GetUnit(i) is Troop troop && !ReferenceEquals(troop, hero))
            {
                extras.Add(troop);
            }
        }

        for (int i = 0; i < extras.Count; i++)
        {
            if (TryParkHex(map, hero: hero, hexX: out int hexX, hexY: out int hexY, level: out int level))
            {
                InSynchronizedPlay(map, () => _ = extras[i].Place(hexX, Y: hexY, L: level, player: hero.Player, mode: UnitPlaceModes.NeglectEmptyPlayerLocation));
            }
        }

        ClearEnchantments(hero);
        // The bit follows the type-4 abilities that remain after the enchantments come off.
        // Health stays at the value SustainCaster stored. One point dies to the first area hit, and a dead leader ends the scenario.
        hero.UpdateEnchanted();
    }

    private static bool TryParkHex(StrategicMap map, Hero hero, out int hexX, out int hexY, out int level)
    {
        MapCoordinate origin = hero.GetLocation();
        level = origin.MapLevel;
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        for (int y = 0; y < mapLevel.Height; y++)
        {
            for (int x = 0; x < mapLevel.Width; x++)
            {
                if (HexGeometry.DeltaHexToRadius(origin.X, origin.Y, x, y) <= 4)
                {
                    continue;
                }

                MapField field = mapLevel.GetField(x, y: y);
                if (field.GetArmyHexSprite() is not null || field.FindNoneTransparentHexSprite(typeof(Structure)) is not null)
                {
                    continue;
                }

                if (field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Dirt)
                {
                    hexX = x;
                    hexY = y;
                    return true;
                }
            }
        }

        hexX = 0;
        hexY = 0;
        return false;
    }

    private static void ClearEnchantments(Troop troop)
    {
        EnchantmentList enchantments = new(null) { Holder = troop };
        try
        {
            troop.ListEnchantments(enchantments);
            for (int i = enchantments.Count - 1; i >= 0; i--)
            {
                _ = enchantments[i].Dispel();
            }
        }
        finally
        {
            enchantments.Dispose();
        }
    }

    // Holy Champion accepts a pure, good or unaligned living friend. The sweep's wounded ally is none of those.
    private static bool StackGoodFriend(StrategicMap map, Army army)
    {
        UnitResourceList resources = Engine(map).GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            UnitResource? resource = resources[i];
            if (resource is null
                || resource.Champion
                || resource.Level > 1
                || resource.Moves < 8
                || resource.Hits < 2
                || resource.Alignment is not (Alignment.PureGood or Alignment.Good or Alignment.Unaligned))
            {
                continue;
            }

            return StackResource(map, army: army, resource: resource, wound: false);
        }

        return false;
    }

    // A second walking unit joins the caster's army so a friend-target spell has someone other than the caster.
    private static bool StackAlly(StrategicMap map, Army army, bool wound)
    {
        UnitResource? resource = Engine(map).GamePack.UnitResources.GetUnitResource(222);
        return resource is not null && StackResource(map, army: army, resource: resource, wound: wound);
    }

    private static bool StackResource(StrategicMap map, Army army, UnitResource resource, bool wound)
    {
        Unit unit = new(null) { Holder = Engine(map) };
        unit.SetUnitResource(resource);
        bool added;
        using (unit.PinOperation())
        {
            added = army.AddUnit(unit);
            if (!added)
            {
                unit.RetireForLeavePlay();
            }

            unit.EndCreationHold();
        }

        if (added && wound && unit.GetHits() > 1)
        {
            unit.SetHitPoints(1);
        }

        return added;
    }

    // Recall Spirits and Animate Dead need one corpse and one living enemy. One defender leaves neither.
    private static void EnsureSecondEnemy(StrategicMap map, Army enemy)
    {
        if (enemy.Units.Count >= 2)
        {
            return;
        }

        _ = StackAlly(map, army: enemy, wound: false);
    }

    // The masteries double the opposed sphere for the rest of the game. Combat casts cannot channel, and Spell Casting V stops at 50 points.
    private static void ReleaseSphereDoubling(StrategicMap map)
    {
        int[] counts = Globals(map).DoubleSphereManaCount;
        for (int i = 0; i < counts.Length; i++)
        {
            counts[i] = 0;
        }
    }

    private static void ClearFriendHaste(Battle battle, Hero hero)
    {
        CombatUnit? source = FindCasterUnit(battle, hero: hero);
        if (source is null)
        {
            return;
        }

        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit
                || ReferenceEquals(unit, source)
                || unit.Side != source.Side
                || unit.Troop is not Troop troop)
            {
                continue;
            }

            if (troop.GetAbilityEnabled(AbilityId.Haste))
            {
                _ = troop.RemoveAbility(AbilityId.Haste);
            }

            // The bit follows the type-4 abilities that remain. A later Changed call writes the same bit.
            troop.UpdateEnchanted();
        }
    }

    private static void ClearCombatEnchantedBit(Battle battle)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit unit && unit.Troop is Troop troop)
            {
                troop.UpdateEnchanted();
            }
        }
    }

    private static void ClearFriendAbility(Battle battle, Hero hero, AbilityId ability)
    {
        CombatUnit? source = FindCasterUnit(battle, hero: hero);
        if (source is null)
        {
            return;
        }

        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit
                || ReferenceEquals(unit, source)
                || unit.Side != source.Side
                || unit.Troop is not Troop troop)
            {
                continue;
            }

            if (troop.GetAbilityEnabled(ability))
            {
                _ = troop.RemoveAbility(ability);
            }

            return;
        }
    }

    // A new army makes a second party at the defender's position, and that create throws.
    // The replacement joins the defender party that is already in the battle and takes a hex beside the caster.
    private static void EnsureLivingStrikeTarget(StrategicMap map, Battle battle, Hero hero)
    {
        if (FindCasterUnit(battle, hero: hero) is not TacticalBattleUnit caster || caster.UnitHexSprite is not { } casterSprite)
        {
            return;
        }

        if (HasLivingEnemySprite(battle, caster: caster) || map.CombatMap is not CombatMap combatMap)
        {
            return;
        }

        CombatParty? party = DefenderParty(battle, caster: caster);
        UnitResource? resource = Engine(map).GamePack.UnitResources.GetUnitResource(222);
        int slot = party is null ? 16 : NextPartySlot(battle, partyPosition: party.Position);
        if (party is null || resource is null || slot > 15 || battle.CreateCombatUnit() is not TacticalBattleUnit unit)
        {
            return;
        }

        Unit recruit = new(null) { Holder = Engine(map) };
        recruit.SetUnitResource(resource);
        using (recruit.PinOperation())
        {
            recruit.EndCreationHold();
            unit.Setup(
                id: battle.CreateUniqueCombatObjectId(),
                side: (int)CombatSideIndex.Defender,
                troop: recruit,
                position: (byte)((party.Position << 4) + slot),
                combatPlayerIndex: party.PlayerIndex);
            battle.CombatData.AddObject(unit);
            if (!unit.Status.Contains(CombatObjectStatuses.Activated))
            {
                unit.Activate(battle);
            }
        }

        if (!TryCombatNeighbor(combatMap, originX: casterSprite.HexX, originY: casterSprite.HexY, neighborIndex: 0, hexX: out int hexX, hexY: out int hexY))
        {
            return;
        }

        TacticalBattleUnitHexSprite sprite = new(null) { Holder = Engine(map) };
        sprite.Initialize(unit);
        if (!combatMap.PlaceHex(sprite, hexX: hexX, hexY: hexY, L: 0))
        {
            unit.UnitHexSprite = null;
        }
    }

    private static CombatParty? DefenderParty(Battle battle, TacticalBattleUnit caster)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not TacticalBattleUnit unit
                || unit.Side == caster.Side
                || unit.Side == CombatSideIndex.Neutral)
            {
                continue;
            }

            return battle.CombatData.Parties.GetParty((byte)(unit.Position >>> 4));
        }

        return null;
    }

    private static int NextPartySlot(Battle battle, byte partyPosition)
    {
        int slot = 0;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit || unit.Position >>> 4 != partyPosition)
            {
                continue;
            }

            int next = (unit.Position & 0x0F) + 1;
            if (next > slot)
            {
                slot = next;
            }
        }

        return slot;
    }

    private static bool HasLivingEnemySprite(Battle battle, TacticalBattleUnit caster)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is TacticalBattleUnit unit
                && !ReferenceEquals(unit, caster)
                && unit.Side != caster.Side
                && unit.Side != CombatSideIndex.Neutral
                && unit.GetEnabled()
                && unit.UnitHexSprite is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Positive combat ranges fail when the defender is still on the far deployment hex. A corpse spell keeps the bodies where they fell.
    private static void DrawEnemiesClose(StrategicMap map, Battle battle, Hero hero, bool heal)
    {
        if (FindCasterUnit(battle, hero: hero) is not TacticalBattleUnit source || source.UnitHexSprite is not { } sourceSprite)
        {
            return;
        }

        CombatMap? combatMap = Engine(map).CombatMap;
        if (combatMap is null)
        {
            return;
        }

        int originX = sourceSprite.HexX;
        int originY = sourceSprite.HexY;
        int neighborIndex = 0;
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not TacticalBattleUnit unit || ReferenceEquals(unit, source))
            {
                continue;
            }

            if (unit.Side == source.Side || unit.Side == CombatSideIndex.Neutral)
            {
                continue;
            }

            if (unit.Status.Contains(CombatObjectStatuses.Destroyed))
            {
                continue;
            }

            if (heal && unit.Troop is Troop troop && troop.GetHits() > 0 && troop.GetHitPoints() < troop.GetHits())
            {
                troop.SetHitPoints((sbyte)troop.GetHits());
            }

            if (unit.UnitHexSprite is not { } sprite)
            {
                continue;
            }

            if (HexGeometry.DeltaHexToRadius(originX, originY, sprite.HexX, sprite.HexY) <= 1)
            {
                continue;
            }

            if (!TryCombatNeighbor(combatMap, originX: originX, originY: originY, neighborIndex: neighborIndex, hexX: out int hexX, hexY: out int hexY))
            {
                continue;
            }

            int oldX = sprite.HexX;
            int oldY = sprite.HexY;
            combatMap.Remove(sprite);
            if (!combatMap.PlaceHex(sprite, hexX: hexX, hexY: hexY, L: 0))
            {
                _ = combatMap.PlaceHex(sprite, oldX, oldY, L: 0);
            }

            neighborIndex++;
        }
    }

    private static bool TryCombatNeighbor(CombatMap combatMap, int originX, int originY, int neighborIndex, out int hexX, out int hexY)
    {
        hexX = originX;
        hexY = originY;
        if (combatMap.MapContainer is not MapContainer container || container.LevelCount == 0)
        {
            return false;
        }

        MapLevel level = container.GetMapLevel(0);
        int seenCount = 0;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, originX, originY, radius: 0);
        while (walk.Radius <= 2)
        {
            if (walk.HexNumber != 0
                && walk.X >= 0 && walk.Y >= 0
                && walk.X < level.Width && walk.Y < level.Height
                && level.GetField(walk.X, y: walk.Y).FindOwnedChild(TacticalBattleUnitHexSprite.ClassId) is null
                && level.GetField(walk.X, y: walk.Y).FindOwnedChild(TacticalBattleCorpseHexSprite.ClassId) is null)
            {
                if (seenCount == neighborIndex)
                {
                    hexX = walk.X;
                    hexY = walk.Y;
                    return true;
                }

                seenCount++;
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return false;
    }

    private static CombatUnit? FindCasterUnit(Battle battle, Hero hero)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is CombatUnit unit && ReferenceEquals(unit.Troop, hero))
            {
                return unit;
            }
        }

        return null;
    }

    private static void EnsureForeignEnchantment(StrategicMap map, Hero hero)
    {
        string reason = "";
        Spell? spell = Engine(map).GamePack.SpellControl[SpellId.Disjunction];
        if (spell is not null && spell.CanActivate(hero, messageText: ref reason))
        {
            return;
        }

        Player? other = null;
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? candidate = map.Players.GetPlayers(i);
            if (candidate is not null && candidate.PlayerIndex != hero.Player && candidate.Status == PlayerStatus.Playing)
            {
                other = candidate;
                break;
            }
        }

        if (other is null)
        {
            return;
        }

        // Fire Mastery's activation ignites hexes across the map. Earth Mastery's own CreateEnchantment
        // builds the enchantment, and Activate is the path a cast uses.
        Spell? earthSpell = Engine(map).GamePack.SpellControl[SpellId.EarthMastery];
        GlobalEnchantment? enchantment = earthSpell is GlobalEnchantmentSpell mastery ? mastery.CreateEnchantment() : null;
        if (enchantment is null)
        {
            return;
        }

        bool handedOff = false;
        try
        {
            if (!enchantment.CanActivate(other.PlayerIndex, reason: ref reason))
            {
                return;
            }

            // Activate registers the enchantment before it returns. A throw after that registration
            // must not dispose the registered object. A throw before registration leaves it
            // unregistered, and that throw ends this child.
            handedOff = true;
            _ = enchantment.Activate(other.PlayerIndex);
        }
        finally
        {
            if (!handedOff)
            {
                enchantment.Dispose();
            }
        }
    }

    private static bool TryPrepare(StrategicMap map, [NotNullWhen(true)] out Player? player, [NotNullWhen(true)] out Hero? hero, out string? reason)
    {
        if (!TryChooseCaster(map, player: out player, hero: out hero, reason: out reason))
        {
            return false;
        }

        Seat(map, player: player);
        Reveal(map, player: player);
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? other = map.Players.GetPlayers(i);
            if (other is null || other.PlayerIndex == player.PlayerIndex || other.Status != PlayerStatus.Playing)
            {
                continue;
            }

            // History is stored for players 1 and up. A relation aimed at player 0 has no slot.
            if (PlayerIdExtensions.ToOriginal(other.PlayerIndex) <= 0)
            {
                continue;
            }

            player.DiplomaticRelations.ValidateHistory();
            if (PlayerIdExtensions.ToOriginal(player.PlayerIndex) > 0)
            {
                other.DiplomaticRelations.ValidateHistory();
                map.Players.SetDiplomaticRelation(player.PlayerIndex, otherPlayer: other.PlayerIndex, relation: DiplomaticRelation.War);
            }
            else
            {
                player.DiplomaticRelations.SetDiplomaticRelation(other.PlayerIndex, value: DiplomaticRelation.War);
            }
        }

        foreach (Spell? spell in Engine(map).GamePack.SpellControl.RegisteredSpells)
        {
            if (spell is not null)
            {
                _ = player.MagicControl.ExecuteSpellResearched(spell.SpellId);
            }
        }

        CoverCost(hero);
        Refill(player, hero: hero, mana: ManaBudget(map));
        PrepareArena(map, player: player, hero: hero);
        return true;
    }

    // The sweep asks every spell through its own target check. The arena gives that check
    // one valid subject where the loaded map has none: a war, a wound, a foreign enchantment,
    // a water hex, a neighboring enemy and a razed city beside a standing enemy city.
    private static void PrepareArena(StrategicMap map, Player player, Hero hero)
    {
        if (hero.GetHits() > 1)
        {
            hero.SetHitPoints(1);
        }

        Player? foreign = ForeignPlayer(map, player: player);
        if (foreign is not null && hero.ExpandAbility(AbilityId.StoneSkin)
            && hero.GetAbilityData(AbilityId.StoneSkin) is UnitEnchantmentAbilityData data
            && data.Enchantment is { } enchantment)
        {
            // Stone Skin is already on the hero. SetSource retargets it to a foreign player. No foreign unit casts it.
            enchantment.SetSource(foreign.PlayerIndex);
        }

        MapCoordinate location = hero.GetLocation();
        List<MapCoordinate> neighbors = EmptyNeighbors(map, origin: location);
        bool placed = false;
        if (neighbors.Count > 0 && foreign is not null)
        {
            SetTerrain(map, hexX: neighbors[0].X, hexY: neighbors[0].Y, level: neighbors[0].MapLevel, terrain: TerrainType.Dirt);
            placed = PlaceNeighbor(map, at: neighbors[0], owner: foreign.PlayerIndex);
        }

        bool water = false;
        if (neighbors.Count > 1)
        {
            SetTerrain(map, hexX: neighbors[1].X, hexY: neighbors[1].Y, level: neighbors[1].MapLevel, terrain: TerrainType.Water);
            MapField watered = Container(map).GetField(neighbors[1].X, y: neighbors[1].Y, level: neighbors[1].MapLevel);
            water = watered.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Water;
        }

        int nearestDistance = NearestEnemyCity(map, hero: hero, standingCount: out int standingCount, razedCount: out int razedCount);
        if (razedCount == 0 && standingCount >= 2)
        {
            RazeSpareCity(map, hero: hero);
            nearestDistance = NearestEnemyCity(map, hero: hero, standingCount: out standingCount, razedCount: out razedCount);
        }

        Line($"arena neighbors={neighbors.Count.ToString(CultureInfo.InvariantCulture)} placed={(placed ? "yes" : "no")} water={(water ? "yes" : "no")} standing={standingCount.ToString(CultureInfo.InvariantCulture)} razed={razedCount.ToString(CultureInfo.InvariantCulture)} nearest={nearestDistance.ToString(CultureInfo.InvariantCulture)}");
    }

    // Earlier casts move the caster and turn cities independent. Each spell below asks again for the subject its own check accepts.
    private static void PrepareSubject(StrategicMap map, Player player, Hero hero, CastEntry entry)
    {
        SustainCaster(hero, spell: entry.Spell);
        if (entry.Spell.SpellId == SpellId.SummonMermaid)
        {
            EnsureWater(map, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.BirdsView)
        {
            ClearCasterExplored(map, player: player, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.ConcealArea)
        {
            PrepareConceal(map, player: player, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.Anarchy)
        {
            EnsureAnarchyCity(map, player: player, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.AnimateRuins)
        {
            EnsureRazedCity(map, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.DispelMagic)
        {
            EnsureDispellableFriend(map, hero: hero);
        }
        else if (entry.Spell.SpellId == SpellId.TownQuake)
        {
            EnsureQuakeTarget(map, player: player, hero: hero);
        }
        else
        {
            PrepareCastHex(map, player: player, hero: hero, spell: entry.Spell);
        }
    }

    // The sweep clicks the first hex inside the spell range. These spells write on that hex, so the hex has to hold the subject they read.
    private static void PrepareCastHex(StrategicMap map, Player player, Hero hero, Spell spell)
    {
        if (spell.SpellId == SpellId.ResurrectHero || spell.SpellId == SpellId.AnimateHero)
        {
            // Both spells list dead heroes and finish with no change when that list is empty.
            // One hero who is not a leader and not above the join cap dies here.
            EnsureDeadHero(map, caster: hero);
            return;
        }

        int range = spell.SpellId == SpellId.DispelMagic ? 4 : 12;
        if (!TryFirstRangeHex(map, hero: hero, range: range, hexX: out int hexX, hexY: out int hexY, level: out int level))
        {
            return;
        }

        if (spell.SpellId == SpellId.Tornado)
        {
            // An earlier cast can leave a stack that the warp roll drops or that cannot move. This cast puts its own subject down.
            EnsureWarpSubject(map, player: player, hero: hero, hexX: hexX, hexY: hexY, level: level);
            return;
        }

        if (spell.SpellId == SpellId.FireStorm || spell.SpellId == SpellId.LightningStorm)
        {
            // EnsureArmy sets dirt only while the hex is empty. Changing terrain under an army asserts in the event log.
            EnsureArmy(map, player: player, hexX: hexX, hexY: hexY, level: level);
            return;
        }

        if (spell.SpellId == SpellId.Vortex)
        {
            // The click requires water, and the token damages only a swimmer or a sailing unit who is not flying.
            // The unit placed here is a ground unit with swimming, standing on this hex.
            EnsureSwimmer(map, player: player, hero: hero, hexX: hexX, hexY: hexY, level: level);
            return;
        }

        if (spell.SpellId == SpellId.DivineStorm)
        {
            // Divine Storm rewrites terrain other than water and ice into grass. A fresh disk is water or ice, so that rewrite changes nothing.
            // Dirt is neither, and the storm turns it into grass.
            PrepareOpenDisk(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: 1, terrain: TerrainType.Dirt);
            return;
        }

        if (spell.SpellId == SpellId.FreezeWater)
        {
            // Freeze Water turns army-free water into ice. The click lands on this hex, and a fresh disk has no water there.
            PrepareOpenDisk(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: 1, terrain: TerrainType.Water);
            return;
        }

        if (spell.SpellId == SpellId.FireBarrier)
        {
            // Fire Barrier places fire on dry ground with no army and no structure.
            // Freeze Water leaves this disk as ice. Removing a terrain-giving map object from a frozen field re-reads the field terrain.
            // The notice carries no terrain, and the frozen-water sprite's handler throws on that read (issue #501). A terrain change to dirt drops the ice through its own terrain notice.
            PrepareDryDisk(map, hero: hero, hexX: hexX, hexY: hexY, level: level);
            return;
        }

        if (spell.SpellId == SpellId.PoisonPlants || spell.SpellId == SpellId.HolyWoods || spell.SpellId == SpellId.EvilWoods || spell.SpellId == SpellId.RaiseTerrain)
        {
            if (spell.SpellId == SpellId.RaiseTerrain)
            {
                // Raise Terrain rejects a hex that holds an army. The army moves off before the ground change, which asserts under an army.
                ClearDiskArmies(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: 1);
            }

            PrepareGroundHexes(map, hexX: hexX, hexY: hexY, level: level);
            if (spell.SpellId == SpellId.RaiseTerrain)
            {
                // Earlier spells leave fire, clouds and animations on this hex. A sprite at level 10 or above blocks the mountain.
                ClearDiskSprites(map, hexX: hexX, hexY: hexY, level: level, radius: 1);
                // The raised mountain draws only terrain types its image library holds. Dirt has no image, and the place then returns no sprite.
                if (FirstRaisedTerrain(map) is TerrainType raised)
                {
                    SetDiskTerrain(map, hexX: hexX, hexY: hexY, level: level, terrain: raised);
                }
            }

            return;
        }

        if (spell.SpellId == SpellId.HealingShowers)
        {
            PrepareShowers(map, hero: hero, hexX: hexX, hexY: hexY, level: level);
            return;
        }

        if (spell.SpellId == SpellId.Rejuvenate)
        {
            PrepareRejuvenate(map, hero: hero, hexX: hexX, hexY: hexY, level: level);
        }
    }

    private static void PrepareGroundHexes(StrategicMap map, int hexX, int hexY, int level)
    {
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                if (field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    field.RestoreTerrain();
                    SetTerrain(map, walk.X, walk.Y, level: level, terrain: TerrainType.Dirt);
                    field.OverlayType = null;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    private static void PrepareShowers(StrategicMap map, Hero hero, int hexX, int hexY, int level)
    {
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        bool opened = false;
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                if (field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, walk.X, walk.Y, level: level, terrain: TerrainType.Wasteland);
                    field.OverlayType = null;
                    opened = true;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        if (!opened && hero.GetHits() > 1)
        {
            hero.SetHitPoints(1);
        }
    }

    // Bird's View explores a radius 14 disk. Reveal already set those bits, so the disk is cleared before the before digest.
    private static void ClearCasterExplored(StrategicMap map, Player player, Hero hero)
    {
        MapCoordinate location = hero.GetLocation();
        if (location.MapLevel < 0)
        {
            return;
        }

        MapLevel mapLevel = Container(map).GetMapLevel(location.MapLevel);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, location.X, location.Y, radius: 0);
        while (walk.Radius <= ViewDiskRadius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                mapLevel.GetField(walk.X, y: walk.Y).SetExplored(player.PlayerIndex, value: false);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // Conceal Area clears an explored bit of a war player on a hex that player cannot see.
    private static void PrepareConceal(StrategicMap map, Player player, Hero hero)
    {
        Player? warPlayer = null;
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? other = map.Players.GetPlayers(i);
            if (other is null || other.PlayerIndex == player.PlayerIndex || PlayerIdExtensions.ToOriginal(other.PlayerIndex) <= 0)
            {
                continue;
            }

            if (map.Players.GetDiplomaticRelation(player.PlayerIndex, otherPlayer: other.PlayerIndex) == DiplomaticRelation.War)
            {
                warPlayer = other;
                break;
            }
        }

        if (warPlayer is null)
        {
            return;
        }

        MapCoordinate location = hero.GetLocation();
        if (location.MapLevel < 0)
        {
            return;
        }

        MapLevel mapLevel = Container(map).GetMapLevel(location.MapLevel);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, location.X, location.Y, radius: 0);
        while (walk.Radius <= ViewDiskRadius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height
                && !map.VisibleForPlayer(walk.X, Y: walk.Y, level: location.MapLevel, player: warPlayer.PlayerIndex))
            {
                mapLevel.GetField(walk.X, y: walk.Y).SetExplored(warPlayer.PlayerIndex, value: true);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // Rejuvenate turns desert through wasteland into grass inside radius 2. The disk starts as wasteland with no army and no sprite.
    private static void PrepareRejuvenate(StrategicMap map, Hero hero, int hexX, int hexY, int level)
    {
        ClearDiskArmies(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: RejuvenateRadius);
        ClearDiskSprites(map, hexX: hexX, hexY: hexY, level: level, radius: RejuvenateRadius);
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= RejuvenateRadius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                if (field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, walk.X, walk.Y, level: level, terrain: TerrainType.Wasteland);
                    field.OverlayType = null;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // The click lands on the first hex in range. Move any other army off it, then stand a foreign unit there for the warp.
    private static void EnsureWarpSubject(StrategicMap map, Player player, Hero hero, int hexX, int hexY, int level)
    {
        MapField field = Container(map).GetField(hexX, hexY, level: level);
        if (field.GetArmyHexSprite() is ArmyHexSprite army && hero.ArmyOwner?.GetArmyHexSprite() != army)
        {
            MoveOutsideDisk(map, army: army, hexX: hexX, hexY: hexY, level: level, hero: hero, diskRadius: 0);
        }

        EnsureArmy(map, player: player, hexX: hexX, hexY: hexY, level: level);
    }

    private static void EnsureArmy(StrategicMap map, Player player, int hexX, int hexY, int level)
    {
        MapField field = Container(map).GetField(hexX, hexY, level: level);
        if (field.GetArmyHexSprite() is not null)
        {
            return;
        }

        Player? foreign = ForeignPlayer(map, player: player);
        if (foreign is null)
        {
            return;
        }

        SetTerrain(map, hexX: hexX, hexY: hexY, level: level, terrain: TerrainType.Dirt);
        field.OverlayType = null;
        _ = PlaceNeighbor(map, at: new MapCoordinate((sbyte)hexX, (sbyte)hexY, (sbyte)level), owner: foreign.PlayerIndex);
    }

    private static void EnsureSwimmer(StrategicMap map, Player player, Hero hero, int hexX, int hexY, int level)
    {
        MapField field = Container(map).GetField(hexX, hexY, level: level);
        if (field.GetArmyHexSprite() is ArmyHexSprite army)
        {
            if (WaterTerrain(field) && NonFlyingSwimmer(army))
            {
                return;
            }

            MoveOutsideDisk(map, army: army, hexX: hexX, hexY: hexY, level: level, hero: hero, diskRadius: 1);
        }

        // A sprite on the hex refuses the change to water. The click then lands on a later water hex, and this army is missed.
        ClearDiskSprites(map, hexX: hexX, hexY: hexY, level: level, radius: 0);
        field = Container(map).GetField(hexX, hexY, level: level);
        if (field.GetArmyHexSprite() is not null || field.FindNoneTransparentHexSprite(typeof(Structure)) is not null)
        {
            return;
        }

        SetTerrain(map, hexX: hexX, hexY: hexY, level: level, terrain: TerrainType.Water);
        field.OverlayType = null;
        if (!WaterTerrain(field))
        {
            return;
        }

        Player? foreign = ForeignPlayer(map, player: player);
        if (foreign is null)
        {
            return;
        }

        _ = PlaceSwimmer(map, at: new MapCoordinate((sbyte)hexX, (sbyte)hexY, (sbyte)level), owner: foreign.PlayerIndex);
    }

    // Resurrect Hero and Animate Hero ignore a leader and a hero above the caster's join cap.
    // An unplaced hero is the subject. A placed hero is the fallback, and the caster's own army stays out of that fallback.
    private static void EnsureDeadHero(StrategicMap map, Hero caster)
    {
        HeroControl? control = map.HeroControl;
        if (control is null)
        {
            return;
        }

        Player? player = map.Players.GetPlayers(caster.Player);
        if (player is null)
        {
            return;
        }

        int levelCap = player.BaseHeroJoinLevel + 2;
        Hero? unplaced = null;
        Hero? placed = null;
        for (int i = 0; i < control.GetCount(); i++)
        {
            Hero candidate = control[i];
            if (ReferenceEquals(candidate, caster) || candidate is Leader || candidate.GetLevel() > levelCap)
            {
                continue;
            }

            if (candidate.HeroStatus.Contains(HeroStatuses.Died))
            {
                return;
            }

            if (candidate.ArmyOwner is null)
            {
                unplaced ??= candidate;
            }
            else if (!ReferenceEquals(candidate.ArmyOwner, caster.ArmyOwner))
            {
                placed ??= candidate;
            }
        }

        (unplaced ?? placed)?.Killed();
    }

    // Fire Barrier needs dry ground. The ice sprite stays until the terrain change drops it.
    private static void PrepareDryDisk(StrategicMap map, Hero hero, int hexX, int hexY, int level)
    {
        ClearDiskArmies(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: 1);
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                bool border = field.TryGetTerrain(out TerrainType current) && current == TerrainType.Border;
                if (!border && field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, hexX: walk.X, hexY: walk.Y, level: level, terrain: TerrainType.Dirt);
                    field.OverlayType = null;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // The storm and the freeze both rewrite a radius 1 disk. Armies and sprites move off first, because a terrain change under an army asserts.
    private static void PrepareOpenDisk(StrategicMap map, Hero hero, int hexX, int hexY, int level, int radius, TerrainType terrain)
    {
        ClearDiskArmies(map, hero: hero, hexX: hexX, hexY: hexY, level: level, radius: radius);
        ClearDiskSprites(map, hexX: hexX, hexY: hexY, level: level, radius: radius);
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                bool border = field.TryGetTerrain(out TerrainType current) && current == TerrainType.Border;
                if (!border && field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, hexX: walk.X, hexY: walk.Y, level: level, terrain: terrain);
                    field.OverlayType = null;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    private static bool PlaceSwimmer(StrategicMap map, MapCoordinate at, PlayerId? owner)
    {
        UnitResourceList resources = Engine(map).GamePack.UnitResources;
        for (int i = 0; i < resources.Count; i++)
        {
            UnitResource? resource = resources[i];
            if (resource is null || resource.Champion || resource.Hits < 2 || resource.GetMoveTypes().Contains(MoveTypes.Flying))
            {
                continue;
            }

            if (PlaceNeighbor(map, at: at, owner: owner, ability: AbilityId.Swimming, resource: resource))
            {
                return true;
            }
        }

        return false;
    }

    private static bool WaterTerrain(MapField field)
        => field.TryGetTerrain(out TerrainType terrain) && terrain is TerrainType.Water or TerrainType.UndergroundWater;

    private static bool NonFlyingSwimmer(ArmyHexSprite army)
    {
        if (army.Army is not Army party)
        {
            return false;
        }

        for (int i = 0; i < party.Units.Count; i++)
        {
            if (party.Units.GetUnit(i) is not Troop troop || troop.GetMoveTypes().Contains(MoveTypes.Flying))
            {
                continue;
            }

            if (troop.GetAbilityEnabled(AbilityId.Swimming) || troop.GetAbilityEnabled(AbilityId.Sailing))
            {
                return true;
            }
        }

        return false;
    }

    private static TerrainType? FirstRaisedTerrain(StrategicMap map)
    {
        MapObjectResourceList resources = Engine(map).GamePack.MapObjectResourceList;
        for (int i = resources.Count - 1; i >= 0; i--)
        {
            MapObjectResource resource = resources[i];
            if (resource.EngineClass.ClassId != RaisedMountain.Resource.ClassId || resource.TerrainList.UsedTerrain() != 1)
            {
                continue;
            }

            int count = Engine(map).GamePack.TerrainTypes?.Count ?? 0;
            for (int terrain = 0; terrain < count && terrain <= 15; terrain++)
            {
                // Raise Terrain rejects water, ice and the map border. The image still has to exist.
                if (terrain is 0 or 6 or 10 or 13 or 15)
                {
                    continue;
                }

                ImageSequenceList? sequences = resource.ImageSequenceList;
                bool image = sequences is null ? resource.ImageLibrary.ImageExist(terrain) : sequences.GetImageSequence(terrain) is not null;
                if (image)
                {
                    return TerrainType.FromOriginal(terrain);
                }
            }

            return null;
        }

        return null;
    }

    private static void SetDiskTerrain(StrategicMap map, int hexX, int hexY, int level, TerrainType terrain)
    {
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                bool border = field.TryGetTerrain(out TerrainType current) && current == TerrainType.Border;
                if (!border && field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, walk.X, walk.Y, level: level, terrain: terrain);
                    field.OverlayType = null;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    private static void ClearDiskSprites(StrategicMap map, int hexX, int hexY, int level, int radius)
    {
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        List<HexSprite> sprites = [];
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height)
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                for (int childIndex = 0; childIndex < field.Count; childIndex++)
                {
                    if (field.GetChild(childIndex) is HexSprite sprite && sprite is not Hex && sprite is not BorderHex)
                    {
                        sprites.Add(sprite);
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        for (int i = 0; i < sprites.Count; i++)
        {
            map.Remove(sprites[i]);
        }
    }

    private static void ClearDiskArmies(StrategicMap map, Hero hero, int hexX, int hexY, int level, int radius)
    {
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        List<ArmyHexSprite> armies = [];
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= radius)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height
                && mapLevel.GetField(walk.X, y: walk.Y).GetArmyHexSprite() is ArmyHexSprite army
                && !armies.Contains(army))
            {
                armies.Add(army);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        for (int i = 0; i < armies.Count; i++)
        {
            MoveOutsideDisk(map, army: armies[i], hexX: hexX, hexY: hexY, level: level, hero: hero, diskRadius: radius);
        }
    }

    private static void MoveOutsideDisk(StrategicMap map, ArmyHexSprite army, int hexX, int hexY, int level, Hero hero, int diskRadius)
    {
        bool caster = hero.ArmyOwner?.GetArmyHexSprite() == army;
        MapLevel mapLevel = Container(map).GetMapLevel(level);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, hexX, hexY, radius: 0);
        while (walk.Radius <= 30)
        {
            if (walk.Radius > diskRadius
                && walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height
                && (!caster || HexGeometry.DeltaHexToRadius(walk.X, walk.Y, hexX, hexY) <= 12))
            {
                MapField field = mapLevel.GetField(walk.X, y: walk.Y);
                bool border = field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Border;
                if (border
                    || field.GetArmyHexSprite() is not null
                    || field.FindNoneTransparentHexSprite(typeof(Structure)) is not null)
                {
                    HexNumberWalkData.WalkToNextHexNumber(ref walk);
                    continue;
                }

                bool placed = false;
                InSynchronizedPlay(map, () => placed = army.Place(walk.X, y: walk.Y, mapLevel: level, mode: ArmyPlaceModes.None));
                if (placed)
                {
                    return;
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    // Dispel on the map accepts only a friendly party, and only a unit that still carries a foreign enchantment.
    private static void EnsureDispellableFriend(StrategicMap map, Hero hero)
    {
        MapCoordinate origin = hero.GetLocation();
        if (origin.MapLevel < 0)
        {
            return;
        }

        MapLevel mapLevel = Container(map).GetMapLevel(origin.MapLevel);
        for (int y = 0; y < mapLevel.Height; y++)
        {
            for (int x = 0; x < mapLevel.Width; x++)
            {
                if (HexGeometry.DeltaHexToRadius(origin.X, origin.Y, x, y) > 4)
                {
                    continue;
                }

                ArmyHexSprite? army = mapLevel.GetField(x, y: y).GetArmyHexSprite();
                if (army?.Army is not Army party || party.Player != hero.Player)
                {
                    continue;
                }

                Player? caster = map.Players.GetPlayers(hero.Player);
                if (caster is null)
                {
                    return;
                }

                for (int i = 0; i < party.Units.Count; i++)
                {
                    if (party.Units.GetUnit(i) is not Troop troop)
                    {
                        continue;
                    }

                    if (!troop.CanDispelEnchantment(hero.Player))
                    {
                        _ = troop.RemoveAbility(AbilityId.StoneSkin);
                        MarkTroop(map, troop: troop, caster: caster);
                    }

                    if (troop.CanDispelEnchantment(hero.Player))
                    {
                        return;
                    }
                }
            }
        }
    }

    private static void EnsureQuakeTarget(StrategicMap map, Player player, Hero hero)
    {
        List<City> cities = Cities(map);
        for (int i = 0; i < cities.Count; i++)
        {
            City city = cities[i];
            if (city.GetRazed() || city.Player is null || city.Player == hero.Player)
            {
                continue;
            }

            if (!InSpellRange(hero, city: city) && !MoveNear(map, hero: hero, city: city))
            {
                continue;
            }

            if (city.Enchantments.Contains(CityEnchantmentIds.AntiMagicShell))
            {
                city.ResetEnchantments();
            }

            if (city.WallType == 0)
            {
                city.WallType = 1;
            }

            EnsureArmy(map, player: player, hexX: city.HexX, hexY: city.HexY, level: city.HexLevel);
            return;
        }
    }

    // ChangeTerrain, a razed city's crop count and an army arrival draw StrategicMap.Random.
    // A player meets those draws inside a token. The same calls here run inside that window, so the draw uses DefendersSeed and logs no invalid use.
    private static void InSynchronizedPlay(StrategicMap map, Action body)
    {
        map.SynchronizeBegin();
        try
        {
            body();
        }
        finally
        {
            map.SynchronizeEnd();
        }
    }

    private static void SetTerrain(StrategicMap map, int hexX, int hexY, int level, TerrainType terrain)
        => InSynchronizedPlay(map, () => _ = map.ChangeTerrain(null, X: hexX, Y: hexY, L: level, radius: 0, terrainType: (int)terrain));

    private static void RazeCity(StrategicMap map, City city)
        => InSynchronizedPlay(map, () => city.SetRazed(value: true));

    private static bool TryFirstRangeHex(StrategicMap map, Hero hero, int range, out int hexX, out int hexY, out int level)
    {
        hexX = 0;
        hexY = 0;
        level = 0;
        MapCoordinate origin = hero.GetLocation();
        if (origin.MapLevel < 0)
        {
            return false;
        }

        for (int scanLevel = 0; scanLevel < Container(map).LevelCount; scanLevel++)
        {
            MapLevel mapLevel = Container(map).GetMapLevel(scanLevel);
            for (int y = 0; y < mapLevel.Height; y++)
            {
                for (int x = 0; x < mapLevel.Width; x++)
                {
                    if (HexGeometry.DeltaHexToRadius(origin.X, origin.Y, x, y) > range)
                    {
                        continue;
                    }

                    MapField field = mapLevel.GetField(x, y: y);
                    if (field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Border)
                    {
                        continue;
                    }

                    if (!MouseLands(map, x: x, y: y, level: scanLevel, mouseX: out _, mouseY: out _))
                    {
                        continue;
                    }

                    hexX = x;
                    hexY = y;
                    level = scanLevel;
                    return true;
                }
            }
        }

        return false;
    }

    // Remedy and Healing Water need a wound. Every other cast starts from full health so a five-point hit does not remove the caster.
    private static void SustainCaster(Hero hero, Spell spell)
    {
        if (hero.UnitStatus.Contains(UnitStatuses.Killed))
        {
            return;
        }

        bool wantsWound = spell.SpellId == SpellId.Remedy || spell.SpellId == SpellId.HealingWater;
        if (wantsWound)
        {
            if (hero.GetHits() > 1 && hero.GetHitPoints() == hero.GetHits())
            {
                hero.SetHitPoints(1);
            }
        }
        else if (hero.GetHitPoints() < hero.GetHits())
        {
            hero.SetHitPoints((sbyte)hero.GetHits());
        }
    }

    private static void EnsureWater(StrategicMap map, Hero hero)
    {
        MapCoordinate location = hero.GetLocation();
        if (location.MapLevel < 0)
        {
            return;
        }

        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, location.X, location.Y, radius: 0);
        while (walk.Radius <= 2)
        {
            if (walk.HexNumber != 0
                && walk.X >= 0 && walk.Y >= 0
                && walk.X < Container(map).Width && walk.Y < Container(map).Height)
            {
                MapField field = Container(map).GetField(walk.X, y: walk.Y, level: location.MapLevel);
                if (field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    SetTerrain(map, hexX: walk.X, hexY: walk.Y, level: location.MapLevel, terrain: TerrainType.Water);
                    // UpdateOverlayType copies the overlay from the sprites, so the terrain routine cannot clear one.
                    field.OverlayType = null;
                    if (field.TryGetTerrain(out TerrainType terrain) && terrain == TerrainType.Water)
                    {
                        return;
                    }
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }
    }

    private static void EnsureAnarchyCity(StrategicMap map, Player player, Hero hero)
    {
        List<City> cities = Cities(map);
        bool placed = false;
        for (int i = 0; i < cities.Count; i++)
        {
            if (OwnedEnemy(cities[i], hero: hero) && InSpellRange(hero, city: cities[i]))
            {
                placed = true;
                break;
            }
        }

        if (!placed)
        {
            for (int i = 0; i < cities.Count; i++)
            {
                if (OwnedEnemy(cities[i], hero: hero) && MoveNear(map, hero: hero, city: cities[i]))
                {
                    placed = true;
                    break;
                }
            }
        }

        if (!placed)
        {
            Player? foreign = ForeignPlayer(map, player: player);
            if (foreign is not null)
            {
                for (int i = 0; i < cities.Count; i++)
                {
                    City city = cities[i];
                    if (city.GetRazed() || city.Player == hero.Player)
                    {
                        continue;
                    }

                    city.SetPlayer(foreign.PlayerIndex);
                    if (OwnedEnemy(city, hero: hero) && (InSpellRange(hero, city: city) || MoveNear(map, hero: hero, city: city)))
                    {
                        break;
                    }
                }
            }
        }

        PrepareRebellionCities(map, hero: hero);
    }

    // CheckRebellion fires at Unruly or Unrest. A low wall, a low upgrade and an empty garrison keep the status there under anarchy.
    private static void PrepareRebellionCities(StrategicMap map, Hero hero)
    {
        List<City> cities = Cities(map);
        for (int i = 0; i < cities.Count; i++)
        {
            City city = cities[i];
            if (!OwnedEnemy(city, hero: hero) || !InSpellRange(hero, city: city))
            {
                continue;
            }

            if (city.Enchantments.Contains(CityEnchantmentIds.AntiMagicShell))
            {
                city.ResetEnchantments();
            }

            if (city.Mode.Contains(City.Modes.WarMode))
            {
                city.Mode &= ~City.Modes.WarMode;
            }

            city.WallType = 0;
            city.SetUpgradeLevel(1);
            _ = city.MoveArmiesOutOfCity(City.MoveOutOfCitySelections.None);
        }
    }

    private static void EnsureRazedCity(StrategicMap map, Hero hero)
    {
        List<City> cities = Cities(map);
        for (int i = 0; i < cities.Count; i++)
        {
            if (RazedEnemy(cities[i], hero: hero) && InSpellRange(hero, city: cities[i]))
            {
                return;
            }
        }

        for (int i = 0; i < cities.Count; i++)
        {
            if (RazedEnemy(cities[i], hero: hero) && MoveNear(map, hero: hero, city: cities[i]))
            {
                return;
            }
        }

        for (int i = 0; i < cities.Count; i++)
        {
            City city = cities[i];
            if (city.GetRazed() || city.Player == hero.Player)
            {
                continue;
            }

            if (!InSpellRange(hero, city: city) && !MoveNear(map, hero: hero, city: city))
            {
                continue;
            }

            RazeCity(map, city: city);
            return;
        }
    }

    private static bool OwnedEnemy(City city, Hero hero)
        => !city.GetRazed() && city.Player is not null && city.Player != hero.Player && city.Player != PlayerId.Independent;

    private static bool RazedEnemy(City city, Hero hero) => city.GetRazed() && city.Player != hero.Player;

    private static bool InSpellRange(Hero hero, City city)
    {
        MapCoordinate location = hero.GetLocation();
        return location.MapLevel >= 0 && HexGeometry.DeltaHexToRadius(location.X, location.Y, city.HexX, city.HexY) <= 12;
    }

    private static bool MoveNear(StrategicMap map, Hero hero, City city)
    {
        if (InSpellRange(hero, city: city))
        {
            return true;
        }

        if (hero.ArmyOwner?.GetArmyHexSprite() is not ArmyHexSprite sprite)
        {
            return false;
        }

        MapLevel level = Container(map).GetMapLevel(city.HexLevel);
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, city.HexX, city.HexY, radius: 0);
        while (walk.Radius <= 12)
        {
            if (walk.HexNumber != 0
                && walk.X >= 0 && walk.Y >= 0
                && walk.X < level.Width && walk.Y < level.Height
                && level.GetField(walk.X, y: walk.Y).GetArmyHexSprite() is null)
            {
                bool placed = false;
                InSynchronizedPlay(map, () => placed = sprite.Place(walk.X, y: walk.Y, mapLevel: city.HexLevel, mode: ArmyPlaceModes.None));
                if (placed)
                {
                    return InSpellRange(hero, city: city);
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return false;
    }

    private static List<City> Cities(StrategicMap map)
    {
        List<City> cities = [];
        for (int level = 0; level < Container(map).LevelCount; level++)
        {
            MapLevel mapLevel = Container(map).GetMapLevel(level);
            for (int y = 0; y < mapLevel.Height; y++)
            {
                for (int x = 0; x < mapLevel.Width; x++)
                {
                    if (mapLevel.GetField(x, y: y).FindNoneTransparentHexSprite(typeof(City)) is City city && !Listed(cities, city: city))
                    {
                        cities.Add(city);
                    }
                }
            }
        }

        return cities;
    }

    // The battle admits every army within one hex of the defender. Leave the caster and one new enemy.
    private static void IsolateBattleNeighbors(StrategicMap map, Player? player, Hero hero, Army casterArmy)
    {
        if (casterArmy.GetArmyHexSprite() is null)
        {
            return;
        }

        MoveNeighborsExcept(map, hero: hero, keep: casterArmy, origin: casterArmy.GetLocation(), alsoKeep: null);
        if (player is null)
        {
            return;
        }

        Player? foreign = ForeignPlayer(map, player: player);
        if (foreign is null)
        {
            return;
        }

        Army? enemy = PlaceAdjacentEnemy(map, casterArmy: casterArmy, owner: foreign.PlayerIndex);
        if (enemy is null)
        {
            return;
        }

        MoveNeighborsExcept(map, hero: hero, keep: casterArmy, origin: enemy.GetLocation(), alsoKeep: enemy);
    }

    private static void MoveNeighborsExcept(StrategicMap map, Hero hero, Army keep, MapCoordinate origin, Army? alsoKeep)
    {
        if (origin.MapLevel < 0)
        {
            return;
        }

        MapLevel mapLevel = Container(map).GetMapLevel(origin.MapLevel);
        List<ArmyHexSprite> armies = [];
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, origin.X, origin.Y, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.X >= 0 && walk.Y >= 0 && walk.X < mapLevel.Width && walk.Y < mapLevel.Height
                && mapLevel.GetField(walk.X, y: walk.Y).GetArmyHexSprite() is ArmyHexSprite sprite
                && !ReferenceEquals(sprite.Army, keep)
                && !ReferenceEquals(sprite.Army, alsoKeep)
                && !armies.Contains(sprite))
            {
                armies.Add(sprite);
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        for (int i = 0; i < armies.Count; i++)
        {
            MoveOutsideDisk(map, army: armies[i], hexX: origin.X, hexY: origin.Y, level: origin.MapLevel, hero: hero, diskRadius: 1);
        }
    }

    private static bool ArmyEntered(Battle battle, Army army)
    {
        for (int i = 0; i < battle.CombatData.GetCount(); i++)
        {
            if (battle.CombatData.GetObjects(i) is not CombatUnit unit || unit.Troop is not Troop troop)
            {
                continue;
            }

            for (int unitIndex = 0; unitIndex < army.Units.Count; unitIndex++)
            {
                if (ReferenceEquals(army.Units.GetUnit(unitIndex), troop))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Army? PlaceAdjacentEnemy(StrategicMap map, Army casterArmy, PlayerId? owner)
    {
        List<MapCoordinate> neighbors = EmptyNeighbors(map, origin: casterArmy.GetLocation());
        if (neighbors.Count == 0)
        {
            return null;
        }

        SetTerrain(map, hexX: neighbors[0].X, hexY: neighbors[0].Y, level: neighbors[0].MapLevel, terrain: TerrainType.Dirt);
        MapField field = Container(map).GetField(neighbors[0].X, y: neighbors[0].Y, level: neighbors[0].MapLevel);
        // UpdateOverlayType copies the overlay from the sprites, so the terrain routine cannot clear one.
        field.OverlayType = null;
        return PlaceNeighbor(map, at: neighbors[0], owner: owner) ? field.GetArmyHexSprite()?.Army : null;
    }

    // The battle map copies the defender hex. The caster enters only when that hex is terrain he can cross.
    private static Army? FootingEnemy(StrategicMap map, Army casterArmy, Hero hero)
    {
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? other = map.Players.GetPlayers(i);
            if (other is null || other.PlayerIndex == casterArmy.Player)
            {
                continue;
            }

            for (int armyIndex = 0; armyIndex < other.Armies.Count; armyIndex++)
            {
                Army candidate = other.Armies[armyIndex];
                if (!candidate.Status.Contains(ArmyStatuses.Activated) || candidate.GetLocation().MapLevel != casterArmy.GetLocation().MapLevel)
                {
                    continue;
                }

                if (HexGeometry.DeltaHexToRadius(casterArmy.Location.X, casterArmy.Location.Y, candidate.Location.X, candidate.Location.Y) > 1)
                {
                    continue;
                }

                MapField field = Container(map).GetField(candidate.Location.X, y: candidate.Location.Y, level: candidate.Location.MapLevel);
                int terrainType = field.TryGetTerrain(out TerrainType terrain) ? terrain.ToOriginal() : -1;
                if (hero.ValidTerrain(terrainType, overlayType: field.OverlayType.ToOriginal()))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static Player? ForeignPlayer(StrategicMap map, Player player)
    {
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? other = map.Players.GetPlayers(i);
            if (other is not null && other.PlayerIndex != player.PlayerIndex && other.Status == PlayerStatus.Playing && PlayerIdExtensions.ToOriginal(other.PlayerIndex) > 0)
            {
                return other;
            }
        }

        return null;
    }

    private static List<MapCoordinate> EmptyNeighbors(StrategicMap map, MapCoordinate origin)
    {
        List<MapCoordinate> found = [];
        HexNumberWalkData.InitializeHexNumberWalk(out HexNumberWalkData walk, origin.X, origin.Y, radius: 0);
        while (walk.Radius <= 1)
        {
            if (walk.HexNumber != 0
                && walk.X >= 0 && walk.Y >= 0
                && walk.X < Container(map).Width && walk.Y < Container(map).Height)
            {
                MapField field = Container(map).GetField(walk.X, y: walk.Y, level: origin.MapLevel);
                if (field.GetArmyHexSprite() is null && field.FindNoneTransparentHexSprite(typeof(Structure)) is null)
                {
                    found.Add(new MapCoordinate((sbyte)walk.X, (sbyte)walk.Y, MapLevel: origin.MapLevel));
                }
            }

            HexNumberWalkData.WalkToNextHexNumber(ref walk);
        }

        return found;
    }

    private static bool PlaceNeighbor(StrategicMap map, MapCoordinate at, PlayerId? owner, AbilityId? ability = null, UnitResource? resource = null)
    {
        resource ??= Engine(map).GamePack.UnitResources.GetUnitResource(222);
        if (resource is null)
        {
            return false;
        }

        Unit unit = new(null) { Holder = Engine(map) };
        unit.SetUnitResource(resource);
        if (ability is AbilityId granted)
        {
            _ = unit.ExpandAbility(granted);
        }

        bool placed;
        using (unit.PinOperation())
        {
            ArmyHexSprite? sprite = null;
            InSynchronizedPlay(map, () => sprite = unit.Place(at.X, Y: at.Y, L: at.MapLevel, player: owner, mode: UnitPlaceModes.NeglectEmptyPlayerLocation));
            placed = sprite is not null;
            if (!placed)
            {
                unit.RetireForLeavePlay();
            }

            unit.EndCreationHold();
        }

        return placed;
    }

    private static int NearestEnemyCity(StrategicMap map, Hero hero, out int standingCount, out int razedCount)
    {
        standingCount = 0;
        razedCount = 0;
        int nearestDistance = -1;
        MapCoordinate location = hero.GetLocation();
        List<City> cities = [];
        for (int y = 0; y < Container(map).Height; y++)
        {
            for (int x = 0; x < Container(map).Width; x++)
            {
                if (Container(map).GetField(x, y: y, level: location.MapLevel).FindNoneTransparentHexSprite(typeof(City)) is not City city || Listed(cities, city: city))
                {
                    continue;
                }

                cities.Add(city);
                int distance = HexGeometry.DeltaHexToRadius(location.X, location.Y, city.HexX, city.HexY);
                if (nearestDistance < 0 || distance < nearestDistance)
                {
                    nearestDistance = distance;
                }

                if (distance > 12 || city.Player == hero.Player)
                {
                    continue;
                }

                if (city.GetRazed())
                {
                    razedCount++;
                }
                else if (city.Player != PlayerId.Independent)
                {
                    standingCount++;
                }
            }
        }

        return nearestDistance;
    }

    private static void RazeSpareCity(StrategicMap map, Hero hero)
    {
        MapCoordinate location = hero.GetLocation();
        List<City> standingCities = [];
        List<City> razedCities = [];
        for (int y = 0; y < Container(map).Height; y++)
        {
            for (int x = 0; x < Container(map).Width; x++)
            {
                if (Container(map).GetField(x, y: y, level: location.MapLevel).FindNoneTransparentHexSprite(typeof(City)) is not City city || Listed(standingCities, city: city) || Listed(razedCities, city: city))
                {
                    continue;
                }

                if (HexGeometry.DeltaHexToRadius(location.X, location.Y, city.HexX, city.HexY) > 12)
                {
                    continue;
                }

                if (city.GetRazed())
                {
                    razedCities.Add(city);
                }
                else if (city.Player != hero.Player && city.Player != PlayerId.Independent)
                {
                    standingCities.Add(city);
                }
            }
        }

        if (razedCities.Count == 0 && standingCities.Count >= 2)
        {
            RazeCity(map, city: standingCities[1]);
        }
    }

    private static bool Listed(List<City> cities, City city)
    {
        for (int i = 0; i < cities.Count; i++)
        {
            if (ReferenceEquals(cities[i], city))
            {
                return true;
            }
        }

        return false;
    }

    // A spell resolves on the turn it is asked only when the hero can pay its cost at once.
    // The caster is a living hero already standing in an activated army on the surface.
    // One with an enemy on a neighboring hex can also open the tactical battle.
    // Day 1 of a non-campaign map with unfixed leaders clears Leader.Owner, so the sweep stacks that leader again.
    private static bool TryChooseCaster(StrategicMap map, [NotNullWhen(true)] out Player? player, [NotNullWhen(true)] out Hero? hero, out string? reason)
    {
        player = null;
        hero = null;
        reason = null;
        RestackDetachedLeaders(map);
        // The loaded map keeps its only hero on the independent seat. A cast from that seat
        // explores nothing, so the hero's army moves to a playing seat before the search.
        AdoptPlayingSeat(map);
        // Seat 0 is the independents. ReadWrite forces that index to ptIndependent
        // (Player.PAS line 1105). GetExplored rotates by the seat and leaves the carry set
        // when the count is 0 (AoWHSMap.PAS line 34), so ExploreArea writes nothing for that seat.
        Player? current = map.Players.GetPlayers(map.CurrentPlayer);
        if (current is not null && IsPlayingSeat(current) && TryFindHero(map, player: current, requireEnemy: true, hero: out hero))
        {
            player = current;
            return true;
        }

        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? candidate = map.Players.GetPlayers(i);
            if (!IsPlayingSeat(candidate))
            {
                continue;
            }

            if (TryFindHero(map, player: candidate, requireEnemy: true, hero: out hero))
            {
                player = candidate;
                return true;
            }
        }

        if (current is not null && IsPlayingSeat(current) && TryFindHero(map, player: current, requireEnemy: false, hero: out hero))
        {
            player = current;
            return true;
        }

        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? candidate = map.Players.GetPlayers(i);
            if (!IsPlayingSeat(candidate))
            {
                continue;
            }

            if (TryFindHero(map, player: candidate, requireEnemy: false, hero: out hero))
            {
                player = candidate;
                return true;
            }
        }

        reason = "the map has no living hero of a playing seat in an activated army on the surface.";
        return false;
    }

    // Day 1 start leaves the leader out of every army and out of the hero list.
    // A cast needs a location, and the player-heroes rule needs the list, so the leader joins both again.
    private static void RestackDetachedLeaders(StrategicMap map)
    {
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? player = map.Players.GetPlayers(i);
            if (!IsPlayingSeat(player) || player.Leader is not Leader leader || leader.Owner is not null || leader.UnitStatus.Contains(UnitStatuses.Killed))
            {
                continue;
            }

            Army? army = ArmyForDetachedLeader(map, player: player, leader: leader);
            if (army is null)
            {
                continue;
            }

            if (!army.AddUnit(leader))
            {
                if (leader.Owner == army && FirstLivingHero(army) is null)
                {
                    leader.SetOwner(null);
                }

                continue;
            }

            if (player.Heroes.IndexOfChild(leader) < 0)
            {
                _ = player.Heroes.AddChild(leader);
                _ = player.MagicControl.RegisterPowerSource(leader.PowerSource);
            }
        }
    }

    // An army beside an enemy opens the tactical casts. Otherwise the fullest surface army still gives the hero a location.
    private static Army? ArmyForDetachedLeader(StrategicMap map, Player player, Leader leader)
    {
        Army? besideEnemy = null;
        int besideEnemyCount = -1;
        Army? fullest = null;
        int fullestCount = -1;
        for (int armyIndex = 0; armyIndex < player.Armies.Count; armyIndex++)
        {
            Army army = player.Armies[armyIndex];
            if (!army.Status.Contains(ArmyStatuses.Activated) || army.GetLocation().MapLevel != 0 || !army.CanAddUnit(leader) || !leader.CanActivate())
            {
                continue;
            }

            if (army.Units.Count > fullestCount)
            {
                fullest = army;
                fullestCount = army.Units.Count;
            }

            if (AdjacentEnemy(map, casterArmy: army) is not null && army.Units.Count > besideEnemyCount)
            {
                besideEnemy = army;
                besideEnemyCount = army.Units.Count;
            }
        }

        return besideEnemy ?? fullest;
    }

    // Seat 0 holds the independents, and this map's only hero stands there. SetPlayer moves that
    // army onto the first playing seat, which is a wizard index from 1 to 12.
    private static void AdoptPlayingSeat(StrategicMap map)
    {
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? candidate = map.Players.GetPlayers(i);
            if (IsPlayingSeat(candidate) && TryFindHero(map, player: candidate, requireEnemy: false, hero: out _))
            {
                return;
            }
        }

        Player? seat = null;
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? candidate = map.Players.GetPlayers(i);
            if (IsPlayingSeat(candidate))
            {
                seat = candidate;
                break;
            }
        }

        if (seat is null)
        {
            return;
        }

        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? owner = map.Players.GetPlayers(i);
            if (owner is null || IsPlayingSeat(owner))
            {
                continue;
            }

            for (int armyIndex = 0; armyIndex < owner.Armies.Count; armyIndex++)
            {
                Army army = owner.Armies[armyIndex];
                if (!army.Status.Contains(ArmyStatuses.Activated) || army.GetLocation().MapLevel != 0 || FirstLivingHero(army) is null)
                {
                    continue;
                }

                army.SetPlayer(seat.PlayerIndex);
                return;
            }
        }
    }

    // A playing seat is a wizard, original index 1 to 12. Index 0 is the independents.
    private static bool IsPlayingSeat([NotNullWhen(true)] Player? player)
        => player is not null && player.Status == PlayerStatus.Playing && PlayerIdExtensions.ToOriginal(player.PlayerIndex) > 0;

    private static bool TryFindHero(StrategicMap map, Player player, bool requireEnemy, [NotNullWhen(true)] out Hero? hero)
    {
        hero = null;
        for (int i = 0; i < player.Armies.Count; i++)
        {
            Army army = player.Armies[i];
            if (!army.Status.Contains(ArmyStatuses.Activated) || army.GetLocation().MapLevel != 0)
            {
                continue;
            }

            Hero? stacked = FirstLivingHero(army);
            if (stacked is null)
            {
                continue;
            }

            if (requireEnemy && AdjacentEnemy(map, casterArmy: army) is null)
            {
                continue;
            }

            hero = stacked;
            return true;
        }

        return false;
    }

    private static Hero? FirstLivingHero(Army army)
    {
        for (int i = 0; i < army.Units.Count; i++)
        {
            if (army.Units.GetUnit(i) is Hero hero && !hero.UnitStatus.Contains(UnitStatuses.Killed))
            {
                return hero;
            }
        }

        return null;
    }

    private static Army? AdjacentEnemy(StrategicMap map, Army casterArmy)
    {
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? other = map.Players.GetPlayers(i);
            if (other is null || other.PlayerIndex == casterArmy.Player)
            {
                continue;
            }

            for (int armyIndex = 0; armyIndex < other.Armies.Count; armyIndex++)
            {
                Army candidate = other.Armies[armyIndex];
                if (!candidate.Status.Contains(ArmyStatuses.Activated) || candidate.GetLocation().MapLevel != casterArmy.GetLocation().MapLevel)
                {
                    continue;
                }

                if (HexGeometry.DeltaHexToRadius(casterArmy.Location.X, casterArmy.Location.Y, candidate.Location.X, candidate.Location.Y) <= 1)
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static void Seat(StrategicMap map, Player player)
    {
        if (map.CurrentPlayer != player.PlayerIndex)
        {
            map.SetCurrentPlayer(player.PlayerIndex);
        }

        if (map.SeatedPlayer != player.PlayerIndex)
        {
            map.SetSeatedPlayer(player.PlayerIndex);
        }

        MakeLocal(map, player: player);
        map.ResetTurnTimer();
    }

    private static void MakeLocal(StrategicMap map, Player player)
    {
        PlayerCommunicationControl? communication = map.PlayerCommunicator.PlayerCommunicationControlOrNull;
        if (communication is null)
        {
            return;
        }

        if (player.PlayerIndex is not PlayerId playerId)
        {
            return;
        }

        switch (communication)
        {
            case LocalPlayerCommunicationControl local:
                local.SetConnectionMode(playerId, mode: ConnectionMode.Local);
                break;
            case RemotePlayerCommunicationControl remote:
                remote.SetConnectionMode(PlayerIdExtensions.ToOriginal(playerId), mode: ConnectionMode.Local);
                break;
            default:
                break;
        }
    }

    private static void PrepareCast(StrategicMap map, Player player, Hero hero)
    {
        Seat(map, player: player);
        if (!hero.UnitStatus.Contains(UnitStatuses.Killed) && hero.CastingSpellId is not null)
        {
            _ = hero.ExecuteCancelCasting();
        }
    }

    private static string DescribeRefusal(Hero hero, Player player, Spell spell, string reason)
    {
        if (reason.Length > 0)
        {
            return reason;
        }

        MapCoordinate location = hero.GetLocation();
        int casting = hero.CastingSpellId is SpellId castingId ? castingId.Value : -1;
        return string.Create(
            CultureInfo.InvariantCulture,
            handler: $"the spell did not accept the cast points={hero.GetCastingPoints()} max={hero.GetCastingPointsMax()} cost={hero.CastingMana(spell)} busy={player.GetBusy()} casting={casting} level={location.MapLevel}");
    }

    private static void Reveal(StrategicMap map, Player player)
    {
        for (int level = 0; level < Container(map).LevelCount; level++)
        {
            MapLevel mapLevel = Container(map).GetMapLevel(level);
            for (int y = 0; y < mapLevel.Height; y++)
            {
                for (int x = 0; x < mapLevel.Width; x++)
                {
                    MapField field = mapLevel.GetField(x, y: y);
                    field.SetExplored(player.PlayerIndex, value: true);
                    field.SetFogCount(1);
                }
            }
        }
    }

    private static void Refill(Player player, Hero hero, int mana)
    {
        player.MagicControl.SetMana(mana);
        hero.SetCastingPoints(hero.GetCastingPointsMax());
    }

    private static int ManaBudget(StrategicMap map)
    {
        return map.VictoryCondition == StrategicMapVictoryCondition.AccumulateMana && map.VictoryMana > 100
            ? Math.Min(ManaReserve, map.VictoryMana - 1)
            : ManaReserve;
    }

    // Mana and the combat logbook are not effect fields. The end line prints the mana spent, and the sweep does not compare it to the cost.
    // The combat map is part of the digest. Ooze places TacticalBattleOozeHexSprite from the ranged token when the effect reports Done, and that sprite stays in the overlay and sprite fields.
    private static EffectDigest Digest(StrategicMap map)
    {
        int armyCount = 0;
        int placementHash = 1;
        int exploredHash = 1;
        int fogTotal = 0;
        for (int i = 0; i < map.Players.Count; i++)
        {
            Player? player = map.Players.GetPlayers(i);
            if (player is null)
            {
                continue;
            }

            armyCount += player.Armies.Count;
            for (int armyIndex = 0; armyIndex < player.Armies.Count; armyIndex++)
            {
                Army army = player.Armies[armyIndex];
                MapCoordinate location = army.GetLocation();
                placementHash = unchecked((placementHash * 31) + location.X);
                placementHash = unchecked((placementHash * 31) + location.Y);
                placementHash = unchecked((placementHash * 31) + location.MapLevel);
                placementHash = unchecked((placementHash * 31) + army.Units.Count);
                // Selected is the highlight. The next click clears it. The other army status bits stay.
                placementHash = unchecked((placementHash * 31) + (int)(army.Status & ~ArmyStatuses.Selected));
            }
        }

        int unitCount = Units(map).GetCount();
        int hitPointTotal = 0;
        int abilityHash = 1;
        int statusHash = 1;
        for (int i = 0; i < unitCount; i++)
        {
            Troop troop = Units(map)[i];
            hitPointTotal += troop.GetHitPoints();
            abilityHash = unchecked((abilityHash * 31) + troop.UnitId);
            int abilityCount = troop.GetAbilityCount();
            for (int ability = 0; ability < abilityCount; ability++)
            {
                if (troop.GetAbilitySet(AbilityId.FromInt32(ability)))
                {
                    abilityHash = unchecked((abilityHash * 31) + ability);
                }
            }

            statusHash = unchecked((statusHash * 31) + (int)troop.UnitStatus);
        }

        int terrainHash = 0;
        int overlayHash = 0;
        int spriteHash = 1;
        MixContainerFields(map, container: Container(map), terrainHash: ref terrainHash, overlayHash: ref overlayHash, exploredHash: ref exploredHash, fogTotal: ref fogTotal, spriteHash: ref spriteHash);
        if (map.CombatMap?.MapContainer is MapContainer combatContainer)
        {
            MixContainerFields(map, container: combatContainer, terrainHash: ref terrainHash, overlayHash: ref overlayHash, exploredHash: ref exploredHash, fogTotal: ref fogTotal, spriteHash: ref spriteHash);
            if (map.Combat is Battle battle)
            {
                for (int i = 0; i < battle.CombatData.GetCount(); i++)
                {
                    CombatObject combatObject = battle.CombatData.GetObjects(i);
                    // A unit's points are already in the troop total. A wall keeps its own.
                    if (combatObject is not CombatUnit)
                    {
                        hitPointTotal += combatObject.HitPoints;
                    }
                }
            }
        }

        spriteHash = MixSprites(spriteHash, list: map.DynamicFixedVisibleHexSprite);
        spriteHash = MixSprites(spriteHash, list: map.DynamicVisibleHexSprite);

        int enchantmentHash = Globals(map).Enchantments.Count;
        for (int i = 0; i < Globals(map).Enchantments.Count; i++)
        {
            GlobalEnchantment enchantment = Globals(map).Enchantments.GetEnchantments(i);
            enchantmentHash = unchecked((enchantmentHash * 31) + (int)enchantment.EnchantmentType);
            enchantmentHash = unchecked((enchantmentHash * 31) + PlayerIdExtensions.ToOriginal(enchantment.PlayerIndex));
        }

        int cityHash = 1;
        foreach (City city in Cities(map))
        {
            int owner = city.Player is PlayerId ownerId ? PlayerIdExtensions.ToOriginal(ownerId) : -1;
            cityHash = unchecked((cityHash * 31) + owner);
            cityHash = unchecked((cityHash * 31) + (city.GetRazed() ? 1 : 0));
            cityHash = unchecked((cityHash * 31) + city.UpgradeLevel);
            cityHash = unchecked((cityHash * 31) + (int)city.Enchantments);
            cityHash = unchecked((cityHash * 31) + city.HexX);
            cityHash = unchecked((cityHash * 31) + city.HexY);
            cityHash = unchecked((cityHash * 31) + city.WallType);
        }

        return new EffectDigest(
            unitCount,
            HitPointTotal: hitPointTotal,
            ArmyCount: armyCount,
            PlacementHash: placementHash,
            EnchantmentHash: enchantmentHash,
            TerrainHash: terrainHash,
            OverlayHash: overlayHash,
            AbilityHash: abilityHash,
            ExploredHash: exploredHash,
            FogTotal: fogTotal,
            CityHash: cityHash,
            SpriteHash: spriteHash,
            StatusHash: statusHash);
    }

    private static string ChangedFields(EffectDigest before, EffectDigest after)
    {
        List<string> names = [];
        if (before.UnitCount != after.UnitCount)
        {
            names.Add("units");
        }

        if (before.HitPointTotal != after.HitPointTotal)
        {
            names.Add("hp");
        }

        if (before.ArmyCount != after.ArmyCount)
        {
            names.Add("armies");
        }

        if (before.PlacementHash != after.PlacementHash)
        {
            names.Add("placement");
        }

        if (before.EnchantmentHash != after.EnchantmentHash)
        {
            names.Add("enchantments");
        }

        if (before.TerrainHash != after.TerrainHash)
        {
            names.Add("terrain");
        }

        if (before.OverlayHash != after.OverlayHash)
        {
            names.Add("overlay");
        }

        if (before.AbilityHash != after.AbilityHash)
        {
            names.Add("abilities");
        }

        if (before.ExploredHash != after.ExploredHash)
        {
            names.Add("explored");
        }

        if (before.FogTotal != after.FogTotal)
        {
            names.Add("fog");
        }

        if (before.CityHash != after.CityHash)
        {
            names.Add("cities");
        }

        if (before.SpriteHash != after.SpriteHash)
        {
            names.Add("sprites");
        }

        if (before.StatusHash != after.StatusHash)
        {
            names.Add("status");
        }

        return names.Count == 0 ? "none" : string.Join(",", values: names);
    }

    private static void MixContainerFields(StrategicMap map, MapContainer container, ref int terrainHash, ref int overlayHash, ref int exploredHash, ref int fogTotal, ref int spriteHash)
    {
        for (int level = 0; level < container.LevelCount; level++)
        {
            MapLevel mapLevel = container.GetMapLevel(level);
            for (int y = 0; y < mapLevel.Height; y++)
            {
                for (int x = 0; x < mapLevel.Width; x++)
                {
                    MapField field = mapLevel.GetField(x, y: y);
                    if (field.TryGetTerrain(out TerrainType terrainType))
                    {
                        terrainHash = unchecked((terrainHash * 31) + (int)terrainType);
                    }

                    overlayHash = unchecked((overlayHash * 31) + field.OverlayType.ToOriginal());
                    int exploredBits = 0;
                    for (int playerIndex = 0; playerIndex < map.Players.Count; playerIndex++)
                    {
                        Player? player = map.Players.GetPlayers(playerIndex);
                        if (player is not null && field.GetExplored(player.PlayerIndex))
                        {
                            exploredBits |= 1 << playerIndex;
                        }
                    }

                    exploredHash = unchecked((exploredHash * 31) + exploredBits);
                    fogTotal += field.FogCount;
                    spriteHash = MixFieldSprites(spriteHash, field: field);
                }
            }
        }
    }

    // A cast image, a twinkle, a projectile and a range highlight are on the map for the screen.
    // The next frame or the draw that finishes the picture removes them.
    // A storm picture is the same kind of sprite. Its damage and terrain change stay in the hit point and terrain fields.
    // Woods, a plant, a barrier and a unit stay in the sprite field.
    private static bool LastsOnTheMap(HexSprite sprite)
        => sprite is not Animation and not FixedVisibleHexSprite;

    private static int MixFieldSprites(int hash, MapField field)
    {
        HexSprite?[] sprites = field.HexSpriteList;
        int spriteCount = Math.Min(field.Count, sprites.Length);
        int lastingCount = 0;
        int classHash = 1;
        for (int spriteIndex = 0; spriteIndex < spriteCount; spriteIndex++)
        {
            HexSprite? sprite = sprites[spriteIndex];
            if (sprite is not null && LastsOnTheMap(sprite))
            {
                lastingCount++;
                classHash = unchecked((classHash * 31) + sprite.EngineClass.ClassId);
            }
        }

        hash = unchecked((hash * 31) + lastingCount);
        return unchecked((hash * 31) + classHash);
    }

    private static List<CastEntry> ListCasts(StrategicMap map)
    {
        List<Spell> world = [];
        List<Spell> tactical = [];
        foreach (Spell? spell in Engine(map).GamePack.SpellControl.RegisteredSpells)
        {
            if (spell is null)
            {
                continue;
            }

            if (WorldKind(spell) is not null)
            {
                world.Add(spell);
            }

            if (spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
            {
                tactical.Add(spell);
            }
        }

        world.Sort(static (left, right) => left.SpellId.Value.CompareTo(right.SpellId.Value));
        int ward = world.FindIndex(static spell => spell.SpellId == SpellId.SpellWard);
        if (ward >= 0 && ward < world.Count - 1)
        {
            Spell wardSpell = world[ward];
            world.RemoveAt(ward);
            world.Add(wardSpell);
        }

        tactical.Sort(static (left, right) => left.SpellId.Value.CompareTo(right.SpellId.Value));
        List<CastEntry> casts = [];
        foreach (Spell spell in world)
        {
            casts.Add(new CastEntry(casts.Count, Spell: spell, Kind: WorldKind(spell) ?? "global", Tactical: false));
        }

        foreach (Spell spell in tactical)
        {
            casts.Add(new CastEntry(casts.Count, Spell: spell, Kind: "tactical", Tactical: true));
        }

        return casts;
    }

    private static string? WorldKind(Spell spell)
        => spell.SpellControlTypes.Contains(SpellControlTypes.Global)
            ? spell switch
            {
                UnitSpell => "unit-target",
                GlobalTargetSpell or CityTargetSpell or StormSpell => "global-target",
                _ => "global",
            }
            : null;

    private static void PrintCounts(List<CastEntry> casts)
    {
        int globalCount = casts.Count(static entry => entry.Kind == "global");
        int globalTargetCount = casts.Count(static entry => entry.Kind == "global-target");
        int unitTargetCount = casts.Count(static entry => entry.Kind == "unit-target");
        int tacticalCount = casts.Count(static entry => entry.Kind == "tactical");
        Line($"counts global={globalCount.ToString(CultureInfo.InvariantCulture)} global-target={globalTargetCount.ToString(CultureInfo.InvariantCulture)} unit-target={unitTargetCount.ToString(CultureInfo.InvariantCulture)} tactical={tacticalCount.ToString(CultureInfo.InvariantCulture)} listed={casts.Count.ToString(CultureInfo.InvariantCulture)}");
    }

    private static string Id(CastEntry entry) => entry.Spell.SpellId.Value.ToString(CultureInfo.InvariantCulture);

    private static string OneLine(string text)
        => text.Replace("\r", newValue: " ", comparisonType: StringComparison.Ordinal).Replace("\n", newValue: " ", comparisonType: StringComparison.Ordinal).Trim();

    private static void Line(string text)
    {
        Console.Out.WriteLine("SPELL-SWEEP: " + text);
        Console.Out.Flush();
    }

    private static GameEngine Engine(StrategicMap map)
        => map.GetEngine() ?? throw new InvalidOperationException("The spell sweep map has no engine.");

    private static TokenManager Tokens(StrategicMap map)
        => map.TokenManager ?? throw new InvalidOperationException("The spell sweep map has no token manager.");

    private static UnitControl Units(StrategicMap map)
        => map.UnitControl ?? throw new InvalidOperationException("The spell sweep map has no units.");

    private static GlobalMagicControl Globals(StrategicMap map)
        => map.GlobalMagicControl ?? throw new InvalidOperationException("The spell sweep map has no global magic.");

    private static MapContainer Container(StrategicMap map)
        => map.MapContainer ?? throw new InvalidOperationException("The spell sweep map has no map container.");

    private readonly record struct EffectDigest(
        int UnitCount,
        int HitPointTotal,
        int ArmyCount,
        int PlacementHash,
        int EnchantmentHash,
        int TerrainHash,
        int OverlayHash,
        int AbilityHash,
        int ExploredHash,
        int FogTotal,
        int CityHash,
        int SpriteHash,
        int StatusHash);

    // Conceal Area and Bird's View leave a sprite on the fixed visible list.
    // Show removes it when the picture finishes. The host draws nothing, so the sprite stays.
    // It is presentation, and the digest leaves it out. Explored bits and fog are the effect fields.
    private static int MixSprites(int hash, VisibilityList list)
    {
        int lastingCount = 0;
        for (int i = 0; i < list.Count; i++)
        {
            HexSprite sprite = list[i];
            if (!LastsOnTheMap(sprite))
            {
                continue;
            }

            lastingCount++;
            hash = unchecked((hash * 31) + sprite.EngineClass.ClassId);
        }

        return unchecked((hash * 31) + lastingCount);
    }

    // First-chance fires on every thread. The lock keeps the lists intact.
    // A file probe is dropped only when a stack frame is a LayeredFileSystem method
    // or ImageLibraryManager.LinkToImageLibrary. The exception text is not the test.
    // The same exception types from any other site stay on the list.
    private sealed class CastWatch(Lock gate)
    {
        private readonly List<Exception> _errors = [];
        private readonly List<Exception> _reported = [];
        private readonly List<int> _haltIds = [];
        private bool _accepting = true;

        public void OnFirstChance(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (IsFileProbe(args.Exception))
            {
                return;
            }

            lock (gate)
            {
                if (!_accepting)
                {
                    return;
                }

                _errors.Add(args.Exception);
            }
        }

        public void Remove(List<Exception> recorded)
        {
            lock (gate)
            {
                RemoveHeld(recorded);
            }
        }

        // The caller holds the gate.
        public void RemoveHeld(List<Exception> recorded) => _ = _errors.RemoveAll(recorded.Contains);

        // The caller holds the gate. Later handlers see the watch closed and leave this list alone.
        public List<Exception> StopAndCopy()
        {
            _accepting = false;
            return CopyHeld();
        }

        // The caller holds the gate.
        public List<Exception> CopyHeld() => [.. _errors];

        // The caller holds the gate.
        public List<Exception> UnreportedHeld()
        {
            List<Exception> pending = [];
            foreach (Exception error in _errors)
            {
                if (!_reported.Contains(error))
                {
                    pending.Add(error);
                }
            }

            return pending;
        }

        public void MarkReported(List<Exception> errors)
        {
            lock (gate)
            {
                foreach (Exception error in errors)
                {
                    if (!_reported.Contains(error))
                    {
                        _reported.Add(error);
                    }
                }
            }
        }

        private static bool IsFileProbe(Exception error)
        {
            StackFrame[] frames = new StackTrace(error, fNeedFileInfo: false).GetFrames() ?? [];
            foreach (StackFrame frame in frames)
            {
                if (frame.GetMethod() is not System.Reflection.MethodBase method || method.DeclaringType is not Type declaringType)
                {
                    continue;
                }

                for (Type? type = declaringType; type is not null; type = type.DeclaringType)
                {
                    if (type.FullName == "Aow.Platform.LayeredFileSystem")
                    {
                        return true;
                    }

                    if (type.FullName == "Aow.Game.Draw.Images.ImageLibraryManager" && method.Name == "LinkToImageLibrary")
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void OnExecuted(object? sender, TokenEventExecutedEventArgs args)
        {
            if (args.Result != ExecuteResult.DoneHalt)
            {
                return;
            }

            // StartCasting ends DoneHalt while a channel waits for points. That halt is the channel
            // itself. A channel that is still open is named by the still-casting line.
            int? halted = args.TokenEvent switch
            {
                SpellTokenEvent spell when spell.EventSpellId is SpellId spellId => spellId.Value,
                _ => null,
            };
            if (halted is not int tokenId)
            {
                return;
            }

            lock (gate)
            {
                if (!_haltIds.Contains(tokenId))
                {
                    _haltIds.Add(tokenId);
                }
            }
        }

        public void Add(Exception error)
        {
            lock (gate)
            {
                if (!_accepting || _errors.Contains(error))
                {
                    return;
                }

                _errors.Add(error);
            }
        }

        public List<Exception> Errors()
        {
            lock (gate)
            {
                return CopyHeld();
            }
        }

        public List<int> HaltIds()
        {
            lock (gate)
            {
                return [.. _haltIds];
            }
        }
    }

    private sealed record CastEntry(int Index, Spell Spell, string Kind, bool Tactical)
    {
        // The synthesized hash takes the identity hash of the record's EqualityContract type, and game code takes no identity hash (issue 417).
        public override int GetHashCode()
            => throw new NotSupportedException("CastEntry does not support identity hashing on the game thread (issue 417).");
    }
}
