// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Collections;
using Aow.Game.Magic;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.LegacyApplication;

namespace Aow.Game.Units;

/// <summary>
/// Unit resource indexes with a stored default (Delphi <c>TUnitIndexList</c>, UnitRes.PAS). A slot
/// past the end reads as <see cref="Default"/>, and a write past the end fills the gap with it. The
/// constructor's default is -1, the empty slot. A load keeps a stored default that differs.
/// </summary>
public sealed class UnitIndexList
{
    /// <summary>The stored indexes, in stored order.</summary>
    public List<int> Items { get; } = [];

    /// <summary>The value of a slot past the end and of the gap a growing write fills.</summary>
    public int Default { get; set; } = -1;

    public int Count => Items.Count;

    // UnitRes.PAS:225. A slot past the stored items reads the list default.
    public int GetUnitIndex(int index) => Items.ItemOrDefault(index, defaultValue: Default);

    // UnitRes.PAS:231
    public void VerifyUnits(bool showErrors, GameEngine engine)
    {
        // The list is verified for a loaded game set.
        foreach (CatalogSlot<int> unitRow in CatalogSequence.Reverse(Items))
        {
            int unitIndex = unitRow.Entry;
            if (unitIndex != -1 && engine.GamePack.UnitResources.GetUnitResourceOrNull(unitIndex) is null)
            {
                if (showErrors)
                {
                    ShowMessage($"Used unit missing (unit index:{unitIndex.ToString(CultureInfo.InvariantCulture)})");
                }

                Items[unitRow.Slot] = Default;
            }
        }
    }

    // UnitRes.PAS:245
    public void SetUnitIndex(int index, int unitIndex)
    {
        Assert(index >= 0, message: "List index out of bounds (TUnitIndexList)", file: "UnitRes.PAS", line: 250);
        // A slot past the stored items grows the list and the gap takes the list default.
        Items.SetGrowing(index, value: unitIndex, fill: Default);
    }

    // UnitRes.PAS:262
    public void SortUnits(GameEngine engine)
    {
        if (engine.GamePackOrNull is { } gamePack)
        {
            // TIntegerList.Pack (Engine.pas:3410) deletes every item equal to the default.
            _ = Items.RemoveAll(unitIndex => unitIndex == Default);
            try
            {
                Items.SortDelphi((leftUnitIndex, rightUnitIndex) => CompareUnitIndexes(gamePack.UnitResources, leftUnitIndex, rightUnitIndex));
            }
            catch (Exception error)
            {
                HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
            }
        }
    }

    private static int CompareUnitIndexes(UnitResourceList unitResources, int leftUnitIndex, int rightUnitIndex)
    {
        // UnitRes.PAS:256 tests the first item twice.
        Assert(unitResources.GetUnitResourceOrNull(leftUnitIndex) is not null, message: "Undefined UnitResource Used!", file: "UnitRes.PAS", line: 256);
        UnitResource rightResource = unitResources.GetUnitResource(rightUnitIndex);
        UnitResource leftResource = unitResources.GetUnitResource(leftUnitIndex);
        return rightResource.Level - leftResource.Level;
    }
}
