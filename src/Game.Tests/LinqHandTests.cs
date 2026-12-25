using System.Text;
using Aow.Engine;
using Aow.Engine.Collections;
using Aow.Engine.Nodes;
using Aow.Formats;
using Aow.Formats.Original;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.AI;
using Aow.Game.AI.Groups;
using Aow.Game.Magic.Abilities;

namespace Aow.Game.Tests;

// Issue 317 packages 2 and 3. Each fact pins a converted query on duplicates, an empty slot, and an empty list.
public sealed class LinqHandTests
{
    [Fact]
    public void BitCountsAndSearchesTreatFalseAsTheEmptySlot()
    {
        BitList empty = [];
        Assert.Equal(0, empty.GetBitsSet());
        Assert.Equal(0, empty.GetBitsCleared());
        Assert.Equal(-1, empty.IndexOf(true));

        // Add grows through Put, which raises the count to the new index. Count assigns three slots.
        BitList bits = [];
        bits.Count = 3;
        bits[0] = true;
        bits[2] = true;
        Assert.Equal(2, bits.GetBitsSet());
        Assert.Equal(1, bits.GetBitsCleared());
        Assert.Equal(0, bits.IndexOf(true));
        Assert.Equal(1, bits.IndexOf(false));
    }

    [Fact]
    public void Int32DefaultRunsRoundTripThroughTheCodec()
    {
        // Canonical runs of default 0, then 4, a run of two defaults, and 4. An empty list stores the default and a count of 0.
        RunListCodec codec = new(4);
        EncodeContext context = new(s_schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
        ByteBuffer buffer = new();
        codec.WriteImage(new DefaultListNode(4, defaultValue: 0, items: [4, 0, 0, 4]), context, data: buffer, frame: Frame());
        byte[] bytes = buffer.ToArray();
        byte[] expected =
        [
            0, 0, 0, 0,
            4, 0, 0, 0,
            4, 0, 0, 0,
            0, 0, 0, 0,
            2, 0, 0, 0,
            4, 0, 0, 0,
        ];
        Assert.Equal(expected, bytes);
        DefaultListNode stored = (DefaultListNode)codec.ReadImage(Context(bytes), start: 0, end: bytes.Length, frame: Frame());
        Assert.Equal(0L, stored.Default);
        long[] expectedItems = [4L, 0L, 0L, 4L];
        Assert.Equal(expectedItems, stored.Items);

        ByteBuffer emptyBuffer = new();
        codec.WriteImage(new DefaultListNode(4, defaultValue: 0, items: []), context, data: emptyBuffer, frame: Frame());
        byte[] emptyBytes = emptyBuffer.ToArray();
        byte[] emptyExpected = [0, 0, 0, 0, 0, 0, 0, 0];
        Assert.Equal(emptyExpected, emptyBytes);
        DefaultListNode empty = (DefaultListNode)codec.ReadImage(Context(emptyBytes), start: 0, end: emptyBytes.Length, frame: Frame());
        Assert.Equal(0L, empty.Default);
        Assert.Empty(empty.Items);
    }

    private const string IntegerListSchema = """
        {"version": 6, "classes": [
          {"name": "Holder", "id": 1, "engines": ["game"], "properties": [
            {"name": "Items", "id": 1, "codec": "int-list"}
          ]}
        ]}
        """;

    private static readonly FormatSchema s_schema = FormatSchema.Load(Encoding.UTF8.GetBytes(IntegerListSchema), file: "integer-list.json");

    private static ImageFrame Frame()
    {
        SchemaProperty property = s_schema.Get("Holder").PropertyByName("Items")!;
        return new()
        {
            Property = property,
            Id = property.Id ?? 0,
            Path = DocumentNodePath.Root.Member("Items"),
        };
    }

    private static DecodeContext Context(byte[] bytes)
        => new(bytes, s_schema, engine: "game", profile: "game", file: null, limits: FormatLimits.Default);
}

[Collection("Engine")]
[EngineState]
public sealed class LinqHandNodeTests
{
    [Fact]
    public void FindChildIndexKeepsTheLastMatchAndANullSlot()
    {
        SearchNode node = new();
        Assert.Equal(-1, node.FindChildIndex(null));
        Slot first = new();
        Slot second = new();
        _ = node.AddChild(first);
        _ = node.AddChild(second);
        node.SetChild(3, child: first);
        Assert.Equal(3, node.FindChildIndex(first));
        Assert.Equal(1, node.FindChildIndex(second));
        Assert.Equal(2, node.FindChildIndex(null));

        OwningNode owner = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal(-1, owner.FindChildIndex(null));
        _ = owner.AddChild(first);
        _ = owner.AddChild(null);
        _ = owner.AddChild(first);
        Assert.Equal(2, owner.FindChildIndex(first));
        Assert.Equal(1, owner.FindChildIndex(null));
    }

