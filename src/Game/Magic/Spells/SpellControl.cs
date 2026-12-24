// Translated from AoWE.pas.
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Formats.Tree;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;
using static Aow.Rtl.IntegerObjects;

namespace Aow.Game.Magic.Spells;

// (registered-spell list)
public sealed class SpellControl(CustomNode? owner) : EngineObject(owner)
{

    public List<Spell?> RegisteredSpells { get; init; } = [];

    // Spells.PAS:582
    public override void Dispose()
    {
        UnregisterAll();
        RegisteredSpells.Clear();
        base.Dispose();
    }

    // Spells.PAS:588
    // A slot no registered spell asks for stays unread, as the original ReadWrite leaves its id.
    public override void PersistFields(IPersister persister)
    {
        base.PersistFields(persister);
        foreach (CatalogSlot<Spell?> row in CatalogSequence.Forward(RegisteredSpells))
        {
            if (row.Entry is not null)
            {
                persister.ObjectSlot("RegisteredSpells", slot: row.Slot, objectValue: row.Entry);
            }
        }

        persister.Skip("RegisteredSpells");
    }

    // Spells.PAS:597
    public int GetCount() => RegisteredSpells.Count;

    // Spells.PAS:601. The rules ask for spells the pack registers, so the readers read on. An id past
    // the list and an empty slot still answer null, as the original does. A reader that asks whether
    // the spell exists asks FindSpell.
    public Spell this[SpellId index]
    {
        get
        {
            if (index.Value < 0)
            {
                // { Preserve the original assertion diagnostic. }
                Assert(false, message: "Invalid SpellID", file: "D:\\AoWDev\\AoWE\\inc\\Spells.PAS", line: 54989);
            }
            if (index.Value < RegisteredSpells.Count)
            {
                Spell? spell = RegisteredSpells[index.Value];
                return spell!;
            }
            else
            {
                return null!;
            }
        }
    }

    public Spell this[SpellId? index] => (index is SpellId spellId ? this[spellId] : null)!;

    /// <summary>The spell registered under the id, or null when there is none.</summary>
    public Spell? FindSpell(SpellId? index) => this[index];

    // RegisterSpell stores exactly one instance per id and refuses a second registration. The caller names
    // the kind registered at that id. Another class throws InvalidCastException. An id past the list returns
    // null, as GetSpell does.
    public T GetSpell<T>(SpellId index) where T : Spell => (T)this[index];

    // Spells.PAS:610
    public void RegisterSpell(Spell spell)
    {
        int id = spell.SpellId.Value;
        if (id != 0)
        {
            if (id < RegisteredSpells.Count && RegisteredSpells[id] is not null)
            {
                throw new InvalidOperationException($"Spell already registered ({id.ToString(CultureInfo.InvariantCulture)})");
            }

            while (RegisteredSpells.Count <= id)
            {
                RegisteredSpells.Add(null);
            }

            RegisteredSpells[id] = spell;
            spell.CastImages.LinkToImageLibrary();
        }
        else
        {
            throw new ArgumentException($"Invalid SpellID ({spell.GetType().Name})");
        }
    }

    // Spells.PAS:627
    public void UnregisterSpell(Spell spell)
    {
        int id = spell.SpellId.Value;
        if (id != 0)
        {
            if (id < 0 || id >= RegisteredSpells.Count || RegisteredSpells[id] != spell)
            {
                throw new InvalidOperationException($"Cannot Unregister Spell ({id.ToString(CultureInfo.InvariantCulture)})");
            }

            if (RegisteredSpells[id] is not null)
            {
                spell.CastImages.ReleaseImageLibrary();
                RegisteredSpells[id]?.Dispose();
                RegisteredSpells[id] = null;
            }
        }
        else
        {
            throw new ArgumentException($"Invalid SpellID ({spell.GetType().Name})");
        }
    }

    // Spells.PAS:646
    public void UnregisterSpellId(SpellId spellId)
    {
        if (RegisteredSpells[spellId.Value] is not null)
        {
            // The test above read the same slot.
            UnregisterSpell(RegisteredSpells[spellId.Value]!);
        }
    }

    // Spells.PAS:651
    public void UnregisterAll()
    {
        foreach (CatalogSlot<Spell?> row in CatalogSequence.Reverse(RegisteredSpells))
        {
            if (row.Entry is not null)
            {
                UnregisterSpell(row.Entry);
            }
        }
    }

    // Spells.PAS:659
    public void ListSpells(DelphiStringCollection spellStrings, MagicSpheres spheres)
    {
        spellStrings.Clear();
        foreach (CatalogSlot<Spell?> row in CatalogSequence.Forward(RegisteredSpells))
        {
            if (row.Entry is not null && spheres.Contains(row.Entry.MagicSphere.ToFlag()))
            {
                _ = spellStrings.AddObject(row.Entry.SpellName, item: IntToObject(row.Slot));
            }
        }
    }

    // Spells.PAS:674
    public SpellId? GetRandomSpell(int minLevel, int maxLevel, MagicSpheres spheres)
    {
        List<int> candidates = [];
        foreach (CatalogSlot<Spell?> row in CatalogSequence.Reverse(RegisteredSpells))
        {
            Spell? spell = row.Entry;
            if (spell is not null && spheres.Contains(spell.MagicSphere.ToFlag()) && spell.SpellLevel >= minLevel && spell.SpellLevel <= maxLevel)
            {
                candidates.Add(row.Slot);
            }
        }

        int result = candidates.Count != 0 ? candidates[GetEngine().StrategicMap.Random(candidates.Count)] : 0;
        return SpellId.FromOriginal(result);
    }
}
