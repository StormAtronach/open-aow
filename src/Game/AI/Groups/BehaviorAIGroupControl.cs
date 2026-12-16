#nullable disable warnings
// Translated from BehaviorAG.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;

namespace Aow.Game.AI.Groups;

// TargetSelector
public class BehaviorAIGroupControl : AIGroupControl
{
    public AIGroupTargetSelector TargetSelector { get; }

    // BehaviorAG.pas:150
    public override void Dispose()
    {
        _ = TargetSelector.Release();
        base.Dispose();
    }

    // BehaviorAG.pas:144
    public BehaviorAIGroupControl(CustomNode owner) : base(owner)
    {
        TargetSelector = RefCountedInitialization.Run(
            () => new AIGroupTargetSelector(null),
            initialize: built => built.Holder = CreationHolder());
    }
}
