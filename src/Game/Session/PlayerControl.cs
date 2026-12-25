// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Game.Combat;
using Aow.Game.Commands;
using Aow.Game.Events;
using Aow.Game.Magic.Abilities;
using Aow.Game.Net;
using Aow.Game.Saves;
using Aow.Game.UI.Dialogs;
using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiPaths;
using static Aow.Rtl.DelphiRandom;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Session;

// exit callback, exit mode, password, disconnected-player list, sync warning shown
public class PlayerControl(CustomNode? owner) : EngineObject(owner)
{

    private ExitGameCallBack? _exitCallback;
    private ExitGameMode _exitMode;
    private string _password = "";
    private readonly List<DisconnectedPlayer> _disconnectedPlayers = [];

    private readonly record struct DisconnectedPlayer(int PlayerIndex, int FramesLeft);

    private bool _outOfSyncShown;

    // PlayerC.PAS:7
    public override void Dispose()
    {
        StrategicMap? strategicMap = FindEngine()?.StrategicMapOrNull;
        if (strategicMap is not null && strategicMap.TokenManagerOrNull is not null)
        {
            TokenExecutor tokenExecutor = strategicMap.TokenManager.TokenExecutor;
            tokenExecutor.SetGetSyncValueHandler(null);
            tokenExecutor.SetSyncErrorHandler(null);
        }
        base.Dispose();
    }

    // PlayerC.PAS:70
    public virtual void NewFrame()
    {
        ValidateTurnTiming();
        ValidateDisconnectedPlayers();
    }

