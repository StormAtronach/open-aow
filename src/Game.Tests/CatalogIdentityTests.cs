using System.Reflection;
using System.Runtime.ExceptionServices;
using Aow.Engine;
using Aow.Engine.Nodes;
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
