using System.Text;
using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Tree;
using Aow.Game.AI.Groups;
using Aow.Game.Combat;

namespace Aow.Game.Tests;

[Collection("Engine")]
[EngineState]
public sealed class NarrowModelLoadTests
{
    [Fact]
    public void ACombatPositionOutsideTheModelByteIsRefusedByName()
    {
        ObjectNode tree = new(null, slot: null);
        tree.Add("Position", new IntegerNode(1, signed: false, value: 300));
        using CombatObject combatObject = new(null) { Holder = EngineFixture.Engine };
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: combatObject, factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Position", error.Diagnostic.Path);
        Assert.Equal("300", error.Diagnostic.Value);
        Assert.Contains("Position", error.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AnEnumOutsideItsUnderlyingTypeIsRefusedByName()
    {
        ObjectNode tree = TreeWriter.Write(new EnumProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine));
        EnumNode stored = Assert.IsType<EnumNode>(tree.Find("Value"));
        tree = new(null, slot: null);
        tree.Add("Value", new EnumNode(stored.TypeName, width: 1, signed: false, value: 300));
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: new EnumProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Value", error.Diagnostic.Path);
        Assert.Equal("300", error.Diagnostic.Value);
    }

    [Fact]
    public void AnArrayElementOutsideUInt16IsRefusedByName()
    {
        ListNode list = new();
        list.Items.Add(new IntegerNode(2, signed: false, value: 65_536));
        ObjectNode tree = new(null, slot: null);
        tree.Add("Value", list);
        ConversionException error = Assert.Throws<ConversionException>(() => TreeReader.Read(tree, objectValue: new UInt16ArrayProbe(), factory: new EnginePersistableFactory(EngineFixture.Engine)));
        Assert.Equal("root.Value[0]", error.Diagnostic.Path);
        Assert.Equal("65536", error.Diagnostic.Value);
    }

    [Fact]
    public void AVersion11DocumentNamesItsVersion()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("""{"$format":"OpenAoW","$version":11}""");
        ConversionException error = Assert.Throws<ConversionException>(() => GameFiles.Read(bytes, fileName: "old.oasg"));
        Assert.Contains("version 11", error.Message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("version 12", error.Message, comparisonType: StringComparison.Ordinal);
    }

    private sealed class UInt16ArrayProbe : IPersistable
    {
        private readonly ushort[] _values = new ushort[1];

        public void Persist(IPersister persister) => persister.UInt16Array("Value", _values);
    }

    private sealed class EnumProbe : IPersistable
    {
        public GroupBehavior Value { get; private set; }

        public void Persist(IPersister persister) => Value = persister.Enum("Value", Value);
    }
}