    // PlayerC.PAS:76
    public virtual void NewDay()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.Day += 1;
        strategicMap.Players.BeginUpdate();
        strategicMap.LockRelationsChanged();
        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            // The initialize step below sets it.
            EventLogbook logbook = null!;
            TextEventLog log = RefCountedInitialization.Run(
                () => new NewDayEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Text = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_newDayFormat), arguments: [GetEngine().StrategicMap.Day]);
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    if (engineStrategicMap.DayLimit != 0 && engineStrategicMap.DayLimit - engineStrategicMap.Day <= 10)
                    {
                        string formatDaysLeftString = DurationText.FormatDaysLeftString(GetEngine(), days: engineStrategicMap.DayLimit - engineStrategicMap.Day);
                        built.Text = $"{built.Text} ({formatDaysLeftString})";
                    }
                    built.Player = PlayerId.FromOriginal((sbyte)playerNumber);
                    logbook = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).EventLogbook;
                });
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
        }

        StrategicMap generateNewTurnOrderStrategicMap = GetEngine().StrategicMap;
        if (generateNewTurnOrderStrategicMap.TurnOrderMode == StrategicMapTurnOrderMode.Changing)
        {
            generateNewTurnOrderStrategicMap.GenerateNewTurnOrder();
        }

        StrategicMap resetPlayerRelationsStrategicMap = GetEngine().StrategicMap;
        if (resetPlayerRelationsStrategicMap.Day == 1)
        {
            resetPlayerRelationsStrategicMap.Races.ResetPlayerRelations();
            if (resetPlayerRelationsStrategicMap.ConnectionType == PlayerConnectionType.Local)
            {
                Randomize();
                GetEngine().StrategicMap.InitialRandomSeed = RandSeed;
            }

            StrategicMap defendersSeedStrategicMap = GetEngine().StrategicMap;
            defendersSeedStrategicMap.DefendersSeed = defendersSeedStrategicMap.InitialRandomSeed;
        }

        try
        {
            ITurnCycle.WalkStartDayBelow(GetEngine().StrategicMap);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        try
        {
            GetEngine().StrategicMap.OnDayStarted(this);
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }

        StrategicMap dayLimitStrategicMap = GetEngine().StrategicMap;
        if (dayLimitStrategicMap.DayLimit == dayLimitStrategicMap.Day)
        {
            MessageEventLog messageLog = RefCountedInitialization.Run(
                () => new MessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.InfoText);
                    built.Buttons = MessageEventLogButtons.Ok;
                    built.Layout = MessageEventLogLayout.Normal;
                    string turnLimitReached = AbilityRules.TranslateResourceString(GetEngine(), S: s_turnLimitReachedText);
                    built.Message.Text = turnLimitReached;
                });
            RefCountedInitialization.HandOffAndRelease(messageLog, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(messageLog, immediate: false, done: null));
            StrategicMap gameOverStrategicMap = GetEngine().StrategicMap;
            gameOverStrategicMap.GameOver(gameOverStrategicMap.SeatedPlayer, status: GameOverStatus.Lost);
            for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
            {
                GetEngine().StrategicMap.GameOver(PlayerId.FromOriginal((sbyte)playerNumber), status: GameOverStatus.Lost);
            }
        }

        StrategicMap unlockRelationsChangedStrategicMap = GetEngine().StrategicMap;
        unlockRelationsChangedStrategicMap.UnlockRelationsChanged();
        unlockRelationsChangedStrategicMap.TriggerRelationsChanged();
        GetEngine().StrategicMap.Players.EndUpdate();
        if (!GateSwitches.EmulateOriginalBugs)
        {
            strategicMap.UnitControlOrNull?.RefreshStrengthCaches();
            for (int index = strategicMap.Players.Count - 1; index >= 0; index--)
            {
                strategicMap.Players.FindPlayer(index)?.RefreshCropIncome();
            }
        }
    }

    // PlayerC.PAS:177
    public virtual void NewTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Day != 1)
        {
            // The gold credit reads Income. Port mode refreshes the crop cache first.
            if (!GateSwitches.EmulateOriginalBugs)
            {
                strategicMap.Players.GetPlayers(player).RefreshCropIncome();
            }

            Player? turnPlayer = strategicMap.Players.GetPlayers(player);
            Player? turnPlayerForIncome = strategicMap.Players.GetPlayers(player);
            int upkeep = strategicMap.Players.GetPlayers(player).GetUpkeep();
            strategicMap.Players.GetPlayers(player).SetGems(turnPlayer.Gems + turnPlayerForIncome.Income - upkeep);
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.Players.GetPlayers(player).Gems < 0)
            {
                engineStrategicMap.Players.GetPlayers(player).SetGems(0);
                StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                Player? turnPlayerForMorale = getPlayersStrategicMap.Players.GetPlayers(player);
                turnPlayerForMorale.MoraleValue = (turnPlayerForMorale.MoraleValue - 5).TruncateToSByte();
                if (getPlayersStrategicMap.Players.GetPlayers(player).MoraleValue < -50)
                {
                    getPlayersStrategicMap.Players.GetPlayers(player).MoraleValue = -50;
                }
            }
            else
            {
                GetEngine().StrategicMap.Players.GetPlayers(player).MoraleValue = 0;
            }

            GetEngine().StrategicMap.Players.GetPlayers(player).SetEndTurn(false);
        }

        StrategicMap lockUpdateVisibilityStrategicMap = GetEngine().StrategicMap;
        Player? turnPlayerForDay = lockUpdateVisibilityStrategicMap.Players.GetPlayers(player);
        turnPlayerForDay.Day += 1;
        lockUpdateVisibilityStrategicMap.LockUpdateVisibility();
        ITurnCycle.WalkStartTurnBelow(lockUpdateVisibilityStrategicMap, player: player);
        lockUpdateVisibilityStrategicMap.UpdateSelectedArmyAfterTurnStart(player);
        GetEngine().StrategicMap.OnTurnStarted((sbyte)PlayerIdExtensions.ToOriginal(player));
        ITurnCycle.WalkCompleteTurnStartBelow(GetEngine().StrategicMap, player: player);
        GetEngine().StrategicMap.UnLockUpdateVisibility();
        // SetMana tests for the victory, and the income of the turn does not pass through it. A victory takes the
        // armies and the structures from the losers, so this test waits for the end of the walks of the turn start.
        // Mana that comes back from a diplomatic offer does pass through SetMana, inside the walk, as in the
        // original (deviations.md section 144).
        if (!GateSwitches.EmulateOriginalBugs)
        {
            GetEngine().StrategicMap.Players.GetPlayers(player).MagicControl.CheckManaVictory();
        }

        StrategicMap saveHsmStrategicMap = GetEngine().StrategicMap;
        if (saveHsmStrategicMap.DebugSave)
        {
            try
            {
                if (saveHsmStrategicMap.PlayMode == PlayMode.Simultaneous)
                {
                    if (player == PlayerId.Independent)
                    {
                        GetEngine().SaveHsm($"{GetEngine().StartupDirectory}DEBUG\\{saveHsmStrategicMap.MapName}{saveHsmStrategicMap.Day.ToString(CultureInfo.InvariantCulture)}_p{saveHsmStrategicMap.SeatedPlayer.ToOriginal().ToString(CultureInfo.InvariantCulture)}{FileBoundary.WriteExtension(DocumentKind.Save)}", progress: null, profile: GameProfile.WorldMap);
                    }
                }
                else
                {
                    StrategicMap toStringStrategicMap = GetEngine().StrategicMap;
                    GetEngine().SaveHsm($"{GetEngine().StartupDirectory}DEBUG\\{toStringStrategicMap.MapName}{toStringStrategicMap.Day.ToString(CultureInfo.InvariantCulture)}-{player.ToOriginal().ToString(CultureInfo.InvariantCulture)}_p{toStringStrategicMap.SeatedPlayer.ToOriginal().ToString(CultureInfo.InvariantCulture)}{FileBoundary.WriteExtension(DocumentKind.Save)}", progress: null, profile: GameProfile.WorldMap);
                }
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
        }
    }

    // PlayerC.PAS:133
    public virtual void AutoSave()
    {
        string fileName = "";
        if (GetEngine().StrategicMap.GameType == GameType.Campaign)
        {
            try
            {
                // The autosave takes the extension the host writes (own-formats.md 4.2).
                fileName = $"autosave{FileBoundary.WriteExtension(DocumentKind.CampaignSave)}";
                GetEngine().SaveCampaign($"{GetEngine().StartupDirectory}Save\\{fileName}");
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [fileName]);
                GetEngine().StrategicMap.ShowWarning(format);
            }
        }
        else
        {
            try
            {
                fileName = $"autosave{FileBoundary.WriteExtension(DocumentKind.Save)}";
                GetEngine().SaveHsm($"{GetEngine().StartupDirectory}Save\\{fileName}", progress: null, profile: GameProfile.WorldMap);
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [fileName]);
                GetEngine().StrategicMap.ShowWarning(format);
            }
        }
    }

    // PlayerC.PAS:515
    public virtual void ValidateTurnTiming()
    {
    }

    // PlayerC.PAS:19
    public virtual void Setup()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.ConnectionType == PlayerConnectionType.Network && !strategicMap.Status.Contains(HexSpriteMapStatuses.Editting))
        {
            if (strategicMap.PlayerCommunicator.PlayerCommunicationControlOrNull is null)
            {
                throw new InvalidOperationException("Please setup DirectPlayPCC");
            }

            TokenExecutor tokenExecutor = strategicMap.TokenManager.TokenExecutor;
            tokenExecutor.SetGetSyncValueHandler(GetSyncValue);
            tokenExecutor.SetSyncErrorHandler(OutOfSync);
        }
        else
        {
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if ((engineStrategicMap.Status.Contains(HexSpriteMapStatuses.Editting) || engineStrategicMap.ConnectionType is PlayerConnectionType.Local or PlayerConnectionType.Email) && engineStrategicMap.PlayerCommunicator.PlayerCommunicationControlOrNull is null)
            {
                LocalPlayerCommunicationControl playerCommunicationControl = new(this);
                playerCommunicationControl.Setup(engineStrategicMap.Players.Count);
                StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                for (int playerNumber = 0, last = getPlayersStrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
                {
                    if (getPlayersStrategicMap.Players.GetPlayers(playerNumber).PlayerType == PlayerType.Human)
                    {
                        playerCommunicationControl.SetConnectionMode(PlayerId.FromInt32(playerNumber), mode: ConnectionMode.Local);
                    }
                    else
                    {
                        playerCommunicationControl.SetConnectionMode(PlayerId.FromInt32(playerNumber), mode: ConnectionMode.Global);
                    }
                }

                _ = getPlayersStrategicMap.PlayerCommunicator.ActivatePlayerCommunicationControl(playerCommunicationControl);
                playerCommunicationControl.Release();
                GetEngine().StrategicMap.Players.Update();
            }
        }
    }

    // PlayerC.PAS:224
    public virtual void StartNewMap()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        for (int playerNumber = 0, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber == 0 || strategicMap.Players.GetPlayers(playerNumber).PlayerType != PlayerType.Independent)
            {
                strategicMap.Players.GetPlayers(playerNumber).Status = PlayerStatus.Playing;
            }
        }
    }

    // PlayerC.PAS:233
    public virtual void StartLoadedMap()
    {
    }

    // PlayerC.PAS:463
    public virtual void PasswordFailed() => GetEngine().StrategicMap.ExecuteExitGame();

    // PlayerC.PAS:468
    public virtual void PasswordValidated()
    {
    }

    // PlayerC.PAS:236
    public virtual void SetPlayerGameOverStatus(PlayerId? player, GameOverStatus status) => GetEngine().StrategicMap.Players.GetPlayers(player).SetGameOverStatus(status);

    // PlayerC.PAS:241
    public virtual void GameOver(PlayerId? player, GameOverStatus status)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.GetPlayers(player).GameOverStatus != status && strategicMap.Players.GetPlayers(player).Status != PlayerStatus.Terminated)
        {
            using (strategicMap.LockGameOverEvent())
            {
                SetPlayerGameOverStatus(player, status);
                if (status == GameOverStatus.Lost)
                {
                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    if (!engineStrategicMap.AlliedVictory)
                    {
                        if (engineStrategicMap.Players.ActivePlayers.Count == 1)
                        {
                            GameOver(PlayerId.FromOriginal((sbyte)engineStrategicMap.Players.ActivePlayers[0]), status: GameOverStatus.Won);
                        }
                    }
                    else
                    {
                        if (GetEngine().StrategicMap.Players.GetActivePlayersAllied())
                        {
                            for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
                            {
                                if (playerNumber != PlayerIdExtensions.ToOriginal(player) && GetEngine().StrategicMap.Players.GetPlayers(playerNumber).Status == PlayerStatus.Playing && GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GameOverStatus != GameOverStatus.Lost)
                                {
                                    SetPlayerGameOverStatus(PlayerId.FromOriginal((sbyte)playerNumber), status: GameOverStatus.Won);
                                }
                            }
                        }
                    }
                }
                else
                {
                    if (status == GameOverStatus.Won)
                    {
                        for (int playerNumber = 1, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
                        {
                            if (playerNumber != PlayerIdExtensions.ToOriginal(player) && GetEngine().StrategicMap.Players.GetPlayers(playerNumber).Status == PlayerStatus.Playing && GetEngine().StrategicMap.Players.GetPlayers(playerNumber).GameOverStatus != GameOverStatus.Lost)
                            {
                                StrategicMap getDiplomaticRelationStrategicMap = GetEngine().StrategicMap;
                                if (getDiplomaticRelationStrategicMap.Players.GetDiplomaticRelation(player, otherPlayer: PlayerId.FromOriginal((sbyte)playerNumber)) == DiplomaticRelation.Alliance && getDiplomaticRelationStrategicMap.AlliedVictory)
                                {
                                    SetPlayerGameOverStatus(PlayerId.FromOriginal((sbyte)playerNumber), status: GameOverStatus.Won);
                                }
                                else
                                {
                                    SetPlayerGameOverStatus(PlayerId.FromOriginal((sbyte)playerNumber), status: GameOverStatus.Lost);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // PlayerC.PAS:274
    public virtual void GameOverEventHandled(PlayerId? player) => GetEngine().StrategicMap.Players.GetPlayers(player).Status = PlayerStatus.Terminated;

    // The prompt names the file the save writes. A stored name the host refuses stays
    // unexpanded. The caller assigns the exit state only after this name is known.
    private static string PromptFileName(string stored)
    {
        try
        {
            return ExtractFileName(FileBoundary.WriteName(stored));
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
        {
            try
            {
                return ExtractFileName(stored);
            }
            catch (Exception fallback) when (fallback is ArgumentException or UnauthorizedAccessException or NotSupportedException or PathTooLongException)
            {
                return stored;
            }
        }
    }

    // PlayerC.PAS:388
    public virtual void ExitGame(ExitGameMode mode, ExitGameCallBack? done)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Combat is null)
        {
            MessageEventLog log;
            if (strategicMap.ConnectionType == PlayerConnectionType.Network && strategicMap.GameStatus != StrategicMapGameStatus.Terminated && strategicMap.GameType != GameType.Tutorial && strategicMap.Players.HumanPlayers.Count > 1)
            {
                if (strategicMap.PlayMode == PlayMode.Simultaneous || strategicMap.CurrentPlayer == strategicMap.SeatedPlayer)
                {
                    _exitMode = mode;
                    _exitCallback = done;
                    log = RefCountedInitialization.Run(
                        () => new MessageEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_confirmText);
                            built.Buttons = MessageEventLogButtons.YesNoCancel;
                            built.Layout = MessageEventLogLayout.Normal;
                            string yourAboutToExitAMultiPlayerGame = AbilityRules.TranslateResourceString(GetEngine(), S: s_yourAboutToExitMultiPlayerGameText);
                            _ = built.Message.Add(yourAboutToExitAMultiPlayerGame);
                            string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_doYouWantToContinueExitingText);
                            _ = built.Message.Add(translatedText);
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ExitNetworkGameCallback));
                }
                else
                {
                    log = RefCountedInitialization.Run(
                        () => new MessageEventLog(null, holder: CreationHolder()),
                        initialize: built =>
                        {
                            built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.MessageText);
                            built.Buttons = MessageEventLogButtons.Ok;
                            built.Layout = MessageEventLogLayout.Normal;
                            string pleaseWaitTillItIsYourTurn = AbilityRules.TranslateResourceString(GetEngine(), S: s_pleaseWaitTillItIsYourTurnText);
                            _ = built.Message.Add(pleaseWaitTillItIsYourTurn);
                        });
                    RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(log, immediate: false, done: null));
                }
            }
            else
            {
                StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                if (engineStrategicMap.Status.Contains(HexSpriteMapStatuses.Modified) && engineStrategicMap.GameStatus != StrategicMapGameStatus.Terminated && engineStrategicMap.GameType != GameType.Tutorial)
                {
                    if (_exitCallback is null)
                    {
                        if (mode != ExitGameMode.Reload)
                        {
                            string? namedFile = null;
                            GameEngine promptEngine = GetEngine();
                            if (promptEngine.Campaign is null && !IsEmpty(promptEngine.StrategicMap.FileName) && !DocumentKind.Map.HasExtension(ExtractFileExt(promptEngine.StrategicMap.FileName)))
                            {
                                namedFile = PromptFileName(promptEngine.StrategicMap.FileName);
                            }
                            else if (promptEngine.Campaign is not null && !IsEmpty(promptEngine.Campaign.FileName) && !DocumentKind.CampaignMap.HasExtension(ExtractFileExt(promptEngine.Campaign.FileName)))
                            {
                                // The campaign save name decides (deviations.md section 103).
                                namedFile = PromptFileName(promptEngine.Campaign.FileName);
                            }

                            _exitMode = mode;
                            _exitCallback = done;
                            log = RefCountedInitialization.Run(
                                () => new MessageEventLog(null, holder: CreationHolder()),
                                initialize: built =>
                                {
                                    built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: s_confirmText);
                                    built.Buttons = MessageEventLogButtons.YesNoCancel;
                                    built.Layout = MessageEventLogLayout.Normal;
                                    if (namedFile is not null)
                                    {
                                        // The message names the file the save writes (own-formats.md 4.2).
                                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_saveGameFormat), arguments: [namedFile]);
                                        _ = built.Message.Add(format);
                                    }
                                    else
                                    {
                                        string doYouWantToSaveThisGame = AbilityRules.TranslateResourceString(GetEngine(), S: s_doYouWantToSaveThisGameText);
                                        _ = built.Message.Add(doYouWantToSaveThisGame);
                                    }
                                });
                            RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: SaveGameOnExitCallback));
                        }
                        else
                        {
                            // Reload comes from the load window, which passes a callback.
                            done!(mode, Exited: true);
                        }
                    }
                    else
                    {
                        _exitCallback(_exitMode, Exited: false);
                    }
                }
                else
                {
                    GetEngine().StrategicMap.ExecuteExitGame();
                }
            }
        }
        else
        {
            done?.Invoke(mode, Exited: false);
        }
    }

    // PlayerC.PAS:153
    public virtual void EndTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.LockRelationsChanged();
        if (player == strategicMap.SeatedPlayer)
        {
            Player? endingPlayer = strategicMap.Players.GetPlayers(player);
            endingPlayer.SetEndTurn(true);
            if (endingPlayer is not null)
            {
                GetEngine().StrategicMap.GetViewCenter(out int x, out int y, out int mapLevel);
                endingPlayer.View = new MapCoordinate(unchecked((sbyte)(byte)x), unchecked((sbyte)(byte)y), unchecked((sbyte)(byte)mapLevel));
            }
        }

        ITurnCycle.WalkEndTurnBelow(GetEngine().StrategicMap, player: player);
        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        engineStrategicMap.UnlockRelationsChanged();
        engineStrategicMap.TriggerRelationsChanged();
    }

    // Seats the first local human. An empty list seats nobody. Under the switch an empty list
    // seats the independent player (deviations.md section 31).
    internal void SeatFirstLocalHuman()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        PlayerId? localHuman = strategicMap.Players.FirstLocalHuman();
        if (localHuman is not null)
        {
            strategicMap.SetSeatedPlayer(localHuman);
        }
    }

    // PlayerC.PAS:279
    public virtual void SetSeatedPlayer(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (player != strategicMap.SeatedPlayer)
        {
            strategicMap.SeatedPlayer = player;
            strategicMap.NotifySeatedPlayerChanged();
            GetEngine().StrategicMap.ResetSeatedPlayerView();
        }
    }

    // PlayerC.PAS:518
    public virtual void ValidateDisconnectedPlayers()
    {
        for (int i = _disconnectedPlayers.Count - 1; i >= 0; i--)
        {
            int playerNumber = _disconnectedPlayers[i].PlayerIndex;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.Players.GetPlayers(playerNumber).GameOverStatus == GameOverStatus.None)
            {
                // The setup of the map activates the first token control, and one is active from then on.
                if (strategicMap.TokenManager.PlayerReady(strategicMap.CurrentPlayer) && strategicMap.TokenManager.TokenExecutor.ActiveTokenControl!.Count == 0)
                {
                    int framesLeft = _disconnectedPlayers[i].FramesLeft;
                    if (framesLeft > 0)
                    {
                        framesLeft -= 1;
                        _disconnectedPlayers[i] = _disconnectedPlayers[i] with { FramesLeft = framesLeft };
                    }

                    if (framesLeft == 0)
                    {
                        PlayerConnectionEventLog log = RefCountedInitialization.Run(
                            () => new PlayerConnectionEventLog(null, holder: CreationHolder()),
                            initialize: built =>
                            {
                                built.Setup(PlayerId.FromOriginal((sbyte)playerNumber), reason: 2);
                            });
                        RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(log, immediate: false, done: null));
                        _disconnectedPlayers.RemoveAt(i);
                    }
                }
            }
            else
            {
                _disconnectedPlayers.RemoveAt(i);
            }
        }
    }

    // PlayerC.PAS:556
    public virtual void ConnectionLost()
    {
        PlayerConnectionEventLog log = RefCountedInitialization.Run(
            () => new PlayerConnectionEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.Setup(null, reason: 2);
            });
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(log, immediate: false, done: null));
    }

    // PlayerC.PAS:289
    public virtual bool LockAI()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        return strategicMap.ConnectionType == PlayerConnectionType.Local && !strategicMap.RequestCombatType && strategicMap.AILockCount != 0;
    }

    // PlayerC.PAS:49
    public void GetSyncValue(out int syncValue) => syncValue = GetEngine().StrategicMap.DefendersSeed;

    // PlayerC.PAS:54
    public void OutOfSync(object sender)
    {
        // The executor reports a sync error while it runs the events of its active token control.
        if (GetEngine().StrategicMap.TokenManager.TokenExecutor.ActiveTokenControl!.Active)
        {
            if (!_outOfSyncShown)
            {
                // The initialize step below sets it.
                StrategicMap strategicMap = null!;
                PlayerConnectionEventLog log = RefCountedInitialization.Run(
                    () => new PlayerConnectionEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        built.Setup(null, reason: 3);
                        strategicMap = GetEngine().StrategicMap;
                    });
                RefCountedInitialization.HandOffAndRelease(log, handOff: () => strategicMap.TriggerExecuteEventLog(log, immediate: strategicMap.Combat is not null, done: null));
                _outOfSyncShown = true;
            }
            else
            {
                GetEngine().StrategicMap.TokenManager.TokenExecutor.Lock();
            }
        }
    }

    // PlayerC.PAS:295
    public void ListPlayerInfo(DelphiStringCollection strings)
    {
        PlayerCommunicationControl playerCommunicationControl = GetEngine().StrategicMap.PlayerCommunicator.PlayerCommunicationControl;
        for (int playerNumber = 0, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            string text = $"Player {playerNumber.ToString(CultureInfo.InvariantCulture)}";
            int raceIndex = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).PlayerRace;
            if (raceIndex != -1)
            {
                string raceNamesPlural = AbilityRules.TranslateResourceString(GetEngine(), S: GameTables.RaceNamesPluralTexts[raceIndex]);
                text = $"{text}({raceNamesPlural})";
            }

            text = $"{text} at system {playerCommunicationControl.Players[playerNumber].SystemId.ToString(CultureInfo.InvariantCulture)}";
            _ = (strings?.Add(text));

            GetEngine().OutputDebugString(text);
        }
    }

    // The field is cleared before the continuation runs, so a throw leaves no callback set.
    private void InvokeExitCallback(bool hasExited)
    {
        ExitGameCallBack? callback = _exitCallback;
        _exitCallback = null;
        callback?.Invoke(_exitMode, Exited: hasExited);
    }

    // PlayerC.PAS:313
    public void ExitSaveGameCallback(SaveGameEventLog log)
    {
        bool hasExited = false;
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

                GetEngine().StrategicMap.ExecuteExitGame();
                hasExited = true;
            }
            catch
            {
                string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(log.FileName)]);
                GetEngine().StrategicMap.ShowWarning(format);
            }
        }

        InvokeExitCallback(hasExited);
    }

    // PlayerC.PAS:326
    public void SaveGameOnExitCallback(MessageEventLog log)
    {
        if (log.PressedButton == PressedEventLogButton.Yes)
        {
            // Each read of the campaign below follows a test of it, and nothing runs between them.
            string currentFileName = GetEngine().Campaign is not null ? GetEngine().Campaign!.FileName : GetEngine().StrategicMap.FileName;
            if (RtlHost.Files.IsExternalPath(currentFileName) || (GetEngine().Campaign is null && (IsEmpty(GetEngine().StrategicMap.FileName) || DocumentKind.Map.HasExtension(ExtractFileExt(GetEngine().StrategicMap.FileName)))) || (GetEngine().Campaign is not null && (IsEmpty(GetEngine().Campaign!.FileName) || DocumentKind.CampaignMap.HasExtension(ExtractFileExt(GetEngine().StrategicMap.FileName)))))
            {
                StrategicMap strategicMap = GetEngine().StrategicMap;
                SaveGameEventLog saveLog = RefCountedInitialization.Run(
                    () => new SaveGameEventLog(null, holder: CreationHolder()),
                    initialize: built =>
                    {
                        string fileName = Path.GetFileName(currentFileName.Replace('\\', Path.DirectorySeparatorChar));
                        if (IsEmpty(fileName))
                        {
                            fileName = Path.GetFileName(strategicMap.FileName.Replace('\\', Path.DirectorySeparatorChar));
                        }
                        built.DefaultName = !IsEmpty(fileName)
                            ? FileDialogWindow.SaveBaseName(fileName, kind: DocumentKind.ForExtension(ExtractFileExt(fileName)), fromFile: true)
                            : strategicMap.MapName;
                        built.Directory = $"{GetEngine().StartupDirectory}Save\\";
                    });
                RefCountedInitialization.HandOffAndRelease(saveLog, handOff: () => strategicMap.TriggerTypedExecuteEventLog(saveLog, immediate: false, done: ExitSaveGameCallback));
            }
            else
            {
                GameEngine engine = GetEngine();
                string savedName = currentFileName;
                // The save writes the own sibling of an original's name, which stays untouched
                // (own-formats.md 4.2). A throwing exit continuation warns nothing and runs once.
                bool hasExited = false;
                try
                {
                    if (engine.Campaign is not null)
                    {
                        engine.SaveCampaign(FileBoundary.WriteName(engine.Campaign.FileName));
                    }
                    else
                    {
                        engine.SaveHsm(FileBoundary.WriteName(engine.StrategicMap.FileName), progress: null, profile: GameProfile.WorldMap);
                    }

                    engine.StrategicMap.ExecuteExitGame();
                    hasExited = true;
                }
                catch
                {
                    string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CouldNotSaveFormat), arguments: [RtlHost.Files.HostPath(savedName)]);
                    engine.StrategicMap.ShowWarning(format);
                }

                InvokeExitCallback(hasExited);
            }
        }
        else
        {
            if (log.PressedButton == PressedEventLogButton.No)
            {
                GetEngine().StrategicMap.ExecuteExitGame();
                InvokeExitCallback(hasExited: true);
            }
            else
            {
                // A question that closes without an answer counts as Cancel (deviations.md section 164).
                InvokeExitCallback(hasExited: false);
            }
        }
    }

    // PlayerC.PAS:372
    public void ExitNetworkGameCallback(MessageEventLog log)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (log.PressedButton == PressedEventLogButton.Yes && (strategicMap.PlayMode == PlayMode.Simultaneous || strategicMap.CurrentPlayer == strategicMap.SeatedPlayer))
        {
            // The token owns the callback from here on. A callback that stays set blocks the next exit.
            ExitGameCallBack? exitCallback = _exitCallback;
            _exitCallback = null;
            // The initialize step below sets it.
            TokenControl tokenEventControl = null!;
            TerminatePlayerTokenEvent tokenEvent = RefCountedInitialization.Run(
                () => new TerminatePlayerTokenEvent(null),
                initialize: built =>
                {
                    built.Holder = CreationHolder();
                    built.Player = strategicMap.SeatedPlayer;
                    built.ExitCallback = exitCallback;
                    built.ExitMode = _exitMode;
                    tokenEventControl = strategicMap.TokenManager.GetTokenControl(strategicMap.SeatedPlayer);
                });
            RefCountedInitialization.HandOffAndRelease(tokenEvent, handOff: () => tokenEventControl.AddEvent(tokenEvent));
        }
        else
        {
            InvokeExitCallback(hasExited: false);
        }
    }

    // PlayerC.PAS:471
    public void PasswordTryAgainCallback(MessageEventLog log)
    {
        if (log.PressedButton == PressedEventLogButton.Yes)
        {
            PasswordEventLog passwordLog = new(null, holder: CreationHolder());
            RefCountedInitialization.HandOffAndRelease(passwordLog, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(passwordLog, immediate: false, done: ValidatePasswordCallback));
        }
        else
        {
            PasswordFailed();
        }
    }

    // PlayerC.PAS:484
    public void ValidatePasswordCallback(PasswordEventLog log)
    {
        string password = AbilityRules.Encode(log.Password);
        if (log.PressedButton != PressedEventLogButton.Ok || password != _password)
        {
            MessageEventLog messageLog = RefCountedInitialization.Run(
                () => new MessageEventLog(null, holder: CreationHolder()),
                initialize: built =>
                {
                    built.Title = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.WarningText);
                    built.Buttons = MessageEventLogButtons.YesNo;
                    string passwordFailed = AbilityRules.TranslateResourceString(GetEngine(), S: s_passwordFailedText);
                    built.Message.Text = passwordFailed;
                    _ = built.Message.Add("");
                    string translatedText = AbilityRules.TranslateResourceString(GetEngine(), S: s_doYouWantToTryAgainText);
                    _ = built.Message.Add(translatedText);
                });
            RefCountedInitialization.HandOffAndRelease(messageLog, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(messageLog, immediate: false, done: PasswordTryAgainCallback));
        }
        else
        {
            PasswordValidated();
        }
    }

    // PlayerC.PAS:504
    public void ValidatePassword(string password)
    {
        if (GetEngine().StrategicMap.SeatedPlayer is not null)
        {
            SetSeatedPlayer(null);
        }

        _password = password;
        PasswordEventLog log = new(null, holder: CreationHolder());
        RefCountedInitialization.HandOffAndRelease(log, handOff: () => GetEngine().StrategicMap.TriggerTypedExecuteEventLog(log, immediate: false, done: ValidatePasswordCallback));
    }

    // PlayerC.PAS:551
    public void PlayerDisconnected(PlayerId? player)
    {
        if (_disconnectedPlayers.FindIndex(disconnected => disconnected.PlayerIndex == PlayerIdExtensions.ToOriginal(player)) == -1)
        {
            _disconnectedPlayers.Add(new DisconnectedPlayer(PlayerIdExtensions.ToOriginal(player), FramesLeft: 150));
        }
    }

    private static readonly string s_newDayFormat = "Day %d dawns";
    private static readonly string s_turnLimitReachedText = "Sorry, turn limit reached!";
    private static readonly string s_confirmText = "Confirm";
    private static readonly string s_yourAboutToExitMultiPlayerGameText = "You're about to exit a multi-player game!";
    private static readonly string s_doYouWantToContinueExitingText = "Do you want to continue exiting?";
    private static readonly string s_pleaseWaitTillItIsYourTurnText = "Please, wait till it is your turn.";
    private static readonly string s_saveGameFormat = "Save game to %s?";
    private static readonly string s_doYouWantToSaveThisGameText = "Do you want to save this game?";
    private static readonly string s_passwordFailedText = "Password failed!";
    private static readonly string s_doYouWantToTryAgainText = "Do you want to try again?";
}
