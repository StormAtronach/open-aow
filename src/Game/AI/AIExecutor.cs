// Translated from AoWE.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

using Aow.Game.Draw;
using Aow.Game.Host;

using Aow.Game.Session;

using Aow.Game.World.Map;
using Aow.Rtl;
using Aow.Rtl.Host;

using static Aow.Rtl.DelphiAssert;

namespace Aow.Game.AI;

// cycles, players, current player, player cycles, status, token done, time mode, time, used
// time, start, token cycles, token cycle, lock count
public sealed partial class AIExecutor(CustomNode? owner) : EngineObject(owner)
{

    public int ProcessCycles { get; set; }

    private readonly List<byte> _players = [];

    public PlayerId? Player { get; private set; } = null;

    private int _playerProcessCycles;

    public AIExecutorStatuses Status { get; private set; }

    private bool _tokenControlDone;
    private readonly AIExecutorProcessTimeMode _processTimeMode = AIExecutorProcessTimeMode.Static;
    private readonly int _processTime = 5_000;
    private int _processTimeUsed;
    private int _processStarted;
    private int _tokenCycles = 5;
    private int _tokenCycle;

    public int LockCount { get; private set; }

    // AI.pas:569
    public override void Dispose() => base.Dispose();

    // AI.pas:575
    public bool RequestProcessTime(int time)
    {
        switch (_processTimeMode)
        {
            case AIExecutorProcessTimeMode.Static:
                int used = _processTimeUsed;
                return used == 0 || time <= _processTime - used;
            case AIExecutorProcessTimeMode.Dynamic:
                return _processTimeUsed == 0 || time < ProcessTimeLeft;
            default:
                return false;
        }
    }

    // AI.pas:593
    public int ProcessTimeLeft
    {
        get
        {
            switch (_processTimeMode)
            {
                case AIExecutorProcessTimeMode.Static:
                    return _processTime - _processTimeUsed;
                case AIExecutorProcessTimeMode.Dynamic:
                    // { Original behavior: the millisecond delta is multiplied by 1000. }
                    int elapsedMilliseconds = PixelFormats.ElapsedMilliseconds;
                    return _processTime - ((elapsedMilliseconds - _processStarted) * 1_000);
                default:
                    return -1;
            }
        }
    }

    // AI.pas:603
    public int ProcessTimeElapsed => _processTimeMode switch
    {
        AIExecutorProcessTimeMode.Static => _processTimeUsed,
        AIExecutorProcessTimeMode.Dynamic => (PixelFormats.ElapsedMilliseconds - _processStarted) * 1_000,
        _ => -1,
    };

    // The host tests read which seats the executor is driving.
    internal bool Drives(PlayerId? player) => _players.IndexOf((byte)PlayerIdExtensions.ToOriginal(player)) != -1;

    // AI.pas:617
    public bool ActivatePlayer(PlayerId? player)
    {
        if (_players.IndexOf((byte)PlayerIdExtensions.ToOriginal(player)) == -1)
        {
            _players.Add(PlayerIdExtensions.ToOriginal(player).TruncateToByte());
            Status |= AIExecutorStatuses.Enabled;
            GetEngine().StrategicMap.Players.GetPlayers(player).AIControl.Activate(this);
            Player ??= player;

            return true;
        }
        else
        {
            return false;
        }
    }

    // AI.pas:630
    public void DeactivatePlayer(PlayerId? player)
    {
        if (_players.IndexOf((byte)PlayerIdExtensions.ToOriginal(player)) != -1)
        {
            _ = _players.Remove(PlayerIdExtensions.ToOriginal(player).TruncateToByte());
            GetEngine().StrategicMap.Players.GetPlayers(player).AIControl.Deactivate();
            if (_players.Count == 0)
            {
                Player = null;
                Status &= ~AIExecutorStatuses.Enabled;
            }
        }
    }

    // AI.pas:644
    public void TokenControlDoneEvent(object? sender, EventArgs e)
    {
        if (!HeadlessHooks.SuppressAI && Status.Contains(AIExecutorStatuses.Enabled) && GetEngine().StrategicMap.PlayMode == PlayMode.Simultaneous)
        {
            _tokenControlDone = true;
            StrategicMap strategicMap = GetEngine().StrategicMap;
            if (strategicMap.CurrentPlayer == PlayerId.Independent && strategicMap.CombatMap is null)
            {
                CaptureTokenCycles(5);
            }
        }
    }

    // AI.pas:654
    public void Lock() => LockCount += 1;

    /// <summary>Stops the computer players until the holder is disposed.</summary>
    public HeldLock LockUntilDispose()
    {
        Lock();
        return new HeldLock("computer players", release: Unlock);
    }

