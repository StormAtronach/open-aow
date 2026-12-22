using System.Reflection;
using System.Runtime.ExceptionServices;
using Aow.Engine;
using Aow.Engine.Nodes;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Magic.Spells;
using Aow.Game.Units;
using Aow.Game.World.Structures;

namespace Aow.Game.Tests;

/// <summary>
/// Catalog identity for abilities, spells, item kinds, and city enchantments.
/// </summary>
[Collection("Engine")]
[EngineState]
public sealed class CatalogIdentityTests
{
    [Fact]
    public void ANameMapsBackToTheIntegerTheTableRecords()
    {
        Assert.Equal(AbilityId.Walking, AbilityId.FromName("Walking"));
        Assert.Equal(0, AbilityId.FromName("Walking")?.Value);
        Assert.Equal(SpellId.ConcealArea, SpellId.FromName("ConcealArea"));
        Assert.Equal(1, SpellId.FromName("ConcealArea")?.Value);
        Assert.Null(AbilityId.FromName("NotAnAbility"));
        Assert.Null(SpellId.FromName("NotASpell"));
    }

    [Fact]
    public void TheBaseCatalogWalksInMappingSlotOrderAndTheNameKeyIsNotThatOrder()
    {
        // The fixture engine does not run GameClasses.Register. This test registers one live spell
        // and removes it. The name tables lock the full order. The live walks check each registered
        // object against its mapping slot.
        List<int> abilityIds = NamedIds(first: 0, last: 169, toName: AbilityId.ToName);
        Assert.Equal(147, abilityIds.Count);
        Assert.Empty(NamedIds(first: 170, last: 220, toName: AbilityId.ToName));
        Assert.Equal("Walking", AbilityId.ToName(abilityIds[0]));
        Assert.Equal(145, PositionsThatDifferFromNameOrder(abilityIds, AbilityId.ToName));
        Assert.Null(AbilityId.ToName(33));
        Assert.Null(AbilityId.ToName(-1));
        Assert.Null(AbilityId.ToName(170));

        List<int> spellIds = NamedIds(first: 0, last: 130, toName: SpellId.ToName);
        Assert.Equal(108, spellIds.Count);
        Assert.Empty(NamedIds(first: 131, last: 180, toName: SpellId.ToName));
        Assert.Equal("ConcealArea", SpellId.ToName(spellIds[0]));
        Assert.Equal(107, PositionsThatDifferFromNameOrder(spellIds, SpellId.ToName));
        Assert.Null(SpellId.ToName(0));
        Assert.Null(SpellId.ToName(79));
        Assert.Null(SpellId.ToName(131));

        ConcealArea liveSpell = new(null, holder: EngineFixture.Engine);
        SpellControl spellControl = EngineFixture.Engine.GamePack.SpellControl;
        try
        {
            spellControl.RegisterSpell(liveSpell);
            List<int> liveSpellSlots = NonNullSlots(
                CatalogSequence.Forward(spellControl.RegisteredSpells),
                readId: static spell => spell.SpellId.Value,
                readName: static spell => spell.StableKey.Name,
                toName: SpellId.ToName);
            Assert.Equal([SpellId.ConcealArea.Value], liveSpellSlots);
        }
        finally
        {
            // UnregisterSpell disposes the registered instance. A spell that never entered the list is disposed here.
            if (ReferenceEquals(spellControl[SpellId.ConcealArea], liveSpell))
            {
                spellControl.UnregisterSpell(liveSpell);
            }
            else
            {
                liveSpell.Dispose();
            }
        }

        Assert.NotEmpty(NonNullSlots(
            CatalogSequence.Forward(EngineFixture.Engine.GamePack.AbilityControl.Abilities),
            readId: static ability => ability.AbilityId.Value,
            readName: static ability => ability.StableKey.Name,
            toName: AbilityId.ToName));

        CatalogKey walking = new(CatalogKey.BaseModId, Name: "Walking");
        CatalogKey flying = new(CatalogKey.BaseModId, Name: "Flying");
        CatalogKey assignedWalking = new(ModId: "assigned", Name: "Walking");
        Assert.Equal(-884_957_424, walking.GetHashCode());
        Assert.Equal(-2_028_457_881, new CatalogKey(CatalogKey.BaseModId, Name: "ConcealArea").GetHashCode());
        Assert.Equal(1_384_460_824, assignedWalking.GetHashCode());
        Assert.Equal(0, new CatalogKey(null!, Name: "Walking").GetHashCode());
        Assert.Equal(walking.Equals(walking), actual: walking.CompareTo(walking) == 0);
        Assert.Equal(walking.Equals(assignedWalking), actual: walking.CompareTo(assignedWalking) == 0);
        Assert.True(flying.CompareTo(walking) < 0);
        Assert.True(AbilityId.Flying.Value > AbilityId.Walking.Value);
    }

