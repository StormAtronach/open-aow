using Aow.Game.Events;
using Aow.Game.Session;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

/// <summary>
/// The first turn of a play-by-email game has a map file and no save file yet. The end of the turn and the
/// exit then ask for the name of the save, and the dialog proposes the name of the e-mail game.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class PbemSaveDialogTests
{
    [Theory]
    [InlineData(true, "Autumn", "Autumn.asg")]
    [InlineData(true, "", "")]
    [InlineData(false, "Autumn", "Autumn.asg")]
    [InlineData(false, "", "")]
    public void AGameWithoutASaveFileAsksForItsName(bool endsTurn, string gameName, string proposedName)
    {
        using StrategicMap map = new(null, holder: EngineFixture.Engine) { FileName = "Valley.hsm" };
        using IDisposable scope = EngineFixture.UseMap(map);
        Player player = map.Players.GetPlayers(PlayerId.Player1)!;
        player.Status = PlayerStatus.Playing;
        player.PlayerType = PlayerType.Human;
        player.PbemSettings!.Status = PbemPlayerStatuses.Playing;
        player.PbemSettings.EmailGame!.Name = gameName;
        map.CurrentPlayer = PlayerId.Player1;
        List<SaveGameEventLog> asked = [];
        map.ExecutingEventLog += (_, e) => asked.Add(Assert.IsType<SaveGameEventLog>(e.Info.Log));
        PbemPlayerControl control = new(null) { Holder = EngineFixture.Engine };

        if (endsTurn)
        {
            control.EndTurn(PlayerId.Player1);
        }
        else
        {
            control.ExitGame(ExitGameMode.Exit, done: null);
        }

        SaveGameEventLog log = Assert.Single(asked);
        Assert.Equal(proposedName, log.DefaultName);
        Assert.EndsWith("EmailIn\\", log.Directory, comparisonType: StringComparison.Ordinal);
    }
}
