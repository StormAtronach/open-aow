// Translated from PassiveAb.pas.
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities.Passive;

// (maximum level, level costs.)
public class MarksmanshipAbility : MultiLevelAbility
{
    // PassiveAb.pas:1384
    public MarksmanshipAbility(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText);
        AbilityType = AbilityType.Enhancement;
        AbilityId = AbilityId.Marksmanship;
        SelectionTypes = AbilitySelectionTypes.Unit | AbilitySelectionTypes.HeadItem | AbilitySelectionTypes.TorsoItem | AbilitySelectionTypes.DefenseItem | AbilitySelectionTypes.RingItem | AbilitySelectionTypes.Editor;
        MaxLevel = 4;
        // Level 0 has no cost. The first write grows the list and fills level 0 with 0, as TIntegerList.Put does.
        LevelCosts.SetGrowing(1, value: 5, fill: 0);
        LevelCosts.SetGrowing(2, value: 5, fill: 0);
        LevelCosts.SetGrowing(3, value: 5, fill: 0);
        LevelCosts.SetGrowing(4, value: 5, fill: 0);
    }

    // PassiveAb.pas:1398
    public override string GetLevelName(int level)
    {
        return level switch
        {
            0 => AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText),
            1 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText)} I",
            2 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText)} II",
            3 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText)} III",
            4 => $"{AbilityRules.TranslateResourceString(GetEngine(), S: s_marksmanshipText)} IV",
            _ => "",
        };
    }

    private static readonly string s_marksmanshipText = "Marksmanship";
}
