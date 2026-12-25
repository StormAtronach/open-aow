// Translated from AoWE.pas.
using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Game.Combat;
using Aow.Game.Session;
using Aow.Game.World.Movement;

using Aow.Rtl;

using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Magic.Abilities;

// (AbilityData,)
public class AbilityOwner(CustomNode? owner) : CustomAbilityList(owner), ITurnCycle
{
    public AbilityData? AbilityData { get; set; }

    // Ability.PAS:1762
    // The load follows AbilityDataIds, as the original ReadWrite does: one AbilityData per stored id, from the slot of
    // that id, and a slot AbilityDataIds does not name stays unread. The original ReadWrite reads neither member when the
    // ability bits (property 3) are absent.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        if (persister.Loading)
        {
            if (!persister.Has("AbilityBits"))
            {
                persister.Skip("AbilityDataIds");
                persister.Skip("AbilityData");
                return;
            }

            List<int> ids = [];
            _ = persister.Int32List(name: "AbilityDataIds", list: ids, defaultValue: 0);
            AbilityData? previous = null;
            for (int i = 0; i < ids.Count; i++)
            {
                AbilityData? data = persister.CreatedSlot<AbilityData>("AbilityData", slot: ids[i], objectValue: null);
                if (data is not null)
                {
                    int abilityId = AbilityIdExtensions.ToOriginal(data.GetAbilityId());
                    string member = data switch
                    {
                        MultiLevelAbilityData => "LevelAbilityId",
                        DurationAbilityData => "AbilityId",
                        UnitEnchantmentAbilityData => "EnchantmentAbilityId",
                        _ => "AbilityId",
                    };
                    PersistNarrowing.RequireFit(persister, name: $"AbilityData[{ids[i]}].{member}", value: abilityId, fits: abilityId == ids[i], targetType: $"slot {ids[i]}");
                }
                previous?.Next = data;

                previous = data;
                AbilityData ??= data;
            }

            persister.Skip("AbilityData");
            return;
        }

        // Under the translate stream the original takes its read branch, and the stream's empty
        // property table holds no ability bits, so no ability data is visited.
        if (AbilityData is null || persister.Translating())
        {
            return;
        }

        List<int> stored = [];
        for (AbilityData? data = AbilityData; data is not null; data = data.Next)
        {
            stored.Add(AbilityIdExtensions.ToOriginal(data.GetAbilityId()));
        }

