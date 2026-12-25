using Aow.Engine.Nodes;
using Aow.Game.Commands;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 679, docs/specs/deviations.md section 211: a city has no owner while armies of two players stand in it, and after
/// Animate Ruins until an army enters it. A city spell takes such a city as a target only when it works there.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class CitySpellWithoutOwnerTests
{
    public static TheoryData<SpellId, bool, bool> Cases => new()
    {
        { SpellId.Anarchy, false, false },
        { SpellId.TownQuake, false, true },
        { SpellId.AnimateRuins, false, false },
        { SpellId.AnimateRuins, true, true },
        { SpellId.TownGate, false, false },
        { SpellId.AntiMagicShell, false, false },
        { SpellId.FountainOfLife, false, false },
        { SpellId.GoldRush, false, false },
        { SpellId.Warmonger, false, false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void ACitySpellTakesACityWithoutAnOwnerOnlyWhenItWorks(SpellId spellId, bool isRazed, bool isTarget)
    {
        using CityScene scene = new(spellId);
        scene.City.SetPlayer(null);
        if (isRazed)
        {
            typeof(City).GetProperty(nameof(City.Mode))!.SetValue(scene.City, value: scene.City.Mode | City.Modes.Razed);
        }

        bool isValid = scene.Spell.ValidTargetCity(scene.Caster, targetCity: scene.City);
        if (isValid)
        {
            scene.StartCast();
        }

        Assert.Equal(isTarget, actual: isValid);
    }

    [Fact]
    public void AnarchyStillTakesTheCityOfAnotherPlayer()
    {
        using CityScene scene = new(SpellId.Anarchy);
        scene.City.SetPlayer(PlayerId.Player2);
        Assert.True(scene.Spell.ValidTargetCity(scene.Caster, targetCity: scene.City));
        int logCount = scene.Map.Players[PlayerId.Player2].EventLogbook.GetCount();
        scene.StartCast();
        Assert.Equal(logCount + 1, scene.Map.Players[PlayerId.Player2].EventLogbook.GetCount());
        scene.City.SetPlayer(PlayerId.Independent);
        Assert.False(scene.Spell.ValidTargetCity(scene.Caster, targetCity: scene.City));
    }

    private sealed class CityScene : IDisposable
    {
        private readonly ImageLibraryManager _imageLibraryManager = new(null);
        private readonly IDisposable _packScope;
        private readonly IDisposable _mapScope;
        private readonly Resource _resource = new(null) { Holder = EngineFixture.Engine };

        internal StrategicMap Map { get; }

        internal City City { get; }

        internal CityTargetSpell Spell { get; }

        internal Troop Caster { get; } = new(null) { Holder = EngineFixture.Engine };

        internal CityScene(SpellId spellId)
        {
            GamePack pack = EngineFixture.CreateGamePack(_imageLibraryManager);
            _packScope = EngineFixture.UsePack(pack);
            Map = new StrategicMap(null, holder: EngineFixture.Engine) { SeatedPlayer = PlayerId.Player1 };
            MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = Map };
            MapLevel level = new(container);
            level.CreateMapFieldList(3, 3);
            container.Width = 3;
            container.Height = 3;
            container.LevelCount = 1;
            Map.MapContainer = container;
            IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);
            _mapScope = EngineFixture.UseMap(Map);

            _resource.TerrainList.SetTerrain(0, value: 1);
            _resource.ImageSequenceList = new ImageSequenceList(null, imageLibrary: null);
            IEngineAttachment.WalkAttachToEngine(_resource, engine: EngineFixture.Engine);
            City = new City(null!, holder: EngineFixture.Engine);
            City.SetResource(_resource);
            MemberNames.Field(typeof(ImageLibraryTerrainMapObject), name: "TerrainType")!.SetValue(City, value: (int)TerrainType.Grass);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(City, value: 1);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(City, value: 1);
            MapField field = container.GetField(1, 1, level: 0);
            field.SetTerrain(TerrainType.Grass);
            City.SetOwnerWithoutNotify(field);
            _ = field.AddHexSprite(City, hexNumber: 0);
            field.UpdateMapField();

            Spell = CreateSpell(spellId);
            pack.SpellControl.RegisterSpell(Spell);
            _ = Spell.CastImages.Add(new ImageSequence(Spell.CastImages));
            Caster.SetPlayer(PlayerId.Player1);
            Map.UnitControl.RegisterUnit(Caster);
        }

        // The token executor catches a failure and shows a message. The test sees it.
        internal void StartCast()
        {
            using CityTargetSpellTokenEvent tokenEvent = Spell.CreateTokenEvent();
            Assert.True(Spell.SetupTokenEvent(tokenEvent, source: Caster, x: 1, y: 1, mapLevel: 0));
            Map.SynchronizeBegin();
            try
            {
                Assert.True(Spell.ExecuteTokenEvent(tokenEvent, source: Caster, executeCount: 0));
            }
            finally
            {
                Map.SynchronizeEnd();
            }
        }

        private static CityTargetSpell CreateSpell(SpellId spellId) => spellId.Value switch
        {
            SpellId.Values.Anarchy => new Anarchy(null, holder: EngineFixture.Engine),
            SpellId.Values.TownQuake => new TownQuake(null, holder: EngineFixture.Engine),
            SpellId.Values.AnimateRuins => new AnimateRuins(null, holder: EngineFixture.Engine),
            SpellId.Values.TownGate => new TownGate(null, holder: EngineFixture.Engine),
            SpellId.Values.FountainOfLife => new FountainOfLife(null, holder: EngineFixture.Engine),
            SpellId.Values.GoldRush => new GoldRush(null, holder: EngineFixture.Engine),
            SpellId.Values.AntiMagicShell => new AntiMagicShell(null, holder: EngineFixture.Engine),
            SpellId.Values.Warmonger => new Warmonger(null, holder: EngineFixture.Engine),
            _ => throw new ArgumentOutOfRangeException(nameof(spellId), actualValue: spellId.Value, message: "Not a city spell."),
        };

        public void Dispose()
        {
            _mapScope.Dispose();
            Map.Dispose();
            _resource.Dispose();
            _packScope.Dispose();
            _imageLibraryManager.Dispose();
        }
    }
}
