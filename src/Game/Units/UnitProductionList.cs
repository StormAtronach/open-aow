// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Game.World.Map;

using Aow.Rtl;

namespace Aow.Game.Units;

public sealed class UnitProductionList(CustomNode? owner) : OwningNode(owner), IChildList<UnitProduction>
{
    // The child in slot index, read as the original reads the list, without a range check.
    // AcceptsChild admits only an UnitProduction, so the cast never fails.
    public UnitProduction this[int index] => GetChild<UnitProduction>(index);

    protected sealed override bool AcceptsChild(EngineObject child) => child is UnitProduction;

    int IChildSink<UnitProduction>.AddChild(UnitProduction child) => AddChild(child);

    // Structur.PAS:14
    // A caller passes a slot of the list. Another index still reads as null, and a reader that asks
    // for one asks GetItemOrNull.
    public UnitProduction GetItem(int index) => (index >= 0 && index < Count ? this[index] : null)!;

    /// <summary>The production in the slot, or null when the list has no such slot.</summary>
    public UnitProduction? GetItemOrNull(int index) => GetItem(index);

    // Structur.PAS:20
    public void Add(int unitIndex, bool researched)
    {
        _ = new UnitProduction(this)
        {
            UnitIndex = unitIndex,
            Researched = researched
        };
    }

    // Structur.PAS:29
    public int IndexOf(int index)
        => this.FindLastIndex(index, match: static (sought, production) => sought == production.UnitIndex);

    // Structur.PAS:55
    public void SortOnLevel() => SortChildren<UnitProduction>(CompareUnitProductionLevel);

    private static int CompareUnitProductionLevel(UnitProduction leftProduction, UnitProduction rightProduction)
    {
        UnitProduction unitProduction = leftProduction;
        GamePack gamePack = leftProduction.GetEngine().GamePack;
        int leftLevel = (gamePack.UnitResources.GetUnitResourceOrNull(unitProduction.UnitIndex) is not null) ? (gamePack.UnitResources.GetUnitResource(unitProduction.UnitIndex).Level * 2) : 0;
        int rightLevel = (gamePack.UnitResources.GetUnitResourceOrNull(rightProduction.UnitIndex) is not null) ? (gamePack.UnitResources.GetUnitResource(rightProduction.UnitIndex).Level * 2) : 0;
        int comparison = leftLevel - rightLevel;
        if (comparison == 0)
        {
            comparison = leftProduction.UnitIndex - rightProduction.UnitIndex;
        }
        return comparison;
    }
}
