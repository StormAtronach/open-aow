// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Combat;
using Aow.Game.Session;

namespace Aow.Game.Magic.Abilities;

// (duration mode)
public class DurationAbility(CustomNode? owner, EngineObject holder, AbilityId abilityId) : AdjustableAbility(owner, holder: holder, abilityId: abilityId)
{
    public DurationMode DurationMode { get; protected init; }

    // AoWAb.PAS:96
    public override string GetName(AbilityOwner? owner)
    {
        string result = "";
        if (owner is not null)
        {
            switch (DurationMode)
            {
                case DurationMode.Day:
                    result = base.GetName(owner);
                    if (GetDuration(owner) != 0)
                    {
                        int duration = GetDuration(owner);
                        int totalDuration = TotalDuration;
                        string format = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.DurationDaysFormat), arguments: [duration.ToString(CultureInfo.InvariantCulture), totalDuration.ToString(CultureInfo.InvariantCulture)]);
                        return $"{result} {format}";
                    }

                    break;
                case DurationMode.CombatTurn:
                    int duration2 = GetDuration(owner);
                    int totalDuration2 = TotalDuration;
                    string formattedText = AbilityRules.Format(AbilityRules.TranslateResourceString(GetEngine(), S: GameText.DurationCombatTurnFormat), arguments: [duration2.ToString(CultureInfo.InvariantCulture), totalDuration2.ToString(CultureInfo.InvariantCulture)]);
                    return $"{base.GetName(owner)} {formattedText}";
                case DurationMode.EntireCombat:
                    string name = base.GetName(owner);
                    string durationEntireCombat = AbilityRules.TranslateResourceString(GetEngine(), S: GameText.DurationEntireCombatText);
                    return $"{name} {durationEntireCombat}";
                case DurationMode.None:
                default:
                    break;
            }
        }
        else
        {
            // { Original leaves the string untouched for dmNone and a nonnil owner. }
            return base.GetName(owner);
        }

        return result;
    }

    // AoWAb.PAS:40
    public override void NewDay(AbilityOwner owner)
    {
        if (GetEngine().StrategicMap.Day == 1)
        {
            _ = owner.RemoveAbility(AbilityId);
        }
    }

    // AoWAb.PAS:26
    public override void NewTurn(AbilityOwner owner, PlayerId player)
    {
        if (DurationMode == DurationMode.Day)
        {
            DurationAbilityData? data = GetData(owner);
            if (data is not null)
            {
                if (data.Duration != 0 && data.PlayerIndex == player)
                {
                    data.Duration = CountDomain.StepDownByte(data.Duration);
                    if (data.Duration == 0)
                    {
                        _ = owner.RemoveAbility(AbilityId);
                    }
                }
            }
            else
            {
                _ = owner.RemoveAbility(AbilityId);
            }
        }
    }

    // AoWAb.PAS:103
    public override bool Expand(AbilityOwner owner)
    {
        bool result = false;
        DurationAbilityData? data = GetData(owner);
        if (data is null)
        {
            data = new DurationAbilityData(null)
            {
                Holder = CreationHolder(),
                AbilityId = (ushort)AbilityId.Value,
                Duration = CountDomain.FitByte(TotalDuration)
            };
            SetAbility(owner, index: AbilityId, value: 1);
            owner.AddAbilityData(data);
            return true;
        }
        else
        {
            if (TotalDuration > data.Duration)
            {
                result = true;
                data.Duration = CountDomain.FitByte(TotalDuration);
            }
        }

        return result;
    }

    // AoWAb.PAS:45
    public override void NewCombatTurn(CombatObject combatObject, PlayerId player)
    {
        if (DurationMode == DurationMode.CombatTurn)
        {
            // The combat object runs its own abilities, so it has an ability owner.
            DurationAbilityData? data = GetData(combatObject.AbilityOwner!);
            if (data is not null)
            {
                if (data.Duration != 0 && data.PlayerIndex == player)
                {
                    data.Duration = CountDomain.StepDownByte(data.Duration);
                    if (data.Duration == 0)
                    {
                        // The combat object runs its own abilities, so it has an ability owner.
                        _ = combatObject.AbilityOwner!.RemoveAbility(AbilityId);
                    }
                }
            }
            else
            {
                // The combat object runs its own abilities, so it has an ability owner.
                _ = combatObject.AbilityOwner!.RemoveAbility(AbilityId);
            }
        }
    }

    // AoWAb.PAS:88
    public override void CombatDone(CombatObject combatObject)
    {
        switch (DurationMode)
        {
            case DurationMode.CombatTurn:
            case DurationMode.EntireCombat:
                // The combat object runs its own abilities, so it has an ability owner.
                _ = combatObject.AbilityOwner!.RemoveAbility(AbilityId);
                break;
            case DurationMode.None:
            case DurationMode.Day:
            default:
                break;
        }
    }

    // AoWAb.PAS:120
    public virtual int GetDuration(AbilityOwner abilityOwner)
    {
        DurationAbilityData? data = GetData(abilityOwner);
        return data is not null ? data.Duration : 0;
    }

    // AoWAb.PAS:19
    public virtual int TotalDuration => 3;

    // AoWAb.PAS:30
    public override EngineClass AbilityDataClass() => EngineClass.Of<DurationAbilityData>();

    public DurationAbilityData? GetData(AbilityOwner owner) => owner.FindAbilityData<DurationAbilityData>(AbilityId);

    public override bool Remove(AbilityOwner owner)
    {
        AbilityData? data = owner.GetAbilityData(AbilityId);
        SetAbility(owner, index: AbilityId, value: 0);
        if (data is null)
        {
            return false;
        }

        owner.RemoveAbilityData(data);
        return true;
    }
}
