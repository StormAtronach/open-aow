using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349 P4 step B part 1 (p4-stepB-entry.md item 1 and Opus finding 8):
// Pins the product typed walk helpers (MapField.Visit, Ask, AskReference, Fold, and
// EngineWalk.Walk / WalkBelow backed by ForEachBelow) on CustomNode, ObservableNode, OwningNode
// and MapField against the traces the original child-list dispatch produced, and pins the step B
// part 1 rulings for reentrant MapField snapshots, null slots without KeepIndex, mid-walk node
// removal, direct backing-list reads, and Fold accumulation.
[Collection("Engine")]
[EngineState]
public sealed class WalkProofTests
{
    private interface IProofEngineReceiver
    {
        NodeWalk BeforeWalk(EngineNotice notice) => NodeWalk.Continue;

        void AfterWalk(EngineNotice notice) { }
    }

    private interface IProofMapFieldReceiver
    {
        int? AskAnswer(MapFieldVisit visit) => null;

        string? AskText(MapFieldVisit visit) => null;

        void Observe(MapFieldVisit visit) { }

        int FoldStep(int sum, MapFieldVisit visit) => sum;
    }

    private sealed class KeepIndexObservableNode(CustomNode? owner) : ObservableNode(owner)
    {
        public override ControlStyles GetControlStyle() => base.GetControlStyle() | EngineServices.KeepIndex;
    }

    private sealed class KeepIndexOwningNode(CustomNode? owner) : OwningNode(owner)
    {
        public override ControlStyles GetControlStyle() => base.GetControlStyle() | EngineServices.KeepIndex;
    }

    private sealed class GetChildForbiddenObservableNode(CustomNode? owner) : ObservableNode(owner)
    {
        public override EngineObject? GetChild(int index) => throw new InvalidOperationException("GetChild must not run during walk.");
    }

    private sealed class GetChildForbiddenOwningNode(CustomNode? owner) : OwningNode(owner)
    {
        public override EngineObject? GetChild(int index) => throw new InvalidOperationException("GetChild must not run during walk.");
    }

    private sealed class ProofCustomNode(CustomNode? owner) : CustomNode(owner)
    {
        private readonly List<EngineObject?> _slots = [];

        public override EngineObject? GetChild(int index) => _slots[index];

        public override void SetChild(int index, EngineObject? child)
        {
            while (index >= _slots.Count)
            {
                _slots.Add(null);
            }

            _slots[index] = child;
        }

        public override int GetCount() => _slots.Count;

        public override int AddChild(EngineObject? child)
        {
            _slots.Add(child);
            return _slots.Count - 1;
        }

        public override int RemoveChild(EngineObject? child)
        {
            int index = _slots.IndexOf(child);
            if (index >= 0)
            {
                _slots.RemoveAt(index);
            }

            return index;
        }
    }

    private sealed class ProofLeaf(
        string name,
        CustomNode? owner,
        List<string> walkTrace,
        Action? onWalkMutation = null)
        : EngineObject(owner), IProofEngineReceiver
    {
        public string Name { get; } = name;

        public void AssignOwner(CustomNode? owner) => SetOwnerWithoutNotify(owner);

        public NodeWalk BeforeWalk(EngineNotice notice) => NodeWalk.Continue;

        public void AfterWalk(EngineNotice notice)
        {
            walkTrace.Add(Name);
            onWalkMutation?.Invoke();
        }
    }

    private sealed class ProofBranchNode(
        string name,
        CustomNode? owner,
        bool stopBelow,
        List<string> walkTrace)
        : ObservableNode(owner), IProofEngineReceiver
    {
        public string Name { get; } = name;

        public NodeWalk BeforeWalk(EngineNotice notice)
        {
            walkTrace.Add($"{Name}:before");
            return stopBelow ? NodeWalk.StopBelow : NodeWalk.Continue;
        }

        public void AfterWalk(EngineNotice notice) => walkTrace.Add($"{Name}:after");
    }

