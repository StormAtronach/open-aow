// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Audio;
using Aow.Game.Combat;
using Aow.Game.Events;
using Aow.Game.Host;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Spells;
using Aow.Game.World.Map;
using Aow.Rtl.Host;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiStrings;

namespace Aow.Game.Session;

public sealed class SimultaneousPlayerControl(CustomNode? owner) : PlayerControl(owner)
{
    public new const int ClassId = 131_665;

    // PlayerC.PAS:1343
    public override void NewDay()
    {
        GetEngine().StrategicMap.Selection.UnselectLocation();
        base.NewDay();
        for (int playerNumber = 0, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            NewTurn(PlayerId.FromOriginal((sbyte)playerNumber));
        }

        _ = AudioPlayback.PlaySample("SFX\\EVENTS\\NEWTURN.WAV");
        if (GetEngine().Registry.GetAutoSave())
        {
            AutoSave();
        }
    }

    // PlayerC.PAS:1258
    public override void NewTurn(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (player == strategicMap.SeatedPlayer)
        {
            if (strategicMap.Players.GetPlayers(player).PlayerType == PlayerType.Human)
            {
                if (strategicMap.Day == 1)
                {
                    if (strategicMap.GameType == GameType.Custom)
                    {
                        ShowBookEventLog log = new(null, holder: CreationHolder());
                        RefCountedInitialization.HandOffAndRelease(log, handOff: () => strategicMap.TriggerExecuteEventLog(log, immediate: false, done: null));
                    }

                    StrategicMap engineStrategicMap = GetEngine().StrategicMap;
                    if (engineStrategicMap.Players.GetPlayers(player).MagicControl.ResearchSpellId is null)
                    {
                        SpellList spells = new();
                        engineStrategicMap.Players.GetPlayers(player).MagicControl.ListResearchSpells(spells, spellTypes: SpellTypes.Combat | SpellTypes.Unit | SpellTypes.Global);
                        if (spells.GetCount() > 0)
                        {
                            PlayerMagicEventLog research = RefCountedInitialization.Run(
                                () => new PlayerMagicEventLog(null, holder: CreationHolder()),
                                initialize: built =>
                                {
                                    built.Mode = PlayerMagicEventLog.EventMode.StartResearch;
                                });
                            RefCountedInitialization.HandOffAndRelease(research, handOff: () => GetEngine().StrategicMap.TriggerExecuteEventLog(research, immediate: false, done: null));
                        }
                    }
                }
                else
                {
                    StrategicMap resetTurnTimerStrategicMap = GetEngine().StrategicMap;
                    resetTurnTimerStrategicMap.ResetTurnTimer();
                    resetTurnTimerStrategicMap.EnableTurnTimer();
                }
            }
        }

        base.NewTurn(player);
        StrategicMap handSeatToAIStrategicMap = GetEngine().StrategicMap;
        if (HeadlessHooks.HandSeatToAI(handSeatToAIStrategicMap.Players.GetPlayers(player).PlayerType))
        {
            if (handSeatToAIStrategicMap.Players.GetPlayers(player).Status == PlayerStatus.Playing)
            {
                _ = handSeatToAIStrategicMap.AIExecutor.ActivatePlayer(player);
            }
        }
    }