    private static List<int> NamedIds(int first, int last, Func<int, string?> toName)
    {
        List<int> ids = [];
        for (int id = first; id <= last; id++)
        {
            if (toName(id) is not null)
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    private static List<int> NonNullSlots<T>(
        IEnumerable<CatalogSlot<T?>> rows,
        Func<T, int> readId,
        Func<T, string> readName,
        Func<int, string?> toName)
        where T : class
    {
        List<int> slots = [];
        int previous = -1;
        foreach (CatalogSlot<T?> row in rows)
        {
            T? entry = row.Entry;
            if (entry is null)
            {
                continue;
            }

            Assert.Equal(row.Slot, readId(entry));
            Assert.Equal(toName(row.Slot), readName(entry));
            Assert.True(row.Slot > previous);
            previous = row.Slot;
            slots.Add(row.Slot);
        }

        return slots;
    }

    private static int PositionsThatDifferFromNameOrder(List<int> slots, Func<int, string?> toName)
    {
        List<int> byName = [.. slots.OrderBy(slot => toName(slot) ?? "", comparer: StringComparer.Ordinal)];
        int moved = 0;
        for (int index = 0; index < slots.Count; index++)
        {
            if (slots[index] != byName[index])
            {
                moved++;
            }
        }

        return moved;
    }

    [Fact]
    public void TwoAbilitiesWithTheSameIdCompareEqualAndHashEqual()
    {
        using CharmAbility first = new(null!, holder: EngineFixture.Engine);
        using CharmAbility second = new(null!, holder: EngineFixture.Engine);
        Assert.Equal(first.AbilityId, second.AbilityId);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotSame(first, second);
    }

    [Fact]
    public void TwoSpellsWithTheSameIdCompareEqualAndHashEqual()
    {
        using ConcealArea first = new(null, holder: EngineFixture.Engine);
        using ConcealArea second = new(null, holder: EngineFixture.Engine);
        Assert.Equal(first.SpellId, second.SpellId);
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotSame(first, second);
    }

    [Fact]
    public void TwoTemplatesWithTheSameKindKeyCompareEqualWhileTheItemsStayDistinct()
    {
        using Item first = new(null) { Holder = EngineFixture.Engine, LibraryName = "Arms", LibraryId = 3 };
        using Item second = new(null) { Holder = EngineFixture.Engine, LibraryName = "Arms", LibraryId = 3 };
        Assert.Equal(first.KindKey, second.KindKey);
        Assert.Equal(first.KindKey.GetHashCode(), second.KindKey.GetHashCode());
        Assert.Equal(3, first.KindKey.GetHashCode());
        Assert.NotSame(first, second);
        Assert.False(first.Equals(second));
        ItemKindKey otherName = new("Other", LibraryId: 3);
        Assert.NotEqual(first.KindKey, otherName);
        Assert.Equal(first.KindKey.GetHashCode(), otherName.GetHashCode());
    }

    [Fact]
    public void ATemplateWhoseStoredLibraryNameDiffersFromItsLibraryIsFoundByTheLibraryAndTheId()
    {
        ItemLibraryManager manager = EngineFixture.Engine.GamePack.ItemLibraries;
        using ItemLibrary library = new(manager.Libraries) { Name = "FoldRelics" };
        Item template = new(null) { Holder = EngineFixture.Engine, LibraryName = "FoldArms", Name = "Moved template" };
        template.SetOwner(library);
        template.DisposeIfUnheld();
        Assert.NotEqual(library.Name, template.LibraryName);

        Assert.Same(template, manager.FindItem("FoldRelics", libraryId: template.LibraryId));
        Assert.Same(template, manager.FindItem("foldrelics", libraryId: template.LibraryId));
        Assert.Same(template, manager.FindItem(new ItemKindKey("FoldRelics", LibraryId: template.LibraryId)));

        Item worldItem = new(null)
        {
            Holder = EngineFixture.Engine,
            LibraryName = "FoldRelics",
            LibraryId = template.LibraryId,
            Name = "Stale copy"
        };
        worldItem.UpdateFromLibrary();
        Assert.False(worldItem.IsDisposed);
        Assert.Equal("Moved template", worldItem.Name);
        worldItem.Dispose();
    }

    [Fact]
    public void EachRegisteredCatalogClassBuildsWithItsIdOrRefuses()
    {
        List<string> withDefaultId = [];
        List<string> refused = [];
        foreach (EngineClass engineClass in EngineClass.All.Where(c => typeof(Ability).IsAssignableFrom(c.Type) || typeof(Spell).IsAssignableFrom(c.Type)))
        {
            EngineObject created;
            try
            {
                created = engineClass.CreateInstance(null, holder: EngineFixture.Engine);
            }
            catch (NotSupportedException)
            {
                refused.Add(engineClass.Type.Name);
                continue;
            }

            int id = created switch
            {
                Ability ability => ability.AbilityId.Value,
                Spell spell => spell.SpellId.Value,
                _ => throw new InvalidOperationException(created.GetType().Name)
            };
            created.Dispose();
            if (id == 0)
            {
                withDefaultId.Add(engineClass.Type.Name);
            }
        }

        Assert.Equal("", string.Join(", ", values: withDefaultId));
        Assert.Equal(CatalogClassesThatRefuse.Select(type => type.Name).Order(StringComparer.Ordinal), refused.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Builds a class of <see cref="CatalogClassesThatRefuse"/> through its constructor that takes the catalog id. The
    /// id is a stand-in for scaffolding that needs a blank object of the class. No persister writes the id.
    /// </summary>
    internal static EngineObject CreateWithStandInId(Type type, EngineObject holder, CustomNode? owner = null)
    {
        object id = typeof(Ability).IsAssignableFrom(type) ? AbilityId.Charm : SpellId.Haste;
        ConstructorInfo constructor = type.GetConstructor([typeof(CustomNode), typeof(EngineObject), id.GetType()])
            ?? throw new InvalidOperationException($"{type.Name} has no constructor that takes its catalog id.");
        try
        {
            return (EngineObject)constructor.Invoke([owner, holder, id]);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(error.InnerException).Throw();
            throw;
        }
    }

    /// <summary>
    /// The ability and spell classes whose registry entry refuses to build an object, because the class takes
    /// its catalog id from a factory or a subclass.
    /// </summary>
    internal static IReadOnlySet<Type> CatalogClassesThatRefuse { get; } = new HashSet<Type>
    {
        typeof(Ability),
        typeof(AdjustableAbility),
        typeof(BoltsAbility),
        typeof(BreathAbility),
        typeof(CityEnchantmentSpell),
        typeof(CityTargetSpell),
        typeof(CombatSpell),
        typeof(CommandAbility),
        typeof(CommandedAbility),
        typeof(DurationAbility),
        typeof(EnhancementAbility),
        typeof(GlobalEnchantmentSpell),
        typeof(GlobalTargetSpell),
        typeof(ImmunityAbility),
        typeof(MovementAbility),
        typeof(MultiLevelAbility),
        typeof(ProtectionAbility),
        typeof(RangedAttackAbility),
        typeof(Spell),
        typeof(StormSpell),
        typeof(StrikeEnhancementAbility),
        typeof(SummonSpell),
        typeof(TouchAbility),
        typeof(UnitEnchantmentAbility),
        typeof(UnitSpell)
    };

    [Fact]
    public void ASubclassIdIsSetBeforeAnOwnerIsAttached()
    {
        using IdBeforeOwnerAbility ability = new(EngineFixture.Engine);
        Assert.Equal(AbilityId.Charm, ability.IdAtSetOwner);
        Assert.Equal(AbilityId.Charm, ability.AbilityId);
        Assert.Null(ability.Owner);
    }

    [Fact]
    public void TheCatalogIdsHaveNoWriterAfterConstruction()
    {
        Assert.Null(typeof(Ability).GetProperty(nameof(Ability.AbilityId))!.SetMethod);
        Assert.Null(typeof(Spell).GetProperty(nameof(Spell.SpellId))!.SetMethod);
    }

    [Fact]
    public void CityEnchantmentEqualsByTheEnumValue()
    {
        Assert.Equal(CityEnchantmentId.GoldRush, (CityEnchantmentId)1);
        Assert.Equal(1, CityEnchantmentId.GoldRush.GetHashCode());
        Assert.NotEqual(CityEnchantmentId.FountainOfLife, CityEnchantmentId.GoldRush);
    }

    private sealed class IdBeforeOwnerAbility(EngineObject holder) : Ability(owner: null, holder: holder, abilityId: AbilityId.Charm)
    {
        public AbilityId IdAtSetOwner { get; private set; }

        public override void SetOwner(CustomNode? owner)
        {
            IdAtSetOwner = AbilityId;
            base.SetOwner(owner);
        }
    }
}
