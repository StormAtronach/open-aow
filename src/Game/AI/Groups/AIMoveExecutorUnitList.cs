#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Magic.Abilities;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// children
public class AIMoveExecutorUnitList(CustomNode? owner) : OwningNode(owner), IChildList<AIMoveExecutorUnit>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only an AIMoveExecutorUnit.
    public AIMoveExecutorUnit this[int index] => GetChild<AIMoveExecutorUnit>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is AIMoveExecutorUnit;

    int IChildSink<AIMoveExecutorUnit>.AddChild(AIMoveExecutorUnit child) => AddChild(child);

    // AIGroup.pas:4328
    public AIMoveExecutorUnit GetUnits(int index) => this[index];

    // AIGroup.pas:4333
    public int IndexOfUnitId(int id) => this.FindLastIndex(unit => unit.UnitId == id);

    // AIGroup.pas:4344
    public int IndexOfUnit(Troop? troop) => this.FindLastIndex(unit => unit.Troop == troop);

    // AIGroup.pas:4355
    public int FindStatusUnit(AIMoveExecutorUnitStatus status) => this.FindLastIndex(unit => unit.Status == status);

    // AIGroup.pas:4366
    public int ValidateSelection(int selection)
    {
        int unitCount = Count;
        if (unitCount > 8)
        {
            unitCount = 8;
        }

        return selection & AbilityRules.ArmySelectionMasks[unitCount];
    }

    // AIGroup.pas:4375
    public int SelectionCount(int selection)
    {
        selection = ValidateSelection(selection);
        int result = 0;
        while (selection != 0)
        {
            if ((selection & 1) != 0)
            {
                result += 1;
            }

            selection >>>= 1;
        }

        return result;
    }

    // AIGroup.pas:4386
    public AIMoveExecutorUnit? Transporter(int selection)
    {
        for (int i = 0, last = Count - 1; i <= last; i++)
        {
            if ((selection & 1) != 0)
            {
                if (this[i].Troop.GetTransporter())
                {
                    return this[i];
                }
            }

            selection >>>= 1;
        }

        return null;
    }

    // AIGroup.pas:4403
    public void SetMoveResult(int selection, int moveResult)
    {
        foreach (AIMoveExecutorUnit unit in this)
        {
            if ((selection & 1) != 0)
            {
                unit.MoveResult = moveResult;
            }

            selection >>>= 1;
        }
    }

    // AIGroup.pas:4415
    public void SetTransportStatus(int selection, AIMoveExecutorTransportStatus status)
    {
        foreach (AIMoveExecutorUnit unit in this)
        {
            if ((selection & 1) != 0)
            {
                unit.TransportStatus = status;
            }

            selection >>>= 1;
        }
    }

    // AIGroup.pas:4428
    public void SetStatus(int selection, AIMoveExecutorUnitStatus status)
    {
        foreach (AIMoveExecutorUnit unit in this)
        {
            if ((selection & 1) != 0)
            {
                unit.Status = status;
            }

            selection >>>= 1;
        }
    }
}
