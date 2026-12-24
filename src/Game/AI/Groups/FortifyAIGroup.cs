// Translated from MainAG.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

namespace Aow.Game.AI.Groups;

public class FortifyAIGroup : AIGroup, IAIGroupClass
{
    // MainAG.pas:247
    public new const int ClassId = 136_281;

    // MainAG.pas:240
    public FortifyAIGroup(CustomNode? owner) : base(owner)
    {
        ProcessPriority = 15;
        RecruitmentPriority = 0;
    }

    // MainAG.pas:253
    public override EngineClass GroupControlClass() => EngineClass.Of<FortifyAIGroupControl>();

    // MainAG.pas:250
    public static new GroupBehavior Behavior => GroupBehavior.Fortify;

}
