// Translated from AoWE.pas.
using Aow.Engine;

using Aow.Engine.Nodes;

using Aow.Game.Combat;

using Aow.Game.Units;
using Aow.Rtl.Host;

namespace Aow.Game.Magic.Abilities;

public class PossessedAbility : PossessAbility
{
    // AoWAb.PAS:2562
    public PossessedAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.Possessed)
    {
        AbilityName = AbilityRules.TranslateResourceString(GetEngine(), S: s_possessedText);
        AbilityType = AbilityType.Enchantment;
        SelectionTypes = AbilitySelectionTypes.None;
    }

    // AoWAb.PAS:2597
    public override bool Expand(AbilityOwner owner)
    {
        PossessedAbilityData? data = GetData(owner);
        if (data is null)
        {
            data = new PossessedAbilityData(null) { Holder = CreationHolder() };
            SetAbility(owner, index: AbilityId, value: 1);
            owner.AddAbilityData(data);
            return true;
        }

        return false;
    }

    // AoWAb.PAS:2612
    public override bool Remove(AbilityOwner owner)
    {
        PossessedAbilityData? data = GetData(owner);
        if (data is not null)
        {
            SetAbility(owner, index: AbilityId, value: 0);
            owner.RemoveAbilityData(data);
        }
        else
        {
            SetAbility(owner, index: AbilityId, value: 0);
        }

        return true;
    }

    // AoWAb.PAS:2571
    public override void CombatObjectDestroyed(CombatObject combatObject)
    {
        if (combatObject is CombatUnit combatUnit)
        {
            if (!GateSwitches.EmulateOriginalBugs)
            {
                // The units that the body took return, as for every other commander that dies (deviations.md section 233).
                foreach (AbilityId commandAbilityId in AbilityRules.CommandAbilityIds)
                {
                    GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(commandAbilityId).ResetCommandedUnits(combatUnit);
                }
            }

            combatUnit.SetStatus(combatUnit.Status & ~CombatObjectStatuses.Destroyed);
            Unit newUnit = new(null) { Holder = CreationHolder() };
            newUnit.SetUnitResource(GetEngine().GamePack.UnitResources.GetUnitResource(152));
            PossessedAbilityData? data = GetData(combatUnit.Troop);
            if (data is not null)
            {
                newUnit.SetExperience(data.SourceExperience);
            }

            if (combatUnit.Troop.UnitStatus.Contains(UnitStatuses.Moving))
            {
                newUnit.UnitStatus = UnitStatuses.Moving | newUnit.UnitStatus;
            }

            if (!GateSwitches.EmulateOriginalBugs)
            {
                foreach (AbilityId commandAbilityId in AbilityRules.CommandAbilityIds)
                {
                    GetEngine().GamePack.AbilityControl.GetAbility<CommandAbility>(commandAbilityId).CarryCommand(combatUnit.Troop, to: newUnit);
                }
            }

            combatUnit.Troop.Killed();
            combatUnit.SetUnit(newUnit);
            newUnit.EndCreationHold();
        }
    }

    // AoWAb.PAS:2592
    public override EngineClass AbilityDataClass() => s_possessedDataClass;

    public PossessedAbilityData? GetData(AbilityOwner owner) => owner.FindAbilityData<PossessedAbilityData>(AbilityId);

    private static readonly EngineClass s_possessedDataClass = EngineClass.Of<PossessedAbilityData>();
    private static readonly string s_possessedText = "Possessed";

}
