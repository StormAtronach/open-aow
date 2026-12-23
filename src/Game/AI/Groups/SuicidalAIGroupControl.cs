#nullable disable warnings
// Translated from MainAG.pas.
using Aow.Engine.Nodes;

using Aow.Game.Combat;

namespace Aow.Game.AI.Groups;

public class SuicidalAIGroupControl(CustomNode owner) : AIGroupControl(owner)
{

    // MainAG.pas:750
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

    // MainAG.pas:738
    public override void TargetFoundEvent(AIGroupTargetFinder sender, AIGroupControlTarget target, ref bool searchDone)
    {
        SetupCP(target);
        CombatResult execute = CombatPredictor.Execute();
        if (execute is CombatResult.Victory or CombatResult.Defeat or CombatResult.NoDefenders)
        {
            if (CombatPredictor.GetEfficiency() > 0)
            {
                int efficiency = CombatPredictor.GetEfficiency();
                AITargetData data = target.Data;
                data.Priority = efficiency + ((data.Priority * 100) - (target.MovePoints * 5));
                target.Data = data;
                base.TargetFoundEvent(sender, target, ref searchDone);
            }
        }
    }

    // MainAG.pas:759
    public override void ProcessStates()
    {
        switch (State)
        {
            case 0:
                AIGroupTargetFinder finder = RefCountedInitialization.Run(
                    () => new AIGroupTargetFinder(null),
                    initialize: built => built.Holder = CreationHolder());
                RefCountedInitialization.HandOffAndRelease(finder, handOff: () =>
                {
                    _ = finder.Setup(this);
                    finder.Selector.MovePointsMax = 100;
                    ActivatePlugin(finder);
                });
                State += 1;
                break;
            case 1:
                _ = Targets.Validate();
                if (Targets.Count != 0)
                {
                    Targets.SortOnPriority();
                    SetupME();
                    AIGroupControlTarget targetLocation = Targets.GetTargets(0);
                    AIGroupControlTarget target = Targets.GetTargets(0);
                    ExecuteME(Targets.GetTargets(0).Location.X, target.Location.Y, mapLevel: targetLocation.Location.MapLevel);
                    Targets.Delete(0);
                }
                else
                {
                    Done();
                }

                break;
            default:
                break;
        }
    }
}