    // AI.pas:659
    public void Unlock()
    {
        Assert(LockCount != 0, message: "", file: "AI.pas", line: 931);
        LockCount -= 1;
    }

    // AI.pas:935
    public void CaptureTokenCycles(int cycles)
    {
        Assert(!Status.Contains(AIExecutorStatuses.TokenLocked), message: "", file: "AI.pas", line: 937);
        Status |= AIExecutorStatuses.TokenLocked;
        GetEngine().StrategicMap.TokenManager.TokenExecutor.Lock();
        _tokenCycle = 0;
        _tokenCycles = cycles;
    }

    // AI.pas:944
    public void TokenCyclesCaptured()
    {
        Assert(Status.Contains(AIExecutorStatuses.TokenLocked), message: "", file: "AI.pas", line: 947);
        Status &= ~AIExecutorStatuses.TokenLocked;
        GetEngine().StrategicMap.TokenManager.TokenExecutor.Unlock();
    }

    // AI.pas:952
    public void Process()
    {
        if (Status.Contains(AIExecutorStatuses.Enabled) && LockCount == 0)
        {
            StrategicMap strategicMap = GetEngine().StrategicMap;
            Status |= AIExecutorStatuses.Executing;
            strategicMap.SynchronizeBegin();
            _processTimeUsed = 0;
            _processStarted = _processTimeMode == AIExecutorProcessTimeMode.Dynamic ? PixelFormats.ElapsedMilliseconds : 0;

            // AI.pas runs SynchroniseEnd and clears aesExecuting after its except. The finally keeps both
            // steps when a throw of the cycle propagates (deviations.md section 27).
            try
            {
                switch (strategicMap.PlayMode)
                {
                    case PlayMode.Turn:
                        if (!strategicMap.Players.GetPlayers(Player).GetBusy() && strategicMap.TokenManager.PlayerReady(Player))
                        {
                            ProcessCycles += 1;
                            _ = strategicMap.Players.GetPlayers(Player).AIControl.Process(this, _tokenControlDone);
                            _tokenControlDone = false;
                        }

                        break;
                    case PlayMode.Simultaneous:
                        if (Status.Contains(AIExecutorStatuses.TokenLocked))
                        {
                            ProcessCycles += 1;
                            bool done = false;
                            int unfinishedPlayerCount = 0;
                            while (!done && ProcessTimeLeft > 0 && Status.Contains(AIExecutorStatuses.Enabled) && unfinishedPlayerCount < _players.Count)
                            {
                                done = GetEngine().StrategicMap.Players.GetPlayers(Player).AIControl.Process(this, _tokenControlDone);
                                if (done)
                                {
                                    _playerProcessCycles += 1;
                                    unfinishedPlayerCount = 0;
                                }
                                else
                                {
                                    unfinishedPlayerCount += 1;
                                }

                                _tokenControlDone = false;
                                if (!done || GetEngine().StrategicMap.Players.GetPlayers(Player).AIControl.GetProcessCyclesMax() <= _playerProcessCycles)
                                {
                                    int index = _players.IndexOf((byte)PlayerIdExtensions.ToOriginal(Player));
                                    index += 1;
                                    _playerProcessCycles = 0;
                                    // AI.pas:997. After the last driven player the index equals the count.
                                    // The original test uses > and the read returns player 0.
                                    // The port wraps to the first driven player. An empty list keeps the player
                                    // DeactivatePlayer already cleared. Under the switch the read returns player 0
                                    // (deviations.md section 30).
                                    if (_players.Count == 0)
                                    {
                                        if (GateSwitches.EmulateOriginalBugs)
                                        {
                                            Player = PlayerId.FromOriginal((sbyte)_players.ItemOrDefault(index, defaultValue: (byte)0));
                                        }
                                    }
                                    else
                                    {
                                        bool pastLast = GateSwitches.EmulateOriginalBugs ? index > _players.Count : index >= _players.Count;
                                        if (pastLast)
                                        {
                                            index = 0;
                                        }

                                        byte nextPlayerNumber = GateSwitches.EmulateOriginalBugs
                                            ? _players.ItemOrDefault(index, defaultValue: (byte)0)
                                            : _players[index];
                                        Player = PlayerId.FromOriginal((sbyte)nextPlayerNumber);
                                    }
                                }
                            }

                            _tokenCycle += 1;
                            if (unfinishedPlayerCount >= _players.Count || _tokenCycle >= _tokenCycles)
                            {
                                TokenCyclesCaptured();
                            }
                        }

                        break;
                    case PlayMode.None:
                    default:
                        break;
                }
            }
            finally
            {
                GetEngine().StrategicMap.SynchronizeEnd();
                Status &= ~AIExecutorStatuses.Executing;
            }
        }
    }
}

public enum AIExecutorProcessTimeMode : byte
{
    Static = 0, Dynamic = 1
}
