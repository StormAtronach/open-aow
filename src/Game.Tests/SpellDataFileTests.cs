using System.Buffers.Binary;
using System.Globalization;
using Aow.Engine.Nodes;
using Aow.Game.Magic;
using Aow.Game.Magic.Spells;

namespace Aow.Game.Tests;

/// <summary>
/// The constructors of the spells set defaults. <c>Release/Spells.pfs</c> replaces them when the game pack
/// loads, so the values in play are those of the file. The test reads the file with a reader of its own.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class SpellDataFileTests
{
    private const string AnyMap = "Athendore.hsm";

    [InstalledManifestFact]
    public void EverySpellHasTheValuesOfTheDataFile()
    {
        byte[] file = File.ReadAllBytes(Path.Combine(InstalledSave.Root, "Release", "Spells.pfs"));
        IReadOnlyDictionary<int, StoredSpell> storedSpells = ReadSpells(file);
        Assert.Equal(108, storedSpells.Count);
        using PublishedMapSession session = new(AnyMap);
        SpellControl control = session.Engine.GamePack.SpellControl;

        List<int> registered = [];
        List<string> differences = [];
        for (int id = 0; id < control.GetCount(); id++)
        {
            if (control[SpellId.FromInt32(id)] is not { } spell)
            {
                continue;
            }

            registered.Add(id);
            if (!storedSpells.TryGetValue(id, out StoredSpell? expected))
            {
                continue;
            }

            StoredSpell actual = new(spell.BaseManaCost, ManaUpkeep: spell.ManaUpkeep, ResearchCost: spell.ResearchCost, Sphere: spell.MagicSphere, Level: spell.SpellLevel);
            if (actual != expected)
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, handler: $"{id} {spell.SpellName}: file {expected}, game {actual}"));
            }
        }

        Assert.Equal(storedSpells.Keys.Order(), actual: registered);
        Assert.Empty(differences);
        AssertMastery(control, id: SpellId.AirMastery, sphere: MagicSphere.Air);
        AssertMastery(control, id: SpellId.LifeMastery, sphere: MagicSphere.Life);
        AssertMastery(control, id: SpellId.DeathMastery, sphere: MagicSphere.Death);
    }

    private static void AssertMastery(SpellControl control, SpellId id, MagicSphere sphere)
    {
        Spell spell = control[id];
        Assert.Equal((sphere, 4), actual: (spell.MagicSphere, spell.SpellLevel));
    }

    private sealed record StoredSpell(int ManaCost, int ManaUpkeep, int ResearchCost, MagicSphere Sphere, int Level);

    // The root object holds the spells under the id of the spell plus 10. A spell holds its mana cost,
    // upkeep, research cost, sphere and level under the ids 13 to 17. A value of 0 is not stored.
    private static Dictionary<int, StoredSpell> ReadSpells(byte[] file)
    {
        const int rootTable = 7;
        const int firstSpellMember = 10;
        (Dictionary<int, int> spells, int spellData) = ReadTable(file, position: rootTable);
        Dictionary<int, StoredSpell> result = [];
        foreach ((int member, int offset) in spells)
        {
            (Dictionary<int, int> values, int data) = ReadTable(file, position: spellData + offset);
            int Int32(int id) => values.TryGetValue(id, out int start) ? BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(data + start)) : 0;
            int Byte(int id) => values.TryGetValue(id, out int start) ? file[data + start] : 0;
            result.Add(member - firstSpellMember, value: new StoredSpell(Int32(13), ManaUpkeep: Int32(14), ResearchCost: Int32(15), Sphere: (MagicSphere)Byte(16), Level: Byte(17)));
        }

        return result;
    }

    // A stored object starts with a table of member ids and the offsets of their data. The short entries
    // are byte pairs. The high bit of the count announces a count of long entries.
    private static (Dictionary<int, int> Offsets, int DataStart) ReadTable(byte[] file, int position)
    {
        int shortCount = file[position++];
        int longCount = 0;
        if ((shortCount & 0b1000_0000) != 0)
        {
            shortCount &= 0b0111_1111;
            longCount = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(position));
            position += sizeof(int);
        }

        Dictionary<int, int> offsets = [];
        for (int i = 0; i < shortCount; i++, position += 2)
        {
            offsets[file[position]] = file[position + 1];
        }

        for (int i = 0; i < longCount; i++, position += 2 * sizeof(int))
        {
            offsets[BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(position))] = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(position + sizeof(int)));
        }

        return (offsets, position);
    }
}
