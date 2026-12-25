using System.Reflection;
using Aow.Engine.Nodes;
using Aow.Game.Magic;
using Aow.Game.Magic.Abilities;
using Aow.Game.Session;
using Aow.Game.Units;
using Aow.Game.World;
using Aow.Game.World.Hexes;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349, the engine pass: the engine messages are typed notices that walk the tree through
// the family interfaces. These tests pin the order a walk keeps (a node's guard around its whole
// visit, its before step, the nodes below it, its forwards around its after step) and check that
// every receiver's member is the one its interface calls.
[Collection("Engine")]
[EngineState]
public sealed class EngineNoticeTests
{
    private static readonly Type[] s_families =
    [
        typeof(IEngineAttachment),
        typeof(IMapRelease),
        typeof(ITurnCycle),
        typeof(ISeatedPlayerView),
        typeof(IMasteryWatcher),
        typeof(IMapValidation),
        typeof(IEditorDropTarget),
        typeof(IEditorPlacement),
        typeof(IPlayerListObserver),
    ];

    private interface ITraceReceiver
    {
        NodeWalk TraceBeforeChildren() => NodeWalk.Continue;

        void TraceAfterChildren()
        {
        }
    }

    private sealed class TraceNode(string name, List<string> trace, bool stopBelow, CustomNode? owner) : OwningNode(owner), ITraceReceiver
    {
        public List<EngineObject> Forwards { get; } = [];

        public NodeWalk TraceBeforeChildren()
        {
            trace.Add($"{name}:before");
            return stopBelow ? NodeWalk.StopBelow : NodeWalk.Continue;
        }

        public void TraceAfterChildren() => trace.Add($"{name}:after");

        protected internal override void GuardWalk(EngineNotice notice, Action walkNode)
        {
            trace.Add($"{name}:guard");
            walkNode();
            trace.Add($"{name}:unguard");
        }

        protected internal override void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
        {
            if (Forwards.Count != 0)
            {
                visit(Forwards[0]);
            }

            runAfterChildren();
            foreach (EngineObject forward in Forwards.Skip(1))
            {
                visit(forward);
            }
        }
    }

    private static readonly EngineNotice s_traceNotice = new("Trace", ownedOnly: true);

    private static void WalkTrace(EngineObject node) => EngineWalk.Walk<ITraceReceiver>(
        node,
        notice: s_traceNotice,
        before: static receiver => receiver.TraceBeforeChildren(),
        after: static receiver => receiver.TraceAfterChildren());

