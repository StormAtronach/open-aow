using Aow.Engine;

namespace Aow.Game.Tests;

// The fixed channels replace the registry each engine filled at startup. The values and labels are
// the ids and names that registry held, in its order (the engine startup snapshot before issue 193).
[Collection("Engine")]
public sealed class DebugChannelTests
{
    [Fact]
    public void ChannelsKeepTheRegisteredIdsAndNames()
    {
        (DebugChannel Channel, int Id, string Label)[] registered =
        [
            (DebugChannel.User, -1, "User"),
            (DebugChannel.HexSpriteEngine, 0, "HS-Engine"),
            (DebugChannel.NetworkEngine, 1, "Network Engine"),
            (DebugChannel.Combat, 2, "Combat"),
            (DebugChannel.AI, 3, "AI"),
            (DebugChannel.Temporary, 4, "TMP"),
            (DebugChannel.Magic, 5, "MAGIC"),
        ];
        Assert.Equal(registered.Length, Enum.GetValues<DebugChannel>().Length);
        foreach ((DebugChannel channel, int id, string? label) in registered)
        {
            Assert.Equal(id, (int)channel);
            Assert.Equal(label, channel.Label);
        }
    }

    [Fact]
    public void MessagesCarryTheirChannel()
    {
        using GameEngine engine = new(null);
        List<(DebugChannel Channel, string Text)> received = [];
        void Handler(object? sender, DebugMessageEventArgs e) => received.Add((e.Info.Channel, e.Info.Text));
        engine.DebugMessageWritten += Handler;
        engine.OutputDebugMessage(DebugChannel.Combat, S: "combat");
        engine.OutputDebugString("user");
        engine.DebugMessageWritten -= Handler;
        Assert.Equal([(DebugChannel.Combat, "combat"), (DebugChannel.User, "user")], received);
    }
}
