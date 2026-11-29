#nullable disable warnings
// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;

using Aow.Formats.Tree;

using Aow.Rtl;

using static Aow.Rtl.DelphiConversions;
using static Aow.Rtl.DelphiStrings;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Magic.Abilities;

// ability-bit buffer, bit count
public class CustomAbilityList(CustomNode? owner) : EngineObject(owner)
{
    public byte[] AbilityBits { get; internal set; } = [];

    public int AbilityCount { get; set; }

    // Ability.PAS:942
    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    // Ability.PAS:1161
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        int count = AbilityCount;
        count = persister.Int32("AbilityCount", count);
        if (persister.Loading)
        {
            SetAbilityCount(count);
        }

        int length = (AbilityCount + 7) >>> 3;
        persister.BitArray("AbilityBits", count: AbilityCount, bits: AbilityBits.AsSpan(0, length));
        if (persister.Preview)
        {
            return;
        }

        for (int index = 0; index < AbilityCount; index++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(index)) && GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(index)] is null)
            {
                SetAbilitySet(AbilityId.FromInt32(index), value: 0);
            }
        }
    }

    // Ability.PAS:948
    public override void Clear()
    {
        base.Clear();
        SetAbilityCount(0);
    }

    // Ability.PAS:1130
    public virtual int OwnAbilityCount => AbilityCount;

    // Ability.PAS:1216
    public virtual void ListAbilities(DelphiStringCollection text, AbilitySelectionTypes types)
    {
        text.Clear();
        for (int i = 0, last = AbilityCount - 1; i <= last; i++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(i)))
            {
                Ability? ability = GetEngine().GamePack.AbilityControl[AbilityId.FromInt32(i)];
                if ((ability.SelectionTypes & types) != AbilitySelectionTypes.None)
                {
                    _ = text.AddObject(ability.GetName(null), item: IntToObject(i));
                }
            }
        }
    }

    // Ability.PAS:994
    public void SetAbilityCount(int value)
    {
        // Ability.PAS:1119 asserts a bounds predicate that admits every Integer, so no check remains.
        int oldSize = (AbilityCount + 7) >>> 3;
        int newSize = (value + 7) >>> 3;
        if (newSize != oldSize)
        {
            byte[] abilityBits = AbilityBits;
            Array.Resize(ref abilityBits, newSize);
            AbilityBits = abilityBits;
            if (newSize > oldSize)
            {
                AbilityBits.AsSpan(oldSize, length: newSize - oldSize).Fill(unchecked(0));
            }
        }

        AbilityCount = value;
    }

    // Ability.PAS:1134
    public void AssignAbility(CustomAbilityList source)
    {
        int count = source.OwnAbilityCount > OwnAbilityCount ? source.OwnAbilityCount : OwnAbilityCount;
        for (int i = 0; i <= count - 1; i++)
        {
            if (source.GetAbilitySetAt(AbilityId.FromInt32(i)) != GetAbilitySetAt(AbilityId.FromInt32(i)))
            {
                SetAbilitySet(AbilityId.FromInt32(i), value: source.GetAbilitySetAt(AbilityId.FromInt32(i)) ? 1 : 0);
            }
        }
    }

    // Ability.PAS:1144
    public bool CompareAbility(CustomAbilityList source)
    {
        bool result = source.OwnAbilityCount == AbilityCount;
        if (result)
        {
            int abilityCount = OwnAbilityCount;
            return AbilityBits.AsSpan(0, length: (abilityCount + 7) >>> 3).SequenceEqual(source.AbilityBits.AsSpan(0, length: (abilityCount + 7) >>> 3));
        }

        return result;
    }

    // Ability.PAS:1149
    public bool ComposeAbility(CustomAbilityList source)
    {
        bool result = false;
        for (int i = 0, last = source.OwnAbilityCount - 1; i <= last; i++)
        {
            if (source.GetAbilitySetAt(AbilityId.FromInt32(i)) && !GetAbilitySetAt(AbilityId.FromInt32(i)))
            {
                SetAbilitySet(AbilityId.FromInt32(i), value: 1);
                result = true;
            }
        }

        return result;
    }

    // Ability.PAS:1184
    public string GetItemString()
    {
        string result = "";
        for (int i = 0, last = AbilityCount - 1; i <= last; i++)
        {
            if (GetAbilitySetAt(AbilityId.FromInt32(i)))
            {
                result = $"{result}{i.ToString(CultureInfo.InvariantCulture)},";
            }
        }

        return !IsEmpty(result) ? DelphiStrings.Copy(result, index: 1, count: result.Length - 1) : result;
    }

    // Ability.PAS:1193
    public void SetItemString(string S)
    {
        Clear();
        int p = Pos(",", haystack: S);
        while (!IsEmpty(S))
        {
            string part;
            if (p != 0)
            {
                part = DelphiStrings.Copy(S, index: 1, count: p - 1);
                S = Delete(S, index: 1, count: p);
            }
            else
            {
                part = S;
                S = "";
            }

            if (!IsEmpty(part))
            {
                SetAbilitySet(AbilityId.FromInt32(StrToInt(part)), value: 1);
            }

            p = Pos(",", haystack: S);
        }
    }

    public virtual void SetAbilitySet(AbilityId index, int value)
    {
        if ((uint)index.Value >= (uint)AbilityCount)
        {
            SetAbilityCount(index.Value + 1);
        }

        byte[] bits = AbilityBits;
        byte mask = (byte)(1 << (index.Value & 0b0111));
        if (value != 0)
        {
            bits[index.Value >> 3] |= mask;
        }
        else
        {
            bits[index.Value >> 3] &= (byte)~mask;
        }
    }

    public virtual bool GetAbilitySetAt(AbilityId index) => (uint)index.Value < (uint)AbilityCount && (AbilityBits[index.Value >> 3] & (1 << (index.Value & 7))) != 0;
}