    private sealed class ProofHexSprite(
        string name,
        int priority,
        List<string> walkTrace,
        Action? onWalkMutation = null,
        int? intAnswer = null,
        string? textAnswer = null,
        int? foldDelta = null)
        : HexSprite(null!), IProofEngineReceiver, IProofMapFieldReceiver
    {
        public string Name { get; } = name;

        public void AssignOwner(CustomNode? owner) => SetOwnerWithoutNotify(owner);

        public override int GetShowPriority() => priority;

        public NodeWalk BeforeWalk(EngineNotice notice) => NodeWalk.Continue;

        public void AfterWalk(EngineNotice notice)
        {
            walkTrace.Add(Name);
            onWalkMutation?.Invoke();
        }

        public int? AskAnswer(MapFieldVisit visit)
        {
            walkTrace.Add($"{Name}:{visit.HexNumber}");
            onWalkMutation?.Invoke();
            return intAnswer;
        }

        public string? AskText(MapFieldVisit visit)
        {
            walkTrace.Add($"{Name}:{visit.HexNumber}");
            onWalkMutation?.Invoke();
            return textAnswer;
        }

        public void Observe(MapFieldVisit visit)
        {
            walkTrace.Add($"{Name}:{visit.HexNumber}");
            onWalkMutation?.Invoke();
        }

        public int FoldStep(int sum, MapFieldVisit visit)
        {
            walkTrace.Add($"{Name}:{visit.HexNumber}");
            onWalkMutation?.Invoke();
            return sum + (foldDelta ?? 0) + visit.HexNumber;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CustomNodeWalkVisitsChildrenFromTheLastDown(bool ownedOnly)
    {
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        ProofCustomNode node = new(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        _ = node.AddChild(null);
        ProofLeaf lastOwned = new("owned-3", owner: node, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        EngineNotice notice = new("CustomNodeNotice", ownedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        if (ownedOnly)
        {
            Assert.Equal(["owned-3", "owned-0"], walkTrace);
        }
        else
        {
            Assert.Equal(["shared-4", "owned-3", "shared-1", "owned-0"], walkTrace);
        }

        Assert.NotNull(firstOwned);
        Assert.NotNull(lastOwned);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ObservableNodeWalkVisitsChildrenFromTheLastDown(bool keepIndex, bool ownedOnly)
    {
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        ObservableNode node = keepIndex
            ? new KeepIndexObservableNode(null) { Holder = EngineFixture.Engine }
            : new ObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        ProofLeaf removedSlot = new("removed-2", owner: node, walkTrace: walkTrace);
        ProofLeaf lastOwned = new("owned-3", owner: node, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        // Removing removedSlot leaves a null gap when KeepIndex is active, or compacts when not.
        _ = node.RemoveChild(removedSlot);

        EngineNotice notice = new("ProofNotice", ownedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        if (ownedOnly)
        {
            Assert.Equal(["owned-3", "owned-0"], walkTrace);
        }
        else
        {
            Assert.Equal(["shared-4", "owned-3", "shared-1", "owned-0"], walkTrace);
        }

        Assert.NotNull(firstOwned);
        Assert.NotNull(lastOwned);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void OwningNodeWalkVisitsChildrenFromTheLastDown(bool keepIndex, bool ownedOnly)
    {
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        OwningNode node = keepIndex
            ? new KeepIndexOwningNode(null) { Holder = EngineFixture.Engine }
            : new OwningNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        ProofLeaf removedSlot = new("removed-2", owner: node, walkTrace: walkTrace);
        ProofLeaf lastOwned = new("owned-3", owner: node, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        _ = node.RemoveChild(removedSlot);

        EngineNotice notice = new("ProofNotice", ownedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        if (ownedOnly)
        {
            Assert.Equal(["owned-3", "owned-0"], walkTrace);
        }
        else
        {
            Assert.Equal(["shared-4", "owned-3", "shared-1", "owned-0"], walkTrace);
        }

        Assert.NotNull(firstOwned);
        Assert.NotNull(lastOwned);
    }

    [Fact]
    public void MapFieldNonOwnedWalkVisitsSpritesFromTheHighestPriorityDown()
    {
        List<string> walkTrace = [];
        MapField externalOwner = new(null) { Holder = EngineFixture.Engine };
        MapField field = new(null) { Holder = EngineFixture.Engine };

        ProofHexSprite lowOwned = new("low-owned", priority: 10, walkTrace: walkTrace);
        lowOwned.AssignOwner(field);
        ProofHexSprite midShared = new("mid-shared", priority: 20, walkTrace: walkTrace);
        midShared.AssignOwner(externalOwner);
        ProofHexSprite highOwned = new("high-owned", priority: 30, walkTrace: walkTrace);
        highOwned.AssignOwner(field);

        _ = field.AddHexSprite(lowOwned, hexNumber: 0);
        _ = field.AddHexSprite(midShared, hexNumber: 1);
        _ = field.AddHexSprite(highOwned, hexNumber: 0);

        EngineNotice notice = new("NonOwned", ownedOnly: false);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            field,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(["high-owned", "mid-shared", "low-owned"], walkTrace);
    }

    [Fact]
    public void MapFieldOwnedWalkUsesASnapshotUnderMutation()
    {
        List<string> walkTrace = [];
        MapField externalOwner = new(null) { Holder = EngineFixture.Engine };
        MapField field = new(null) { Holder = EngineFixture.Engine };

        ProofHexSprite lowOwned = new("low-owned", priority: 10, walkTrace: walkTrace);
        lowOwned.AssignOwner(field);
        ProofHexSprite midShared = new("mid-shared", priority: 20, walkTrace: walkTrace);
        midShared.AssignOwner(externalOwner);
        ProofHexSprite addedDuringWalk = new("late-added", priority: 5, walkTrace: walkTrace);
        addedDuringWalk.AssignOwner(field);

        // Top owned sprite removes lowOwned and inserts addedDuringWalk mid-walk.
        // Because MapField snapshots StoredCount sprites before the owned-only walk,
        // lowOwned still runs and late-added does not run during this walk.
        void Mutate()
        {
            _ = field.RemoveHexSprite(lowOwned);
            _ = field.AddHexSprite(addedDuringWalk, hexNumber: 0);
        }

        ProofHexSprite highOwned = new("high-owned", priority: 30, walkTrace: walkTrace, onWalkMutation: Mutate);
        highOwned.AssignOwner(field);

        _ = field.AddHexSprite(lowOwned, hexNumber: 0);
        _ = field.AddHexSprite(midShared, hexNumber: 1);
        _ = field.AddHexSprite(highOwned, hexNumber: 0);

        EngineNotice notice = new("OwnedSnapshot", ownedOnly: true);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            field,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(["high-owned", "low-owned"], walkTrace);
    }

    [Fact]
    public void MapFieldReentrantOwnedWalkPreservesOuterSnapshot()
    {
        // Step B part 1 ruling: MapField.ForEachBelow allocates a per-call local snapshot
        // instead of sharing one static list. When a receiver triggers a nested owned walk on
        // another MapField, the outer walk keeps its remaining sprite.
        List<string> walkTrace = [];

        MapField outerField = new(null) { Holder = EngineFixture.Engine };
        MapField innerField = new(null) { Holder = EngineFixture.Engine };

        ProofHexSprite innerOnly = new("inner-only", priority: 20, walkTrace: walkTrace);
        innerOnly.AssignOwner(innerField);
        _ = innerField.AddHexSprite(innerOnly, hexNumber: 0);

        ProofHexSprite outerLow = new("outer-low", priority: 10, walkTrace: walkTrace);
        outerLow.AssignOwner(outerField);

        void NestedWalk()
        {
            // The product asserts in a debug build that no owned field walk nests. This proof
            // nests one on purpose to pin what the walk does if one ever does.
            using MapField.NestedOwnedWalkScope nested = MapField.AllowNestedOwnedWalks();
            EngineNotice innerNotice = new("InnerOwned", ownedOnly: true);
            EngineWalk.WalkBelow<IProofEngineReceiver>(
                innerField,
                notice: innerNotice,
                before: receiver => receiver.BeforeWalk(innerNotice),
                after: receiver => receiver.AfterWalk(innerNotice));
        }

        ProofHexSprite outerHigh = new("outer-high", priority: 30, walkTrace: walkTrace, onWalkMutation: NestedWalk);
        outerHigh.AssignOwner(outerField);

        _ = outerField.AddHexSprite(outerLow, hexNumber: 0);
        _ = outerField.AddHexSprite(outerHigh, hexNumber: 0);

        EngineNotice outerNotice = new("OuterOwned", ownedOnly: true);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            outerField,
            notice: outerNotice,
            before: receiver => receiver.BeforeWalk(outerNotice),
            after: receiver => receiver.AfterWalk(outerNotice));

        Assert.Equal(["outer-high", "inner-only", "outer-low"], walkTrace);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NodeWithoutKeepIndexThrowsOnNullSlot(bool isOwning, bool ownedOnly)
    {
        // SetChild pads empty slots with null even without KeepIndex. The walk skips null slots
        // only under KeepIndex and throws NullReferenceException otherwise.
        List<string> walkTrace = [];
        CustomNode node = isOwning
            ? new OwningNode(null) { Holder = EngineFixture.Engine }
            : new ObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf slotTwo = new("slot-2", owner: null, walkTrace: walkTrace);
        slotTwo.AssignOwner(node);
        node.SetChild(2, child: slotTwo);

        EngineNotice notice = new("NullSlotCheck", ownedOnly: ownedOnly);
        _ = Assert.Throws<NullReferenceException>(() => EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice)));

        Assert.Equal(["slot-2"], walkTrace);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void NodeWalkFollowsTheChildListUnderMidWalkRemoval(bool isOwning, bool keepIndex, bool ownedOnly)
    {
        List<string> walkTrace = [];

        CustomNode node = (isOwning, keepIndex) switch
        {
            (false, false) => new ObservableNode(null) { Holder = EngineFixture.Engine },
            (false, true) => new KeepIndexObservableNode(null) { Holder = EngineFixture.Engine },
            (true, false) => new OwningNode(null) { Holder = EngineFixture.Engine },
            (true, true) => new KeepIndexOwningNode(null) { Holder = EngineFixture.Engine },
        };

        ProofLeaf childZero = new("child-0", owner: node, walkTrace: walkTrace);
        ProofLeaf childOne = new("child-1", owner: node, walkTrace: walkTrace);
        bool removed = false;
        void RemoveMiddleOnce()
        {
            if (!removed)
            {
                removed = true;
                _ = node.RemoveChild(childOne);
            }
        }

        ProofLeaf childTwo = new("child-2", owner: node, walkTrace: walkTrace, onWalkMutation: RemoveMiddleOnce);

        Assert.NotNull(childZero);
        Assert.NotNull(childTwo);

        EngineNotice notice = new("MidWalkRemoval", ownedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        if (keepIndex)
        {
            Assert.Equal(["child-2", "child-0"], walkTrace);
        }
        else
        {
            // Without KeepIndex, Delete(1) shifts child-2 into slot 1 while i counts down 2, 1, 0.
            Assert.Equal(["child-2", "child-2", "child-0"], walkTrace);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NodeWalkReadsBackingListNotVirtualGetChild(bool isOwning, bool ownedOnly)
    {
        // Step B part 1 ruling: ObservableNode.ForEachBelow and OwningNode.ForEachBelow read
        // _children.List[i] / _children[i] directly, not virtual GetChild(i).
        List<string> walkTrace = [];
        CustomNode node = isOwning
            ? new GetChildForbiddenOwningNode(null) { Holder = EngineFixture.Engine }
            : new GetChildForbiddenObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf first = new("first", owner: node, walkTrace: walkTrace);
        ProofLeaf second = new("second", owner: node, walkTrace: walkTrace);

        EngineNotice notice = new("DirectBackingList", ownedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(["second", "first"], walkTrace);
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void EngineWalkTreeHonorsBeforeAfterAndStopBelowAcrossNestedNodes()
    {
        List<string> walkTrace = [];

        KeepIndexOwningNode root = new(null) { Holder = EngineFixture.Engine };
        ProofBranchNode continuedBranch = new("continued", owner: root, stopBelow: false, walkTrace: walkTrace);
        ProofLeaf childInContinued = new("leaf-in-continued", owner: continuedBranch, walkTrace: walkTrace);
        ProofBranchNode stoppedBranch = new("stopped", owner: root, stopBelow: true, walkTrace: walkTrace);
        ProofLeaf childInStopped = new("leaf-in-stopped", owner: stoppedBranch, walkTrace: walkTrace);

        EngineNotice notice = new("TreeWalk", ownedOnly: true);
        EngineWalk.Walk<IProofEngineReceiver>(
            root,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(
            ["stopped:before", "stopped:after", "continued:before", "leaf-in-continued", "continued:after"],
            walkTrace);
        Assert.NotNull(childInContinued);
        Assert.NotNull(childInStopped);
    }

    // The traces below are what the original SendMapFieldMessage dispatch produced.
    [Fact]
    public void MapFieldAskAskReferenceAndVisitWalkFromTheTopDown()
    {
        List<string> askWalkTrace = [];
        MapField askField = new(null) { Holder = EngineFixture.Engine };
        _ = askField.AddHexSprite(new ProofHexSprite("low", priority: 10, walkTrace: askWalkTrace, intAnswer: 10), hexNumber: 2);
        _ = askField.AddHexSprite(new ProofHexSprite("mid", priority: 20, walkTrace: askWalkTrace, intAnswer: 20), hexNumber: 1);
        _ = askField.AddHexSprite(new ProofHexSprite("top-skip", priority: 30, walkTrace: askWalkTrace, intAnswer: null), hexNumber: 0);

        int? askResult = askField.Ask<IProofMapFieldReceiver, int>(static (receiver, visit) => receiver.AskAnswer(visit));

        Assert.Equal(20, askResult);
        Assert.Equal(["top-skip:0", "mid:1"], askWalkTrace);

        List<string> referenceWalkTrace = [];
        MapField referenceField = new(null) { Holder = EngineFixture.Engine };
        _ = referenceField.AddHexSprite(new ProofHexSprite("low", priority: 10, walkTrace: referenceWalkTrace, textAnswer: "low-text"), hexNumber: 3);
        _ = referenceField.AddHexSprite(new ProofHexSprite("high", priority: 20, walkTrace: referenceWalkTrace, textAnswer: "high-text"), hexNumber: 0);

        string? referenceResult = referenceField.AskReference<IProofMapFieldReceiver, string>(static (receiver, visit) => receiver.AskText(visit));

        Assert.Equal("high-text", referenceResult);
        Assert.Equal(["high:0"], referenceWalkTrace);

        // Visit visits every sprite in reverse order and skips indexes removed mid-walk.
        List<string> visitWalkTrace = [];
        MapField visitField = new(null) { Holder = EngineFixture.Engine };
        ProofHexSprite visitLow = new("low", priority: 10, walkTrace: visitWalkTrace);
        ProofHexSprite visitMid = new("mid", priority: 20, walkTrace: visitWalkTrace);
        void RemoveMid() => _ = visitField.RemoveHexSprite(visitMid);
        ProofHexSprite visitHigh = new("high", priority: 30, walkTrace: visitWalkTrace, onWalkMutation: RemoveMid);
        _ = visitField.AddHexSprite(visitLow, hexNumber: 4);
        _ = visitField.AddHexSprite(visitMid, hexNumber: 2);
        _ = visitField.AddHexSprite(visitHigh, hexNumber: 0);

        visitField.Visit<IProofMapFieldReceiver>(static (receiver, visit) => receiver.Observe(visit));

        Assert.Equal(["high:0", "high:0", "low:4"], visitWalkTrace);
    }

    [Fact]
    public void MapFieldFoldAccumulatesInReverseOrderUnderMidWalkRemoval()
    {
        // Covers MapField.Fold with a non-zero initial state, reverse sprite order, HexNumber
        // propagation, and mid-walk removal.
        List<string> foldWalkTrace = [];

        MapField field = new(null) { Holder = EngineFixture.Engine };
        ProofHexSprite veryLow = new("very-low", priority: 5, walkTrace: foldWalkTrace, foldDelta: 5);
        ProofHexSprite low = new("low", priority: 10, walkTrace: foldWalkTrace, foldDelta: 10);
        ProofHexSprite mid = new("mid", priority: 20, walkTrace: foldWalkTrace, foldDelta: 20);
        bool removed = false;
        void RemoveMidOnce()
        {
            if (!removed)
            {
                removed = true;
                _ = field.RemoveHexSprite(mid);
            }
        }

        ProofHexSprite high = new("high", priority: 30, walkTrace: foldWalkTrace, onWalkMutation: RemoveMidOnce, foldDelta: 30);

        _ = field.AddHexSprite(veryLow, hexNumber: 1);
        _ = field.AddHexSprite(low, hexNumber: 4);
        _ = field.AddHexSprite(mid, hexNumber: 2);
        _ = field.AddHexSprite(high, hexNumber: 0);

        int foldSum = field.Fold<IProofMapFieldReceiver, int>(
            100,
            fold: static (sum, receiver, visit) => receiver.FoldStep(sum, visit: visit));

        Assert.Equal(["high:0", "high:0", "low:4", "very-low:1"], foldWalkTrace);
        Assert.Equal(100 + 30 + 0 + 30 + 0 + 10 + 4 + 5 + 1, foldSum);
    }
}
