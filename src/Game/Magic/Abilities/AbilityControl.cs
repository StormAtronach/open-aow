// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;

using Aow.Rtl;

using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.DelphiTextCompare;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Magic.Abilities;

// (Abilities, AbilitiesByType,)
public sealed class AbilityControl : EngineObject
{
    private const AbilitySelectionTypes AllAbilitySelectionTypes = AbilitySelectionTypes.Unit | AbilitySelectionTypes.HeadItem | AbilitySelectionTypes.TorsoItem | AbilitySelectionTypes.AttackItem | AbilitySelectionTypes.DefenseItem | AbilitySelectionTypes.RingItem | AbilitySelectionTypes.UseItem | AbilitySelectionTypes.CustomizeLeader | AbilitySelectionTypes.HeroUpgrade | AbilitySelectionTypes.Editor;

    // Ability.PAS:2035
    public AbilityControl(CustomNode? owner) : base(owner)
    {
        Abilities = [];
        for (int kindOrdinal = (int)AbilityType.Enhancement; kindOrdinal <= (int)AbilityType.Enchantment; kindOrdinal++)
        {
            AbilityType kind = (AbilityType)kindOrdinal;
            AbilityTypeList abilityTypeList = [];
            AbilitiesByType[(int)kind] = abilityTypeList;
        }
    }

    public List<Ability?> Abilities { get; }

    public AbilityTypeList[] AbilitiesByType { get; } = new AbilityTypeList[5];

    // Ability.PAS:2044
    public override void Dispose()
    {
        UnregisterAll();
        for (int kindOrdinal = (int)AbilityType.Enhancement; kindOrdinal <= (int)AbilityType.Enchantment; kindOrdinal++)
        {
            AbilityType kind = (AbilityType)kindOrdinal;
            AbilitiesByType[(int)kind].Dispose();
        }

        Abilities.Clear();
        base.Dispose();
    }

    // Ability.PAS:2053
    // A slot no registered ability asks for stays unread, as the original ReadWrite leaves its id.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        foreach (CatalogSlot<Ability?> row in CatalogSequence.Forward(Abilities))
        {
            if (row.Entry is not null)
            {
                persister.ObjectSlot("Abilities", slot: row.Slot, objectValue: row.Entry);
            }
        }