    [Fact]
    public void FindClassReturnsTheFirstRegisteredClass()
    {
        EngineClass first = EngineClass.All[0];
        EngineClass second = EngineClass.All.First(engineClass => engineClass.ClassId != first.ClassId);
        EngineObjectClassList empty = [];
        Assert.Null(empty.FindClass(first.ClassId));
        Assert.Equal(-1, empty.FindClassIndex(first.ClassId));

        EngineObjectClassList list = [];
        _ = list.Add(first);
        _ = list.Add(second);
        _ = list.Add(first);
        Assert.Equal(0, list.FindClassIndex(first.ClassId));
        Assert.Same(first, list.FindClass(first.ClassId));
        _ = list.Add(null);
        _ = Assert.Throws<NullReferenceException>(() => list.FindClass(-1));
    }

    [Fact]
    public void EmptyGroupMinimaStayAtTheSeed()
    {
        AIGroup group = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal(50, group.GetMovePointsMin());
        Assert.Equal(50, group.GetMovesMin());
    }

    [Fact]
    public void CooperateMoveDaysIncludeTheFirstGroup()
    {
        AIGroupCooperationControl control = new(null) { Holder = EngineFixture.Engine };
        AIRecruitmentGroup first = new(null) { Holder = EngineFixture.Engine };
        AIRecruitmentGroup second = new(null) { Holder = EngineFixture.Engine };
        first.SetGroup(new AIGroup(null) { Holder = EngineFixture.Engine });
        first.MovePoints = 10_001;
        second.SetGroup(new AIGroup(null) { Holder = EngineFixture.Engine });
        second.MovePoints = 101;
        _ = control.Groups.AddChild(first);
        Assert.Equal(200, control.GetCooperateMoveDays());
        _ = control.Groups.AddChild(second);
        Assert.Equal(200, control.GetCooperateMoveDays());
    }

    [Fact]
    public void EmptyProductionAndRecruitDaysStayAtTheSeed()
    {
        AIGroupProductionControl production = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal(-1, production.GetCurrentProductionTime());
        AIGroupRecruitControl recruit = new(null) { Holder = EngineFixture.Engine };
        Assert.Equal(-1, recruit.GetRecruitMoveDays());
    }

    [Fact]
    public void FindUnitReturnsTheLastOfTwoMatchingGroups()
    {
        AIRecruitmentGroupList list = new(null) { Holder = EngineFixture.Engine };
        Troop troop = new(null) { Holder = EngineFixture.Engine };
        Assert.Null(list.Groups.FindUnit(troop));
        Assert.False(list.Groups.UnitExists(troop));

        AIGroup firstGroup = new(null) { Holder = EngineFixture.Engine };
        AIGroup secondGroup = new(null) { Holder = EngineFixture.Engine };
        _ = firstGroup.AddChild(troop);
        _ = secondGroup.AddChild(troop);
        AIRecruitmentGroup first = new(null) { Holder = EngineFixture.Engine };
        AIRecruitmentGroup second = new(null) { Holder = EngineFixture.Engine };
        first.SetGroup(firstGroup);
        second.SetGroup(secondGroup);
        _ = list.AddChild(first);
        _ = list.AddChild(second);
        Assert.Same(second, list.Groups.FindUnit(troop));
        Assert.True(list.Groups.UnitExists(troop));
    }

