using Aow.Engine;
using Aow.Formats;
using Aow.Formats.Json;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game.Draw;
using Aow.Game.Magic.Abilities;
using Aow.Game.Magic.Abilities.Passive;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 580. The package image names nine leadership bytes. Levels past those bytes clamp.
[Collection("Engine")]
[EngineState]
public sealed class LeadershipTableTests
{
    [Theory]
    [InlineData(false, true, 0, 0)]
    [InlineData(false, true, 1, 1)]
    [InlineData(false, false, 1, 0)]
    [InlineData(false, true, 5, 2)]
    [InlineData(true, true, 5, 0)]
    [InlineData(true, true, 6, 1)]
    [InlineData(true, true, 7, 1)]
    [InlineData(true, true, 8, 2)]
    [InlineData(false, true, 9, 2)]
    [InlineData(true, true, 9, 2)]
    [InlineData(false, false, 5, 2)]
    [InlineData(true, false, 5, 2)]
    [InlineData(false, false, 9, 2)]
    [InlineData(true, false, 9, 2)]
    public void StoredLevelReadsTheNamedByteOrTheLastEntry(bool emulate, bool attack, int level, int expected)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        using LeadershipAbility ability = new(null, holder: EngineFixture.Engine);
        using AbilityOwner owner = new(null) { Holder = EngineFixture.Engine };
        LeadershipAbilityData data = new(null)
        {
            Holder = EngineFixture.Engine,
            Level = (byte)level,
            LevelAbilityId = (ushort)AbilityId.Leadership.Value,
        };
        owner.AddAbilityData(data);
        int actual = attack ? ability.GetAttack(owner) : ability.GetDefense(owner);
        Assert.Equal(expected, actual);
    }
}

// Issue 580. Activate applies the leader bonus. Day 1 clears the ability bits. The second
// TArmy.Update, which StrategicMap runs only with the switch off, puts the bonus back.
[Collection("Engine")]
[EngineState]
public sealed class DayOneLeadershipTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DayOneKeepsTheLeaderBonusOnlyWhenTheSecondUpdateRuns(bool emulate)
    {
        using IDisposable abilities = HoldLeadershipAndVision();
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        using MapScope scope = new();
        StrategicMap map = scope.Map;
        map.Status |= HexSpriteMapStatuses.Editting;
        Player player = map.Players[PlayerId.Player1];
        using UnitResource leaderResource = new(null) { Holder = EngineFixture.Engine };
        using UnitResource followerResource = new(null) { Holder = EngineFixture.Engine };
        Assert.True(leaderResource.Abilities[(int)Unit.Rank.None].ExpandAbility(AbilityId.Leadership));
        Unit leader = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 1,
            UnitResource = leaderResource,
        };
        Unit follower = new(null)
        {
            Holder = EngineFixture.Engine,
            UnitId = 2,
            UnitResource = followerResource,
        };
        Army army = new(null)
        {
            Holder = EngineFixture.Engine,
            Player = player.PlayerIndex,
        };
        _ = army.AddChild(leader);
        _ = army.AddChild(follower);
        Assert.True(leader.ExpandAbility(AbilityId.Leadership));

        army.Activate();

        LeadershipAbility ability = EngineFixture.Engine.GamePack.AbilityControl.GetAbility<LeadershipAbility>(AbilityId.Leadership);
        Assert.True(follower.GetAbilityEnabled(AbilityId.Leadership));
        Assert.Equal(1, ability.GetLevel(follower));

        map.Day = 1;
        leader.NewDay();
        follower.NewDay();
        Assert.False(follower.GetAbilityEnabled(AbilityId.Leadership));

        if (!emulate)
        {
            map.UpdateArmiesAfterNewMap();
        }

        // Day 1 sets the ability count to 0 and rebuilds from the resource. The follower's
        // resource has no leadership, so the bit stays off. The external data from Activate
        // stays, and GetLevel still reads it (AoWAb.PAS:1192). The second update sets the bit
        // again. The level is 1 either way.
        Assert.Equal(!emulate, actual: follower.GetAbilityEnabled(AbilityId.Leadership));
        Assert.Equal(1, ability.GetLevel(follower));
    }

    // The fixture pack does not load the ability file. Army.Update reads the vision level of
    // every unit, and the leader bonus needs its ability. Slots this test fills are removed
    // again when the test ends.
    private static IDisposable HoldLeadershipAndVision()
    {
        GamePack pack = EngineFixture.Engine.GamePackOrNull ?? throw new InvalidOperationException("The engine has no pack.");
        AbilityControl control = pack.AbilityControl;
        Ability? leadership = null;
        Ability? vision = null;
        if (control[AbilityId.Leadership] is null)
        {
            LeadershipAbility createdLeadership = new(null, holder: EngineFixture.Engine);
            control.RegisterAbility(createdLeadership);
            leadership = createdLeadership;
        }

        if (control[AbilityId.Vision] is null)
        {
            VisionAbility createdVision = new(null, holder: EngineFixture.Engine);
            control.RegisterAbility(createdVision);
            vision = createdVision;
        }

        return new AbilitySlots(control, leadership: leadership, vision: vision);
    }

    private sealed class MapScope : IDisposable
    {
        private readonly IDisposable _previous = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);

        public MapScope()
        {
            Map = new StrategicMap(null, holder: EngineFixture.Engine);
            EngineFixture.SetMap(Map);
        }

        public StrategicMap Map { get; }

        public void Dispose()
        {
            Map.Dispose();
            _previous.Dispose();
        }
    }

    private sealed class AbilitySlots(AbilityControl control, Ability? leadership, Ability? vision) : IDisposable
    {
        public void Dispose()
        {
            if (leadership is not null)
            {
                control.UnregisterAbility(leadership);
            }

            if (vision is not null)
            {
                control.UnregisterAbility(vision);
            }
        }
    }
}

