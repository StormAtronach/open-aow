#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
// Translated from UnitSpells.pas.
using Aow.Engine.Nodes;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Magic.Spells;

public class Remedy : UnitSpell
{
    // UnitSpells.pas:424
    public Remedy(CustomNode owner, EngineObject holder) : base(owner, holder: holder)
    {
        SpellName = AbilityRules.TranslateResourceString(GetEngine(), S: s_remedyText);
        SpellId = SpellId.Remedy;
        BaseManaCost = 5;
        SpellLevel = 1;
        MagicSphere = MagicSphere.Cosmos;
        TargetRange = 12;
        SpellControlTypes = SpellControlTypes.Global | SpellControlTypes.Combat;
    }

    // UnitSpells.pas:458
    public override bool ValidTargetUnit(Troop source, Troop target)
    {
        bool result = base.ValidTargetUnit(source, target);
        return result && (target.GetHitPoints() != target.GetHits() || target.GetAbilityEnabled(AbilityId.Poisoned) || target.GetAbilityEnabled(AbilityId.Stunned) || target.GetAbilityEnabled(AbilityId.Panicked) || target.GetAbilityEnabled(AbilityId.HolyFear) || target.GetAbilityEnabled(AbilityId.Cursed) || target.GetAbilityEnabled(AbilityId.Burning));
    }

    // UnitSpells.pas:436
    public override bool ExecuteSpell(Troop source, Troop target, int mana, Span<int> data)
    {
        if (ValidTargetUnit(source, target))
        {
            int hitPoints = target.GetHitPoints() + 5;
            if (hitPoints > target.GetHits())
            {
                hitPoints = target.GetHits();
            }

            target.SetHitPoints((sbyte)hitPoints);
            _ = target.RemoveAbility(AbilityId.Cursed);
            _ = target.RemoveAbility(AbilityId.Poisoned);
            _ = target.RemoveAbility(AbilityId.Panicked);
            _ = target.RemoveAbility(AbilityId.HolyFear);
            _ = target.RemoveAbility(AbilityId.Stunned);
            _ = target.RemoveAbility(AbilityId.Burning);
            return true;
        }
        else
        {
            return false;
        }
    }

    private static readonly string s_remedyText = "Remedy";
}
