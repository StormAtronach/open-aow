// Translated from PassiveAb.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type. maximum level, level costs
public class VisionAbility : MultiLevelAbility
{
    // PassiveAb.pas:461
    public VisionAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SelectionTypes = AbilitySelectionTypes.Unit | AbilitySelectionTypes.HeadItem | AbilitySelectionTypes.TorsoItem | AbilitySelectionTypes.DefenseItem | AbilitySelectionTypes.RingItem | AbilitySelectionTypes.Editor;
        MaxLevel = 4;
        AbilityId = AbilityId.Vision;
        // Level 0 has no cost. The first write grows the list and fills level 0 with 0, as TIntegerList.Put does.
        LevelCosts.SetGrowing(1, value: 5, fill: 0);
        LevelCosts.SetGrowing(2, value: 5, fill: 0);
        LevelCosts.SetGrowing(3, value: 5, fill: 0);
        LevelCosts.SetGrowing(4, value: 5, fill: 0);
    }

    // PassiveAb.pas:473
    public override string GetLevelName(int level)
    {
        return level switch
        {
            0 => AbilityRules.TranslateResourceString(GetEngine(), S: s_visionText),
            1 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_visionText)} I",
            2 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_visionText)} II",
            3 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_visionText)} III",
            4 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_visionText)} IV",
            _ => "",
        };
    }

    private static readonly string s_visionText = "Vision";
}
