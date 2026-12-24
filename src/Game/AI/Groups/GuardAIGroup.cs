// Translated from IndependentAG.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

namespace Aow.Game.AI.Groups;

public class GuardAIGroup : AIGroup, IAIGroupClass
{
    // IndependentAG.pas:144
    public new const int ClassId = 136_275;

    // IndependentAG.pas:137
    public GuardAIGroup(CustomNode? owner) : base(owner)
    {
        ProcessPriority = 1;
        RecruitmentPriority = 2;
    }

    // IndependentAG.pas:150
    public override EngineClass GroupControlClass() => EngineClass.Of<GuardAIGroupControl>();

    // IndependentAG.pas:147
    public static new GroupBehavior Behavior => GroupBehavior.Guard;

}
