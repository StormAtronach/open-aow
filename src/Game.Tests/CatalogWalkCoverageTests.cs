using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Coverage for two catalog walks the oracle and the frames layer do not enter.
[Collection("Engine")]
[EngineState]
public sealed class CatalogWalkCoverageTests
{
    [Fact]
    public void UpdatePlacesRacesOnTheResourceSlotsAndClearsAHole()
    {
        // CreateNewMap is the production caller of this walk. Its only settings leave the hex sprite
        // file name empty, and it then clears the game pack. This test runs the placement itself.
        GamePack pack = new(null, holder: EngineFixture.Engine);
        IDisposable packScope = EngineFixture.UsePack(pack);
        StrategicMap? map = null;
        IDisposable? mapScope = null;
        try
        {
            _ = new RaceResource(pack.RaceResources);
            RaceResource hole = new(pack.RaceResources);
            _ = new RaceResource(pack.RaceResources);
            hole.Dispose();

            map = new StrategicMap(null, holder: EngineFixture.Engine);
            mapScope = EngineFixture.UseMap(map);
            Race kept = new(map.Races) { RaceIndex = 0 };
            Race occupyingHole = new(map.Races);

            map.Races.Update();

            Assert.Same(kept, map.Races.GetRace(0));
            Assert.Equal(0, kept.RaceIndex);
            Assert.False(kept.Enabled);
            Assert.Null(map.Races.GetRace(1));
            Assert.True(occupyingHole.Owner is null);
            Race placed = map.Races.GetRace(2)!;
            Assert.NotNull(placed);
            Assert.Equal(2, placed.RaceIndex);
            Assert.True(placed.Enabled);
        }
        finally
        {
            mapScope?.Dispose();
            map?.Dispose();
            packScope.Dispose();
            pack.Dispose();
        }
    }

    [Fact]
    public void TheCheatPrefetchVisitsCombatSpellsInCatalogSlotOrder()
    {
        GamePack pack = new(null, holder: EngineFixture.Engine);
        IDisposable packScope = EngineFixture.UsePack(pack);
        StrategicMap? map = null;
        IDisposable? mapScope = null;
        FastBattle? battle = null;
        CombatUnit? source = null;
        Unit? troop = null;
        SpellCastingAbility? ability = null;
        try
        {
            List<int> visits = [];
            // Registration order is Bless, Fireball, Haste, DispelMagic. The combat rows in slot order are
            // DispelMagic, Bless, Fireball. The Haste id is registered with a global control type.
            pack.SpellControl.RegisterSpell(new VisitSpell(SpellId.Bless, visits, combat: true));
            pack.SpellControl.RegisterSpell(new VisitSpell(SpellId.Fireball, visits, combat: true));
            pack.SpellControl.RegisterSpell(new VisitSpell(SpellId.Haste, visits, combat: false));
            pack.SpellControl.RegisterSpell(new VisitSpell(SpellId.DispelMagic, visits, combat: true));

            map = new StrategicMap(null, holder: EngineFixture.Engine);
            mapScope = EngineFixture.UseMap(map);
            Player? caster = map.Players.GetPlayers(PlayerId.Player1);
            Assert.NotNull(caster);
            caster.PlayerType = PlayerType.Human;
            caster.MagicControl.CheatEnabled = true;

            battle = new FastBattle(null!) { Holder = EngineFixture.Engine };
            _ = new CombatPlayer(battle.CombatData.Players)
            {
                Holder = EngineFixture.Engine,
                Player = PlayerId.Player1.Value,
                SideIndex = (int)CombatSideIndex.Attacker,
            };
            source = new CombatUnit(battle.CombatData.CombatObjects)
            {
                Holder = EngineFixture.Engine,
                Combat = battle,
            };
            source.SetCombatPlayer(0);
            troop = new Unit(null) { Holder = EngineFixture.Engine };
            source.SetUnit(troop);

            ability = new SpellCastingAbility(null!, holder: EngineFixture.Engine);
            using FastBattleCommandList commands = new(source, combat: battle, side: battle.Sides[(int)CombatSideIndex.Attacker]);
            ability.FastBattlePrefetchCombatCommands(commands);

            Assert.Equal([SpellId.DispelMagic.Value, SpellId.Bless.Value, SpellId.Fireball.Value], visits);
            Assert.DoesNotContain(SpellId.Haste.Value, collection: visits);
        }
        finally
        {
            source?.SetUnit(null);
            if (troop is { IsDisposed: false })
            {
                troop.Dispose();
            }

            ability?.Dispose();
            battle?.Dispose();
            mapScope?.Dispose();
            map?.Dispose();
            packScope.Dispose();
            pack.Dispose();
        }
    }

    private sealed class VisitSpell : Spell
    {
        private readonly List<int> _visits;

        public VisitSpell(SpellId spellId, List<int> visits, bool combat)
            : base(null, holder: EngineFixture.Engine, spellId: spellId)
        {
            _visits = visits;
            if (combat)
            {
                SpellControlTypes = SpellControlTypes.Combat;
            }
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "The override keeps the command list from FastBattlePrefetchCombatCommands.")]
        public override void FastBattlePrefetchCombatCommands(FastBattleCommandList commands) => _visits.Add(SpellId.Value);
    }
}
