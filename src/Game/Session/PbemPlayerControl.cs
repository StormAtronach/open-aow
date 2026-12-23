// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Formats;

using Aow.Game.Combat;
using Aow.Game.Events;

using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Saves;

using Aow.Game.World.Map;

using Aow.Rtl;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.DelphiTextCompare;

namespace Aow.Game.Session;

// local player
public sealed class PbemPlayerControl(CustomNode? owner) : TurnPlayerControl(owner)
{
    public new const int ClassId = 131_667;
    private PlayerId? _localPlayer = PlayerId.Independent;

    // PlayerC.PAS:984
    public override void NewTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(player).PbemSettings.Status.Contains(PbemPlayerStatuses.NewTurn) || strategicMap.Players.GetPlayers(player).PlayerType != PlayerType.Human || strategicMap.Players.GetPlayers(player).Status == PlayerStatus.Terminated)
        {
            base.NewTurn(player);
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            Player? players = engineStrategicMap.Players.GetPlayers(player);
            engineStrategicMap.Players.GetPlayers(player).PbemSettings.Status = (players.PbemSettings.Status & ~(PbemPlayerStatuses.NewTurn | PbemPlayerStatuses.TurnDone)) | PbemPlayerStatuses.Playing;
        }
        else
        {
            StrategicMap setCurrentPlayerStrategicMap = GetEngine().StrategicMap;
            if (setCurrentPlayerStrategicMap.Players.HumanPlayers.Count > 1 || player != _localPlayer)
            {
                setCurrentPlayerStrategicMap.SetCurrentPlayer(player);
                Player? players = setCurrentPlayerStrategicMap.Players.GetPlayers(player);
                setCurrentPlayerStrategicMap.Players.GetPlayers(player).PbemSettings.Status = players.PbemSettings.Status | PbemPlayerStatuses.NewTurn;
                SendEmailGameEventLog log = RefCountedInitialization.Run(
                    () => new SendEmailGameEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Mode = 2;
                        built.SendPlayer = player;
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => setCurrentPlayerStrategicMap.TriggerExecuteEventLog(log, immediate: false, done: SendEmailGameCallback));
            }
            else
            {
                base.NewTurn(player);
                StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                Player? players = getPlayersStrategicMap.Players.GetPlayers(player);
                getPlayersStrategicMap.Players.GetPlayers(player).PbemSettings.Status = (players.PbemSettings.Status & ~(PbemPlayerStatuses.NewTurn | PbemPlayerStatuses.TurnDone)) | PbemPlayerStatuses.Playing;
            }
        }
    }

    // PlayerC.PAS:1194
    public override void StartNewMap()
    {
        DefaultStartMap();
        NewDay();
        int i = 0;
        StrategicMap strategicMap = GetEngine().StrategicMap;
        int last = strategicMap.Players.Count - 1;
        for (; i <= last; i += 1)
        {
            if (i == 0 || strategicMap.Players.GetPlayers(i).PlayerType != PlayerType.Independent)
            {
                strategicMap.Players.GetPlayers(i).Status = PlayerStatus.Playing;
            }
        }

        i = 0;
        while (true)
        {
            bool condition = i < strategicMap.TurnOrder.Count;
            if (condition)
            {
                int item = strategicMap.TurnOrder[i];
                condition = strategicMap.Players.GetPlayers(item).PlayerType != PlayerType.Human;
            }

            if (!condition)
            {
                break;
            }

            i += 1;
        }

        // With no human in the turn order the scan stops at the count, and the read past the end gives the stored default, as TByteList.Get does.
        int player = strategicMap.TurnOrder.ItemOrDefault(i, defaultValue: strategicMap.TurnOrderDefault);
        Player? players = strategicMap.Players.GetPlayers(player);
        bool test = GetEngine().EmailGames.FindEmailGame(players.PbemSettings.EmailGame) is not null;
        if (test)
        {
            test = CompareText(b: GetEngine().Registry.GetLocalEmailAddress(), a: GetEngine().StrategicMap.Players.GetPlayers(player).PbemSettings.EmailGame.EmailAddress) == 0;
        }

        if (test)
        {
            _localPlayer = PlayerId.FromOriginal((sbyte)player);
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            Player? fPlayersPlayers = engineStrategicMap.Players.GetPlayers(player);
            engineStrategicMap.Players.GetPlayers(player).PbemSettings.Status = fPlayersPlayers.PbemSettings.Status | PbemPlayerStatuses.NewTurn;
        }
        else
        {
            GetEngine().StrategicMap.SetSeatedPlayer(null);
        }

        // A turn order that holds only the independent slot reads the stored default here, as TByteList.Get does.
        StrategicMap turnOrderStrategicMap = GetEngine().StrategicMap;
        NewTurn(PlayerId.FromOriginal((sbyte)turnOrderStrategicMap.TurnOrder.ItemOrDefault(1, defaultValue: turnOrderStrategicMap.TurnOrderDefault)));
    }

    // PlayerC.PAS:1187
    public override void StartLoadedMap()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!IsEmpty(strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).Settings))
        {
            ValidatePassword(strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).Settings);
        }
        else
        {
            ValidateLoadedMap();
        }
    }

    // PlayerC.PAS:1184
    public override void PasswordValidated() => ValidateLoadedMap();

    // PlayerC.PAS:1230
    public override void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).PbemSettings.Status.Contains(PbemPlayerStatuses.Playing))
        {
            if (DocumentKind.Map.HasExtension(ExtractFileExt(strategicMap.FileName)))
            {
                // The initialize step below sets it.
                StrategicMap engineStrategicMap = null!;
                SaveGameEventLog log = RefCountedInitialization.Run(
                    () => new SaveGameEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        engineStrategicMap = GetEngine().StrategicMap;
                        built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_saveEmailGameText);
                        if (!IsEmpty(engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer).PbemSettings.EmailGame.Name))
                        {
                            built.DefaultName = $"{engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer).PbemSettings.EmailGame.Name}.asg";
                        }
                        built.Directory = $"{GetEngine().StartupDirectory}EmailIn\\";
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => engineStrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ExitGameSaveAsCallback));
            }
            else
            {
                // A game file outside EmailIn and EmailOut takes the name the host writes (own-formats.md 4.2).
                // A stored name the host refuses shows the save warning and does not exit.
                StrategicMap writeNameStrategicMap = GetEngine().StrategicMap;
                string stored = writeNameStrategicMap.FileName;
                try
                {
                    string written = FileBoundary.WriteName(stored);
                    writeNameStrategicMap.FileName = written;
                    GetEngine().SaveHsm(written, progress: null, profile: GameProfile.WorldMap);
                    GetEngine().StrategicMap.ExecuteExitGame();
                }
                catch
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(stored)]);
                    GetEngine().StrategicMap.ShowWarning(format);
                }
            }
        }
        else
        {
            GetEngine().StrategicMap.ExecuteExitGame();
        }
    }

    // PlayerC.PAS:1053
    public override void EndTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human && strategicMap.Players.GetPlayers(player).Status == PlayerStatus.Playing)
        {
            if (DocumentKind.Map.HasExtension(ExtractFileExt(strategicMap.FileName)))
            {
                // The initialize step below sets it.
                StrategicMap engineStrategicMap = null!;
                SaveGameEventLog saveLog = RefCountedInitialization.Run(
                    () => new SaveGameEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        engineStrategicMap = GetEngine().StrategicMap;
                        built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_saveEmailGameText);
                        if (!IsEmpty(engineStrategicMap.Players.GetPlayers(player).PbemSettings.EmailGame.Name))
                        {
                            built.DefaultName = $"{engineStrategicMap.Players.GetPlayers(player).PbemSettings.EmailGame.Name}.asg";
                        }
                        built.Directory = $"{GetEngine().StartupDirectory}EmailIn\\";
                    });
                RefCountedInitialization.HandOffAndRelease(saveLog, handOff: () => engineStrategicMap.TriggerTypedExecuteEventLog(saveLog, immediate: false, done: EndTurnGameSavedCallback));
            }
            else
            {
                StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                Player? players = getPlayersStrategicMap.Players.GetPlayers(player);
                getPlayersStrategicMap.Players.GetPlayers(player).PbemSettings.Status = (players.PbemSettings.Status | PbemPlayerStatuses.TurnDone) & ~PbemPlayerStatuses.Playing;
                bool saved;
                try
                {
                    // A game file outside EmailIn and EmailOut takes the name the host writes (own-formats.md 4.2).
                    string written = FileBoundary.WriteName(getPlayersStrategicMap.FileName);
                    getPlayersStrategicMap.FileName = written;
                    GetEngine().SaveHsm(written, progress: null, profile: GameProfile.WorldMap);
                    saved = true;
                }
                catch
                {
                    saved = false;
                }

                if (saved)
                {
                    base.EndTurn(GetEngine().StrategicMap.CurrentPlayer);
                }
                else
                {
                    MessageEventLog messageLog = RefCountedInitialization.Run(
                        () => new MessageEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat) + ".", arguments: [RtlHost.Files.HostPath(GetEngine().StrategicMap.FileName)]);
                            built.Message.Text = format;
                        });
                    RefCountedInitialization.HandOffAndRelease(messageLog, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(messageLog, immediate: false, done: TerminateEmailGameCallback));
                }
            }
        }
        else
        {
            // The argument names the player to end (deviations.md section 102).
            base.EndTurn(player);
        }
    }

    // PlayerC.PAS:887
    public void TerminateEmailGame() => GetEngine().StrategicMap.ExitGame(ExitGameMode.Exit, done: null);

    // PlayerC.PAS:890
    public void TerminateEmailGameCallback(EventLog log) => TerminateEmailGame();

    // PlayerC.PAS:893
    public void SendEmailGameAutomatedCallback(SmtpEventLog log)
    {
        _ = RtlHost.Files.DeleteFile(log.FileName);
        if (!log.Success)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            SendEmailGameEventLog sendLog = RefCountedInitialization.Run(
                () => new SendEmailGameEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Mode = 1;
                    built.SendPlayer = strategicMap.CurrentPlayer;
                });
            RefCountedInitialization.HandOffAndRelease(sendLog, handOff: () => strategicMap.TriggerExecuteEventLog(sendLog, immediate: false, done: SendEmailGameCallback));
        }
        else
        {
            TerminateEmailGame();
        }
    }

    // PlayerC.PAS:909
    public void SendEmailGameManualCallback(SaveGameEventLog log)
    {
        bool failed;
        if (!IsEmpty(log.FileName))
        {
            try
            {
                GetEngine().SaveHsm(log.FileName, progress: null, profile: GameProfile.WorldMap);
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.GameSavedFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowMessage(format);
                failed = false;
            }
            catch
            {
                failed = true;
            }
        }
        else
        {
            failed = true;
        }

        MessageEventLog messageLog;
        if (failed)
        {
            messageLog = RefCountedInitialization.Run(
                () => new MessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat) + ".", arguments: [RtlHost.Files.HostPath(log.FileName)]);
                    built.Message.Text = format;
                });
            RefCountedInitialization.HandOffAndRelease(messageLog, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(messageLog, immediate: false, done: TerminateEmailGameCallback));
        }
        else
        {
            messageLog = RefCountedInitialization.Run(
                () => new MessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_gameSuccessfullySavedText) + ".", arguments: [RtlHost.Files.HostPath(log.FileName)]);
                    built.Message.Text = format;
                });
            RefCountedInitialization.HandOffAndRelease(messageLog, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(messageLog, immediate: false, done: TerminateEmailGameCallback));
        }
    }

    // PlayerC.PAS:938
    public void SendEmailGameCallback(EventLog log)
    {
        switch (((SendEmailGameEventLog)log).Mode)
        {
            case 2:
                TerminateEmailGame();
                break;
            case 1:
                StrategicMap strategicMap = GetEngine().StrategicMap;
                SaveGameEventLog saveLog = new(null, holder: CreationHolder())
                {
                    Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_saveEmailGameText),
                    DefaultName = strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).PbemSettings.EmailGame.Name,
                    // The outgoing turn files sit beside the incoming ones, as EmailIn is placed above.
                    Directory = $"{GetEngine().StartupDirectory}EmailOut\\"
                };
                strategicMap.TriggerTypedExecuteEventLog(saveLog, immediate: false, done: SendEmailGameManualCallback);
                _ = saveLog.Release();
                break;
            case 0:
                // The original saves the turn file to the temporary directory and sends it by SMTP.
                // The port has no mail service (design.md open question 7), so the temporary copy
                // has nothing to go to. The player is told, and the game goes on as after a failed
                // send (SendEmailGameAutomatedCallback): the send dialog asks again for a manual save.
                // The original shows the SMTP dialog first. The port skips it, and no game path
                // raises SmtpEventLog until open question 7 is decided. Only tests reach that dialog.
                LegacyApplication.ShowMessage(SmtpSender.NotAvailableText);
                StrategicMap sendStrategicMap = GetEngine().StrategicMap;
                SendEmailGameEventLog sendLog = new(null, holder: CreationHolder())
                {
                    Mode = 1,
                    SendPlayer = sendStrategicMap.CurrentPlayer
                };
                sendStrategicMap.TriggerExecuteEventLog(sendLog, immediate: false, done: SendEmailGameCallback);
                _ = sendLog.Release();
                break;
            default:
                break;
        }
    }

    // PlayerC.PAS:1018
    public void TriggerGameRestartedEvents(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.SynchronizeBegin();
        RestartGameEventLog log = RefCountedInitialization.Run(
            () => new RestartGameEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.Player = player;
                string name = strategicMap.Players.GetPlayers(player).GetName();
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_gameRestartEventLogFormat), arguments: [name]);
                built.Message.Text = format;
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => EventLog.DistributeEventLog(log, execute: false));
        GetEngine().StrategicMap.SynchronizeEnd();
    }

    // PlayerC.PAS:1031
    public void EndTurnGameSavedCallback(SaveGameEventLog log)
    {
        bool failed;
        if (!IsEmpty(log.FileName))
        {
            try
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                Player? players = strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer);
                strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).PbemSettings.Status = (players.PbemSettings.Status | PbemPlayerStatuses.TurnDone) & ~PbemPlayerStatuses.Playing;
                GetEngine().SaveHsm(log.FileName, progress: null, profile: GameProfile.WorldMap);
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.GameSavedFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowMessage(format);
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                engineStrategicMap.SynchronizeBegin();
                base.EndTurn(engineStrategicMap.CurrentPlayer);
                GetEngine().StrategicMap.SynchronizeEnd();
                failed = false;
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowWarning(format);
                failed = true;
            }
        }
        else
        {
            failed = true;
        }

        if (failed)
        {
            StrategicMap triggerEndTurnEventStrategicMap = GetEngine().StrategicMap;
            triggerEndTurnEventStrategicMap.TriggerEndTurnEvent(triggerEndTurnEventStrategicMap.CurrentPlayer);
        }
    }

    // PlayerC.PAS:1094
    public void StartLoadedEmailGame()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer).PbemSettings.EmailGame.LastDay = strategicMap.Day;
        Player? players = strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer);
        _ = GetEngine().EmailGames.UpdateGame(players.PbemSettings.EmailGame);
        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        Player? fPlayersPlayers = engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer);
        engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer).PbemSettings.Status = fPlayersPlayers.PbemSettings.Status | PbemPlayerStatuses.Playing;
        if (engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer).PbemSettings.Status.Contains(PbemPlayerStatuses.NewTurn))
        {
            engineStrategicMap.SynchronizeBegin();
            DefaultStartMap();
            engineStrategicMap.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(engineStrategicMap.CurrentPlayer));
            NewTurn(GetEngine().StrategicMap.CurrentPlayer);
            GetEngine().StrategicMap.SynchronizeEnd();
        }
        else
        {
            ContinueLoadedMap();
        }
    }

    // PlayerC.PAS:1111
    public void ContinueRestartedGameCallback(MessageEventLog log)
    {
        if (log.PressedButton == PressedEventLogButton.Yes)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            strategicMap.SynchronizeBegin();
            TriggerGameRestartedEvents(strategicMap.CurrentPlayer);
            GetEngine().StrategicMap.SynchronizeEnd();
            StartLoadedEmailGame();
        }
        else
        {
            GetEngine().StrategicMap.ExecuteExitGame();
        }
    }

    // PlayerC.PAS:1123
    public void ContinueTurnDoneGameCallback(MessageEventLog log)
    {
        if (log.PressedButton == PressedEventLogButton.Yes)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            strategicMap.SynchronizeBegin();
            DefaultStartMap();
            strategicMap.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(strategicMap.CurrentPlayer));
            EndTurn(GetEngine().StrategicMap.CurrentPlayer);
            GetEngine().StrategicMap.SynchronizeEnd();
        }
        else
        {
            GetEngine().StrategicMap.ExecuteExitGame();
        }
    }

    // PlayerC.PAS:1136
    public void ValidateLoadedMap()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        _localPlayer = strategicMap.CurrentPlayer;
        Player? players = strategicMap.Players.GetPlayers(strategicMap.CurrentPlayer);
        if (GetEngine().EmailGames.FindEmailGame(players.PbemSettings.EmailGame) is null)
        {
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            Player? fPlayersPlayers = engineStrategicMap.Players.GetPlayers(engineStrategicMap.CurrentPlayer);
            bool restarted = GetEngine().EmailGames.EmailGameRestarted(fPlayersPlayers.PbemSettings.EmailGame);
            StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
            Player? players2 = getPlayersStrategicMap.Players.GetPlayers(getPlayersStrategicMap.CurrentPlayer);
            Player? players3 = getPlayersStrategicMap.Players.GetPlayers(getPlayersStrategicMap.CurrentPlayer);
            EmailGame emailGame = GetEngine().EmailGames.CreateEmailGame(players3.PbemSettings.EmailGame.Name, players2.PbemSettings.EmailGame.EmailAddress);
            StrategicMap setGameStrategicMap = GetEngine().StrategicMap;
            setGameStrategicMap.Players.GetPlayers(setGameStrategicMap.CurrentPlayer).PbemSettings.SetGame(emailGame);
            if (restarted)
            {
                TriggerGameRestartedEvents(GetEngine().StrategicMap.CurrentPlayer);
            }

            StartLoadedEmailGame();
        }
        else
        {
            StrategicMap playersStrategicMap = GetEngine().StrategicMap;
            Player? fPlayersPlayers = playersStrategicMap.Players.GetPlayers(playersStrategicMap.CurrentPlayer);
            MessageEventLog log;
            if (GetEngine().EmailGames.EmailGameRestarted(fPlayersPlayers.PbemSettings.EmailGame))
            {
                SetSeatedPlayer(null);
                log = RefCountedInitialization.Run(
                    () => new MessageEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Buttons = MessageEventLogButtons.YesNo;
                        built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.WarningText);
                        string pbemRestartCheat = AbilityRules.TranslateResourceString(GetEngine(), S: s_pbemRestartCheatText);
                        built.Message.Text = pbemRestartCheat;
                        _ = built.Message.Add("");
                        string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_doYouWantToContinueText);
                        _ = built.Message.Add(translatedText);
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ContinueRestartedGameCallback));
            }
            else
            {
                SetSeatedPlayer(null);
                StrategicMap currentPlayerStrategicMap = GetEngine().StrategicMap;
                if ((currentPlayerStrategicMap.Players.GetPlayers(currentPlayerStrategicMap.CurrentPlayer).PbemSettings.Status & (PbemPlayerStatuses.NewTurn | PbemPlayerStatuses.TurnDone)) == PbemPlayerStatuses.TurnDone)
                {
                    log = RefCountedInitialization.Run(
                        () => new MessageEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.WarningText);
                            built.Buttons = MessageEventLogButtons.YesNo;
                            string pbemGameEnded = AbilityRules.TranslateResourceString(GetEngine(), S: s_pbemGameEndedText);
                            built.Message.Text = pbemGameEnded;
                            _ = built.Message.Add("");
                            string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_doYouWantToContinueText);
                            _ = built.Message.Add(translatedText);
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ContinueTurnDoneGameCallback));
                }
                else
                {
                    StartLoadedEmailGame();
                }
            }
        }
    }

    // PlayerC.PAS:1219
    public void ExitGameSaveAsCallback(SaveGameEventLog log)
    {
        if (!IsEmpty(log.FileName))
        {
            try
            {
                GetEngine().SaveHsm(log.FileName, progress: null, profile: GameProfile.WorldMap);
                GetEngine().StrategicMap.ExecuteExitGame();
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowWarning(format);
            }
        }
    }

    private static readonly string s_doYouWantToContinueText = "Do you want to continue?";
    private static readonly string s_gameRestartEventLogFormat = "Game is restarted for unknown reason, contact %s for more information";
    private static readonly string s_gameSuccessfullySavedText = "Game successfully saved";
    private static readonly string s_pbemGameEndedText = "This game's turn has been ended. Restarting is only allowed for resend purposes.";
    private static readonly string s_pbemRestartCheatText = "This game isn't the original game. Restarting it qualifies you as a cheater!";
    private static readonly string s_saveEmailGameText = "Save email game...";
}
