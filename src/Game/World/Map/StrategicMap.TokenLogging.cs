#nullable disable warnings
using System.Globalization;
using Aow.Game.Commands;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.World.Map;

public sealed partial class StrategicMap
{
    private Stream? _tokenLog;

    // Delphi I- suppresses file errors on these diagnostic writes.
    private void WriteTokenLog(string text, bool flush = false)
    {
        try
        {
            if (_tokenLog is null)
            {
                return;
            }

            _tokenLog.Write(Cp1252.Encode($"{text}\r\n"));
            if (flush)
            {
                _tokenLog.Flush();
            }
        }
        catch (IOException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    public void StartTokenEventLogging()
    {
        if (TokenEventLogging || GetEngine().StrategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            return;
        }

        try
        {
            try
            {
                _tokenLog = RtlHost.Files.Open($"{GetEngine().StartupDirectory}Debug\\SYNC_LOG{PixelFormats.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)}.TXT", mode: FileOpenMode.Create);
            }
            catch (IOException error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
            catch (UnauthorizedAccessException error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
            WriteTokenLog($"Map Session: {MapName}");
            // An empty list has no local player to log. Under the switch the log names player 0
            // (deviations.md section 31).
            PlayerId? localHuman = GetEngine().StrategicMap.Players.FirstLocalHuman();
            if (localHuman is not null)
            {
                int player = PlayerIdExtensions.ToOriginal(localHuman);
                WriteTokenLog($"Local Player: {player.ToString(CultureInfo.InvariantCulture)}");
                WriteTokenLog($"Local Race: {AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[GetEngine().StrategicMap.Players.GetPlayers(localHuman).PlayerRace])}");
            }
            TokenEventLogging = true;
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    public void StopTokenEventLogging()
    {
        if (!TokenEventLogging)
        {
            return;
        }

        try
        {
            _tokenLog?.Dispose();
        }
        catch (IOException error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
        _tokenLog = null;
        TokenEventLogging = false;
    }

    public void OnExecuteTokenEvent(TokenEvent token)
    {
        if (token.EngineClass.ClassId != PassTokenTokenEvent.ClassId)
        {
            SetModified();
        }

        if (TokenEventLogging && TokenManager.TokenExecutor.ExecuteCount == 0)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            WriteTokenLog($"{token.GetType().Name} (P:{TokenManager.TokenExecutor.ActiveTacticalBattleIndex.ToString(CultureInfo.InvariantCulture)}/T:{token.TokenCounter.ToString(CultureInfo.InvariantCulture)}/S:{DefendersSeed.ToString(CultureInfo.InvariantCulture)}/D:{strategicMap.Day.ToString(CultureInfo.InvariantCulture)}/AIPC:{strategicMap.AIExecutor.ProcessCycles.ToString(CultureInfo.InvariantCulture)}", flush: true);
        }
    }

    public void OnTokenManagerMessage(object sender, string message)
    {
        if (TokenEventLogging)
        {
            WriteTokenLog(message);
        }

        GetEngine().OutputDebugString(message);
    }

    public void OnStreamError(string message, ref bool handled)
    {
        if (IgnoreStreamErrors)
        {
            return;
        }

        int answer = (RtlHost.Dialogs ?? throw new InvalidOperationException(message)).Show(new($"{message} Ignore failure?", Caption: "Error", Flags: 0, DefaultResult: 7));
        handled = answer is 6 or 8;
        IgnoreStreamErrors = answer == 8;
    }
}