// Issue 580. Two frozen-water sprites share a show priority. An own document keeps stored
// order. An original image reverses it, and so does an own document under the switch.
// The old-order document is the stored list an earlier save would hold.
[Collection("Engine")]
[EngineState]
public sealed class EqualPrioritySpriteOrderTests
{
    private const string OldOrder = """{"HexSpriteList":[{"$class":"FrozenWaterHexSprite","DaysRemaining":1,"CasterPlayer":-1},{"$class":"FrozenWaterHexSprite","DaysRemaining":2,"CasterPlayer":-1}],"FieldFlags":0}""";

    [Fact]
    public void OwnDocumentKeepsOrderAndTheImageReversesIt()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        bool added = RegisterFrozenWater();
        try
        {
            MapField source = FieldInLiveOrder();
            try
            {
                (JsonObject document, byte[] image) = Write(source);
                Assert.Equal([2, 1], Load(document, own: true, emulate: false));
                Assert.Equal([1, 2], LoadImage(image, emulate: false));
                Assert.Equal([1, 2], Load(document, own: true, emulate: true));
            }
            finally
            {
                source.Dispose();
            }
        }
        finally
        {
            ReleaseFrozenWater(added);
        }
    }

    [Fact]
    public void AnOldStoredOrderLoadsUnchanged()
    {
        using EmulatedOriginalBugs emulation = new(isOn: false);
        bool added = RegisterFrozenWater();
        try
        {
            JsonObject document = (JsonObject)JsonReader.Parse(OldOrder, file: "old-order.json");
            Assert.Equal([1, 2], Load(document, own: true, emulate: false));
        }
        finally
        {
            ReleaseFrozenWater(added);
        }
    }

    // The fixture engine unregisters FrozenWaterHexSprite with the global target spells. A load
    // then goes on without a created sprite whose class is not in the table. The test puts the
    // class back for the read and takes it out again.
    private static bool RegisterFrozenWater()
    {
        EngineClass descriptor = EngineClass.Of<FrozenWaterHexSprite>();
        if (EngineFixture.Engine.ClassTable.ContainsKey(descriptor.ClassId))
        {
            return false;
        }

        EngineFixture.Engine.RegisterEngineClasses([descriptor]);
        return true;
    }

    private static void ReleaseFrozenWater(bool added)
    {
        if (added)
        {
            EngineFixture.Engine.UnregisterEngineClasses([EngineClass.Of<FrozenWaterHexSprite>()]);
        }
    }

    private static MapField FieldInLiveOrder()
    {
        MapField field = new(null) { Holder = EngineFixture.Engine };
        FrozenWaterHexSprite first = new(null) { Holder = EngineFixture.Engine, DaysRemaining = 1, CasterPlayer = PlayerId.Independent };
        FrozenWaterHexSprite second = new(null) { Holder = EngineFixture.Engine, DaysRemaining = 2, CasterPlayer = PlayerId.Independent };
        first.SetOwner(field);
        second.SetOwner(field);
        return field;
    }

    private static (JsonObject Document, byte[] Image) Write(MapField field)
    {
        EnginePersistableFactory factory = new(EngineFixture.Engine);
        ObjectNode node = TreeWriter.Write(field, factory: factory);
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get("MapField");
        JsonObject document = DocumentBackend.Write(node, classValue, schema: schema, engine: "game");
        byte[] image = GameBoundary.WriteWrittenObject(node, className: "MapField", classTable: "game");
        return (document, image);
    }

    private static int[] Load(JsonObject document, bool own, bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        FormatSchema schema = FormatSchema.Current;
        SchemaClass classValue = schema.Get("MapField");
        ObjectNode node = DocumentBackend.Read(document, classValue, schema: schema, engine: "game");
        return Read(new GameFileTree(node, ClassName: "MapField", ClassId: MapField.ClassId, Own: own));
    }

    private static int[] LoadImage(byte[] image, bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        ObjectNode node = GameBoundary.ReadWrittenObject(image, className: "MapField", classTable: "game");
        return Read(new GameFileTree(node, ClassName: "MapField", ClassId: MapField.ClassId, Own: false));
    }

    private static int[] Read(GameFileTree tree)
    {
        MapField loaded = new(null) { Holder = EngineFixture.Engine };
        try
        {
            EngineFixture.Engine.ReadTree(tree, objectValue: loaded, progress: null);
            int[] days = new int[loaded.GetCount()];
            for (int index = 0; index < days.Length; index++)
            {
                days[index] = ((FrozenWaterHexSprite)loaded.GetChild(index)!).DaysRemaining;
            }

            return days;
        }
        finally
        {
            loaded.Dispose();
        }
    }
}