        _ = persister.Int32List(name: "AbilityDataIds", list: stored, defaultValue: 0);
        for (AbilityData? data = AbilityData; data is not null; data = data.Next)
        {
            _ = persister.CreatedSlot("AbilityData", slot: AbilityIdExtensions.ToOriginal(data.GetAbilityId()), objectValue: data);
        }
    }

    // Ability.PAS:1667
    public override void Clear()
    {
        base.Clear();
        while (AbilityData is not null)
        {
            RemoveAbilityData(AbilityData);
        }
    }

    // Ability.PAS:1998
    public virtual void StartDayAfterChildren() => TriggerNewDay();

    // Ability.PAS:1998
    public virtual void StartTurnAfterChildren(PlayerId? player) => TriggerNewTurn(player ?? PlayerId.FromInt32(PlayerId.NoneValue));

    public virtual void CompleteTurnStartAfterChildren(PlayerId? player)
    {
    }

    // Ability.PAS:1754
    public override void SetAbilitySet(AbilityId index, int value) => base.SetAbilitySet(index, value);

    // Ability.PAS:2004
    public override void ListAbilities(DelphiStringCollection text, AbilitySelectionTypes types)
    {
        text.Clear();
        for (int abilityId = 0, last = AbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                Ability ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)];
                if ((ability.SelectionTypes & types) != AbilitySelectionTypes.None)
                {
                    _ = text.AddObject(ability.GetName(this), item: IntToObject(abilityId));
                }
            }
        }
    }

    // Ability.PAS:1758
    public virtual int Execute() => 1;

    // Ability.PAS:1676
    public virtual string GetOwnerName() => "";

    // Ability.PAS:1927
    public virtual string GetOwnAbilityName(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetName(this);

    // Ability.PAS:1931
    public virtual int GetAbilityAttack(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetAttack(this);

    // Ability.PAS:1935
    public virtual int GetAbilityDefense(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetDefense(this);

    // Ability.PAS:1939
    public virtual int GetAbilityResistance(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetResistance(this);

    // Ability.PAS:1943
    public virtual int GetAbilityDamage(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetDamage(this);

    // Ability.PAS:1947
    public virtual MoveTypes GetAbilityMoveTypes(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetMoveTypes(this);

    // Ability.PAS:1951
    public virtual DamageTypes GetAbilityProtectionTypes(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetProtectionTypes(this);

    // Ability.PAS:1955
    public virtual DamageTypes GetAbilityImmunityTypes(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetImmunityTypes(this);

    // Ability.PAS:1959
    public virtual int GetOwnAbilityLevel(AbilityId abilityId) => GetEngine().GamePack.AbilityControl[abilityId].GetLevel(this);

    // Ability.PAS:1963
    public virtual bool GetOwnAbilityEnabled(AbilityId abilityId) => GetAbilitySetAt(abilityId) && GetEngine().GamePack.AbilityControl[abilityId].GetEnabled(this);

    // Ability.PAS:1672
    public virtual AbilitySelectionTypes GetAbilitySelectionTypes() => AbilitySelectionTypes.None;

    // Ability.PAS:1837
    public virtual void Changed()
    {
    }

    // Ability.PAS:1840
    public virtual bool ExpandAbility(AbilityId abilityId)
    {
        bool result = GetEngine().GamePack.AbilityControl[abilityId].Expand(this);
        if (result)
        {
            Changed();
        }

        return result;
    }

    // Ability.PAS:1845
    public virtual bool RemoveAbility(AbilityId abilityId)
    {
        bool result = GetEngine().GamePack.AbilityControl[abilityId].Remove(this);
        if (result)
        {
            Changed();
        }

        return result;
    }

    // Ability.PAS:1678
    public void ValidateOwnerTypeAbilities()
    {
        AbilitySelectionTypes types = GetAbilitySelectionTypes();
        for (int abilityId = OwnAbilityCount - 1; abilityId >= 0; abilityId--)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)) && (GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].SelectionTypes & types) == AbilitySelectionTypes.None)
            {
                SetAbilitySet(AbilityId.FromInt32(abilityId), value: 0);
            }
        }
    }

    // Ability.PAS:1688
    public AbilityData? GetAbilityData(AbilityId abilityId)
    {
        AbilityData? data = AbilityData;
        while (data is not null && data.GetAbilityId() != abilityId)
        {
            data = data.Next;
        }

        return data;
    }

    // The data for one ability, typed by the caller. Each call site names the
    // data class its ability id stores, so the lookup keeps the single cast. The caller knows that
    // the owner has the ability with its data. Without the data the call still returns null, and a
    // reader that asks whether the owner has it asks FindAbilityData.
    public T GetAbilityData<T>(AbilityId abilityId) where T : AbilityData => (T)GetAbilityData(abilityId)!;

    /// <summary>The data of the ability, or null when the owner has none.</summary>
    public T? FindAbilityData<T>(AbilityId abilityId) where T : AbilityData => GetAbilityData<T>(abilityId);

    // Ability.PAS:1696
    public void AssignAbility(AbilityOwner source)
    {
        while (AbilityData is not null)
        {
            RemoveAbilityData(AbilityData);
        }

        SetAbilityCount(source.OwnAbilityCount);
        for (int abilityId = source.OwnAbilityCount - 1; abilityId >= 0; abilityId--)
        {
            if (source.GetAbilitySetAt(AbilityId.FromInt32(abilityId)) != GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                SetAbilitySet(AbilityId.FromInt32(abilityId), value: source.GetAbilitySetAt(AbilityId.FromInt32(abilityId)) ? 1 : 0);
            }
        }

        AbilityData? data = source.AbilityData;
        while (data is not null)
        {
            AddAbilityData(data.Copy<AbilityData>(GetEngine()));
            data = data.Next;
        }
    }

    // Ability.PAS:1712
    public void AddAbilityData(AbilityData data)
    {
        data.Next = AbilityData;
        AbilityData = data;
    }

    // Ability.PAS:1717
    public void RemoveAbilityData(AbilityData data)
    {
        AbilityData? current = AbilityData;
        AbilityData? previous = null;
        while (current is not null && current != data)
        {
            previous = current;
            current = current.Next;
        }

        if (current == data)
        {
            // { Original dereferences nil when Data is nil. }
            if (previous is not null)
            {
                previous.Next = current.Next;
            }
            else
            {
                AbilityData = current.Next;
            }

            current.Dispose();
        }
    }

    // Ability.PAS:1736
    public void RemoveAbilityDataId(AbilityId abilityId)
    {
        AbilityData? current = AbilityData;
        AbilityData? previous = null;
        while (current is not null && current.GetAbilityId() != abilityId)
        {
            previous = current;
            current = current.Next;
        }

        if (current is not null && current.GetAbilityId() == abilityId)
        {
            if (previous is not null)
            {
                previous.Next = current.Next;
            }
            else
            {
                AbilityData = current.Next;
            }

            current.Dispose();
        }
    }

    // Ability.PAS:1818
    public void UpdateDefaultAbilities(AbilityOwner source)
    {
        for (int abilityId = source.OwnAbilityCount - 1; abilityId >= 0; abilityId--)
        {
            if (source.GetAbilitySetAt(AbilityId.FromInt32(abilityId)) && (!GetAbilitySetAt(AbilityId.FromInt32(abilityId)) || source.GetOwnAbilityLevel(AbilityId.FromInt32(abilityId)) > GetOwnAbilityLevel(AbilityId.FromInt32(abilityId))))
            {
                AbilityData? data = source.GetAbilityData(AbilityId.FromInt32(abilityId));
                if (data is not null)
                {
                    RemoveAbilityDataId(AbilityId.FromInt32(abilityId));
                    data = data.Copy<AbilityData>(GetEngine());
                    AddAbilityData(data);
                }

                SetAbilitySet(AbilityId.FromInt32(abilityId), value: 1);
            }
        }
    }

    // Ability.PAS:1850
    public int GetAbilityAttackAll()
    {
        int result = 0;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetOwnAbilityEnabled(AbilityId.FromInt32(abilityId)))
            {
                result = (result + GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetAttack(this)).TruncateToSByte();
            }
        }

        return result;
    }

    // Ability.PAS:1858
    public int GetAbilityDefenseAll()
    {
        int result = 0;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetOwnAbilityEnabled(AbilityId.FromInt32(abilityId)))
            {
                result = (result + GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetDefense(this)).TruncateToSByte();
            }
        }

        return result;
    }

    // Ability.PAS:1866
    public int GetAbilityResistanceAll()
    {
        int result = 0;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetOwnAbilityEnabled(AbilityId.FromInt32(abilityId)))
            {
                result = (result + GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetResistance(this)).TruncateToSByte();
            }
        }

        return result;
    }

    // Ability.PAS:1874
    public int GetAbilityDamageAll()
    {
        int result = 0;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetOwnAbilityEnabled(AbilityId.FromInt32(abilityId)))
            {
                result = (result + GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetDamage(this)).TruncateToSByte();
            }
        }

        return result;
    }

    // Ability.PAS:1882
    public MoveTypes GetAbilityMoveTypesAll()
    {
        MoveTypes result = MoveTypes.None;
        if (GetOwnAbilityEnabled(AbilityId.Walking))
        {
            result |= MoveTypes.Walking;
        }

        if (GetOwnAbilityEnabled(AbilityId.Flying) || GetOwnAbilityEnabled(AbilityId.WindWalking) || GetOwnAbilityEnabled(AbilityId.Floating))
        {
            result |= MoveTypes.Flying;
        }

        if (GetOwnAbilityEnabled(AbilityId.Swimming) || GetOwnAbilityEnabled(AbilityId.Sailing) || GetOwnAbilityEnabled(AbilityId.WaterWalking) || GetOwnAbilityEnabled(AbilityId.LiquidForm))
        {
            result |= MoveTypes.Swimming;
        }

        if (GetOwnAbilityEnabled(AbilityId.Forestry) || GetOwnAbilityEnabled(AbilityId.FreeMovement))
        {
            result |= MoveTypes.Forestry;
        }

        if (GetOwnAbilityEnabled(AbilityId.CaveCrawling) || GetOwnAbilityEnabled(AbilityId.FreeMovement))
        {
            result |= MoveTypes.CaveCrawling;
        }

        if (GetOwnAbilityEnabled(AbilityId.Mountaineering) || GetOwnAbilityEnabled(AbilityId.FreeMovement))
        {
            result |= MoveTypes.Mountaineering;
        }

        if (GetOwnAbilityEnabled(AbilityId.FireImmunity) || GetOwnAbilityEnabled(AbilityId.FireAura))
        {
            // The original set constant is $40.
            result |= MoveTypes.LavaCrossing;
        }

        if (GetOwnAbilityEnabled(AbilityId.Tunneling))
        {
            // The original set constant is $80.
            result |= MoveTypes.Tunneling;
        }

        return result;
    }

    // Ability.PAS:1894
    public WallCombatFeatures GetAbilityWallCombatFeatures()
    {
        WallCombatFeatures result = WallCombatFeatures.None;
        // { Original intersects into an empty set, so the result is always empty. }
        for (int abilityId = OwnAbilityCount - 1; abilityId >= 0; abilityId--)
        {
            if (GetOwnAbilityEnabled(AbilityId.FromInt32(abilityId)))
            {
                result &= GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].GetWallCombatFeatures(this);
            }
        }

        return result;
    }

    // Ability.PAS:1903
    public DamageTypes GetAbilityProtectionTypesAll()
    {
        DamageTypes result = DamageTypes.None;
        if (GetOwnAbilityEnabled(AbilityId.PhysicalProtection) || GetOwnAbilityEnabled(AbilityId.LiquidForm))
        {
            result |= DamageTypes.Physical;
        }

        if (GetOwnAbilityEnabled(AbilityId.FireProtection) || GetOwnAbilityEnabled(AbilityId.FireProtectionEnchantment))
        {
            result |= DamageTypes.Fire;
        }

        if (GetOwnAbilityEnabled(AbilityId.MagicProtection))
        {
            result |= DamageTypes.Magic;
        }

        if (GetOwnAbilityEnabled(AbilityId.ColdProtection))
        {
            result |= DamageTypes.Cold;
        }

        if (GetOwnAbilityEnabled(AbilityId.LightningProtection))
        {
            result |= DamageTypes.Lightning;
        }

        if (GetOwnAbilityEnabled(AbilityId.PoisonProtection))
        {
            result |= DamageTypes.Poison;
        }

        if (GetOwnAbilityEnabled(AbilityId.DeathProtection) || GetOwnAbilityEnabled(AbilityId.Blessed))
        {
            result |= DamageTypes.Death;
        }

        if (GetOwnAbilityEnabled(AbilityId.HolyProtection))
        {
            result |= DamageTypes.Holy;
        }

        return result;
    }

    // Ability.PAS:1915
    public DamageTypes GetAbilityImmunityTypesAll()
    {
        DamageTypes result = DamageTypes.None;
        if (GetOwnAbilityEnabled(AbilityId.PhysicalImmunity))
        {
            result |= DamageTypes.Physical;
        }

        if (GetOwnAbilityEnabled(AbilityId.FireImmunity) || GetOwnAbilityEnabled(AbilityId.FireAura))
        {
            result |= DamageTypes.Fire;
        }

        if (GetOwnAbilityEnabled(AbilityId.MagicImmunity))
        {
            result |= DamageTypes.Magic;
        }

        if (GetOwnAbilityEnabled(AbilityId.ColdImmunity))
        {
            result |= DamageTypes.Cold;
        }

        if (GetOwnAbilityEnabled(AbilityId.LightningImmunity))
        {
            result |= DamageTypes.Lightning;
        }

        if (GetOwnAbilityEnabled(AbilityId.PoisonImmunity))
        {
            result |= DamageTypes.Poison;
        }

        if (GetOwnAbilityEnabled(AbilityId.DeathImmunity))
        {
            result |= DamageTypes.Death;
        }

        if (GetOwnAbilityEnabled(AbilityId.HolyImmunity))
        {
            result |= DamageTypes.Holy;
        }

        return result;
    }

    // Ability.PAS:1967
    public void TriggerNewDay()
    {
        using Troop.OperationPin pin = this is Troop troop ? troop.PinOperation() : default;
        try
        {
            for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
            {
                if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
                {
                    GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].NewDay(this);
                }
            }
        }
        catch (Exception error)
        {
            HostLog.FallbackAtCallSite(RtlHost.Logger, error: error);
        }
    }

    // Ability.PAS:1977
    public void TriggerNewTurn(PlayerId player)
    {
        using Troop.OperationPin pin = this is Troop troop ? troop.PinOperation() : default;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].NewTurn(this, player);
            }
        }
    }

    // Ability.PAS:1984
    public void TriggerNewCombatTurn(CombatObject combat, PlayerId player)
    {
        using Troop.OperationPin pin = this is Troop troop ? troop.PinOperation() : default;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].NewCombatTurn(combat, player);
            }
        }
    }

    // Ability.PAS:1991
    public void TriggerCombatDone(CombatObject combat)
    {
        using Troop.OperationPin pin = this is Troop troop ? troop.PinOperation() : default;
        for (int abilityId = 0, last = OwnAbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)].CombatDone(combat);
            }
        }
    }

    // Ability.PAS:2018
    public void ListAbilities(DelphiStringCollection text)
    {
        text.Clear();
        for (int abilityId = 0, last = AbilityCount - 1; abilityId <= last; abilityId++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(abilityId)))
            {
                Ability ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(abilityId)];
                string name = ability.GetName(this);
                if (!IsEmpty(name))
                {
                    _ = text.AddObject(name, item: IntToObject(abilityId));
                }
            }
        }
    }
}
