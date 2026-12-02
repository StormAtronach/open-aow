using Aow.Engine.Nodes;
using Aow.Game.Commands;
using Aow.Game.Draw.Images;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World;
using Aow.Game.World.Map;
using Aow.Game.World.Structures;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

// Pins the city enchantment dispel mana values from CitySpells.pas:586 and 663..761
// through the real CityEnchantmentSpell.ExecuteTokenEvent code path.
[Collection("Engine")]
[EngineState]
public sealed class CityEnchantmentDispelManaTests
{
    public static TheoryData<SpellId, CityEnchantmentId, int> CityEnchantmentDispelManaCases => new()
    {
        { SpellId.FountainOfLife, CityEnchantmentId.FountainOfLife, 50 },
        { SpellId.GoldRush, CityEnchantmentId.GoldRush, 25 },
        { SpellId.AntiMagicShell, CityEnchantmentId.AntiMagicShell, 100 },
        { SpellId.Warmonger, CityEnchantmentId.Warmonger, 50 },
    };

    [Theory]
    [MemberData(nameof(CityEnchantmentDispelManaCases))]
    public void ExecuteTokenEventActivatesCityEnchantmentWithExpectedDispelMana(
        SpellId spellId,
        CityEnchantmentId expectedEnchantmentId,
        int expectedDispelMana)
    {
        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        StrategicMap map = new(null, holder: EngineFixture.Engine)
        {
            SeatedPlayer = PlayerId.Player2,
        };
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(3, 3);
        container.Width = 3;
        container.Height = 3;
        container.LevelCount = 1;
        map.MapContainer = container;
        EngineMessage.InitializeMessage(out EngineMessage mapMessage, messageId: 0x2000_0008, sender: map);
        mapMessage.Payload = EngineFixture.Engine;
        level.MessageProc(ref mapMessage, sender: map);

        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            using Resource resource = new(null!) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: 1);
            EngineMessage.InitializeMessage(out EngineMessage resourceMessage, messageId: 0x2000_0008, sender: resource);
            resourceMessage.Payload = EngineFixture.Engine;
            resource.MessageProc(ref resourceMessage, sender: resource);

            City targetCity = new(null!, holder: EngineFixture.Engine);
            targetCity.SetResource(resource);
            MemberNames.Field(typeof(ImageLibraryTerrainMapObject), name: "TerrainType")!.SetValue(targetCity, value: (int)TerrainType.Grass);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexX")!.SetValue(targetCity, value: 1);
            MemberNames.Field(typeof(MultiHexMapObject), name: "StoredHexY")!.SetValue(targetCity, value: 1);
            MapField cityField = container.GetField(1, 1, level: 0);
            cityField.SetTerrain(TerrainType.Grass);
            targetCity.SetOwnerWithoutNotify(cityField);
            _ = cityField.AddHexSprite(targetCity, hexNumber: 0);
            cityField.UpdateMapField();
            targetCity.SetPlayer(PlayerId.Player1);

            CityEnchantmentSpell spell = CreateSpell(spellId);
            pack.SpellControl.RegisterSpell(spell);
            ImageSequence sequence = new(spell.CastImages);
            _ = spell.CastImages.Add(sequence);

            Assert.Equal(expectedDispelMana, spell.EnchantmentDispelMana);
            Assert.Equal(expectedEnchantmentId, spell.EnchantmentId);

            using Troop caster = new(null) { Holder = EngineFixture.Engine };
            caster.SetPlayer(PlayerId.Player1);
            Assert.NotNull(map.UnitControl);
            map.UnitControl.RegisterUnit(caster);

            using CityTargetSpellTokenEvent tokenEvent = spell.CreateTokenEvent();
            tokenEvent.Initialize(spell.SpellId, playerIndex: PlayerId.Player1, sourceId: caster.UnitId, mana: 0);
            tokenEvent.SetLocation(1, 1, level: 0);
            tokenEvent.TargetPlayer = PlayerId.Player1;
            Assert.Same(targetCity, tokenEvent.GetSelectedCity());

            _ = spell.ExecuteTokenEvent(tokenEvent, source: caster, executeCount: 0);

            Assert.NotNull(map.GlobalMagicControl);
            CityEnchantment? activated = null;
            for (int i = 0; i < map.GlobalMagicControl.Enchantments.Count; i++)
            {
                if (map.GlobalMagicControl.Enchantments.GetEnchantments(i) is CityEnchantment candidate
                    && candidate.CityEnchantmentId == expectedEnchantmentId)
                {
                    activated = candidate;
                    break;
                }
            }

            Assert.NotNull(activated);
            Assert.Equal(expectedDispelMana, activated.DispelMana);
            Assert.True(targetCity.Enchantments.Contains(expectedEnchantmentId.ToFlag()));
        }
        finally
        {
            map.Dispose();
        }
    }

    private static CityEnchantmentSpell CreateSpell(SpellId spellId) => spellId.Value switch
    {
        SpellId.Values.FountainOfLife => new FountainOfLife(null, holder: EngineFixture.Engine),
        SpellId.Values.GoldRush => new GoldRush(null!, holder: EngineFixture.Engine),
        SpellId.Values.AntiMagicShell => new AntiMagicShell(null, holder: EngineFixture.Engine),
        SpellId.Values.Warmonger => new Warmonger(null!, holder: EngineFixture.Engine),
        _ => throw new ArgumentOutOfRangeException(nameof(spellId), actualValue: spellId.Value, message: "Unexpected city enchantment spell id."),
    };
}