    [Fact]
    public void AWalkGuardsTheWholeVisitAndRunsTheForwardsAroundTheAfterStep()
    {
        List<string> trace = [];
        TraceNode root = new("root", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine };
        TraceNode first = new("first", trace: trace, stopBelow: false, owner: root) { Holder = EngineFixture.Engine };
        TraceNode second = new("second", trace: trace, stopBelow: false, owner: root) { Holder = EngineFixture.Engine };
        TraceNode early = new("early", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine };
        TraceNode late = new("late", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine };
        root.Forwards.Add(early);
        root.Forwards.Add(late);

        WalkTrace(root);

        Assert.Equal(
            [
                "root:guard", "root:before",
                "second:guard", "second:before", "second:after", "second:unguard",
                "first:guard", "first:before", "first:after", "first:unguard",
                "early:guard", "early:before", "early:after", "early:unguard",
                "root:after",
                "late:guard", "late:before", "late:after", "late:unguard",
                "root:unguard",
            ],
            trace);
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void StopBelowSkipsTheNodesBelowButKeepsTheAfterStepAndTheForwards()
    {
        List<string> trace = [];
        TraceNode root = new("root", trace: trace, stopBelow: true, owner: null) { Holder = EngineFixture.Engine };
        TraceNode child = new("child", trace: trace, stopBelow: false, owner: root) { Holder = EngineFixture.Engine };
        TraceNode forward = new("forward", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine };
        root.Forwards.Add(forward);

        WalkTrace(root);

        Assert.Equal(
            ["root:guard", "root:before", "forward:guard", "forward:before", "forward:after", "forward:unguard", "root:after", "root:unguard"],
            trace);
        Assert.NotNull(child);
    }

    [Fact]
    public void WalkBelowVisitsOnlyTheNodesBelow()
    {
        List<string> trace = [];
        TraceNode root = new("root", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine };
        TraceNode child = new("child", trace: trace, stopBelow: false, owner: root) { Holder = EngineFixture.Engine };
        root.Forwards.Add(new TraceNode("forward", trace: trace, stopBelow: false, owner: null) { Holder = EngineFixture.Engine });

        EngineWalk.WalkBelow<ITraceReceiver>(
            root,
            notice: s_traceNotice,
            before: static receiver => receiver.TraceBeforeChildren(),
            after: static receiver => receiver.TraceAfterChildren());

        Assert.Equal(["child:guard", "child:before", "child:after", "child:unguard"], trace);
        Assert.NotNull(child);
    }

    // Every method of any visibility that a class declares under a family member's name is the
    // member its interface calls for that class, or an override of it. A near miss of the
    // signature (an overload the walk never calls), a non-public method under a family name, or a
    // member on a class that does not implement the family fails.
    [Fact]
    public void EveryMethodNamedLikeAFamilyMemberIsWhatItsInterfaceCalls()
    {
        Dictionary<string, Type> familyByMember = [];
        foreach (Type family in s_families)
        {
            foreach (MethodInfo member in family.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                familyByMember.Add(member.Name, value: family);
            }
        }

        List<string> problems = [];
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        foreach (Type type in typeof(GameEngine).Assembly.GetTypes().Where(type => type.IsClass))
        {
            foreach (MethodInfo method in type.GetMethods(declared))
            {
                if (!familyByMember.TryGetValue(method.Name, out Type? family))
                {
                    continue;
                }

                if (!family.IsAssignableFrom(type))
                {
                    problems.Add($"{type.FullName}.{method.Name} without {family.Name}");
                    continue;
                }

                InterfaceMapping mapping = type.GetInterfaceMap(family);
                bool called = Enumerable.Range(0, count: mapping.InterfaceMethods.Length)
                    .Where(i => mapping.InterfaceMethods[i].Name == method.Name)
                    .Any(i => mapping.TargetMethods[i].GetBaseDefinition() == method.GetBaseDefinition());
                if (!called)
                {
                    problems.Add($"{type.FullName}.{method.Name}({string.Join(", ", values: method.GetParameters().Select(parameter => parameter.ParameterType.Name))}) is not what {family.Name} calls");
                }
            }
        }

        Assert.Empty(problems);
    }

    // Where a class places its forwards against its after step, as its original procedure did
    // (Army.PAS:3414 and the others). The after step runs every class level at once, so a class
    // that forwards before it holds only while no ancestor handles a family notice, and a class
    // that forwards after it only while no descendant does.
    private enum ForwardPlace
    {
        BeforeTheAfterStep,
        AfterTheAfterStep,
        AroundTheAfterStep,
    }

    private static readonly (Type Type, ForwardPlace Place)[] s_forwardPlaces =
    [
        (typeof(Draw.ArmyHexSprite), ForwardPlace.BeforeTheAfterStep),
        (typeof(Player), ForwardPlace.AroundTheAfterStep),
        (typeof(PlayerMagicControl), ForwardPlace.AfterTheAfterStep),
        (typeof(HeroControl), ForwardPlace.AfterTheAfterStep),
        (typeof(Combat.CombatData), ForwardPlace.AfterTheAfterStep),
        (typeof(Events.DiplomaticActionEventLog), ForwardPlace.AfterTheAfterStep),
        (typeof(Events.EventLogbook), ForwardPlace.AfterTheAfterStep),
        (typeof(GlobalMagicControl), ForwardPlace.AfterTheAfterStep),
        (typeof(GamePack), ForwardPlace.AfterTheAfterStep),
        (typeof(World.Structures.ExplorationSite), ForwardPlace.AfterTheAfterStep),
        (typeof(World.Structures.Dungeon), ForwardPlace.AfterTheAfterStep),
        (typeof(Draw.TacticalBattleUnitHexSprite), ForwardPlace.AfterTheAfterStep),
    ];

    [Fact]
    public void EveryForwardKeepsItsPlaceAgainstTheOtherClassLevels()
    {
        HashSet<string> memberNames = [.. s_families.SelectMany(family => family.GetMethods(BindingFlags.Public | BindingFlags.Instance)).Select(member => member.Name)];
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        bool DeclaresFamilyMember(Type type) => type.GetMethods(declared).Any(method => memberNames.Contains(method.Name));
        Type[] types = typeof(GameEngine).Assembly.GetTypes();
        List<string> problems = [];
        foreach (Type type in types.Where(type => type != typeof(EngineObject) && type.GetMethod("ForEachForward", bindingAttr: declared) is not null))
        {
            ForwardPlace[] places = [.. s_forwardPlaces.Where(item => item.Type == type).Select(item => item.Place)];
            if (places is not [ForwardPlace place])
            {
                problems.Add($"{type.FullName} forwards without a recorded place");
                continue;
            }

            if (place is ForwardPlace.BeforeTheAfterStep or ForwardPlace.AroundTheAfterStep)
            {
                for (Type? ancestor = type.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
                {
                    if (DeclaresFamilyMember(ancestor))
                    {
                        problems.Add($"{type.FullName} forwards before the after step, and its ancestor {ancestor.Name} handles a family notice");
                    }
                }
            }

            if (place is ForwardPlace.AfterTheAfterStep or ForwardPlace.AroundTheAfterStep)
            {
                foreach (Type descendant in types.Where(other => other != type && type.IsAssignableFrom(other) && DeclaresFamilyMember(other)))
                {
                    problems.Add($"{type.FullName} forwards after the after step, and its descendant {descendant.Name} handles a family notice");
                }
            }
        }

        Assert.Empty(problems);
    }

    // Every family member a receiver handles at the top of its hierarchy is virtual, so a
    // subclass overrides it instead of hiding it from the walk.
    [Fact]
    public void FamilyMembersOfUnsealedReceiversAreVirtual()
    {
        List<string> problems = [];
        foreach (Type type in typeof(GameEngine).Assembly.GetTypes().Where(type => type is { IsClass: true, IsSealed: false }))
        {
            foreach (Type family in s_families.Where(family => family.IsAssignableFrom(type)))
            {
                InterfaceMapping mapping = type.GetInterfaceMap(family);
                foreach (MethodInfo target in mapping.TargetMethods.Where(target => target.DeclaringType == type && (!target.IsVirtual || target.IsFinal)))
                {
                    problems.Add($"{type.FullName}.{target.Name}");
                }
            }
        }

        Assert.Empty(problems);
    }

    // The editor families have no sender in the port. These walks drive the kept handlers the
    // way the original editor sent the messages (HSMEdit.pas:757 and 981, MapSDlg.pas:331).
    [Fact]
    public void TheEditorPlacementWalkKeepsTheLastAnswerOfEachResourceKind()
    {
        Assert.Equal(PlaceOptions.ShowPlaceHexSprite, IEditorPlacement.WalkPlaceOptions(new MapObjectResource(null) { Holder = EngineFixture.Engine }));
        Assert.Equal(PlaceOptions.ShowPlaceHexSprite, IEditorPlacement.WalkPlaceOptions(new TroopResource(null) { Holder = EngineFixture.Engine }));
        Assert.Equal(PlaceOptions.Cursor | PlaceOptions.DropWhileDown, IEditorPlacement.WalkPlaceOptions(new AbstractRoadResource(null) { Holder = EngineFixture.Engine }));
        Assert.Equal(PlaceOptions.Brush | PlaceOptions.DropWhileDown, IEditorPlacement.WalkPlaceOptions(new IsometricHexResource(null) { Holder = EngineFixture.Engine }));
        Assert.Null(IEditorPlacement.WalkPlaceOptions(new OwningNode(null) { Holder = EngineFixture.Engine }));
    }

    [Fact]
    public void TheEditorDropWalkReachesTheResourceAndTheItem()
    {
        TroopResource resource = new(null) { Holder = EngineFixture.Engine };
        MapContainer map = new(null) { Holder = EngineFixture.Engine };
        EditorDrop drop = new(map, brushRadius: 0, isOverwriting: false, pixelX: -100, pixelY: -100, level: 0) { IsPlaced = true };
        IEditorDropTarget.WalkEditDrop(resource, drop: drop);
        Assert.False(drop.IsPlaced);

        Item item = new(null) { Holder = EngineFixture.Engine };
        _ = Assert.Throws<NotImplementedException>(() => IEditorDropTarget.WalkEditDrop(item, drop: drop));
    }

    [Fact]
    public void ThePlayersChangedWalkRaisesTheMapsVisibilityUpdate()
    {
        using IDisposable previousScope = EngineFixture.UseMap(EngineFixture.Engine.StrategicMapOrNull);
        StrategicMap map = new(null, holder: EngineFixture.Engine);
        EngineFixture.SetMap(map);
        int raised = 0;
        map.VisibilityUpdated += (_, _) => raised += 1;

        IPlayerListObserver.WalkPlayersChanged(map);

        Assert.Equal(1, raised);
    }
}
