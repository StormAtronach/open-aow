using System.Text;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Headless;

namespace Aow.Game.Tests;

// Issue 343. A campaign resume marks the recorded seat local after Setup and before the boundary
// snapshot. The transfer seat is stored in the same field. The check names the live mode and the
// recorded local seat. The emulation switch, a missing seat and every other seat stay on the mode
// Setup assigned.
[Collection("Engine")]
[EngineState]
public sealed class CampaignSeatModeTests
{
    private const string SegmentPrefix = """
        { "file": "a.asg", "day": 1, "boundary": "loaded-map", "randSeed": 1, "defendersSeed": 1, "tokenCounter": 0, "round": 0, "executeCount": 0, "addIndex": 0, "hostActionIndex": 0, "traceLine": 0
        """;

    [Fact]
    public void ResumeMarksTheCampaignSeatLocal()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        PlayerCommunicationControl control = Install(scope.Map);

        CampaignSeatMode.RestoreLocal(scope.Map, seat: 1);

        Assert.Equal(ConnectionMode.Global, control.GetPlayers(0).ConnectionMode);
        Assert.Equal(ConnectionMode.Local, control.GetPlayers(1).ConnectionMode);
    }

    [Fact]
    public void EmulatingResumeLeavesTheMode()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: true);
        PlayerCommunicationControl control = Install(scope.Map);

        CampaignSeatMode.RestoreLocal(scope.Map, seat: 1);

        Assert.Equal(ConnectionMode.Global, control.GetPlayers(1).ConnectionMode);
    }

    [Fact]
    public void AMissingSeatLeavesTheMode()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        PlayerCommunicationControl control = Install(scope.Map);

        CampaignSeatMode.RestoreLocal(scope.Map, seat: null);

        Assert.Equal(ConnectionMode.Global, control.GetPlayers(1).ConnectionMode);
    }

    [Fact]
    public void StoredSeatKeepsTheTransferSeatWhenVictoryHasNone()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);

        Assert.Equal(2, CampaignSeatMode.StoredSeat(victorySeat: null, transferSeat: 2));
        Assert.Equal(1, CampaignSeatMode.StoredSeat(victorySeat: 1, transferSeat: 2));
        Assert.Null(CampaignSeatMode.StoredSeat(victorySeat: null, transferSeat: -1));
    }

    [Fact]
    public void ResumeDiagnosticUsesTheStoredTransferSeat()
    {
        Assert.Equal(1, CampaignSeatMode.RestoredSeat(storedSeat: 1, victorySeat: null));
        Assert.Equal(1, CampaignSeatMode.RestoredSeat(storedSeat: 1, victorySeat: 2));
        Assert.Equal(2, CampaignSeatMode.RestoredSeat(storedSeat: null, victorySeat: 2));
        Assert.Null(CampaignSeatMode.RestoredSeat(storedSeat: null, victorySeat: -1));
    }

    [Fact]
    public void StoredSeatStaysEmptyWhileEmulating()
    {
        using EmulatedOriginalBugs emulation = new(isOn: true);

        Assert.Null(CampaignSeatMode.StoredSeat(victorySeat: null, transferSeat: 2));
        Assert.Equal(1, CampaignSeatMode.StoredSeat(victorySeat: 1, transferSeat: 2));
    }

    [Fact]
    public void AGlobalSeatDoesNotMatchTheRecordedModeSeat()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        _ = Install(scope.Map);

        CampaignSeatMode.SeatCheck check = CampaignSeatMode.Check(scope.Map, restoredSeat: 1, recordedLocalSeat: 1);

        Assert.False(check.Matches);
        Assert.Contains("mode global", actualString: check.Line, comparisonType: StringComparison.Ordinal);
        Assert.Contains("recorded mode seat 1", actualString: check.Line, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void ARestoredLocalSeatMatchesTheRecordedModeSeat()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        _ = Install(scope.Map);

        CampaignSeatMode.RestoreLocal(scope.Map, seat: 1);
        CampaignSeatMode.SeatCheck check = CampaignSeatMode.Check(scope.Map, restoredSeat: 1, recordedLocalSeat: 1);

        Assert.True(check.Matches);
        Assert.Contains("mode local", actualString: check.Line, comparisonType: StringComparison.Ordinal);
        Assert.Contains("recorded mode seat 1", actualString: check.Line, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AnAbsentRecordedSeatDoesNotMatch()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: false);
        _ = Install(scope.Map);

        CampaignSeatMode.RestoreLocal(scope.Map, seat: 1);
        CampaignSeatMode.SeatCheck check = CampaignSeatMode.Check(scope.Map, restoredSeat: 1, recordedLocalSeat: null);

        Assert.False(check.Matches);
        Assert.Contains("recorded mode seat absent", actualString: check.Line, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void EmulatingCheckLeavesTheAssertQuiet()
    {
        using MapScope scope = new();
        using EmulatedOriginalBugs emulation = new(isOn: true);
        _ = Install(scope.Map);

        CampaignSeatMode.SeatCheck check = CampaignSeatMode.Check(scope.Map, restoredSeat: 1, recordedLocalSeat: 1);

        Assert.True(check.Matches);
        Assert.Equal("", check.Line);
    }

    [Fact]
    public void ASegmentLoadReadsTheOneRecordedLocalSeat()
    {
        SegmentStart start = LoadSegment(
            name: "r343d-seat-one.json",
            json: SegmentPrefix + """, "state": { "seatControls": { "0": { "connectionMode": "global" }, "1": { "connectionMode": "local" } } } }""");

        Assert.Equal(1, start.RecordedLocalSeat);
    }

    [Fact]
    public void TwoRecordedLocalSeatsReadAsAbsent()
    {
        SegmentStart start = LoadSegment(
            name: "r343d-seat-two.json",
            json: SegmentPrefix + """, "state": { "seatControls": { "0": { "connectionMode": "local" }, "1": { "connectionMode": "local" } } } }""");

        Assert.Null(start.RecordedLocalSeat);
    }

    [Fact]
    public void ASegmentWithoutStateHasNoRecordedLocalSeat()
    {
        SegmentStart start = LoadSegment(name: "r343d-seat-none.json", json: SegmentPrefix + " }");

        Assert.Null(start.RecordedLocalSeat);
    }

    private static SegmentStart LoadSegment(string name, string json)
    {
        string path = Path.Combine(Path.GetTempPath(), name);
        File.WriteAllText(path, contents: json, encoding: new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        try
        {
            return SegmentStart.LoadFile(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static PlayerCommunicationControl Install(StrategicMap map)
    {
        LocalPlayerCommunicationControl control = new(map);
        control.Setup(2);
        control.SetConnectionMode(PlayerId.FromInt32(0), mode: ConnectionMode.Global);
        control.SetConnectionMode(PlayerId.FromInt32(1), mode: ConnectionMode.Global);
        Assert.True(map.PlayerCommunicator.ActivatePlayerCommunicationControl(control));
        control.Release();
        return control;
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previous.Dispose();
        }
    }
}
