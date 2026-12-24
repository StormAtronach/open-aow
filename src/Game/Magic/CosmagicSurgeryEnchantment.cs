// Translated from AoWE.pas.
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Game.Magic.Abilities;

using Aow.Game.Units;

namespace Aow.Game.Magic;

public class CosmagicSurgeryEnchantment(CustomNode? owner) : UnitEnchantment(owner)
{
    public new const int ClassId = 135_964;

    public int FaceIndex { get; set; }

    // AoWAb.PAS:895
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        FaceIndex = persister.Int32("FaceIndex", value: FaceIndex);
    }

    // AoWAb.PAS:901
    public override string GetName()
    {
        // The original does not test the unit, and TUnitEnchantment.GetName does (deviations.md section 142).
        Troop? source = GetEngine().StrategicMap.UnitControl.FindUnit(UnitId);
        // { Original supplies an argument to the unformatted 'Cosmagic Surgery' text. }
        string name = source?.GetName() ?? "";
        return AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.CosmagicSurgeryText), arguments: [name]);
    }
}
