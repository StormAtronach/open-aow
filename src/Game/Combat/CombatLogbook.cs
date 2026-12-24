// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Combat;

// RefCount. InitialData. FinalData. Actions. result flag
public sealed class CombatLogbook : EngineObject, IRefCounted
{
    // Combat2.pas:381
    public new const int ClassId = 131_749;

    // Combat2.pas:349
    public CombatLogbook(CustomNode? owner) : base(owner)
    {
        _refCount = 1;
        try
        {
            Actions = new CombatActionList(null) { Holder = CreationHolder() };
            FinalData = new CombatData(null) { Holder = CreationHolder() };
            InitialData = new CombatData(null) { Holder = CreationHolder() };
            PlayerEliminated = false;
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    private int _refCount;

    public CombatData InitialData { get; }
    public CombatData FinalData { get; }
    public CombatActionList Actions { get; }
    public CombatResult CombatResult { get; }

    public bool PlayerEliminated { get; set; }

    // Combat2.pas:359
    public override void Dispose()
    {
        Clear();
        // A logbook whose constructor threw is released half built, so these tests are live.
        Actions?.Dispose();
        FinalData?.Dispose();
        InitialData?.Dispose();
        base.Dispose();
    }

    // Combat2.pas:396
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("InitialData", objectValue: InitialData);
        persister.Object("FinalData", objectValue: FinalData);
        persister.Object("Actions", objectValue: Actions);
        PlayerEliminated = persister.Boolean("PlayerEliminated", value: PlayerEliminated);
    }

    // Combat2.pas:384
    public override int AddRef()
    {
        _refCount += 1;
        return _refCount;
    }

    // Combat2.pas:387
    public override int Release()
    {
        _refCount -= 1;
        int refCount = _refCount;
        int result = refCount;
        if (refCount == 0)
        {
            Dispose();
        }

        return result;
    }

    // Combat2.pas:374
    public override void Clear()
    {
        FinalData.Clear();
        InitialData.Clear();
        Actions.Clear();
    }

    // Combat2.pas:368
    public void SetInitialData(CombatData data) => InitialData.Assign(data, engine: GetEngine());

    // Combat2.pas:371
    public void SetFinalData(CombatData data) => FinalData.Assign(data, engine: GetEngine());
}
