// Translated from Arena.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;
using Aow.Game.World.Structures;
using static Aow.Rtl.DelphiFormat;

namespace Aow.Game.Events;

// Arena, Selection, Trainable, UnitIds
public partial class EnterArenaEventLog(CustomNode? owner, EngineObject holder) : EventLog(owner, holder: holder)
{

    // The arena sets it when it creates the log.
    public Arena Arena { get; set; } = null!;
    public int Selection { get; private set; }
    public int Trainable { get; set; }
    public List<int> UnitIds { get; } = [];

    // Arena.pas:265
    public override void Dispose() => base.Dispose();

    // Arena.pas:271
    public int GetCount() => UnitIds.Count;

    // Arena.pas:274
    public Troop? this[int index]
    {
        get
        {
            if (index >= 0 && index < UnitIds.Count)
            {
                int unitId = UnitIds[index];
                return GetEngine().StrategicMap.UnitControl.FindUnitInPlay(unitId);
            }
            else
            {
                return null;
            }
        }
    }

    /// <summary>Whether a unit of the log is still in the game. The window closes without one.</summary>
    public bool HasUnitInPlay() => UnitIds.Exists(unitId => GetEngine().StrategicMap.UnitControl.FindUnitInPlay(unitId) is not null);

    // Arena.pas:281
    public void SetSelection(int selection) => Selection = selection & Trainable;

    // Arena.pas:284
    public bool Train(out string errorText)
    {
        List<int> unitIds = [];
        for (int index = 0, last = UnitIds.Count - 1; index <= last; index++)
        {
            if (((1 << index) & Selection) != 0)
            {
                unitIds.Add(UnitIds[index]);
            }
        }

        bool result = Arena.TrainUnits(GetEngine().StrategicMap.SeatedPlayer, units: unitIds, out errorText);
        return result;
    }

    // Arena.pas:294
    public bool CanTrain(ref string errorText)
    {
        List<int> unitIds = [];
        for (int index = 0, last = UnitIds.Count - 1; index <= last; index++)
        {
            if (((1 << index) & Selection) != 0)
            {
                unitIds.Add(UnitIds[index]);
            }
        }

        bool result = Arena.CanTrainUnits(GetEngine().StrategicMap.SeatedPlayer, unitIds: unitIds, ref errorText);
        return result;
    }

    // Arena.pas:304
    public string GetSelectionInfo()
    {
        int totalCost = 0;
        for (int index = 0, last = UnitIds.Count - 1; index <= last; index++)
        {
            if (((1 << index) & Selection) != 0)
            {
                int unitId = UnitIds[index];
                Troop? troop = GetEngine().StrategicMap.UnitControl.FindUnitInPlay(unitId);
                if (troop is not null)
                {
                    totalCost += Arena.UnitTrainCost(troop);
                }
            }
        }

        return totalCost != 0 ? Format(AbilityRules.TranslateResourceString(GetEngine(), S: s_totalCostFormat), args: [totalCost.ToString(CultureInfo.InvariantCulture)]) : "";
    }

    private static readonly string s_totalCostFormat = "Total Cost: %s";

}
