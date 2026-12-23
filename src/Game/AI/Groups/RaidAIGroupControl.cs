#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from IndependentAG.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

namespace Aow.Game.AI.Groups;

public class RaidAIGroupControl(CustomNode owner) : AIGroupControl(owner)
{

    // IndependentAG.pas:589
    public override void MoveExecutorDone(object sender)
    {
        switch (State)
        {
            case 1:
                if (MoveExecutor.Status == AIMoveExecutorStatus.OutOfMovePoints)
                {
                    Done();
                }
                else
                {
                    if (MoveExecutor.Status == AIMoveExecutorStatus.Invalidated)
                    {
                        Done();
                    }
                }

                break;
            default:
                break;
        }
    }

    // IndependentAG.pas:576
    public override void TargetFoundEvent(AIGroupTargetFinder sender, AIGroupControlTarget target, ref bool searchDone)
    {
        SetupCP(target);
        // { Original also accepts crDefeat when the efficiency test passes. }
        CombatResult execute = CombatPredictor.Execute();
        if (execute is CombatResult.Victory or CombatResult.Defeat or CombatResult.NoDefenders)
        {
            if (CombatPredictor.GetEfficiency() > 0)
            {
                int efficiency = CombatPredictor.GetEfficiency();
                AITargetData data = target.Data;
                data.Priority = (efficiency / 10) + ((data.Priority * 100) - (target.MovePoints * 5));
                target.Data = data;
                base.TargetFoundEvent(sender, target, ref searchDone);
            }
        }
    }

    public override void ProcessStates()
    {
        switch (State)
        {
            case 0:
                AIGroupTargetFinder finder = RefCountedInitialization.Run(
                    () => new AIGroupTargetFinder(null!),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                {
                    _ = finder.Setup(this);
                    finder.Selector.MovePointsMax = 100;
                    AITargetInfo targetInfo = finder.Selector.TargetInfo;
                    targetInfo.Mode = AITargetMode.Raid;
                    finder.Selector.TargetInfo = targetInfo;
                    ActivatePlugin(finder);
                });
                State++;
                break;
            case 1:
                _ = Targets.Validate();
                if (Targets.Count != 0)
                {
                    Targets.SortOnPriority();
                    SetupME();
                    AIGroupControlTarget target = Targets.GetTargets(0);
                    ExecuteME(target.Location.X, target.Location.Y, mapLevel: target.Location.MapLevel);
                    Targets.Delete(0);
                    State++;
                }
                else
                {
                    Done();
                }

                break;
            case 2:
                AIGroupRazeControl raze = RefCountedInitialization.Run(
                    () => new AIGroupRazeControl(null!),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(raze, handOff: () =>
                {
                    _ = raze.Setup(this);
                    // loads the set byte 04 from in the original
                    raze.Mode = AIGroupRazeControlModes.Always;
                    ActivatePlugin(raze);
                });
                State = 1;
                break;
            default:
                break;
        }
    }
}
