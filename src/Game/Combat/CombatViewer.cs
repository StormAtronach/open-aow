// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;
using Aow.Rtl.Host;

namespace Aow.Game.Combat;

// Status. Combat. Delay. Speed. Position. Time. Logbook
public sealed class CombatViewer : IDisposable
{
    // Combat2.pas:546
    public CombatViewer(EngineObject creator)
    {
        Creator = creator;
        Combat = new Battle(null) { Holder = Creator.CreationHolder() };
        Time = -1;
        _speed = 5;
        Delay = 5;
    }

    // The node that created this viewer. It and the nodes it creates reach the engine through it.
    public EngineObject Creator { get; }

    // The world map whose seeds the replay leaves as they were. A viewer can run without one.
    private StrategicMap? Map => Creator.FindEngine()?.StrategicMapOrNull;

    public CombatViewerStatuses Status { get; private set; }
    public Battle Combat { get; }
    public int Delay { get; private set; }

    private int _speed;
    private int _replaySeed;
    private bool _replayStarted;

    public int Position { get; private set; }
    public int Time { get; private set; }
    // Initialize sets it, and Finalize clears it again. The viewer reads it only between the two.
    [AllowNull]
    public CombatLogbook Logbook { get => field!; private set; }

    // Combat2.pas:555
    public void Dispose()
    {
        try
        {
            PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, replay: () =>
            {
                if (Status.Contains(CombatViewerStatuses.Initialized))
                {
                    FinalizeCore();
                }

                Combat.Dispose();
            });
        }
        finally
        {
            _replayStarted = false;
        }
    }

    // Combat2.pas:562
    public void Initialize(CombatLogbook logbook)
    {
        if (Status.Contains(CombatViewerStatuses.Initialized))
        {
            Finalize();
        }

        _replayStarted = false;
        bool held = false;
        bool active = false;
        try
        {
            PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, replay: () =>
            {
                Status = CombatViewerStatuses.Initialized;
                _ = logbook.AddRef();
                held = true;
                Logbook = logbook;
                Position = 0;
                Time = -1;
                Combat.CombatData.Assign(logbook.InitialData, engine: Creator.GetEngine());
                Combat.Activate();
                active = true;
                Delay = _speed;
            });
        }
        catch when (!GateSwitches.EmulateOriginalBugs)
        {
            // A logbook that is missing leaves the viewer marked open. The next battle then ends that open while the logbook is still missing.
            TeardownSequence.RunRelease(name: "combat viewer battle", release: () =>
            {
                if (active)
                {
                    Combat.Deactivate();
                    Combat.Clear();
                }
            });
            TeardownSequence.RunRelease(name: "combat viewer log", release: () =>
            {
                if (held)
                {
                    _ = Logbook.Release();
                    Logbook = null;
                }
            });
            TeardownSequence.RunRelease(name: "combat viewer status", release: () => Status &= ~CombatViewerStatuses.Initialized);
            throw;
        }
    }

    // Combat2.pas:575
    public void Finalize()
    {
        try
        {
            PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, replay: FinalizeCore);
        }
        finally
        {
            _replayStarted = false;
        }
    }

    private void FinalizeCore()
    {
        if (Status.Contains(CombatViewerStatuses.Initialized))
        {
            Combat.Deactivate();
            Combat.Clear();
            _ = Logbook.Release();
            Logbook = null;
            Status &= ~CombatViewerStatuses.Initialized;
        }
    }

    // Combat2.pas:587
    public int EndPosition => Logbook.Actions.Count + 1;

    // Combat2.pas:590
    public void SetSpeed(byte speed)
    {
        if (speed == 0)
        {
            speed = 1;
        }

        _speed = speed;
    }

    // Combat2.pas:593
    public void SetPosition(int position) => PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, replay: () => SetPositionCore(position));

    private void SetPositionCore(int position)
    {
        if (Status.Contains(CombatViewerStatuses.Initialized))
        {
            Time = -1;
            if (position > EndPosition)
            {
                position = EndPosition;
            }

            if (position > 0 && position <= Logbook.Actions.Count)
            {
                Combat.Deactivate();
                Combat.CombatData.Assign(Logbook.InitialData, engine: Creator.GetEngine());
                Combat.Activate();
                Position = 0;
                while (position > Position)
                {
                    Position += 1;
                    if (position != Position)
                    {
                        Logbook.Actions.GetCombatActions(Position - 1).Execute(Combat);
                    }
                }
            }
            else
            {
                if (position == 0)
                {
                    Position = 0;
                    Combat.Deactivate();
                    Combat.CombatData.Assign(Logbook.InitialData, engine: Creator.GetEngine());
                    Combat.Activate();
                }
                else
                {
                    Position = EndPosition;
                    Combat.Deactivate();
                    Combat.CombatData.Assign(Logbook.FinalData, engine: Creator.GetEngine());
                    Combat.Activate();
                }
            }
        }
        else
        {
            Position = position;
        }
    }

    // Combat2.pas:629
    public void Play() => Status = (Status | CombatViewerStatuses.Playing) & ~CombatViewerStatuses.Paused;

    // Combat2.pas:632
    public void Pause() => Status |= CombatViewerStatuses.Paused;

    // Combat2.pas:635
    public void Update() => PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, replay: UpdateCore);

    private void UpdateCore()
    {
        if ((Status & (CombatViewerStatuses.Initialized | CombatViewerStatuses.Playing | CombatViewerStatuses.Paused)) == (CombatViewerStatuses.Initialized | CombatViewerStatuses.Playing) && EndPosition != Position)
        {
            bool playing = false;
            if (Position == 0)
            {
                Time += 1;
                if (Time >= Delay)
                {
                    Position = 1;
                    Time = -1;
                }
            }

            while (true)
            {
                bool isInRange = Position > 0;
                if (isInRange)
                {
                    int count = Logbook.Actions.Count;
                    isInRange = Position <= count;
                }

                if (!(isInRange && !playing))
                {
                    break;
                }

                Time += 1;
                playing = Logbook.Actions.GetCombatActions(Position - 1).Play(this);
                if (!playing)
                {
                    Position += 1;
                    Delay = _speed;
                    Time = -1;
                }
            }

            if (EndPosition == Position)
            {
                SetPosition(EndPosition);
            }
        }
    }

    // Combat2.pas:667
    public void ShowObject(CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
        => PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, argument: surface, replay: lockedSurface => ShowObjectCore(combatObject, frame, direction, x, y, surface: in lockedSurface));

    private void ShowObjectCore(CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        if (Logbook.Actions.Count >= Position)
        {
            Logbook.Actions.GetCombatActions(Position - 1).ShowObject(this, combatObject, frame, direction, x, y, surface);
        }
        else
        {
            combatObject.Show(frame, direction, x, y, surface);
        }
    }

    // Combat2.pas:674
    public void ShowFieldObject(CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
        => PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, argument: surface, replay: lockedSurface => ShowFieldObjectCore(combatObject, frame, direction, x, y, surface: in lockedSurface));

    private void ShowFieldObjectCore(CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface)
    {
        bool isInRange = Position > 0;
        if (isInRange)
        {
            int count = Logbook.Actions.Count;
            isInRange = Position <= count;
        }

        if (isInRange)
        {
            Logbook.Actions.GetCombatActions(Position - 1).ShowFieldObject(this, combatObject, frame, direction, x, y, surface);
        }
        else
        {
            combatObject.Show(frame, direction, x, y, surface);
        }
    }

    // Combat2.pas:681
    public void ShowFightingObjects(int frame, int x, int y, in LockedSurface surface)
        => PresentationSeedGuard.ProtectCombatReplay(Map, replaySeed: ref _replaySeed, replayStarted: ref _replayStarted, argument: surface, replay: lockedSurface => ShowFightingObjectsCore(frame, x, y, surface: in lockedSurface));

    private void ShowFightingObjectsCore(int frame, int x, int y, in LockedSurface surface)
    {
        bool isInRange = Position > 0;
        if (isInRange)
        {
            int count = Logbook.Actions.Count;
            isInRange = Position <= count;
        }

        if (isInRange)
        {
            Logbook.Actions.GetCombatActions(Position - 1).ShowFightingObjects(this, frame, x, y, surface);
        }
    }

    // Combat2.pas:688
    public void DefaultShowFightingObjects(CombatObject? source, CombatObject? target, int frame, int x, int y, in LockedSurface surface)
    {
        if (target is not null)
        {
            if (target.Side == CombatSideIndex.Attacker)
            {
                ShowObject(target, frame, direction: 3, x, y, surface);
            }
            else
            {
                ShowObject(target, frame, direction: 5, x + 25, y, surface);
            }
        }

        if (source is not null)
        {
            if (source.Side == CombatSideIndex.Attacker)
            {
                ShowObject(source, frame, direction: 2, x, y + 15, surface);
            }
            else
            {
                ShowObject(source, frame, direction: 6, x + 25, y + 15, surface);
            }
        }
    }
}
