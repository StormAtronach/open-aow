#nullable disable warnings // Enabled before the stage 1 annotations of issue 315.
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Engine.Storage;

namespace Aow.Game.Tests;

public sealed class EngineLeafConstructionTests
{
    private static T Field<T>(object value, string name) => (T)MemberNames.Field(value.GetType(), name)!.GetValue(value)!;

    private sealed class LeafOwner : EngineFixture.Owner
    {

        internal List<EngineObject> ObservedBeforeLeafBody { get; } = [];

        public override int AddChild(EngineObject child)
        {
            Assert.Same(this, child.Owner);
            if (child is PluginControl plugin)
            {
                Assert.Null(plugin.UsedPlugins);
            }

            ObservedBeforeLeafBody.Add(child);
            _ = base.AddChild(child);
            return Members.Count - 1;
        }
    }

    private static GameEngine CreateEngine()
    {
        GameEngine engine = new(null);
        return engine;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeafCreationRoutesKeepTypeOwnerAndState(bool owned)
    {
        GameEngine engine = CreateEngine();
        LeafOwner owner = new();
        CustomNode argument = owned ? owner : null!;
        Type type = typeof(PluginControl);
        EngineClass meta = EngineClass.Of(type);
        engine.RegisterEngineClasses([EngineClass.Of(type)]);
        EngineObject direct = new PluginControl(argument);
        EngineObject[] objects = [direct, meta.CreateInstance(argument, holder: EngineFixture.Engine), engine.CreateEngineObject(meta.ClassId, owner: argument)];
        EngineObject? copy = null;
        try
        {
            Assert.Equal(80, meta.ClassId);
            foreach (EngineObject value in objects)
            {
                Assert.IsType(type, @object: value);
                Assert.Same(argument, value.Owner);
                Assert.Same(meta, value.EngineClass);
                AssertLeafState(value);
            }
            copy = direct.Copy(engine);
            Assert.IsType(type, @object: copy);
            Assert.Null(copy.Owner);
            // Sort style is constructor state and has no ReadWrite override.
            AssertLeafState(copy);
            if (copy is PluginControl copiedPlugin)
            {
                Assert.NotSame(((PluginControl)direct).UsedPlugins, copiedPlugin.UsedPlugins);
            }

            Assert.Equal(owned ? 3 : 0, owner.Members.Count);
            Assert.Equal(owned ? 3 : 0, owner.ObservedBeforeLeafBody.Count);
        }
        finally
        {
            copy?.Dispose();
            foreach (EngineObject value in objects)
            {
                value.Dispose();
            }

            engine.Dispose();
        }
        Assert.Empty(owner.Members);
    }

    private static void AssertLeafState(EngineObject value)
    {
        switch (value)
        {
            case PluginControl plugin:
                Assert.Null(plugin.Engine);
                DelphiStringList strings = Assert.IsType<DelphiStringList>(plugin.UsedPlugins);
                Assert.Equal(0, strings.Count); Assert.True(strings.Sorted);
                Assert.Equal(plugin, strings.OnChange!.Target);
                Assert.Null(strings.OnChanging);
                break;
            default:
                break;
        }
    }

    private sealed class ConvertedNode : CustomNode
    {
        internal ConvertedNode(CustomNode owner) : base(owner) { }

        public override void SetOwner(CustomNode owner) => base.SetOwner(owner);

        public override int GetCount() => 0;

        public override EngineObject GetChild(int index) => throw AbstractErrorException.Create("Abstract Error");

        public override void SetChild(int index, EngineObject child) => throw AbstractErrorException.Create("Abstract Error");

        public override int AddChild(EngineObject child) => throw AbstractErrorException.Create("Abstract Error");

        public override int RemoveChild(EngineObject child) => throw AbstractErrorException.Create("Abstract Error");
    }

    private sealed class ConvertedSort : SortedNode
    {
        internal ConvertedSort(CustomNode owner) : base(owner) { }

        public override void SetOwner(CustomNode owner)
        {
            base.SetOwner(owner);
            Items = new SortItem[1];
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void HelperConstructionKeepsTheFactoryState(int kind)
    {
        object value = kind switch
        {
            0 => new BitList(),
            2 => new BufferStream(),
            3 => new EngineObjectList(),
            4 => new PropertyTable(),
            5 => new QuadItemList(),
            6 => new SByteList(),
            7 => new UInt16List(),
            8 => new EngineObjectClassList(),
            _ => new EngineObjectEditorList()
        };
        try
        {
            switch (value)
            {
                case BitList list:
                    Assert.Empty(list); Assert.Equal(0, list.Capacity); Assert.True(Field<Memory<byte>>(list, name: "List").IsEmpty);
                    break;
                case BufferStream stream:
                    Assert.Equal(0L, stream.Length); Assert.Equal(0L, stream.Position);
                    Assert.Equal(0, stream.Capacity); Assert.Empty(stream.Memory);
                    break;
                case PropertyTable table:
                    Assert.Empty(Field<Array>(table, name: "_items")); Assert.Empty(Field<Array>(table, name: "_stack"));
                    Assert.Equal(0, Field<int>(table, name: "Count")); Assert.Equal(0, Field<int>(table, name: "_capacity"));
                    Assert.Equal(0, Field<int>(table, name: "_nextIndex")); Assert.Equal(0, Field<int>(table, name: "_maxId"));
                    Assert.Equal(0, Field<int>(table, name: "_stackCount")); Assert.Equal(0, Field<int>(table, name: "_stackCapacity"));
                    Assert.Equal(0, Field<int>(table, name: "First"));
                    break;
                case QuadItemList list:
                    Assert.Empty(list); Assert.Equal(0, list.Capacity); Assert.Empty(list.List);
                    break;
                case SByteList list:
                    Assert.Empty(list); Assert.Equal(0, list.Capacity); Assert.Empty(list.List);
                    break;
                case UInt16List list:
                    Assert.Empty(list); Assert.Equal(0, list.Capacity); Assert.Empty(list.List);
                    break;
                case EngineObjectEditorList editors:
                    Assert.Equal(0, editors.Count);
                    break;
                case EngineObjectList children:
                    Assert.Empty(children); Assert.Equal(0, children.Capacity); Assert.Empty(children.List);
                    break;
                case EngineObjectClassList list:
                    Assert.Empty(list); Assert.Equal(0, list.Capacity);
                    break;
                default: Assert.Fail("Missing helper assertion"); break;
            }
        }
        finally
        {
            ((value ?? throw new NullReferenceException()) as IDisposable)?.Dispose();
        }
    }
}
