using Aow.Engine;
using Aow.Formats.Tree;
using Aow.Game.Magic.Abilities;
using Aow.Game.Units;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class NaturalWidthLoadTests
{
    [Fact]
    public void PlainUInt16PropertiesKeepTheWholeLoadedValue()
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        DurationAbilityData duration = new(null) { AbilityId = 70_000 };
        MultiLevelAbilityData multiLevel = new(null) { LevelAbilityId = 70_001 };
        UnitEnchantmentAbilityData enchantment = new(null) { EnchantmentAbilityId = 70_002 };
        ArmyView army = new(null) { ConcealedForPlayers = 70_003 };

        TreeReader.Read(TreeWriter.Write(duration, factory), objectValue: duration, factory);
        TreeReader.Read(TreeWriter.Write(multiLevel, factory), objectValue: multiLevel, factory);
        TreeReader.Read(TreeWriter.Write(enchantment, factory), objectValue: enchantment, factory);
        TreeReader.Read(TreeWriter.Write(army, factory), objectValue: army, factory);

        Assert.Equal(70_000, duration.AbilityId);
        Assert.Equal(70_001, multiLevel.LevelAbilityId);
        Assert.Equal(70_002, enchantment.EnchantmentAbilityId);
        Assert.Equal(70_003, army.ConcealedForPlayers);
    }
}
