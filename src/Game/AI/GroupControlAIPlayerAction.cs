// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.AI;

// group cycles, group control
public class GroupControlAIPlayerAction(CustomNode? owner) : AIPlayerAction(owner), IAIPlayerActionClass
{
    [SuppressMessage("Style", "IDE0052:Remove unread private members", Justification = "Construction snapshots record this field, and the Delphi field is only written.")]
    private int _groupProcessCycles;
    private AIGroupControl? _groupControl;

    // AI.pas:1054
    public override void Dispose()
    {
        DeactivateGroupControl();
        base.Dispose();
    }

    // AI.pas:1083
    public override bool Process()
    {
        _groupProcessCycles += 1;
        try
        {
            bool busy = false;
            bool done = false;
            while (!done && !busy && GetEngine().StrategicMap.AIExecutor.ProcessTimeLeft > 0)
            {
                if (_groupControl is null)
                {
                    Control.Player.AIGroups.SortOnProcessPriority();
                    // FindIndex returns -1 where the loop left the count. Status.Contains reads the set.
                    int index = Control.Player.AIGroups.FindIndex(static group => !group.Status.Contains(AIGroupStatuses.Done));
                    if (index >= 0)
                    {
                        ActivateGroupControl(Control.Player.AIGroups.GetGroups(index));
                    }
                    else
                    {
                        done = true;
                    }
                }

                AIGroupControl? control = _groupControl;
                if (control is not null)
                {
                    busy = control.Process(false);
                    if (!busy)
                    {
                        DeactivateGroupControl();
                    }
                }
                else
                {
                    done = true;
                }
            }

            return !done;
        }
        catch (Exception error)
        {
            HostLog.DebugFallback(RtlHost.Logger, error: error, location: "GroupControlAIPlayerAction.Process");
            return false;
        }
    }

    // AI.pas:1063
    public void ActivateGroupControl(AIGroup group)
    {
        DeactivateGroupControl();
        _groupControl = group.CreateGroupControl();
        bool isActive = false;
        try
        {
            _groupControl.Activate();
            isActive = true;
        }
        finally
        {
            // A group whose control did not start does not keep it (deviations.md section 273).
            if (!isActive)
            {
                TeardownSequence.RunRelease("group control", release: DeactivateGroupControl);
            }
        }
    }

    // AI.pas:1070
    public void DeactivateGroupControl()
    {
        AIGroupControl? control = _groupControl;
        if (control is not null)
        {
            TeardownSequence teardown = new();
            teardown.Step("deactivate group control", step: control.Deactivate);
            teardown.Step("dispose group control", step: () => _groupControl?.Dispose());
            _groupControl = null;
            teardown.Finish();
        }
    }

    // AI.pas:1060
    public static new int Priority => 20;

}