    [Fact]
    public void FindObjectReturnsTheFirstMatchAndSkipsAnEmptySlot()
    {
        EngineObjectList objects = [];
        AIGroup first = new(null) { Holder = EngineFixture.Engine };
        AIGroup second = new(null) { Holder = EngineFixture.Engine };
        int classId = first.EngineClass.ClassId;
        Assert.Null(objects.FindObject(classId));
        Assert.Equal(-1, objects.FindObjectIndex(classId));
        _ = objects.Add(null);
        _ = objects.Add(new OwningNode(null) { Holder = EngineFixture.Engine });
        _ = objects.Add(first);
        _ = objects.Add(null);
        _ = objects.Add(second);
        Assert.Same(first, objects.FindObject(classId));
        Assert.Equal(2, objects.FindObjectIndex(classId));
    }

    [Fact]
    public void FindChildReturnsTheFirstMatchAndSkipsAnEmptySlot()
    {
        SearchNode node = new();
        AIGroup first = new(null) { Holder = EngineFixture.Engine };
        AIGroup second = new(null) { Holder = EngineFixture.Engine };
        int classId = first.EngineClass.ClassId;
        Assert.Null(node.FindChild(classId));
        _ = node.AddChild(null);
        _ = node.AddChild(first);
        _ = node.AddChild(null);
        _ = node.AddChild(second);
        Assert.Same(first, node.FindChild(classId));
    }

    [Fact]
    public void FindOwnedChildSkipsAnUnownedDuplicateAndAnEmptySlot()
    {
        OwningNode owner = new(null) { Holder = EngineFixture.Engine };
        AIGroup unowned = new(null) { Holder = EngineFixture.Engine };
        AIGroup first = new(null) { Holder = EngineFixture.Engine };
        AIGroup second = new(null) { Holder = EngineFixture.Engine };
        int classId = first.EngineClass.ClassId;
        Assert.Null(owner.FindChild(classId));
        Assert.Null(owner.FindOwnedChild(classId));
        _ = owner.AddChild(unowned);
        _ = owner.AddChild(null);
        first.SetOwner(owner);
        second.SetOwner(owner);
        Assert.Same(unowned, owner.FindChild(classId));
        Assert.Same(first, owner.FindOwnedChild(classId));
    }

    [Fact]
    public void FindChildInTreeReturnsTheFirstNestedMatchAndSkipsAnEmptySlot()
    {
        OwningNode root = new(null) { Holder = EngineFixture.Engine };
        OwningNode firstBranch = new(null) { Holder = EngineFixture.Engine };
        OwningNode secondBranch = new(null) { Holder = EngineFixture.Engine };
        AIGroup nested = new(null) { Holder = EngineFixture.Engine };
        AIGroup later = new(null) { Holder = EngineFixture.Engine };
        int classId = nested.EngineClass.ClassId;
        Assert.Null(root.FindChildInTree(classId));
        _ = firstBranch.AddChild(null);
        _ = firstBranch.AddChild(nested);
        _ = secondBranch.AddChild(later);
        _ = root.AddChild(null);
        _ = root.AddChild(firstBranch);
        _ = root.AddChild(secondBranch);
        Assert.Same(nested, root.FindChildInTree(classId));

        AIGroup direct = new(null) { Holder = EngineFixture.Engine };
        _ = root.AddChild(direct);
        Assert.Same(direct, root.FindChildInTree(classId));
    }

    private sealed class Slot : EngineObject
    {
        public Slot() : base(null) => Holder = EngineFixture.Engine;
    }

    private sealed class SearchNode : ObservableNode
    {
        public SearchNode() : base(null) => Holder = EngineFixture.Engine;
    }
}
