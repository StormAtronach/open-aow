// Translated from BehaviorAG.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

namespace Aow.Game.AI.Groups;

public class ExpanderAIGroup : BehaviorAIGroup, IAIGroupClass
{
    // BehaviorAG.pas:502
    public new const int ClassId = 136_290;

    // BehaviorAG.pas:495
    public ExpanderAIGroup(CustomNode? owner) : base(owner)
    {
        ProcessPriority = 10;
        RecruitmentPriority = 10;
    }

    // BehaviorAG.pas:508
    public override EngineClass GroupControlClass() => EngineClass.Of<ExpanderAIGroupControl>();

    // BehaviorAG.pas:505
    public static new GroupBehavior Behavior => GroupBehavior.Expand;

}
