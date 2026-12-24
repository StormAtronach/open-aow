// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Combat.Actions;

public class FleeCombatAction(CustomNode? owner) : CombatAction(owner)
{
    // Combat2.pas:1099
    public new const int ClassId = 131_776;

    public byte ObjectId { get; set; }

    // Combat2.pas:1102
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        ObjectId = persister.Narrow<byte>("ObjectId", persister.RawByte("ObjectId", value: ObjectId));
    }

    // Combat2.pas:1108
    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(ObjectId))
            ? ParticipantStatus.Cancel
            : ParticipantStatus.Run;

    protected override void ExecuteCore(Battle combat)
    {
        // The action names an object of the battle, which keeps its objects until it ends.
        CombatObject combatObject = combat.CombatData.FindId(ObjectId)!;
        combatObject.Status |= CombatObjectStatuses.Fled;
    }

    // Combat2.pas:1115
    public override bool Play(CombatViewer viewer)
    {
        Execute(viewer.Combat);
        return false;
    }
}
