// Translated from AoWE.pas.
using Aow.Rtl;

namespace Aow.Game.Magic.Spells;

// (spell list)
public sealed class SpellList : IDisposable
{
    // Spells.PAS:695
    public SpellList() => _spells = [];

    private readonly DelphiList<Spell> _spells;

    // Spells.PAS:700
    public void Dispose() => _spells.Dispose();

    // Spells.PAS:705
    public Spell? this[int index] => index >= 0 && index < GetCount() ? _spells[index] : null;

    // Spells.PAS:712
    public int GetCount() => _spells.Count;

    // Spells.PAS:716
    public void Add(Spell spell) => _spells.Add(spell);

    // Spells.PAS:720
    public void Delete(int index) => _spells.Delete(index);

    // Spells.PAS:724
    public void Clear() => _spells.Clear();

    // Spells.PAS:734
    public void SortOnName() => _spells.Sort(CompareSpellNames);

    // Spells.PAS:744
    public void SortOnLevel() => _spells.Sort(CompareSpellLevels);

    public static int CompareSpellNames(Spell? leftSpell, Spell? rightSpell)
    {
        // The sorted list holds no empty slot.
        int comparison = DelphiTextCompare.CompareText(leftSpell!.SpellName, rightSpell!.SpellName);
        if (comparison == 0)
        {
            comparison = leftSpell.SpellLevel - rightSpell.SpellLevel;
        }
        return comparison;
    }

    public static int CompareSpellLevels(Spell? leftSpell, Spell? rightSpell)
    {
        // The sorted list holds no empty slot.
        int comparison = leftSpell!.SpellLevel - rightSpell!.SpellLevel;
        if (comparison == 0)
        {
            comparison = DelphiTextCompare.CompareText(leftSpell.SpellName, rightSpell.SpellName);
        }
        return comparison;
    }
}
