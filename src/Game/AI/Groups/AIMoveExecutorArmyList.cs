#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.Draw;

using Aow.Game.World.Map;
using Aow.Rtl;

namespace Aow.Game.AI.Groups;

// armies
public sealed class AIMoveExecutorArmyList(CustomNode? owner) : OwningNode(owner), IChildList<AIMoveExecutorArmy>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only an AIMoveExecutorArmy.
    public AIMoveExecutorArmy this[int index] => GetChild<AIMoveExecutorArmy>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is AIMoveExecutorArmy;

    int IChildSink<AIMoveExecutorArmy>.AddChild(AIMoveExecutorArmy child) => AddChild(child);

    // AIGroup.pas:4642
    public AIMoveExecutorArmy GetArmies(int index) => this[index];

    // AIGroup.pas:4647
    public int IndexOf(ArmyHexSprite army, int selection)
    {
        // { byte local precedes the pointer local }
        int index = Count;
        while (index != 0)
        {
            index -= 1;
            AIMoveExecutorArmy executorArmy = this[index];
            if (army.HexX == executorArmy.Location.X && army.HexY == executorArmy.Location.Y && army.HexLevel == executorArmy.Location.MapLevel)
            {
                executorArmy.RetrieveArmy(255, army: out ArmyHexSprite foundArmy, armySelection: out int foundSelection);
                if (army == foundArmy && foundSelection == selection)
                {
                    return index;
                }
            }
        }

        return -1;
    }

    // AIGroup.pas:4673
    public int IndexOfMapCoordinate(int x, int y, int mapLevel) => this.FindLastIndex(army => x == army.Location.X && army.Location.Y == y && army.Location.MapLevel == mapLevel);

    // AIGroup.pas:4693
    public int IndexOfLocation(MapCoordinate location) => this.FindLastIndex(army => army.Location == location);

    // AIGroup.pas:4704
    public int IndexOfTransportStatus(AIMoveExecutorTransportStatus status) => this.FindLastIndex(army => army.TransportStatus == status);

    // AIGroup.pas:4721
    public void SortOnMovePoints() => SortChildren<AIMoveExecutorArmy>(CompareExecutorArmies);

    private static int CompareExecutorArmies(AIMoveExecutorArmy firstArmy, AIMoveExecutorArmy secondArmy) => firstArmy.MovePoints(255) - secondArmy.MovePoints(255);
}
