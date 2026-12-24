// Translated from AoWE.pas.
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Rtl;

namespace Aow.Game.Combat.Actions;

public class MoveWallCombatAction(CustomNode? owner) : CombatAction(owner)
{
    // Combat2.pas:1072
    public new const int ClassId = 131_767;

    public byte CombatObjectId { get; set; }
    public int InsideWall { get; set; }

    // Combat2.pas:1075
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        CombatObjectId = persister.Narrow<byte>("CombatObjectId", persister.RawByte("CombatObjectId", value: CombatObjectId));
        InsideWall = persister.RawByte("InsideWall", value: InsideWall.TruncateToByte());
    }

    // Combat2.pas:1082
    protected override ParticipantStatus PrepareParticipants(Battle combat)
        => IsRetiredCombatObject(combat.CombatData.FindId(CombatObjectId))
            ? ParticipantStatus.Cancel
            : ParticipantStatus.Run;

    protected override void ExecuteCore(Battle combat)
    {
        // The action names an object of the battle, which keeps its objects until it ends.
        FastBattleUnit fastBattleUnit = combat.CombatData.FindId<FastBattleUnit>(CombatObjectId)!;
        if (InsideWall == 0)
        {
            fastBattleUnit.State |= FastBattleUnitStates.OutsideWall;
        }

        if (InsideWall == 1)
        {
            fastBattleUnit.State &= ~FastBattleUnitStates.OutsideWall;
        }
    }

    // Combat2.pas:1090
    public override bool Play(CombatViewer viewer)
    {
        Execute(viewer.Combat);
        return false;
    }
}
