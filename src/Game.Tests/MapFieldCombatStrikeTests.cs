using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

// Issue 349 P5: pins all 19 converted MapField combat ids across groups M10 (combat strikes) and
// M11 (combat effects), including StrikeReach data on abilities and spells, CombatStrike
// cross-field Tremors sound carry, CityWall wooden vs stone guards, CombatTerrain decoration
// guards, TacticalBattleUnitHexSprite Shake/StopShaking, and TacticalBattleCorpseHexSprite
// resurrection guards.
[Collection("Engine")]
[EngineState]
public sealed class MapFieldCombatStrikeTests
{
    private sealed class RecordingStrikeTarget(int priority, bool setSoundPlayed = false) : HexSprite(null!), ICombatStrikeTarget
    {
        public int AbilityStrikeCalls { get; private set; }
        public int SpellStrikeCalls { get; private set; }
        public int FireDamageCalls { get; private set; }
        public Ability? LastAbility { get; private set; }
        public Spell? LastSpell { get; private set; }
        public bool? SawSoundPlayedBeforeCall { get; private set; }
        public int LastHexNumber { get; private set; } = -1;

        public override int GetShowPriority() => priority;

        public void TakeAbilityStrike(Ability ability, CombatStrike strike, MapFieldVisit visit)
        {
            AbilityStrikeCalls++;
            LastAbility = ability;
            LastHexNumber = visit.HexNumber;
            SawSoundPlayedBeforeCall = strike.SoundPlayed;
        }

        public void TakeSpellStrike(Spell spell, CombatStrike strike, MapFieldVisit visit)
        {
            SpellStrikeCalls++;
            LastSpell = spell;
            LastHexNumber = visit.HexNumber;
            SawSoundPlayedBeforeCall = strike.SoundPlayed;
            if (setSoundPlayed && strike.SingleImpactSound)
            {
                strike.SoundPlayed = true;
            }
        }

        public void TakeFireDamage(MapFieldVisit visit)
        {
            FireDamageCalls++;
            LastHexNumber = visit.HexNumber;
        }
    }

    private static MapField CreateField() => new(null) { Holder = EngineFixture.Engine };

    // Registers the ten combat strike spells in the fixture's SpellControl as GameClasses.cs does,
    // and unregisters them at the end of the scope. The fixture engine does not run
    // GameClasses.Register.
    private sealed class CombatSpellRegistration : IDisposable
    {
        private readonly SpellControl _control = EngineFixture.Engine.GamePack.SpellControl;
        private readonly List<Spell> _spells;
        private readonly ConstructionUndo _undo = new();

        public CombatSpellRegistration()
        {
            GameEngine engine = EngineFixture.Engine;
            _spells =
            [
                new DiseaseCloud(null!, holder: engine),
                new ColdBreath(null!, holder: engine),
                new Tremors(null!, holder: engine),
                new CallFlames(null!, holder: engine),
                new FireBreath(null!, holder: engine),
                new GreatHail(null!, holder: engine),
                new FireBall(null!, holder: engine),
                new FrostBeams(null!, holder: engine),
                new Shockwave(null!, holder: engine),
                new SacrificialFlame(null!, holder: engine),
            ];
            try
            {
                foreach (Spell spell in _spells)
                {
                    _control.RegisterSpell(spell);
                    _undo.Keep(() => _control.UnregisterSpell(spell));
                }
            }
            catch
            {
                ConstructionUndo.Call(_undo.Dispose);
                throw;
            }
        }

        public Spell Resolve(SpellId spellId)
        {
            Spell? spell = _control[spellId];
            Assert.NotNull(spell);
            return spell;
        }

        public void Dispose() => _undo.Dispose();
    }

