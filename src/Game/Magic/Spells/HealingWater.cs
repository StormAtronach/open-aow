#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class HealingWater : UnitSpell
{
    // UnitSpells.pas:467
    public HealingWater(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_healingWaterText);
        SpellId = SpellId.HealingWater;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Cosmos;
        TargetRange = 12;
        SpellControlTypes = SpellControlTypes.Global | SpellControlTypes.Combat;
    }

    // UnitSpells.pas:491
    public override bool ValidTargetUnit(Troop source, Troop target)
    {
        bool result = base.ValidTargetUnit(source, target);
        return result && (target.GetHitPoints() != target.GetHits() || target.GetAbilityEnabled(AbilityId.Burning));
    }

    // UnitSpells.pas:479
    public override bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data)
    {
        if (ValidTargetUnit(source, target))
        {
            _ = target.RemoveAbility(AbilityId.Burning);
            target.SetHitPoints((sbyte)target.GetHits());
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_healingWaterText = "Healing Water";
}
