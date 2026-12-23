// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

// RefCount
public class CombatAction(CustomNode? owner) : EngineObject(owner), IOwned<CombatActionList>, IOwnedSink<CombatActionList>, IRefCounted
{
    // A reference list holds the action and owns it only while the list saves or loads it, and
    // nothing else owns it. AcceptsOwner admits only that list, so the cast never fails.
    public new CombatActionList Owner => GetOwner<CombatActionList>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is CombatActionList;

    void IOwnedSink<CombatActionList>.SetOwner(CombatActionList owner) => SetOwner(owner);

    public int RefCount { get; private set; } = 1;

    // Combat2.pas:701
    public override int AddRef()
    {
        RefCount += 1;
        return RefCount;
    }

    // Combat2.pas:704
    public override int Release()
    {
        RefCount -= 1;
        int refCount = RefCount;
        int result = refCount;
        if (refCount == 0)
        {
            Dispose();
        }

        return result;
    }

    // A touch move reads this after it builds the action. Healing always succeeds. The other touch
    // actions report the result they stored. A combat action that is not a touch action is not asked.
    public virtual bool TouchSucceeded => false;

    // Combat2.pas:713
    public virtual string GetName() => GetType().Name;

    protected internal enum ParticipantStatus : byte
    {
        Run,
        SkipTarget,
        Cancel,
    }

    // Records a gate outcome observed during live execution so CombatViewer replays on fresh
    // unretired copies skip the same target-side or cancelled action without altering PersistFields.
    private ParticipantStatus _recordedGate;

    // intf_P3_02.inc:42
    // Single gate for every queued or direct combat action: a retired source cancels the action,
    // a retired target skips only the target-side body while source-side effects still run, and
    // multi-target actions filter retired ids before running.
    public void Execute(Battle combat)
    {
        ParticipantStatus status = PrepareAndRecordGate(combat);
        ExecutePrepared(combat, status: status);
    }

    internal ParticipantStatus PrepareAndRecordGate(Battle combat)
    {
        ParticipantStatus status = PrepareParticipants(combat);
        if (status > _recordedGate)
        {
            _recordedGate = status;
        }

        return _recordedGate;
    }

    internal void ExecutePrepared(Battle combat, ParticipantStatus status)
    {
        switch (status)
        {
            case ParticipantStatus.Cancel:
                return;
            case ParticipantStatus.SkipTarget:
                ExecuteSourceOnlyCore(combat);
                return;
            case ParticipantStatus.Run:
            default:
                ExecuteCore(combat);
                return;
        }
    }

    protected static bool IsRetiredCombatObject(CombatObject? combatObject)
        => combatObject is CombatUnit { Troop.IsRetired: true };

    protected virtual ParticipantStatus PrepareParticipants(Battle combat) => ParticipantStatus.Run;

    protected virtual void ExecuteCore(Battle combat) => throw AbstractErrorException.Create("Abstract Error");

    protected virtual void ExecuteSourceOnlyCore(Battle combat)
    {
    }

    // intf_P3_02.inc:43
    public virtual bool Play(CombatViewer viewer) => throw AbstractErrorException.Create("Abstract Error");

    // Combat2.pas:716
    public virtual void ShowObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface) => combatObject.Show(frame, direction, x, y, surface);

    // Combat2.pas:721
    public virtual void ShowFieldObject(CombatViewer viewer, CombatObject combatObject, int frame, int direction, int x, int y, in LockedSurface surface) => combatObject.Show(frame, direction, x, y, surface);

    // Combat2.pas:726
    public virtual void ShowFightingObjects(CombatViewer viewer, int frame, int x, int y, in LockedSurface surface)
    {
    }
}
