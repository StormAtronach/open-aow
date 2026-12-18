using Aow.Game.Draw.Images;
using Aow.Game.Magic.Spells;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Headless;

namespace Aow.Game.Tests;

// Proves that the headless host boundary refuses unregistered spell ids passed through the real
// CLI argument parser before any player spell list or replay state is touched.
[Collection("Engine")]
[EngineState]
public sealed class HeadlessSpellBoundaryTests
{
    [Fact]
    public void UnregisteredGlobalSpellParsedFromArgumentsIsRefusedBeforeTouchingPlayerSpells()
    {
        HostRequest request = HostRequest.Parse(["--game-root", "game", "--load", "save.oasg", "--turns", "1", "--out", "out", "--global-spell", "500"]);

        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        Flood registeredSpell = new(null, holder: EngineFixture.Engine);
        pack.SpellControl.RegisterSpell(registeredSpell);

        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            Player player = map.Players.GetPlayers(1) ?? throw new InvalidOperationException("player 1 is missing");
            DirectedInputs inputs = new(map, items: false, spell: request.GlobalSpell, dispel: request.Dispel, endEnchantment: null!, leaderAttack: null, captureLocations: 0);

            InvalidOperationException initialError = Assert.Throws<InvalidOperationException>(inputs.Initial);
            Assert.Contains("--global-spell spell 500 is not registered", initialError.Message);
            Assert.Empty(player.MagicControl.Spells);

            InvalidOperationException replayError = Assert.Throws<InvalidOperationException>(() => inputs.PrepareReplay());
            Assert.Contains("--global-spell spell 500 is not registered", replayError.Message);
            Assert.Empty(player.MagicControl.Spells);
        }
        finally
        {
            map.Dispose();
        }
    }

    [Fact]
    public void UnregisteredDispelParsedFromArgumentsIsRefused()
    {
        HostRequest request = HostRequest.Parse(["--game-root", "game", "--load", "save.oasg", "--turns", "1", "--out", "out", "--dispel", "51"]);

        using ImageLibraryManager imageLibraryManager = new(null);
        GamePack pack = EngineFixture.CreateGamePack(imageLibraryManager);
        using IDisposable packScope = EngineFixture.UsePack(pack);

        StrategicMap map = new(null, holder: EngineFixture.Engine);
        using IDisposable mapScope = EngineFixture.UseMap(map);
        try
        {
            DirectedInputs inputs = new(map, items: false, spell: request.GlobalSpell, dispel: request.Dispel, endEnchantment: null!, leaderAttack: null, captureLocations: 0);

            InvalidOperationException initialError = Assert.Throws<InvalidOperationException>(inputs.Initial);
            Assert.Contains("--dispel spell 51 is not registered", initialError.Message);

            InvalidOperationException replayError = Assert.Throws<InvalidOperationException>(() => inputs.PrepareReplay());
            Assert.Contains("--dispel spell 51 is not registered", replayError.Message);
        }
        finally
        {
            map.Dispose();
        }
    }
}
