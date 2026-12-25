// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

namespace Aow.Game.Combat.Actions;

public class CombatObjectTurnDoneCombatAction(CustomNode? owner) : CombatAction(owner)
{
    // Combat2.pas:1038
    public new const int ClassId = 131_772;

    public byte CombatObjectId { get; set; }

    // Combat2.pas:1041
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        CombatObjectId = persister.Narrow<byte>("CombatObjectId", persister.RawByte("CombatObjectId", value: CombatObjectId));
    }

    // Combat2.pas:1047
    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(CombatObjectId))
            ? ParticipantStatus.Cancel
            : ParticipantStatus.Run;

    protected override void ExecuteCore(Battle combat)
    {
        // The action names an object of the battle, which keeps its objects until it ends.
        CombatObject combatObject = combat.CombatData.FindId(CombatObjectId)!;
        combatObject.Status |= CombatObjectStatuses.TurnDone;
    }

    // Combat2.pas:1054
    public override bool Play(CombatViewer viewer)
    {
        if (viewer.Time == 0)
        {
            Execute(viewer.Combat);
        }

        return viewer.Delay > viewer.Time;
    }
}
