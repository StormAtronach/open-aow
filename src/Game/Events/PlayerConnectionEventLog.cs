// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Formats;

using Aow.Game.Combat;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Rtl;

using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Events;

// { Interface declaration run owned by P1. }
// reason, disconnected player
public class PlayerConnectionEventLog(CustomNode? owner, EngineObject holder) : MessageEventLog(owner, holder)
{
    private int _reason;
    private PlayerId? _disconnectedPlayer = PlayerId.Independent;

    // PlayerC.PAS:1714
    public override bool Yes()
    {
        SaveGameEventLog log = RefCountedInitialization.Run(
            () => new SaveGameEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.ShowsDuringBattle = true;
                built.DefaultName = "";
                built.Directory = $"{GetEngine().StartupDirectory}Save\\";
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ExitSaveGameCallback));
        return true;
    }

    // PlayerC.PAS:1726
    public override bool No()
    {
        GetEngine().StrategicMap.ExecuteExitGame();
        return true;
    }

    // PlayerC.PAS:1671
    public void Setup(PlayerId? player, int reason)
    {
        // The game ends, so the question does not wait for the end of a battle.
        ShowsDuringBattle = true;
        _reason = reason;
        _disconnectedPlayer = player;
        switch (_reason)
        {
            case 3:
                Buttons = MessageEventLogButtons.YesNo;
                string outOfSync = AbilityRules.TranslateResourceString(GetEngine(), S: s_outOfSyncText);
                Message.Text = outOfSync;
                string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_terminateGameSaveText);
                _ = Message.Add(translatedText);
                break;
            case 1:
                Buttons = MessageEventLogButtons.YesNo;
                string name = GetEngine().StrategicMap.Players.GetPlayers(_disconnectedPlayer).GetName();
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_connectionTimeOutFormat), arguments: [name]);
                Message.Text = format;
                _ = Message.Add("");
                string terminateGameSave = AbilityRules.TranslateResourceString(GetEngine(), S: s_terminateGameSaveText);
                _ = Message.Add(terminateGameSave);
                break;
            case 2:
                Buttons = MessageEventLogButtons.YesNo;
                if (_disconnectedPlayer is not null)
                {
                    string disconnectedPlayerName = GetEngine().StrategicMap.Players.GetPlayers(_disconnectedPlayer).GetName();
                    string formattedText = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_connectionLostFormat), arguments: [disconnectedPlayerName]);
                    Message.Text = formattedText;
                }
                else
                {
                    string connectionLost = AbilityRules.TranslateResourceString(GetEngine(), S: s_connectionLostText);
                    Message.Text = connectionLost;
                }

                _ = Message.Add("");
                string terminateGameSaveText = AbilityRules.TranslateResourceString(GetEngine(), S: s_terminateGameSaveText);
                _ = Message.Add(terminateGameSaveText);
                break;
            default:
                break;
        }
    }

    // PlayerC.PAS:1703
    public void ExitSaveGameCallback(SaveGameEventLog log)
    {
        if (!IsEmpty(log.FileName))
        {
            try
            {
                if (GetEngine().Campaign is not null)
                {
                    GetEngine().SaveCampaign(log.FileName);
                }
                else
                {
                    GetEngine().SaveHsm(log.FileName, progress: null, profile: GameProfile.WorldMap);
                }
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowWarning(format);
                return;
            }
        }

        // Cancel reaches this exit once. The original calls it twice (deviations.md section 104).
        GetEngine().StrategicMap.ExecuteExitGame();
    }

    private static readonly string s_connectionLostText = "Connection Lost!";
    private static readonly string s_connectionLostFormat = "Connection to %s lost!";
    private static readonly string s_connectionTimeOutFormat = "Connection to %s timed out!";
    private static readonly string s_outOfSyncText = "Out of sync!";
    private static readonly string s_terminateGameSaveText = "The game will be terminated, do you want to save?";

}
