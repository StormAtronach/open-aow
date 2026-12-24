// Translated from AoWE.pas.
using System.Diagnostics.CodeAnalysis;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.World.Map;

namespace Aow.Game.AI;

// references, location, group, moves, transporter, path strength
public sealed class AIRecruitmentGroup(CustomNode? owner) : EngineObject(owner), IOwned<AIRecruitmentGroupList>, IOwnedSink<AIRecruitmentGroupList>, IRefCounted
{
    // A reference list holds the recruitment group and owns it only while the list saves or loads it, and
    // nothing else owns it. AcceptsOwner admits only that list.
    public new AIRecruitmentGroupList Owner => GetOwner<AIRecruitmentGroupList>();

    protected sealed override bool AcceptsOwner(CustomNode owner) => owner is AIRecruitmentGroupList;

    void IOwnedSink<AIRecruitmentGroupList>.SetOwner(AIRecruitmentGroupList owner) => SetOwner(owner);

    private int _refCount = 1;

    public MapCoordinate Location { get; set; }
    // The finder sets it with SetGroup, and Dispose clears it. A reader that
    // asks for that state reads the nullable twin.
    [AllowNull]
    public AIGroup Group { get => field!; private set; }
    public AIGroup? GroupOrNull => Group;
    public int MovePoints { get; set; }
    public int TransporterId { get; set; }
    public int PathStrength { get; set; }

    // AIGroup.pas:756
    public override void Dispose()
    {
        SetGroup(null);
        base.Dispose();
    }

    // AIGroup.pas:762
    public override int AddRef()
    {
        _refCount += 1;
        return _refCount;
    }

    // AIGroup.pas:768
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

    // AIGroup.pas:788
    public bool Validate(AIGroupControl control)
    {
        if (Group.Units.Count != 0)
        {
            MapCoordinate location = Group.GetLocation();
            return location.X == Location.X && location.Y == Location.Y && location.MapLevel == Location.MapLevel && Group.Player == control.Group.Player;
        }
        else
        {
            return false;
        }
    }

    // AIGroup.pas:775
    public void SetGroup(AIGroup? group)
    {
        AIGroup? oldGroup = GroupOrNull;
        if (oldGroup != group)
        {
            _ = (oldGroup?.Release());

            _ = (group?.AddRef());
            Group = group;
        }
    }
}
