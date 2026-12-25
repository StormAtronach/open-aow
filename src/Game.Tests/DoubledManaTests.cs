using System.Globalization;
using Aow.Game.Combat;
using Aow.Game.Combat.Actions;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Layout;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.UI.Dialogs;
using Aow.Game.Units;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 661, docs/specs/deviations.md section 156: a Mastery doubles the price of a spell for every caster, and
/// each test of the price, each charge and each display counts the doubled price.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class DoubledManaTests(ITestOutputHelper output)
{
    private const string NotEnoughPoints = "Not enough channeling points";

    // The player's hero. The entry of the spell book follows the rule of a click on it.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, 0, true)]
    [InlineData(false, -1, false)]
    [InlineData(true, 0, true)]
    [InlineData(true, -1, true)]
    public void TheBookOfABattleShowsASpellAsAClickOnItAnswers(bool emulatesOriginalBugs, int missingPoints, bool isShownActive)
    {
        using BattleEmulation emulation = new(emulatesOriginalBugs);
        bool? isActive = null;
        string cost = "";
        bool? isClickAccepted = null;
        string clickReason = "";
        int costRight = 0, entryWidth = 0;
        SpellId spellId = default;
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = combat =>
            {
                if (!emulation.StartOnce())
                {
                    return;
                }

                Hero caster = Caster(combat);
                Spell spell = combat.GetEngine().GamePack.SpellControl[spellId];
                using UIContext ui = new(combat.GetEngine());
                SpellBook book = LoadBook(ui);
                try
                {
                    MemberNames.Field(typeof(SpellBook), name: "Hero")!.SetValue(book, value: caster);
                    book.Mode = 1;
                    book.ShowSpellEntry(spell, panel: book.Spell1Panel, button: book.Spell1Button, name: book.Spell1SpellLabel, spellClass: book.Spell1ClassLabel, cost: book.Spell1CostLabel, memo: book.Spell1Memo, icon: book.Spell1Icon);
                    isActive = book.Spell1Button.Visible;
                    cost = book.Spell1CostLabel.Text;
                    costRight = book.Spell1CostLabel.WinLeft + book.Spell1CostLabel.Font.GetTextWidth(cost);
                    entryWidth = book.Spell1Panel.WinWidth;
                    isClickAccepted = caster.CanCastCombatSpell(spellId, reason: ref clickReason);
                }
                finally
                {
                    ui.Find<SpellBook>()?.Dispose();
                    ui.Find<MagicWindow>()?.Dispose();
                    ui.Find<General>()?.Dispose();
                }
            },
        };
        (Hero hero, Spell known) = PreparedHero(siege, missingPoints);
        spellId = known.SpellId;

        _ = AttackWith(siege, hero);
        output.WriteLine($"{known.SpellName}: active {isActive}, click {isClickAccepted} '{clickReason}', cost line '{cost}', right edge {costRight} of {entryWidth}");

        Assert.Equal(isShownActive, actual: isActive);
        Assert.Equal(missingPoints == 0, actual: isClickAccepted);
        Assert.StartsWith($"Cost: {known.BaseManaCost * 2}", cost, comparisonType: StringComparison.Ordinal);
        Assert.Equal(!isShownActive, actual: cost.EndsWith(NotEnoughPoints, comparisonType: StringComparison.Ordinal));
        Assert.Equal(missingPoints == 0 ? "" : NotEnoughPoints, actual: clickReason);
        Assert.True(costRight < entryWidth, userMessage: $"The cost line ends at {costRight} of {entryWidth}.");
    }

    // The computer hero of a tactical battle. The battle AI plays both sides here.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false, 0, 0)]
    [InlineData(false, -1, null)]
    [InlineData(true, -1, -1)]
    public void AComputerHeroCastsOnlyWithTheDoubledPoints(bool emulatesOriginalBugs, int missingPoints, int? pointsAfterACast)
    {
        using BattleEmulation emulation = new(emulatesOriginalBugs);
        int lowest = int.MaxValue;
        int manaAtLowest = 0;
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = combat =>
            {
                if (emulation.StartOnce())
                {
                    MoveEnemyNextToCaster(combat);
                }

                Hero caster = Caster(combat);
                if (caster.CastingPoints < lowest)
                {
                    lowest = caster.CastingPoints;
                    manaAtLowest = combat.GetEngine().StrategicMap.Players.GetPlayers(caster.Player).MagicControl.Mana;
                }
            },
        };
        (Hero hero, Spell known) = PreparedHero(siege, missingPoints);
        int points = hero.CastingPoints;

        SiegeBattleTests.SiegeOutcome outcome = AttackWith(siege, hero);
        output.WriteLine($"{known.SpellName} base {known.BaseManaCost}, points {points}, lowest {lowest}, mana {manaAtLowest}, {outcome}");

        Assert.Equal(pointsAfterACast ?? points, actual: lowest);
        Assert.Equal(pointsAfterACast is null ? 1_000 : 1_000 - (2 * known.BaseManaCost), actual: manaAtLowest);
    }

    // Any hero in an automatic battle.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(0, 0)]
    [InlineData(-1, null)]
    public void AHeroInAnAutomaticBattleCastsOnlyWithTheDoubledPoints(int missingPoints, int? pointsAfterACast)
    {
        using EmulatedOriginalBugs emulation = new(false);
        using SiegeBattleTests.Siege siege = new();
        (Hero hero, Spell known) = PreparedHero(siege, missingPoints);
        int points = hero.CastingPoints;
        PlayerMagicControl magic = siege.Map.Players.GetPlayers(hero.Player).MagicControl;
        Unit defender = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.StrongestFirst);

        (_, int hitPointsLost, CombatResult result, _, string trace, _) = siege.AutoResolve([hero], defender);
        output.WriteLine($"{known.SpellName} base {known.BaseManaCost}, points {points} to {hero.CastingPoints}, mana {magic.Mana}, lost {hitPointsLost}, {result}, {trace}");

        Assert.Equal(pointsAfterACast ?? points, actual: hero.CastingPoints);
        Assert.Equal(pointsAfterACast is null ? 1_000 : 1_000 - (2 * known.BaseManaCost), actual: magic.Mana);
        Assert.Equal(pointsAfterACast is null, actual: result == CombatResult.CannotBreachWall);
    }

    // The action of a cast in an automatic battle carries its price. The original gives these actions the base cost.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void EverySpellOfAnAutomaticBattleTakesTheDoubledPrice(bool emulatesOriginalBugs)
    {
        using BattleEmulation emulation = new(emulatesOriginalBugs);
        List<string> normalPrices = [];
        List<string> wrongPrices = [];
        int count = 0;
        using SiegeBattleTests.Siege siege = new()
        {
            BeforeFrame = combat =>
            {
                if (!emulation.StartOnce())
                {
                    return;
                }

                (TacticalBattleUnit source, TacticalBattleUnit friend, TacticalBattleUnit enemy) = Participants(combat);
                GlobalMagicControl global = combat.GetEngine().StrategicMap.GlobalMagicControl;
                foreach (CatalogSlot<Spell?> row in CatalogSequence.Forward(combat.GetEngine().GamePack.SpellControl.RegisteredSpells))
                {
                    if (row.Entry is not { } spell || !spell.SpellControlTypes.Contains(SpellControlTypes.Combat))
                    {
                        continue;
                    }

                    Array.Clear(global.DoubleSphereManaCount);
                    global.IncrementDoubleSphereManaCount(spell.MagicSphere);
                    SpellCombatInfo info = default;
                    spell.GetCombatInfo(source.Troop, ref info);
                    using CombatAction? action = spell.CreateCombatAction(source, target: info.TargetTypes.Contains(CombatTargetTypes.Enemy) ? enemy : friend, chargeMana: true);
                    object? price = (action?.GetType().GetProperty("ManaCost") ?? action?.GetType().GetProperty("Mana"))?.GetValue(action);
                    if (price is not int mana)
                    {
                        output.WriteLine($"{spell.SpellName}: no price on {action?.GetType().Name}");
                        continue;
                    }

                    count++;
                    if (mana == spell.BaseManaCost)
                    {
                        normalPrices.Add(spell.GetType().Name);
                    }
                    else if (mana != 2 * spell.BaseManaCost)
                    {
                        wrongPrices.Add($"{spell.SpellName} {mana.ToString(CultureInfo.InvariantCulture)}");
                    }
                }
            },
        };
        (Hero hero, _) = PreparedHero(siege, missingPoints: 0);

        _ = AttackWith(siege, hero);
        output.WriteLine($"{count} spells, normal price: {string.Join(", ", values: normalPrices)}");

        Assert.True(count >= 40, userMessage: $"{count} spells.");
        Assert.Empty(wrongPrices);
        if (emulatesOriginalBugs)
        {
            string[] sixSpells = [nameof(Slow), nameof(Entangle), nameof(TurnUndead), nameof(MindDecay), nameof(RecallSpirit), nameof(AnimateDead)];
            Assert.All(sixSpells, name => Assert.Contains(name, collection: normalPrices));
        }
        else
        {
            Assert.Empty(normalPrices);
        }
    }

    // The world map. Each spell gets the same small price, so that one hero can cast it at once. In the original only
    // a spell on units that the player casts takes the doubled price here.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void EverySpellOfTheWorldMapTakesTheDoubledPrice(bool emulatesOriginalBugs)
    {
        const int Price = 4;
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        Hero hero = map.UnitControl.Units.OfType<Hero>().First(hero => hero.Owner is Army && hero.GetLocation() is { MapLevel: 0, X: > 1 } && map.Players.GetPlayers(hero.Player).Structures.OfType<City>().Any());
        MapCoordinate location = hero.GetLocation();
        PlayerMagicControl magic = map.Players.GetPlayers(hero.Player).MagicControl;
        TokenControl tokens = map.TokenManager.GetTokenControl(hero.Player);
        MapCoordinate cityLocation = CityOf(map.Players.GetPlayers(hero.Player)).MapCoordinate;
        MapCoordinate quiet = QuietLocation(map);
        TokenExecutor executor = map.TokenManager.TokenExecutor;
        executor.HoldTokenControl = true;
        executor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(hero.Player));
        List<string> charged = [];
        List<string> wrong = [];
        map.SynchronizeBegin();
        // An active Spell Ward refuses other spells, so it comes last.
        IEnumerable<Spell> spells = CatalogSequence.Forward(session.Engine.GamePack.SpellControl.RegisteredSpells)
            .Select(static row => row.Entry)
            .OfType<Spell>()
            .Where(static spell => spell.SpellControlTypes.Contains(SpellControlTypes.Global))
            .OrderBy(static spell => spell is SpellWard);
        foreach (Spell spell in spells)
        {
            typeof(Spell).GetProperty(nameof(Spell.BaseManaCost))!.SetValue(spell, value: Price);
            Array.Clear(map.GlobalMagicControl.DoubleSphereManaCount);
            map.GlobalMagicControl.IncrementDoubleSphereManaCount(spell.MagicSphere);
            magic.SetMana(1_000);
            hero.SetCastingPoints(hero.GetCastingPointsMax());
            int pointsBefore = hero.CastingPoints;
            _ = spell switch
            {
                GlobalTargetSpell target => target.TargetSelected(hero, location.X, location.Y, mapLevel: location.MapLevel),
                CityTargetSpell cityTarget => cityTarget.TargetSelected(hero, cityLocation.X, cityLocation.Y, mapLevel: cityLocation.MapLevel),
                CosmagicSurgery => CastSurgery(hero),
                UnitSpell unitSpell => CastAt(unitSpell, hero),
                StormSpell storm => storm.ExecuteStormSpell(hero, quiet.X, quiet.Y, mapLevel: quiet.MapLevel),
                Disjunction => CastDisjunction(hero),
                _ => spell.Activate(hero),
            };
            int expected = emulatesOriginalBugs && spell is not UnitSpell or CosmagicSurgery ? Price : 2 * Price;
            int? agreed = tokens.GetCount() == 0 ? null : ((SpellTokenEvent)tokens[0]).EventMana;
            session.DrainPlayer(hero.Player!.Value);
            int mana = 1_000 - magic.Mana;
            int points = pointsBefore - hero.CastingPoints;
            output.WriteLine($"{spell.GetType().Name}: event {agreed}, mana {mana}, points {points}");
            if (points != 0)
            {
                charged.Add(spell.GetType().Name);
            }

            // A spell without a target charges nothing. Disjunction also takes the mana of its chance.
            if ((agreed ?? expected) != expected || (points != 0 && points != expected) || (spell is Disjunction ? mana < points : mana != points))
            {
                wrong.Add($"{spell.GetType().Name} event {agreed} mana {mana} points {points}");
            }
        }

        map.SynchronizeEnd();
        Assert.Empty(wrong);
        Assert.True(charged.Count >= 60, userMessage: $"{charged.Count} spells.");
        string[] ownCharges = [nameof(CosmagicSurgery), nameof(Crusade), nameof(Disjunction), nameof(FireBarrier), nameof(LevelTerrain), nameof(Rejuvenate), nameof(SmokeCloudSpell), nameof(SummonBoar), nameof(Tornado), nameof(Vortex), nameof(WarpParty), nameof(Watcher), nameof(WaterMastery)];
        Assert.All(ownCharges, name => Assert.Contains(name, collection: charged));
    }

    // A computer hero on the world map that lacks one point prepares the spell, as the hero of a player does. The
    // original casts it at once for the normal price.
    [InstalledManifestTheory(playedSave: true)]
    [InlineData(false)]
    [InlineData(true)]
    public void AComputerHeroOnTheWorldMapPreparesASpellThatItCannotPayAtOnce(bool emulatesOriginalBugs)
    {
        const int Price = 4;
        using EmulatedOriginalBugs emulation = new(emulatesOriginalBugs);
        using InvariantFlowTests.InstalledSession session = new();
        StrategicMap map = session.Map;
        Hero hero = map.UnitControl.Units.OfType<Hero>().First(static hero => hero.Owner is Army && hero.GetCastingPointsMax() >= 2 * Price);
        PlayerMagicControl magic = map.Players.GetPlayers(hero.Player).MagicControl;
        GlobalEnchantmentSpell spell = session.Engine.GamePack.SpellControl.GetSpell<GlobalEnchantmentSpell>(SpellId.EnchantedRoads);
        typeof(Spell).GetProperty(nameof(Spell.BaseManaCost))!.SetValue(spell, value: Price);
        typeof(GlobalEnchantmentSpell).GetProperty(nameof(GlobalEnchantmentSpell.AIBasePriority))!.SetValue(spell, value: 1);
        Array.Clear(map.GlobalMagicControl.DoubleSphereManaCount);
        map.GlobalMagicControl.IncrementDoubleSphereManaCount(spell.MagicSphere);
        magic.SetMana(1_000);
        hero.SetCastingPoints((2 * Price) - 1);
        TokenExecutor executor = map.TokenManager.TokenExecutor;
        executor.HoldTokenControl = true;
        executor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(hero.Player));
        map.SynchronizeBegin();

        bool isTaken = spell.AIExecuteCastSpellAction(hero);
        session.DrainPlayer(hero.Player!.Value);
        map.SynchronizeEnd();

        Assert.True(isTaken);
        Assert.Equal(emulatesOriginalBugs ? null : spell.SpellId, hero.CastingSpellId);
        Assert.Equal(emulatesOriginalBugs ? 1_000 - Price : 1_000 - (2 * Price), actual: magic.Mana);
        Assert.Equal(emulatesOriginalBugs ? Price - 1 : 0, actual: hero.CastingPoints);
        Assert.Equal(emulatesOriginalBugs ? 0 : (2 * Price) - 1, actual: hero.CastingManaValue);
    }

    private static bool CastAt(UnitSpell spell, Hero hero)
    {
        using UnitUserList targets = new(null) { Holder = hero.GetEngine() };
        _ = targets.AddUnit(hero);
        return spell.CastSpell(hero, targets);
    }

    private static bool CastSurgery(Hero hero)
    {
        using CosmagicSurgerySpellCaster caster = new(null) { Holder = hero.GetEngine(), CasterSourceId = hero.UnitId, CasterSpellId = SpellId.CosmagicSurgery, TargetUnitId = hero.UnitId };
        return caster.Cast();
    }

    // An enchantment that the test cast before is the target. It goes to an opponent first.
    private static bool CastDisjunction(Hero hero)
    {
        GlobalEnchantment target = hero.GetEngine().StrategicMap.GlobalMagicControl.Enchantments.GetEnchantments(0);
        target.PlayerIndex = hero.Player == PlayerId.Player1 ? PlayerId.Player2 : PlayerId.Player1;
        using DisjunctionSpellCaster caster = new(null) { Holder = hero.GetEngine(), CasterSourceId = hero.UnitId, CasterSpellId = SpellId.Disjunction, EnchantmentId = target.EnchantmentId };
        return caster.Cast();
    }

    // A hex with no army near it. A storm on the hero can kill it.
    private static MapCoordinate QuietLocation(StrategicMap map)
    {
        MapLevel level = map.MapContainer.MapLevels[0];
        for (int x = 4; x < level.Width - 4; x++)
        {
            for (int y = 4; y < level.Height - 4; y++)
            {
                if (!map.UnitControl.Units.Any(troop => troop.Owner is Army && troop.GetLocation() is { MapLevel: 0 } location && HexGeometry.DeltaHexToRadius(x, y, location.X, location.Y) < 6))
                {
                    return new MapCoordinate((sbyte)x, (sbyte)y, 0);
                }
            }
        }

        throw new InvalidOperationException("The map has no quiet hex.");
    }

    private static City CityOf(Player player) => player.Structures.OfType<City>().First(static city => city.Owner is not null);

    // A caster that knows one spell of a doubled sphere, with its doubled points and the given difference.
    private static (Hero Hero, Spell Known) PreparedHero(SiegeBattleTests.Siege siege, int missingPoints)
    {
        Hero hero = siege.SpellOnlyHero();
        Spell known = siege.Map.GetEngine().GamePack.SpellControl[SpellId.FromInt32(siege.Map.Players.GetPlayers(hero.Player).MagicControl.Spells[0])];
        Array.Clear(siege.Map.GlobalMagicControl.DoubleSphereManaCount);
        siege.Map.GlobalMagicControl.IncrementDoubleSphereManaCount(known.MagicSphere);
        hero.SetCastingPoints((2 * known.BaseManaCost) + missingPoints);
        return (hero, known);
    }

    private static SiegeBattleTests.SiegeOutcome AttackWith(SiegeBattleTests.Siege siege, Hero hero)
    {
        Unit friend = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.StrongestFirst);
        Unit defender = siege.NewUnit(SiegeBattleTests.IsMeleeOnly, preference: SiegeBattleTests.StrongestFirst);
        return siege.Attack([hero, friend], defender, melee: friend, shooter: null);
    }

    // Three hexes from the caster and outside the wall, so every spell reaches it.
    private static void MoveEnemyNextToCaster(CombatMap combat)
    {
        (TacticalBattleUnit caster, _, TacticalBattleUnit enemy) = Participants(combat);
        MapLevel level = combat.MapContainer.MapLevels[0];
        TacticalBattleUnitHexSprite sprite = caster.UnitHexSprite;
        for (int x = Math.Max(0, val2: sprite.HexX - 3); x <= Math.Min(level.Width - 1, val2: sprite.HexX + 3); x++)
        {
            for (int y = Math.Max(0, val2: sprite.HexY - 3); y <= Math.Min(level.Height - 1, val2: sprite.HexY + 3); y++)
            {
                if (level.GetField(x, y).GetPlayer() is null && HexGeometry.DeltaHexToRadius(x, y, sprite.HexX, sprite.HexY) == 3)
                {
                    enemy.UnitHexSprite.SetOwner(level.GetField(x, y));
                    return;
                }
            }
        }

        throw new InvalidOperationException("No free hex near the caster.");
    }

    private static Hero Caster(CombatMap combat) => (Hero)Participants(combat).Caster.Troop;

    private static (TacticalBattleUnit Caster, TacticalBattleUnit Friend, TacticalBattleUnit Enemy) Participants(CombatMap combat)
    {
        List<TacticalBattleUnit> units = [];
        for (int i = 0; i < combat.Combat.CombatData.GetCount(); i++)
        {
            if (combat.Combat.CombatData.GetObjects(i) is TacticalBattleUnit unit)
            {
                units.Add(unit);
            }
        }

        TacticalBattleUnit caster = units.Single(static unit => unit.Troop is Hero);
        return (caster, units.Single(unit => unit != caster && unit.Side == caster.Side), units.Single(unit => unit.Side != caster.Side));
    }

    // The original refuses this attack at the wall, so its behavior starts with the first frame of the battle.
    private sealed class BattleEmulation(bool isOn) : IDisposable
    {
        private EmulatedOriginalBugs? _emulation;

        public bool StartOnce()
        {
            if (_emulation is not null)
            {
                return false;
            }

            _emulation = new EmulatedOriginalBugs(isOn);
            return true;
        }

        public void Dispose() => _emulation?.Dispose();
    }

    private static SpellBook LoadBook(UIContext ui)
    {
        LayoutSession session = new();
        _ = ui.Load(session, module: new UIGraphics());
        _ = ui.Load(session, module: new UIFonts());
        _ = ui.Load(session, module: new General(ui));
        _ = ui.Load(session, module: new MagicWindow(ui));
        return ui.Load(session, module: new SpellBook(ui));
    }
}
