#nullable disable warnings
// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Rtl;
using Aow.Rtl.Host;

namespace Aow.Game.Magic.Abilities;

public class LeadershipAbility : MultiLevelAbility
{
    // AoWAb.PAS:1179
    public LeadershipAbility(CustomNode? owner, EngineObject holder) : base(owner, holder: holder, abilityId: AbilityId.Leadership)
    {
        MaxLevel = 1;
        // Level 0 has no cost. The first write grows the list and fills level 0 with 0, as TIntegerList.Put does.
        LevelCosts.SetGrowing(1, value: 10, fill: 0);
    }

    // AoWAb.PAS:1216
    public override int GetAttack(AbilityOwner? owner) => TableBonus(AttackByteOrigin, level: GetLevel(owner));

    // AoWAb.PAS:1227
    public override int GetDefense(AbilityOwner? owner) => TableBonus(DefenseByteOrigin, level: GetLevel(owner));

    // Combat.pas:872 lays the two tables down as nine bytes. Attack starts at the first byte and
    // defense starts at the fifth, so the last attack byte is the first defense byte. A level of
    // 0 or below returns 0 without a read. With the switch off, a level past the five entries
    // returns the last entry. With the switch on, a level that still lands on one of the nine
    // bytes returns that byte. A level past those bytes returns the last entry of the table
    // being read (deviations.md section 84).
    private static int TableBonus(int origin, int level)
    {
        if (level <= 0)
        {
            return 0;
        }

        if (!GateSwitches.EmulateOriginalBugs || origin + level >= LeadershipBytes.Length)
        {
            int index = (uint)level < LeadershipTableLength ? level : LeadershipTableLength - 1;
            return LeadershipBytes[origin + index];
        }

        return LeadershipBytes[origin + level];
    }

    // AoWAb.PAS:1192
    public override int GetLevel(AbilityOwner? owner)
    {
        if (owner is not null)
        {
            LeadershipAbilityData data = GetData(owner);
            return data is not null ? data.ExternalLevel > data.Level ? (byte)data.ExternalLevel : data.Level : 0;
        }
        else
        {
            return 0;
        }
    }

    // AoWAb.PAS:1281
    public override string GetSourceName(AbilityOwner? owner)
    {
        LeadershipAbilityData data = GetData(owner);
        return data is not null && data.ExternalLevel > data.Level ? data.ExternalSource : owner.GetOwnerName();
    }

    // AoWAb.PAS:1292
    public override bool GetInherent(AbilityOwner owner)
    {
        LeadershipAbilityData data = GetData(owner);
        return data is not null && data.Level > 0;
    }

    // AoWAb.PAS:1300
    public override bool CanExpand(AbilityOwner? owner)
    {
        LeadershipAbilityData data = GetData(owner);
        return data is null || data.Level < MaxLevel;
    }

    // AoWAb.PAS:1311
    public override string GetLevelName(int level) => AbilityRules.TranslateResourceString(GetEngine(), S: s_leadershipText);

    // AoWAb.PAS:1238
    public void SetExternalSource(AbilityOwner owner, int level, string sourceName)
    {
        LeadershipAbilityData data = GetData(owner);
        if (data is null)
        {
            SetAbility(owner, index: AbilityId, value: 1);
            data = new LeadershipAbilityData(null)
            {
                Holder = CreationHolder(),
                LevelAbilityId = (ushort)AbilityId.Value,
                Level = 0
            };
            owner.AddAbilityData(data);
        }

        // { Original compares with the inherent level, even if an external level is higher. }
        if (data.Level < level)
        {
            data.ExternalSource = sourceName;
            data.ExternalLevel = level.TruncateToByte();
        }

        if (owner is Troop)
        {
            owner.Changed();
        }
    }

    // AoWAb.PAS:1261
    public void ResetExternalSource(AbilityOwner owner)
    {
        LeadershipAbilityData data = GetData(owner);
        if (data is not null)
        {
            if (data.Level != 0)
            {
                data.ExternalSource = "";
                data.ExternalLevel = 0;
            }
            else
            {
                SetAbility(owner, index: AbilityId, value: 0);
                owner.RemoveAbilityData(data);
            }
        }

        if (owner is Troop)
        {
            owner.Changed();
        }
    }

    // AoWAb.PAS:1187
    public override EngineClass AbilityDataClass() => EngineClass.Of<LeadershipAbilityData>();

    public override LeadershipAbilityData GetData(AbilityOwner? owner) => owner.GetAbilityData<LeadershipAbilityData>(AbilityId);

    private const int AttackByteOrigin = 0;
    private const int DefenseByteOrigin = 4;
    private const int LeadershipTableLength = 5;

    private static ReadOnlySpan<sbyte> LeadershipBytes => [0, 1, 1, 2, 2, 0, 1, 1, 2];

    private static readonly string s_leadershipText = "Leadership";

}
