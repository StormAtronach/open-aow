// Translated from PassiveAb.pas.
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Session;

namespace Aow.Game.Magic.Abilities.Passive;

// inherited name, ability ID, selection types, ability type, duration mode
public class DecayAbility : DurationAbility
{
    // PassiveAb.pas:844
    public DecayAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.Decay)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_decayText);
        AbilityType = AbilityType.Handicap;
        DurationMode = DurationMode.EntireCombat;
        SelectionTypes = AbilitySelectionTypes.None;
    }

    // PassiveAb.pas:855
    public override void NewCombatTurn(CombatObject combatObject, PlayerId player)
    {
        // The combat object runs its own abilities, so it has an ability owner.
        DurationAbilityData? data = GetData(combatObject.AbilityOwner!);
        if (data is not null && data.PlayerIndex == player)
        {
            if (combatObject.AbilityOwner is Troop)
            {
                _ = combatObject.ExecuteDamage(1);
            }
        }
    }

    // PassiveAb.pas:868
    public override void CombatDone(CombatObject combatObject) => combatObject.DestroyObject();

    private static readonly string s_decayText = "Decay";
}