        persister.Skip("Abilities");
    }

    // Ability.PAS:2061
    public int GetCount() => Abilities.Count;

    // Ability.PAS:2078
    public void RegisterAbility(Ability ability)
    {
        int id = ability.AbilityId.Value;
        if (id != -1)
        {
            if (id < Abilities.Count && Abilities[id] is not null)
            {
                throw new InvalidOperationException($"Ability already registered ({id.ToString(CultureInfo.InvariantCulture)})");
            }

            while (id >= Abilities.Count)
            {
                Abilities.Add(null);
            }

            Abilities[id] = ability;
            AbilityType abilityType = ability.GetAbilityType();
            _ = AbilitiesByType[(int)abilityType].Add(ability);
            ability.ImageSequences.LinkToImageLibrary();
        }
        else
        {
            throw new ArgumentException($"Invalid AbilityID ({ability.GetType().Name})");
        }
    }

    // Ability.PAS:2096
    public void UnregisterAbility(Ability ability)
    {
        int id = ability.AbilityId.Value;
        if (id != -1)
        {
            if (id < 0 || id >= Abilities.Count || Abilities[id] != ability)
            {
                throw new InvalidOperationException($"Cannot Unregister Ability ({id.ToString(CultureInfo.InvariantCulture)})");
            }

            // The slot holds the ability until the last line.
            if (Abilities[id] is not null)
            {
                AbilityType abilityType = ability.GetAbilityType();
                _ = AbilitiesByType[(int)abilityType].Remove(ability);
                Abilities[id]!.ImageSequences.ReleaseImageLibrary();
                (Abilities[id] as IDisposable)?.Dispose();
                Abilities[id] = null;
            }
        }
        else
        {
            throw new ArgumentException($"Invalid AbilityID ({ability.GetType().Name})");
        }
    }

    // Ability.PAS:2116
    public void UnregisterAll()
    {
        foreach (CatalogSlot<Ability?> row in CatalogSequence.Reverse(Abilities))
        {
            if (row.Entry is not null)
            {
                UnregisterAbility(row.Entry);
            }
        }
    }

    // Ability.PAS:2129
    public void ListAbilities(DelphiStringCollection text, AbilitySelectionTypes types)
    {
        text.Clear();
        foreach (CatalogSlot<Ability?> row in CatalogSequence.Forward(Abilities))
        {
            if (row.Entry is not null)
            {
                if ((row.Entry.SelectionTypes & types) != AbilitySelectionTypes.None || (types == AllAbilitySelectionTypes && row.Entry.SelectionTypes == AbilitySelectionTypes.None))
                {
                    _ = text.AddObject(row.Entry.GetName(null), item: IntToObject(row.Slot));
                }
            }
        }
    }

    // Ability.PAS:2148
    public void ListAbilityInfo(DelphiStringCollection text, bool sortByName, AbilityInfoModes mode)
    {
        DelphiList<Ability> list = [];
        foreach (CatalogSlot<Ability?> row in CatalogSequence.Forward(Abilities))
        {
            if (row.Entry is not null)
            {
                _ = list.Add(row.Entry);
            }
        }

        if (sortByName)
        {
            list.Sort(CompareAbilityNames);
        }

        // The loop above adds registered abilities only, so no entry is empty.
        // { Original frees the temporary list only after all ability callbacks succeed. }
        for (int i = 0, last = list.Count - 1; i <= last; i++)
        {
            list[i]!.ListInfo(text, mode);
            _ = text.Add("-------------------------------------------------");
            _ = text.Add("");
        }
    }

    // Ability.PAS:2124
    public void UnregisterAbilityId(AbilityId id)
    {
        if (Abilities[id.Value] is Ability ability)
        {
            UnregisterAbility(ability);
        }
    }

    // An ability id in play names a registered ability: a load clears the bits of the others
    // (CustomAbilityList.PersistFields). An id that no ability registers still reads as null, and a
    // reader that asks whether an ability is registered asks FindAbility.
    public Ability this[AbilityId index]
    {
        get
        {
            Assert(index.Value >= 0, message: "Invalid AbilityID", file: "Ability.PAS", line: 2069);
            return (index.Value < Abilities.Count ? Abilities[index.Value] : null)!;
        }
    }

    /// <summary>The ability registered under the id, or null when none is.</summary>
    public Ability? FindAbility(AbilityId id) => this[id];

    // RegisterAbility stores exactly one instance per id and refuses a second registration. The caller names
    // the kind registered at that id. Another class throws InvalidCastException. An id past the list
    // passes null through, as the indexer does.
    public T GetAbility<T>(AbilityId id) where T : Ability => (T)this[id];

    // The sorted list holds registered abilities only.
    public static int CompareAbilityNames(Ability? leftAbility, Ability? rightAbility) => CompareStr(right: rightAbility!.GetName(null), left: leftAbility!.GetName(null));

    internal static void UnregisterPassiveAbilities(AbilityControl control)
    {
        control.UnregisterAbilityId(AbilityId.Walking);
        control.UnregisterAbilityId(AbilityId.Flying);
        control.UnregisterAbilityId(AbilityId.Swimming);
        control.UnregisterAbilityId(AbilityId.Forestry);
        control.UnregisterAbilityId(AbilityId.CaveCrawling);
        control.UnregisterAbilityId(AbilityId.Mountaineering);
        control.UnregisterAbilityId(AbilityId.Sailing);
        control.UnregisterAbilityId(AbilityId.Tunneling);
        control.UnregisterAbilityId(AbilityId.MagicImmunity);
        control.UnregisterAbilityId(AbilityId.FireImmunity);
        control.UnregisterAbilityId(AbilityId.ColdImmunity);
        control.UnregisterAbilityId(AbilityId.LightningImmunity);
        control.UnregisterAbilityId(AbilityId.PoisonImmunity);
        control.UnregisterAbilityId(AbilityId.DeathImmunity);
        control.UnregisterAbilityId(AbilityId.HolyImmunity);
        control.UnregisterAbilityId(AbilityId.PhysicalImmunity);
        control.UnregisterAbilityId(AbilityId.DeathProtection);
        control.UnregisterAbilityId(AbilityId.FireProtection);
        control.UnregisterAbilityId(AbilityId.ColdProtection);
        control.UnregisterAbilityId(AbilityId.HolyProtection);
        control.UnregisterAbilityId(AbilityId.PoisonProtection);
        control.UnregisterAbilityId(AbilityId.LightningProtection);
        control.UnregisterAbilityId(AbilityId.MagicProtection);
        control.UnregisterAbilityId(AbilityId.PhysicalProtection);
        control.UnregisterAbilityId(AbilityId.Vision);
        control.UnregisterAbilityId(AbilityId.HolyChampion);
        control.UnregisterAbilityId(AbilityId.UnholyChampion);
        control.UnregisterAbilityId(AbilityId.TrailOfDarkness);
        control.UnregisterAbilityId(AbilityId.WallClimbing);
        control.UnregisterAbilityId(AbilityId.PassWall);
        control.UnregisterAbilityId(AbilityId.NightVision);
        control.UnregisterAbilityId(AbilityId.Ignition);
        control.UnregisterAbilityId(AbilityId.Regeneration);
        control.UnregisterAbilityId(AbilityId.CauseFear);
        control.UnregisterAbilityId(AbilityId.Invisibility);
        control.UnregisterAbilityId(AbilityId.Dragon);
        control.UnregisterAbilityId(AbilityId.Vision);
        control.UnregisterAbilityId(AbilityId.BardsSkills);
        control.UnregisterAbilityId(AbilityId.TrueVision);
        control.UnregisterAbilityId(AbilityId.Fearless);
        control.UnregisterAbilityId(AbilityId.PathOfDecay);
        control.UnregisterAbilityId(AbilityId.PathOfLife);
        control.UnregisterAbilityId(AbilityId.PathOfFrost);
        control.UnregisterAbilityId(AbilityId.Marksmanship);
        control.UnregisterAbilityId(AbilityId.Animated);
        control.UnregisterAbilityId(AbilityId.Resurrected);
        control.UnregisterAbilityId(AbilityId.CombatResurrected);
        control.UnregisterAbilityId(AbilityId.Cursed);
        control.UnregisterAbilityId(AbilityId.Entangled);
        control.UnregisterAbilityId(AbilityId.Frozen);
        control.UnregisterAbilityId(AbilityId.Poisoned);
        control.UnregisterAbilityId(AbilityId.Webbed);
        control.UnregisterAbilityId(AbilityId.Vertigo);
        control.UnregisterAbilityId(AbilityId.Stunned);
        control.UnregisterAbilityId(AbilityId.NaturesBlessing);
        control.UnregisterAbilityId(AbilityId.Bloodlust);
        control.UnregisterAbilityId(AbilityId.TurnedUndead);
        control.UnregisterAbilityId(AbilityId.HolyFear);
        control.UnregisterAbilityId(AbilityId.Haste);
        control.UnregisterAbilityId(AbilityId.StoneSkin);
        control.UnregisterAbilityId(AbilityId.EnchantedWeapon);
        control.UnregisterAbilityId(AbilityId.Summoned);
        control.UnregisterAbilityId(AbilityId.Fury);
        control.UnregisterAbilityId(AbilityId.FreeMovement);
        control.UnregisterAbilityId(AbilityId.HolyChampionEnchantment);
        control.UnregisterAbilityId(AbilityId.UnholyChampionEnchantment);
        control.UnregisterAbilityId(AbilityId.ConcealmentEnchantment);
        control.UnregisterAbilityId(AbilityId.FireAura);
        control.UnregisterAbilityId(AbilityId.WaterWalking);
        control.UnregisterAbilityId(AbilityId.WindWalking);
        control.UnregisterAbilityId(AbilityId.LiquidForm);
        control.UnregisterAbilityId(AbilityId.Blessed);
        control.UnregisterAbilityId(AbilityId.CosmagicSurgery);
        control.UnregisterAbilityId(AbilityId.Burning);
        control.UnregisterAbilityId(AbilityId.FireProtectionEnchantment);
        control.UnregisterAbilityId(AbilityId.Panicked);
        control.UnregisterAbilityId(AbilityId.Decay);
        control.UnregisterAbilityId(AbilityId.HighPrayerBlessing);
        control.UnregisterAbilityId(AbilityId.DarkGift);
        control.UnregisterAbilityId(AbilityId.Slow);
        control.UnregisterAbilityId(AbilityId.Crusader);
        control.UnregisterAbilityId(AbilityId.SteppeConcealment);
        control.UnregisterAbilityId(AbilityId.UndergroundConcealment);
        control.UnregisterAbilityId(AbilityId.GrassConcealment);
        control.UnregisterAbilityId(AbilityId.SnowConcealment);
        control.UnregisterAbilityId(AbilityId.DesertConcealment);
        control.UnregisterAbilityId(AbilityId.WastelandConcealment);
        control.UnregisterAbilityId(AbilityId.WaterConcealment);
        control.UnregisterAbilityId(AbilityId.Concealment);
    }
}
