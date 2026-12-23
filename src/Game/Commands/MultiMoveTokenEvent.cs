// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Game.Combat;
using Aow.Game.Net;
using Aow.Rtl.Host;

namespace Aow.Game.Commands;

// events, simultaneous
public class MultiMoveTokenEvent : TokenEvent
{
    public new const int ClassId = 135_442;

    public TokenEventList Events { get; }

    public bool Simultaneous { get; set; }

    // MoveT.PAS:3293
    public override void Dispose()
    {
        // Null when the constructor failed before it was created.
        Events?.Dispose();
        base.Dispose();
    }

    // MoveT.PAS:3302
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        persister.Object("Events", objectValue: Events);
        Simultaneous = persister.Boolean("Simultaneous", value: Simultaneous);
    }

    // MoveT.PAS:3286
    public MultiMoveTokenEvent(CustomNode? owner) : base(owner)
    {
        try
        {
            Events = new TokenEventList(null) { Holder = CreationHolder() };
            Simultaneous = true;
        }
        catch
        {
            RefCountedInitialization.ReleaseOnFailure(this);
            throw;
        }
    }

    // MoveT.PAS:3309
    public override ExecuteResult Execute(TokenExecutor executor)
    {
        TokenEventList events = Events;
        bool isValid;
        int index;
        if (executor.ExecuteCount == 0)
        {
            index = events.Count;
            isValid = true;
            while (index != 0)
            {
                index -= 1;
                // Port mode combines every result. The original retains the first event's result
                // (deviations.md section 108).
                isValid = GateSwitches.EmulateOriginalBugs ? events[index].Validate() : isValid & events[index].Validate();
            }

            executor.ReportValidated(this, isValid: isValid);
        }
        else
        {
            isValid = true;
        }

        ExecuteResult moveResult;
        if (isValid)
        {
            if (Simultaneous)
            {
                index = events.Count - 1;
                for (; index >= 0; index -= 1)
                {
                    moveResult = events[index].Execute(executor);
                    if (moveResult is ExecuteResult.Done or ExecuteResult.DoneHalt)
                    {
                        events.Delete(index);
                    }
                }
            }
            else
            {
                moveResult = ExecuteResult.Done;
                while (moveResult is ExecuteResult.Done or ExecuteResult.DoneHalt && Events.Count > 0)
                {
                    moveResult = events[0].Execute(executor);
                    if (moveResult is ExecuteResult.Done or ExecuteResult.DoneHalt)
                    {
                        events.Delete(0);
                    }
                }
            }
        }

        moveResult = !isValid || Events.Count == 0 ? ExecuteResult.Done : ExecuteResult.Retry;

        return moveResult;
    }
}
