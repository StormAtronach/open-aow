using System.Globalization;
using Aow.Game.Net;
using Aow.Game.Session;
using Aow.Game.World.Map;
using Aow.Rtl.Host;

namespace Aow.Headless;

/// <summary>
/// A campaign resume loads a CPU seat that Setup marks global. Continuous play still has that
/// seat local. The headless resume puts the mode back when the emulation switch is off, then
/// checks that the live mode is local on the one seat the segment recorded.
/// </summary>
internal static class CampaignSeatMode
{
    /// <summary>The live mode and whether it is the recorded local seat. An empty line is a quiet pass.</summary>
    public readonly record struct SeatCheck(string Line, bool Matches);

    /// <summary>
    /// The seat written into the segment. A victory seat wins. A transfer stores its CPU seat
    /// only with the emulation switch off. A world map stores nothing.
    /// </summary>
    public static int? StoredSeat(int? victorySeat, int transferSeat)
        => victorySeat is >= 0
            ? victorySeat
            : GateSwitches.EmulateOriginalBugs || transferSeat < 0 ? null : transferSeat;

    public static int? RestoredSeat(int? storedSeat, int? victorySeat)
        => storedSeat ?? (victorySeat is >= 0 ? victorySeat : null);

    public static SeatCheck Check(StrategicMap map, int? restoredSeat, int? recordedLocalSeat)
    {
        if (GateSwitches.EmulateOriginalBugs || restoredSeat is not int seat)
        {
            return new SeatCheck(Line: "", Matches: true);
        }

        string mode = LiveMode(map, seat);
        string recorded = recordedLocalSeat is int localSeat
            ? localSeat.ToString(CultureInfo.InvariantCulture)
            : "absent";
        string line = $"campaign seat {seat} mode {mode}, recorded mode seat {recorded}";
        bool matches = mode == "local" && recordedLocalSeat == seat;
        return new SeatCheck(Line: line, Matches: matches);
    }

    public static void RestoreLocal(StrategicMap map, int? seat)
    {
        if (GateSwitches.EmulateOriginalBugs || seat is not int campaignSeat || campaignSeat < 0)
        {
            return;
        }

        if (map.PlayerCommunicator?.PlayerCommunicationControlOrNull?.FindPlayer(campaignSeat) is PlayerCommunicationSettings settings)
        {
            settings.ConnectionMode = ConnectionMode.Local;
        }
    }

    private static string LiveMode(StrategicMap map, int seat)
    {
        TokenControl? tokenControl = map.TokenManager?.GetTokenControl(PlayerId.FromOriginal(seat));
        PlayerCommunicationSettings? settings = map.PlayerCommunicator?.PlayerCommunicationControlOrNull?.FindPlayer(seat);
        return tokenControl is not null
            ? ModeName(isLocal: tokenControl.Local(), isGlobal: tokenControl.Global(), isRemote: tokenControl.Remote())
            : settings is null
                ? "none"
                : ModeName(
                    isLocal: settings.ConnectionMode == ConnectionMode.Local,
                    isGlobal: settings.ConnectionMode == ConnectionMode.Global,
                    isRemote: settings.ConnectionMode == ConnectionMode.Remote);
    }

    private static string ModeName(bool isLocal, bool isGlobal, bool isRemote)
        => isLocal ? "local" : isGlobal ? "global" : isRemote ? "remote" : "other";
}
