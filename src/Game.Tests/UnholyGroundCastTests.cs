using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Commands;
using Aow.Game.Draw.Images;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Game.World.Terrain;

namespace Aow.Game.Tests;

/// <summary>
/// Evil Woods turns the target hex and its six neighbours into unholy ground (UnHolyG.pas:293).
/// The walk over those hexes once read a copy of the walk record that never advanced, so the cast
/// never returned and the game froze.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class UnholyGroundCastTests
{
    private const int Side = 7;
    private const int TargetX = 3;
    private const int TargetY = 3;

    [Fact]
    public void EvilWoodsCoversTheTargetHexAndItsNeighbours()
    {
        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        StrategicMap map = new(null, holder: EngineFixture.Engine);
        MapContainer container = new(null) { Holder = EngineFixture.Engine, Map = map };
        MapLevel level = new(container);
        level.CreateMapFieldList(Side, Side);
        container.Width = Side;
        container.Height = Side;
        container.LevelCount = 1;
        map.MapContainer = container;
        IEngineAttachment.WalkAttachToEngine(level, engine: EngineFixture.Engine);

        using IDisposable mapScope = EngineFixture.UseMap(map);

        // The fixture engine does not run GameClasses.Register, which registers these classes.
        EngineClass[] groundClasses = [EngineClass.Of<UnholyGround>(), EngineClass.Of<UnholyGround.Resource>()];
        EngineFixture.Engine.RegisterEngineClasses(groundClasses);
        try
        {
            for (int x = 0; x < Side; x++)
            {
                for (int y = 0; y < Side; y++)
                {
                    level.GetField(x, y).SetTerrain(TerrainType.Grass);
                }
            }

            UnholyGroundSpell spell = new(null, holder: EngineFixture.Engine);
            pack.SpellControl.RegisterSpell(spell);
            _ = spell.CastImages.Add(new ImageSequence(spell.CastImages));

            UnholyGround.Resource resource = new(null!) { Holder = EngineFixture.Engine };
            resource.TerrainList.SetTerrain(0, value: (int)TerrainType.Grass);
            _ = pack.MapObjectResourceList.AddChild(resource);
            IEngineAttachment.WalkAttachToEngine(resource, engine: EngineFixture.Engine);

            // Unholy ground takes the terrain under it and needs an image for that terrain to stay
            // placed. The images come after the attachment, which would link them to a library.
            resource.ImageSequenceList = new ImageSequenceList(null, imageLibrary: null);
            resource.ImageSequenceList.SetImageSequence((int)TerrainType.Grass, value: new ImageSequence(null));

            using Troop caster = new(null) { Holder = EngineFixture.Engine };
            caster.SetPlayer(PlayerId.Player1);

            using UnholyGroundSpellTokenEvent tokenEvent = new(null) { Holder = EngineFixture.Engine };
            tokenEvent.Initialize(spell.SpellId, playerIndex: PlayerId.Player1, sourceId: caster.UnitId, mana: spell.BaseManaCost);
            tokenEvent.SetLocation(TargetX, TargetY, layer: 0);

            // The cast runs on its own thread so that a walk that never ends fails the test
            // instead of stopping the test run.
            Exception? castError = null;
            Thread castThread = new(() =>
            {
                try
                {
                    tokenEvent.CreateUnholyGround(caster);
                }
                catch (Exception error)
                {
                    castError = error;
                }
            })
            { IsBackground = true };
            castThread.Start();
            Assert.True(castThread.Join(TimeSpan.FromSeconds(10)), userMessage: "The Evil Woods cast did not return.");
            Assert.Null(castError);

            SortedSet<(int X, int Y)> expected = [];
            for (int hexNumber = 0; hexNumber < HexGeometry.RadiusToHexNumber(2); hexNumber++)
            {
                int x = 0;
                int y = 0;
                HexGeometry.CenterHexNumberToHex(TargetX, TargetY, hexNumber: hexNumber, newHexX: ref x, newHexY: ref y);
                _ = expected.Add((x, y));
            }

            List<UnholyGround> grounds = [];
            SortedSet<(int X, int Y)> covered = [];
            for (int x = 0; x < Side; x++)
            {
                for (int y = 0; y < Side; y++)
                {
                    if (level.GetField(x, y).FindOwnedChild(UnholyGround.ClassId) is UnholyGround ground)
                    {
                        grounds.Add(ground);
                        _ = covered.Add((x, y));
                    }
                }
            }

            Assert.Equal(7, expected.Count);
            Assert.Equal(expected, covered);
            Assert.All(grounds, ground =>
            {
                Assert.Equal(PlayerId.Player1, ground.Player);
                Assert.InRange(ground.Duration, low: 2, high: 4);
            });
        }
        finally
        {
            EngineFixture.Engine.UnregisterEngineClasses(groundClasses);
            map.Dispose();
        }
    }
}
