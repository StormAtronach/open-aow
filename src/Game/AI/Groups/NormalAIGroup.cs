// Translated from BehaviorAG.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

namespace Aow.Game.AI.Groups;

public class NormalAIGroup : BehaviorAIGroup, IAIGroupClass
{
    // BehaviorAG.pas:163
    public new const int ClassId = 136_292;

    // BehaviorAG.pas:156
    public NormalAIGroup(CustomNode? owner) : base(owner)
    {
        ProcessPriority = 10;
        RecruitmentPriority = 10;
    }

    // BehaviorAG.pas:169
    public override EngineClass GroupControlClass() => EngineClass.Of<NormalAIGroupControl>();

    // BehaviorAG.pas:166
    public static new GroupBehavior Behavior => GroupBehavior.Normal;

}
