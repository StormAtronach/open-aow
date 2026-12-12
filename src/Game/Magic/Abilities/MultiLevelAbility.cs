#nullable disable warnings
// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;

namespace Aow.Game.Magic.Abilities;

// (max level, level costs)
public class MultiLevelAbility(CustomNode? owner, EngineObject holder, AbilityId abilityId) : AdjustableAbility(owner, holder: holder, abilityId: abilityId)
{
    public int MaxLevel { get; protected init; } = 4;
    /// <summary>The skill points each level costs, by level. A level without a stored cost costs 0.</summary>
    public List<int> LevelCosts { get; } = [];

    // AoWAb.PAS:255
    public override void Dispose() => base.Dispose();

    // AoWAb.PAS:322
    public virtual string GetLevelName(int level) => $"Unknown {level.ToString(CultureInfo.InvariantCulture)}";

    // AoWAb.PAS:317
    // { branch past the missing-data exit and nil-owner zero result }
    public override EngineClass AbilityDataClass() => AbilityRules.MultiLevelDataClass;

    public virtual MultiLevelAbilityData GetData(AbilityOwner? owner) => owner.GetAbilityData<MultiLevelAbilityData>(AbilityId);

    protected virtual MultiLevelAbilityData CreateData() => AbilityDataClass().Create<MultiLevelAbilityData>(null, holder: CreationHolder());

    public override int GetLevel(AbilityOwner? owner) => owner is null ? 0 : GetData(owner)?.Level ?? 0;
    public override int GetInherentLevel(AbilityOwner? owner) => owner is null ? 0 : GetData(owner)?.Level ?? 0;
    public override string GetName(AbilityOwner? owner) => GetLevelName(GetLevel(owner));
    public override string ExpandName(AbilityOwner? owner) => GetLevelName(GetLevel(owner) + 1);

    public override int ExpandCost(AbilityOwner? owner)
    {
        int level = GetInherentLevel(owner);
        // Leadership stores the cost of level 1 only and Transport none, so a higher level reads the default 0, as TIntegerList.Get does.
        return level >= MaxLevel ? 0 : LevelCosts.ItemOrDefault(level + 1, defaultValue: 0);
    }

    public override bool CanExpand(AbilityOwner? owner) => (owner.GetAbilitySelectionTypes() & SelectionTypes) != default && GetInherentLevel(owner) < MaxLevel;

    public override int GetSkillPoints(AbilityOwner owner)
    {
        int level = GetInherentLevel(owner), sum = 0;
        // Each level up to the current one adds its own cost. The original adds the cost of the
        // current level once per level (AoWAb.PAS GetSkillPoints, deviations.md). The shipped
        // abilities cost the same at every level, so both sums agree on them.
        for (int i = level; i >= 1; --i)
        {
            // Leadership stores the cost of level 1 only and Transport none, so a higher level reads the default 0, as TIntegerList.Get does.
            sum += LevelCosts.ItemOrDefault(i, defaultValue: 0);
        }

        return sum;
    }

    public override bool Expand(AbilityOwner? owner)
    {
        MultiLevelAbilityData data = GetData(owner);
        if (data is null)
        {
            data = CreateData();
            data.LevelAbilityId = (ushort)AbilityId.Value;
            data.Level = 1;
            SetAbility(owner, index: AbilityId, value: 1);
            owner.AddAbilityData(data);
            return true;
        }
        if (data.Level == MaxLevel)
        {
            return false;
        }

        data.Level = (byte)(data.Level + 1);
        return true;
    }

    public override bool Remove(AbilityOwner? owner)
    {
        MultiLevelAbilityData data = GetData(owner);
        if (data is null)
        {
            SetAbility(owner, index: AbilityId, value: 0);
            return false;
        }
        if (data.Level == 1)
        {
            SetAbility(owner, index: AbilityId, value: 0);
            owner.RemoveAbilityData(data);
        }
        else
        {
            data.Level = (byte)(data.Level - 1);
        }

        return true;
    }
}
