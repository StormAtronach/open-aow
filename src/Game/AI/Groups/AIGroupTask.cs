// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// references, cycles, control, status, state
public class AIGroupTask(CustomNode? owner) : EngineObject(owner), IRefCounted
{
    private int _refCount = 1;
    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private int _processCycles;

    // Activate sets it.
    public AIGroupControl GroupControl { get; protected set; } = null!;
    public AIGroupTaskStatuses Status { get; private set; }
    public int State { get; protected set; } = -1;

    // AIGroup.pas:1361
    public override int AddRef()
    {
        _refCount += 1;
        return _refCount;
    }

    // AIGroup.pas:1367
    public override int Release()
    {
        _refCount -= 1;
        int result = _refCount;
        if (_refCount == 0)
        {
            Dispose();
        }

        return result;
    }

    // AIGroup.pas:1374
    public virtual void Validate()
    {
    }

    // AIGroup.pas:1383
    public virtual bool Busy => Status.Contains(AIGroupTaskStatuses.Activated) && State != -1;

    // AIGroup.pas:1388
    public virtual bool Activate(AIGroupControl control)
    {
        _processCycles = 0;
        GroupControl = control;
        Status |= AIGroupTaskStatuses.Activated;
        State = 0;
        return true;
    }

    // AIGroup.pas:1397
    public virtual void Deactivate() => Status &= ~AIGroupTaskStatuses.Activated;

    // AIGroup.pas:1402
    public virtual bool Process()
    {
        Done();
        return false;
    }

    // AIGroup.pas:1378
    public void Done() => State = -1;

    // AIGroup.pas:1408
    public bool MainProcess()
    {
        try
        {
            _processCycles += 1;
            Validate();
            bool busy = false;
            int cycleCount = 0;
            while (!busy && State != -1 && (cycleCount == 0 || GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0))
            {
                cycleCount += 1;
                busy = Process();
            }
        }
        catch (Exception error)
        {
            string text = $"{GetType().Name} exception during state ({State.ToString(CultureInfo.InvariantCulture)})";
            HostLog.CaughtFailure(RtlHost.Logger, error: error, text: text);
            throw new InvalidOperationException(text);
        }

        return State != -1;
    }
}