    [Fact]
    public void StrikeReachMatrixMatchesAllCombatAbilitiesAndSpells()
    {
        AbilityControl abilities = EngineFixture.Engine.GamePack.AbilityControl;

        // Ability StrikeReach matrix.
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.SelfDestruct).StrikeReach);
        Assert.Equal(
            StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.HurlBoulder).StrikeReach);
        Assert.Equal(
            StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.FireCannon).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.WoodenWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.CallFlames).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.FireBreath).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.Structures | StrikeTargets.Terrain,
            abilities.GetAbility<Ability>(AbilityId.FlameThrowing).StrikeReach);
        Assert.Equal(StrikeTargets.Units, abilities.GetAbility<Ability>(AbilityId.ColdBreath).StrikeReach);
        Assert.Equal(StrikeTargets.Units, abilities.GetAbility<Ability>(AbilityId.BlackBreath).StrikeReach);
        Assert.Equal(StrikeTargets.Units, abilities.GetAbility<Ability>(AbilityId.DivineBreath).StrikeReach);
        Assert.Equal(StrikeTargets.Units, abilities.GetAbility<Ability>(AbilityId.GasBreath).StrikeReach);

        // Spell StrikeReach matrix, resolved through SpellControl as the senders resolve it. The
        // registration follows GameClasses.cs.
        using CombatSpellRegistration registration = new();
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.Fireball).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.GreatHail).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.ShockWave).StrikeReach);
        Assert.Equal(
            StrikeTargets.GroundUnits | StrikeTargets.AllWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.Tremors).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.WoodenWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.CallFlames).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.WoodenWalls | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.SacrificialFlame).StrikeReach);
        Assert.Equal(StrikeTargets.Units, registration.Resolve(SpellId.DiseaseCloud).StrikeReach);
        Assert.Equal(StrikeTargets.Units, registration.Resolve(SpellId.FrostBeam).StrikeReach);
        Assert.Equal(StrikeTargets.Units, registration.Resolve(SpellId.ColdBreath).StrikeReach);
        Assert.Equal(
            StrikeTargets.Units | StrikeTargets.Structures | StrikeTargets.Terrain,
            registration.Resolve(SpellId.FireBreath).StrikeReach);
    }

    // The ability strike send (0x31012) runs for the case labels FlameThrowing (30) and FireBreath to
    // GasBreath (86 to 90) in CombatAbilityRangedTokenEvent.Execute. Every unit there took the strike
    // in the old receiver, so every ability that reaches the send has to reach units.
    [Fact]
    public void EveryBreathAbilityAtTheStrikeSendReachesUnits()
    {
        AbilityControl abilities = EngineFixture.Engine.GamePack.AbilityControl;
        int[] abilityValues = [AbilityId.Values.FlameThrowing, .. Enumerable.Range(start: AbilityId.Values.FireBreath, count: AbilityId.Values.GasBreath - AbilityId.Values.FireBreath + 1)];
        Assert.Equal([30, 86, 87, 88, 89, 90], abilityValues);
        foreach (int abilityValue in abilityValues)
        {
            Ability? ability = abilities[AbilityId.FromInt32(abilityValue)];
            Assert.NotNull(ability);
            Assert.True(ability.StrikeReach.HasFlag(StrikeTargets.Units), userMessage: $"Ability {abilityValue} lacks Units");
        }
    }

    // The spell strike send (0x31013) runs for every spell whose TacticalTables.SpellTypes entry is a
    // breath. Every unit there took the strike in the old receiver, so every such spell has to reach
    // units.
    [Fact]
    public void EveryBreathSpellAtTheStrikeSendReachesUnits()
    {
        using CombatSpellRegistration registration = new();
        List<int> breathSpellValues = [];
        for (int spellValue = 0; spellValue < TacticalTables.SpellTypes.Length; spellValue++)
        {
            if (TacticalTables.SpellTypes[spellValue] == BattleEffectType.Breath)
            {
                breathSpellValues.Add(spellValue);
            }
        }

        Assert.Equal([SpellId.ColdBreath.Value, SpellId.FireBreath.Value], breathSpellValues);
        foreach (int spellValue in breathSpellValues)
        {
            Spell spell = registration.Resolve(SpellId.FromInt32(spellValue));
            Assert.True(spell.StrikeReach.HasFlag(StrikeTargets.Units), userMessage: $"Spell {spellValue} lacks Units");
        }
    }

    [Fact]
    public void VisitCombatStrikeCarriesTremorsSoundFlagAcrossFields()
    {
        MapField firstField = CreateField();
        MapField secondField = CreateField();
        RecordingStrikeTarget firstTarget = new(priority: 1, setSoundPlayed: true);
        RecordingStrikeTarget secondTarget = new(priority: 1, setSoundPlayed: false);
        _ = firstField.AddHexSprite(firstTarget, hexNumber: 0);
        _ = secondField.AddHexSprite(secondTarget, hexNumber: 0);

        using CombatSpellRegistration registration = new();
        Spell tremors = registration.Resolve(SpellId.Tremors);
        TacticalBattleUnit attacker = new(null) { Holder = EngineFixture.Engine };
        CombatStrike strike = new(attacker, singleImpactSound: true);

        Assert.False(strike.SoundPlayed);
        firstField.Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(tremors, strike: strike, visit: visit));
        Assert.Equal(1, firstTarget.SpellStrikeCalls);
        Assert.False(firstTarget.SawSoundPlayedBeforeCall);
        Assert.True(strike.SoundPlayed);

        secondField.Visit<ICombatStrikeTarget>((target, visit) => target.TakeSpellStrike(tremors, strike: strike, visit: visit));
        Assert.Equal(1, secondTarget.SpellStrikeCalls);
        Assert.True(secondTarget.SawSoundPlayedBeforeCall);
        Assert.Same(tremors, secondTarget.LastSpell);
    }

    [Fact]
    public void TakeFireDamageAndAbilityStrikeVisitAllTargetsOnField()
    {
        MapField field = CreateField();
        RecordingStrikeTarget first = new(priority: 1);
        RecordingStrikeTarget second = new(priority: 2);
        _ = field.AddHexSprite(first, hexNumber: 0);
        _ = field.AddHexSprite(second, hexNumber: 3);

        Ability hurlBoulder = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.HurlBoulder);
        TacticalBattleUnit attacker = new(null) { Holder = EngineFixture.Engine };
        CombatStrike strike = new(attacker);

        field.Visit<ICombatStrikeTarget>((target, visit) => target.TakeAbilityStrike(hurlBoulder, strike: strike, visit: visit));
        field.Visit<ICombatStrikeTarget>(static (target, visit) => target.TakeFireDamage(visit));

        Assert.Equal(1, first.AbilityStrikeCalls);
        Assert.Equal(1, second.AbilityStrikeCalls);
        Assert.Equal(1, first.FireDamageCalls);
        Assert.Equal(1, second.FireDamageCalls);
        Assert.Equal(0, first.LastHexNumber);
        Assert.Equal(3, second.LastHexNumber);
        Assert.Same(hurlBoulder, first.LastAbility);
    }

    [Fact]
    public void CityWallRespectsWoodenVersusStoneWallStrikeReachAndFireDamage()
    {
        MapField field = CreateField();
        CityWall stoneWall = new(null) { Holder = EngineFixture.Engine };
        CityWall woodenWall = new(null) { Holder = EngineFixture.Engine };
        typeof(CityWall).GetProperty(nameof(CityWall.WallType))!.SetValue(stoneWall, value: 2);
        typeof(CityWall).GetProperty(nameof(CityWall.WallType))!.SetValue(woodenWall, value: 1);
        stoneWall.SetHitPoints(50);
        woodenWall.SetHitPoints(50);

        using CombatSpellRegistration registration = new();
        Spell callFlames = registration.Resolve(SpellId.CallFlames);
        Spell sacrificialFlame = registration.Resolve(SpellId.SacrificialFlame);
        Spell diseaseCloud = registration.Resolve(SpellId.DiseaseCloud);
        Ability callFlamesAbility = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.CallFlames);
        Ability fireBreathAbility = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.FireBreath);
        TacticalBattleUnit attacker = new(null) { Holder = EngineFixture.Engine };
        CombatStrike strike = new(attacker);

        MapFieldVisit centerVisit = new(field, HexNumber: 0);
        MapFieldVisit outerVisit = new(field, HexNumber: 1);

        // Stone wall skips CallFlames, SacrificialFlame, DiseaseCloud, FireBreath, and fire damage.
        stoneWall.TakeSpellStrike(callFlames, strike: strike, visit: centerVisit);
        stoneWall.TakeSpellStrike(sacrificialFlame, strike: strike, visit: centerVisit);
        stoneWall.TakeSpellStrike(diseaseCloud, strike: strike, visit: centerVisit);
        stoneWall.TakeAbilityStrike(callFlamesAbility, strike: strike, visit: centerVisit);
        stoneWall.TakeAbilityStrike(fireBreathAbility, strike: strike, visit: centerVisit);
        stoneWall.TakeFireDamage(centerVisit);
        Assert.Equal(50, stoneWall.HitPoints);

        // Wooden wall skips non-center hexes and unit-only spells.
        woodenWall.TakeSpellStrike(diseaseCloud, strike: strike, visit: centerVisit);
        woodenWall.TakeFireDamage(outerVisit);
        Assert.Equal(50, woodenWall.HitPoints);
    }

    [Fact]
    public void CombatStructureAndCombatTerrainRespectStrikeReachAndGuards()
    {
        MapField field = CreateField();
        CombatStructure structure = new(null) { Holder = EngineFixture.Engine };
        structure.SetHitPoints(40);
        TacticalBattleUnit attacker = new(null) { Holder = EngineFixture.Engine };
        CombatStrike strike = new(attacker);

        using CombatSpellRegistration registration = new();
        Spell coldBreath = registration.Resolve(SpellId.ColdBreath);
        Spell diseaseCloud = registration.Resolve(SpellId.DiseaseCloud);
        Ability coldBreathAbility = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.ColdBreath);

        // Unit-only strikes and non-center hexes leave CombatStructure untouched.
        structure.TakeSpellStrike(coldBreath, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        structure.TakeSpellStrike(diseaseCloud, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        structure.TakeAbilityStrike(coldBreathAbility, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        structure.TakeFireDamage(new MapFieldVisit(field, HexNumber: 1));
        Assert.Equal(40, structure.HitPoints);

        // CombatTerrain skips non-center hexes and unit-only strikes without throwing.
        CombatTerrain terrain = new(null!) { Holder = EngineFixture.Engine };
        terrain.TakeSpellStrike(coldBreath, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        terrain.TakeAbilityStrike(coldBreathAbility, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        terrain.TakeFireDamage(new MapFieldVisit(field, HexNumber: 1));
    }

    [Fact]
    public void TacticalBattleUnitHexSpriteShakeAndStopShakingRespectCenterHex()
    {
        MapField field = CreateField();
        TacticalBattleUnitHexSprite unitSprite = new(null) { Holder = EngineFixture.Engine };
        _ = field.AddHexSprite(unitSprite, hexNumber: 0);

        // Non-center visit leaves offsets unchanged.
        unitSprite.OffsetX = 7;
        unitSprite.OffsetY = -5;
        unitSprite.Shake(3, visit: new MapFieldVisit(field, HexNumber: 1));
        Assert.Equal(7, unitSprite.OffsetX);
        Assert.Equal(-5, unitSprite.OffsetY);
        unitSprite.StopShaking(new MapFieldVisit(field, HexNumber: 1));
        Assert.Equal(7, unitSprite.OffsetX);
        Assert.Equal(-5, unitSprite.OffsetY);

        // Center visit updates offsets within [-amplitude, +amplitude] and StopShaking resets to 0.
        field.Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.Shake(3, visit: visit));
        Assert.InRange(unitSprite.OffsetX, low: -3, high: 3);
        Assert.InRange(unitSprite.OffsetY, low: -3, high: 3);

        field.Visit<TacticalBattleUnitHexSprite>(static (unit, visit) => unit.StopShaking(visit));
        Assert.Equal(0, unitSprite.OffsetX);
        Assert.Equal(0, unitSprite.OffsetY);

        // HurlBoulder and FireCannon skip units (no Units or GroundUnits flag), and TakeFireDamage is a no-op.
        Ability hurlBoulder = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.HurlBoulder);
        Ability fireCannon = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<Ability>(AbilityId.FireCannon);
        TacticalBattleUnit attacker = new(null) { Holder = EngineFixture.Engine };
        CombatStrike strike = new(attacker);
        unitSprite.TakeAbilityStrike(hurlBoulder, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        unitSprite.TakeAbilityStrike(fireCannon, strike: strike, visit: new MapFieldVisit(field, HexNumber: 0));
        ((ICombatStrikeTarget)unitSprite).TakeFireDamage(new MapFieldVisit(field, HexNumber: 0));
    }

    [Fact]
    public void TacticalBattleCorpseHexSpriteResurrectionRespectsNullUnitAndHexZeroGuards()
    {
        MapField field = CreateField();
        TacticalBattleCorpseHexSprite corpse = new(null!) { Holder = EngineFixture.Engine };
        TacticalBattleUnit caster = new(null) { Holder = EngineFixture.Engine };

        // Null Unit is a safe no-op on both BeginResurrection and EndResurrection.
        corpse.BeginResurrection(SpellId.AnimateDead, visit: new MapFieldVisit(field, HexNumber: 0));
        corpse.EndResurrection(caster, spellId: SpellId.AnimateDead, visit: new MapFieldVisit(field, HexNumber: 0));

        // Non-zero HexNumber with a live Unit is also a safe no-op.
        corpse.Unit = new TacticalBattleUnit(null) { Holder = EngineFixture.Engine };
        corpse.BeginResurrection(SpellId.RecallSpirits, visit: new MapFieldVisit(field, HexNumber: 1));
        corpse.EndResurrection(caster, spellId: SpellId.RecallSpirits, visit: new MapFieldVisit(field, HexNumber: 1));
    }
}