    // PlayerC.PAS:1663
    public override void ValidateTurnTiming()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.TurnTimerEnabled && strategicMap.TurnTimeLeft <= 0)
        {
            if (strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).GameOverStatus == GameOverStatus.None && !strategicMap.Players.GetPlayers(strategicMap.SeatedPlayer).SingleProcessCycle)
            {
                if (strategicMap.TokenManager.PlayerReady(strategicMap.SeatedPlayer))
                {
                    _ = AbilityRules.EndPlayerTurn(strategicMap.SeatedPlayer, engine: GetEngine());
                }
            }
        }
    }

    // PlayerC.PAS:1299
    public override void Setup()
    {
        base.Setup();
        GetEngine().StrategicMap.TokenManager.TokenExecutor.HoldTokenControl = false;
    }

    // PlayerC.PAS:1364
    public override void StartNewMap()
    {
        base.StartNewMap();
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.ShowIndependentMoves = false;
        for (int playerNumber = 0, last = strategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (playerNumber == 0 || strategicMap.Players.GetPlayers(playerNumber).PlayerType != PlayerType.Independent)
            {
                strategicMap.Players.GetPlayers(playerNumber).Status = PlayerStatus.Playing;
            }
        }

        strategicMap.Players.Update();
        strategicMap.CurrentPlayer = PlayerId.Independent;
        SeatFirstLocalHuman();
        GetEngine().StrategicMap.NotifySeatedPlayerChanged();
        AssertSeatedLocalHuman();
        GetEngine().StrategicMap.ResetSeatedPlayerView();
        StrategicMap activateTokenControlStrategicMap = GetEngine().StrategicMap;
        activateTokenControlStrategicMap.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(activateTokenControlStrategicMap.CurrentPlayer));
        NewTurnEventLog log = RefCountedInitialization.Run(
            () => new NewTurnEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.TurnPlayer = GetEngine().StrategicMap.SeatedPlayer;
                built.Mode = NewTurnEventLogMode.Dialog;
                built.DialogStyle = NewTurnEventLogDialogStyles.Closeable;
                built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_letGameBeginText);
            });
        ShowStartWindow(log);

        NewDay();
    }

    // PlayerC.PAS:1584. The assert guards a seated local human. An empty list has none, so the
    // port skips it. Under the switch the empty read seated the independent player and the assert runs.
    internal void AssertSeatedLocalHuman()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.Players.LocalHumanPlayers.Count > 0 || GateSwitches.EmulateOriginalBugs)
        {
            Assert(strategicMap.SeatedPlayer != PlayerId.Independent, message: "", file: "PlayerC.PAS", line: 1584);
        }
    }

    // PlayerC.PAS:1639
    public override void StartLoadedMap()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        PlayerId? localHuman = strategicMap.Players.FirstLocalHuman();
        Player? passwordPlayer = localHuman is null ? null : strategicMap.Players.GetPlayers(localHuman);
        if (passwordPlayer is not null && !IsEmpty(passwordPlayer.Settings))
        {
            ValidatePassword(passwordPlayer.Settings);
        }
        else
        {
            ContinueLoadedMap();
        }
    }

    // PlayerC.PAS:1636
    public override void PasswordValidated() => ContinueLoadedMap();

    // PlayerC.PAS:1652
    public override void SetPlayerGameOverStatus(PlayerId? player, GameOverStatus status)
    {
        base.SetPlayerGameOverStatus(player, status);
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.Players.GetPlayers(player).Status = PlayerStatus.Terminated;
        strategicMap.TokenManager.TokenExecutor.GetTokenControl(player).Active = false;
        strategicMap.Players.Update();
        strategicMap.TriggerPlayerTerminatedEvent(player);
        StrategicMap engineStrategicMap = GetEngine().StrategicMap;
        if (engineStrategicMap.Players.LocalHumanPlayers.Count == 0)
        {
            engineStrategicMap.TriggerGameTerminatedEvent();
        }
        else
        {
            EndTurn(player);
        }
    }

    // PlayerC.PAS:1646
    public override void GameOverEventHandled(PlayerId? player)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (!GateSwitches.EmulateOriginalBugs && strategicMap.SeatedPlayer is null && strategicMap.GameStatus == StrategicMapGameStatus.Terminated)
        {
            return;
        }

        GetEngine().StrategicMap.SetSeatedPlayer(null);
        GetEngine().StrategicMap.TriggerGameTerminatedEvent();
    }

    // PlayerC.PAS:1305
    public override void EndTurn(PlayerId? player)
    {
        GetEngine().StrategicMap.Players.GetPlayers(player).SetEndTurn(true);
        bool areAllDone = true;
        int playerNumber = 1;
        while (areAllDone && playerNumber != GetEngine().StrategicMap.Players.Count)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            areAllDone = strategicMap.Players.GetPlayers(playerNumber).Status != PlayerStatus.Playing || strategicMap.Players.GetPlayers(playerNumber).SingleProcessCycle;
            playerNumber += 1;
        }

        if (areAllDone)
        {
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            if (engineStrategicMap.SeatedPlayer == player)
            {
                engineStrategicMap.ClearExecuteEventLogBuffer();
            }

            StrategicMap lockRelationsChangedStrategicMap = GetEngine().StrategicMap;
            using (lockRelationsChangedStrategicMap.LockRelationsChanged())
            {
                playerNumber = 0;
                int last = lockRelationsChangedStrategicMap.Players.Count - 1;
                for (; playerNumber <= last; playerNumber += 1)
                {
                    StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
                    if (getPlayersStrategicMap.Players.GetPlayers(playerNumber).Status == PlayerStatus.Playing)
                    {
                        if (HeadlessHooks.HandSeatToAI(getPlayersStrategicMap.Players.GetPlayers(playerNumber).PlayerType))
                        {
                            getPlayersStrategicMap.AIExecutor.DeactivatePlayer(PlayerId.FromOriginal((sbyte)playerNumber));
                        }

                        // The initialize step below sets it.
                        EventLogbook logbook = null!;
                        EndTurnEventLog log = RefCountedInitialization.Run(
                            () => new EndTurnEventLog(null, holder: CreationHolder()),
                            initialize: built =>
                            {
                                logbook = GetEngine().StrategicMap.Players.GetPlayers(playerNumber).EventLogbook;
                            });
                        RefCountedInitialization.HandOffAndRelease(log, handOff: () => logbook.AddEvent(log));
                    }

                    ITurnCycle.WalkEndTurnBelow(GetEngine().StrategicMap, player: PlayerId.FromInt32(playerNumber));
                }
            }

            NewDay();
        }
    }

    // PlayerC.PAS:1354
    private void StartGameCallback(HeldLock? executorLock)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        if (strategicMap.ConnectionType != PlayerConnectionType.Network)
        {
            executorLock?.Dispose();
            strategicMap.ResetTurnTimer();
            strategicMap.EnableTurnTimer();
        }
    }

    // PlayerC.PAS:1585, 1621. The computer players wait until the player closes the first window. The original
    // takes the lock after the window, so a window that ends at once gives back a lock that nobody holds. The lock
    // comes first here, and a window that fails gives it back (deviations.md section 271).
    private void ShowStartWindow(NewTurnEventLog log)
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        HeldLock? executorLock = strategicMap.ConnectionType == PlayerConnectionType.Network ? null : strategicMap.AIExecutor.LockUntilDispose();
        bool isShown = false;
        try
        {
            RefCountedInitialization.HandOffAndRelease(log, handOff: () => strategicMap.TriggerExecuteEventLog(log, immediate: false, done: _ => StartGameCallback(executorLock)));
            isShown = true;
        }
        finally
        {
            if (!isShown)
            {
                executorLock?.Dispose();
            }
        }

        if (executorLock is null)
        {
            strategicMap.ResetTurnTimer();
            strategicMap.EnableTurnTimer();
        }
    }

    // PlayerC.PAS:1603
    public void ContinueLoadedMap()
    {
        StrategicMap strategicMap = GetEngine().StrategicMap;
        strategicMap.ShowIndependentMoves = false;
        SeatFirstLocalHuman();
        // The seat is final here. Activation left the constructor seat's fog.
        strategicMap.RebuildSeatedFog();
        GetEngine().StrategicMap.NotifySeatedPlayerChanged();
        GetEngine().StrategicMap.ResetSeatedPlayerView();
        for (int playerNumber = 0, last = GetEngine().StrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            StrategicMap engineStrategicMap = GetEngine().StrategicMap;
            Player? player = engineStrategicMap.Players.GetPlayers(playerNumber);
            if (player.Status == PlayerStatus.Playing && HeadlessHooks.HandSeatToAI(player.PlayerType))
            {
                _ = engineStrategicMap.AIExecutor.ActivatePlayer(PlayerId.FromOriginal((sbyte)playerNumber));
            }
        }

        StrategicMap getPlayersStrategicMap = GetEngine().StrategicMap;
        for (int playerNumber = 0, last = getPlayersStrategicMap.Players.Count - 1; playerNumber <= last; playerNumber++)
        {
            if (getPlayersStrategicMap.Players.GetPlayers(playerNumber).Status != PlayerStatus.Playing)
            {
                getPlayersStrategicMap.TokenManager.TokenControls[PlayerId.FromOriginal(playerNumber)].Active = false;
            }
        }

        getPlayersStrategicMap.TokenManager.TokenExecutor.ActivateTokenControl(PlayerIdExtensions.ToOriginal(getPlayersStrategicMap.CurrentPlayer));
        NewTurnEventLog log = RefCountedInitialization.Run(
            () => new NewTurnEventLog(null, holder: CreationHolder()),
            initialize: built =>
            {
                built.TurnPlayer = GetEngine().StrategicMap.SeatedPlayer;
                built.Mode = NewTurnEventLogMode.Dialog;
                built.DialogStyle = NewTurnEventLogDialogStyles.Closeable;
                built.Text = AbilityRules.TranslateResourceString(GetEngine(), S: s_gameContinuesText);
            });
        ShowStartWindow(log);
    }

    private static readonly string s_letGameBeginText = "Let the game begin";
    private static readonly string s_gameContinuesText = "The game continues";
}
