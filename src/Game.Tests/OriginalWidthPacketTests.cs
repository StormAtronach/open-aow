using Aow.Game.Commands;
using Aow.Game.Saves;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class OriginalWidthPacketTests
{
    [Fact]
    public void AnOutOfRangeTokenCoordinateRefusesTheWholePacket()
    {
        using CombatAbilityRangedTokenEvent token = new(null) { Holder = EngineFixture.Engine, TargetX = 65_536 };
        using MemoryStream stream = new();
        FileLogRecord? before = FileBoundary.LastFailure;
        Action<FileLogRecord>? previousLog = FileBoundary.Log;
        List<FileLogRecord> records = [];
        FileBoundary.Log = records.Add;
        try
        {
            Assert.False(EngineFixture.Engine.StoreEngineObject(stream, objectValue: token, progress: null));

            Assert.Equal(0, stream.Length);
            Assert.Same(before, FileBoundary.LastFailure);
            FileLogRecord failure = Assert.Single(records);
            Assert.Equal("65536", failure.Report.Error?.Value);
            Assert.Contains("TargetX", failure.Report.Error?.Path, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            FileBoundary.Log = previousLog;
        }
    }
}
