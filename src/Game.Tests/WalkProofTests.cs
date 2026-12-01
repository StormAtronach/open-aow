using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349 P4 step B part 1 (p4-stepB-entry.md item 1 and Opus finding 8):
// Proves that the product typed walk helpers (MapField.Visit, Ask, AskReference, Fold,
// and EngineWalk.Walk / WalkBelow backed by ForEachBelow) match child-list SendMapFieldMessage
// and SendMessage on CustomNode, ObservableNode, OwningNode, and MapField (StrategicMap and
// MessageProc forwards stay outside EngineWalk until P6), and pins the step B part 1 rulings
// for reentrant MapField snapshots, null slots without KeepIndex, mid-walk node removal,
// direct backing-list reads, and Fold dispatch equality.
[Collection("Engine")]
[EngineState]
public sealed class WalkProofTests
{
    private const int NonOwnedNoticeId = 0x0001_00FF;
    private const int OwnedOnlyNoticeId = 0x2002_0001;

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
        List<string> messageTrace,
        List<string> walkTrace,
        Action? onMessageMutation = null,
        Action? onWalkMutation = null)
        : EngineObject(owner), IProofEngineReceiver
    {
        public string Name { get; } = name;

        public void AssignOwner(CustomNode? owner) => SetOwnerWithoutNotify(owner);

        public override void MessageProc(ref EngineMessage message, EngineObject? sender)
        {
            base.MessageProc(ref message, sender);
            messageTrace.Add(Name);
            onMessageMutation?.Invoke();
        }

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
        List<string> messageTrace,
        List<string> walkTrace)
        : ObservableNode(owner), IProofEngineReceiver
    {
        public string Name { get; } = name;

        public override void MessageProc(ref EngineMessage message, EngineObject? sender)
        {
            messageTrace.Add($"{Name}:before");
            if (!stopBelow)
            {
                base.MessageProc(ref message, sender);
            }

            messageTrace.Add($"{Name}:after");
        }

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
        List<string> messageTrace,
        List<string> walkTrace,
        Action? onMessageMutation = null,
        Action? onWalkMutation = null,
        int? intAnswer = null,
        string? textAnswer = null,
        int? foldDelta = null)
        : HexSprite(null!), IProofEngineReceiver, IProofMapFieldReceiver
    {
        public string Name { get; } = name;

        public void AssignOwner(CustomNode? owner) => SetOwnerWithoutNotify(owner);

        public override int GetShowPriority() => priority;

        public override void MessageProc(ref EngineMessage message, EngineObject? sender)
        {
            base.MessageProc(ref message, sender);
            messageTrace.Add(Name);
            onMessageMutation?.Invoke();
        }

        public NodeWalk BeforeWalk(EngineNotice notice) => NodeWalk.Continue;

        public void AfterWalk(EngineNotice notice)
        {
            walkTrace.Add(Name);
            onWalkMutation?.Invoke();
        }

        public override void MapFieldMessageProc(ref MapFieldMessage message)
        {
            messageTrace.Add($"{Name}:{message.HexNumber}");
            if (intAnswer is int value)
            {
                message.Result = value;
            }
            else if (textAnswer is not null)
            {
                message.Result = new MsgArg(textAnswer);
            }
            else if (foldDelta is int delta)
            {
                MapFieldMessageParameters param = message.Param;
                param[0] = param[0].Int + delta + message.HexNumber;
                message.Param = param;
            }

            onMessageMutation?.Invoke();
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
    public void CustomNodeSendMessageMatchesEngineWalk(bool ownedOnly)
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        ProofCustomNode node = new(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        _ = node.AddChild(null);
        ProofLeaf lastOwned = new("owned-3", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: node);
        node.SendMessage(ref message, sender: node);

        EngineNotice notice = new("CustomNodeNotice", OwnedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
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
    public void ObservableNodeSendMessageMatchesEngineWalk(bool keepIndex, bool ownedOnly)
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        ObservableNode node = keepIndex
            ? new KeepIndexObservableNode(null) { Holder = EngineFixture.Engine }
            : new ObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        ProofLeaf removedSlot = new("removed-2", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf lastOwned = new("owned-3", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        // Removing removedSlot leaves a null gap when KeepIndex is active, or compacts when not.
        _ = node.RemoveChild(removedSlot);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: node);
        node.SendMessage(ref message, sender: node);

        EngineNotice notice = new("ProofNotice", OwnedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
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
    public void OwningNodeSendMessageMatchesEngineWalk(bool keepIndex, bool ownedOnly)
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        OwningNode externalOwner = new(null) { Holder = EngineFixture.Engine };
        OwningNode node = keepIndex
            ? new KeepIndexOwningNode(null) { Holder = EngineFixture.Engine }
            : new OwningNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf firstOwned = new("owned-0", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf sharedMiddle = new("shared-1", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(sharedMiddle);
        ProofLeaf removedSlot = new("removed-2", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf lastOwned = new("owned-3", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf lastShared = new("shared-4", owner: externalOwner, messageTrace: messageTrace, walkTrace: walkTrace);
        _ = node.AddChild(lastShared);

        _ = node.RemoveChild(removedSlot);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: node);
        node.SendMessage(ref message, sender: node);

        EngineNotice notice = new("ProofNotice", OwnedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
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
    public void MapFieldSendMessageNonOwnedMatchesEngineWalkOrder()
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        MapField externalOwner = new(null) { Holder = EngineFixture.Engine };
        MapField field = new(null) { Holder = EngineFixture.Engine };

        ProofHexSprite lowOwned = new("low-owned", priority: 10, messageTrace: messageTrace, walkTrace: walkTrace);
        lowOwned.AssignOwner(field);
        ProofHexSprite midShared = new("mid-shared", priority: 20, messageTrace: messageTrace, walkTrace: walkTrace);
        midShared.AssignOwner(externalOwner);
        ProofHexSprite highOwned = new("high-owned", priority: 30, messageTrace: messageTrace, walkTrace: walkTrace);
        highOwned.AssignOwner(field);

        _ = field.AddHexSprite(lowOwned, hexNumber: 0);
        _ = field.AddHexSprite(midShared, hexNumber: 1);
        _ = field.AddHexSprite(highOwned, hexNumber: 0);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: NonOwnedNoticeId, sender: field);
        field.SendMessage(ref message, sender: field);

        EngineNotice notice = new("NonOwned", OwnedOnly: false);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            field,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(["high-owned", "mid-shared", "low-owned"], walkTrace);
    }

    [Fact]
    public void MapFieldSendMessageOwnedSnapshotMatchesEngineWalkUnderMutation()
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];

        MapField BuildField(bool isMessagePass)
        {
            MapField externalOwner = new(null) { Holder = EngineFixture.Engine };
            MapField field = new(null) { Holder = EngineFixture.Engine };

            ProofHexSprite lowOwned = new("low-owned", priority: 10, messageTrace: messageTrace, walkTrace: walkTrace);
            lowOwned.AssignOwner(field);
            ProofHexSprite midShared = new("mid-shared", priority: 20, messageTrace: messageTrace, walkTrace: walkTrace);
            midShared.AssignOwner(externalOwner);
            ProofHexSprite addedDuringWalk = new("late-added", priority: 5, messageTrace: messageTrace, walkTrace: walkTrace);
            addedDuringWalk.AssignOwner(field);

            // Top owned sprite removes lowOwned and inserts addedDuringWalk mid-dispatch.
            // Because MapField snapshots StoredCount sprites before the owned-only walk,
            // lowOwned still runs and late-added does not run during this walk.
            void Mutate()
            {
                _ = field.RemoveHexSprite(lowOwned);
                _ = field.AddHexSprite(addedDuringWalk, hexNumber: 0);
            }

            ProofHexSprite highOwned = new(
                "high-owned",
                priority: 30,
                messageTrace: messageTrace,
                walkTrace: walkTrace,
                onMessageMutation: isMessagePass ? Mutate : null,
                onWalkMutation: isMessagePass ? null : Mutate);
            highOwned.AssignOwner(field);

            _ = field.AddHexSprite(lowOwned, hexNumber: 0);
            _ = field.AddHexSprite(midShared, hexNumber: 1);
            _ = field.AddHexSprite(highOwned, hexNumber: 0);
            return field;
        }

        MapField messageField = BuildField(isMessagePass: true);
        EngineMessage.InitializeMessage(out EngineMessage message, messageId: OwnedOnlyNoticeId, sender: messageField);
        messageField.SendMessage(ref message, sender: messageField);

        MapField walkField = BuildField(isMessagePass: false);
        EngineNotice notice = new("OwnedSnapshot", OwnedOnly: true);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            walkField,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(["high-owned", "low-owned"], walkTrace);
    }

    [Fact]
    public void MapFieldReentrantOwnedWalkPreservesOuterSnapshot()
    {
        // Step B part 1 ruling: MapField.ForEachBelow allocates a per-call local snapshot
        // instead of sharing static s_sendMessageList (MapField.cs:358). When a receiver
        // triggers a nested owned walk on another MapField, SendMessage overwrites the
        // shared static array and drops the remaining outer sprite, while EngineWalk keeps it.
        List<string> messageTrace = [];
        List<string> walkTrace = [];

        MapField BuildReentrantOuter(bool isMessagePass)
        {
            MapField outerField = new(null) { Holder = EngineFixture.Engine };
            MapField innerField = new(null) { Holder = EngineFixture.Engine };

            ProofHexSprite innerOnly = new("inner-only", priority: 20, messageTrace: messageTrace, walkTrace: walkTrace);
            innerOnly.AssignOwner(innerField);
            _ = innerField.AddHexSprite(innerOnly, hexNumber: 0);

            ProofHexSprite outerLow = new("outer-low", priority: 10, messageTrace: messageTrace, walkTrace: walkTrace);
            outerLow.AssignOwner(outerField);

            void NestedSend()
            {
                EngineMessage.InitializeMessage(out EngineMessage nestedMessage, messageId: OwnedOnlyNoticeId, sender: innerField);
                innerField.SendMessage(ref nestedMessage, sender: innerField);
            }

            void NestedWalk()
            {
                EngineNotice innerNotice = new("InnerOwned", OwnedOnly: true);
                EngineWalk.WalkBelow<IProofEngineReceiver>(
                    innerField,
                    notice: innerNotice,
                    before: receiver => receiver.BeforeWalk(innerNotice),
                    after: receiver => receiver.AfterWalk(innerNotice));
            }

            ProofHexSprite outerHigh = new(
                "outer-high",
                priority: 30,
                messageTrace: messageTrace,
                walkTrace: walkTrace,
                onMessageMutation: isMessagePass ? NestedSend : null,
                onWalkMutation: isMessagePass ? null : NestedWalk);
            outerHigh.AssignOwner(outerField);

            _ = outerField.AddHexSprite(outerLow, hexNumber: 0);
            _ = outerField.AddHexSprite(outerHigh, hexNumber: 0);
            return outerField;
        }

        MapField messageOuter = BuildReentrantOuter(isMessagePass: true);
        EngineMessage.InitializeMessage(out EngineMessage outerMessage, messageId: OwnedOnlyNoticeId, sender: messageOuter);
        messageOuter.SendMessage(ref outerMessage, sender: messageOuter);

        MapField walkOuter = BuildReentrantOuter(isMessagePass: false);
        EngineNotice outerNotice = new("OuterOwned", OwnedOnly: true);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            walkOuter,
            notice: outerNotice,
            before: receiver => receiver.BeforeWalk(outerNotice),
            after: receiver => receiver.AfterWalk(outerNotice));

        Assert.Equal(["outer-high", "inner-only"], messageTrace);
        Assert.Equal(["outer-high", "inner-only", "outer-low"], walkTrace);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void NodeWithoutKeepIndexThrowsOnNullSlotLikeSendMessage(bool isOwning, bool ownedOnly)
    {
        // SetChild pads empty slots with null even without KeepIndex. Both SendMessage and
        // ForEachBelow skip null slots only under KeepIndex and throw NullReferenceException otherwise.
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        CustomNode node = isOwning
            ? new OwningNode(null) { Holder = EngineFixture.Engine }
            : new ObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf slotTwo = new("slot-2", owner: null, messageTrace: messageTrace, walkTrace: walkTrace);
        slotTwo.AssignOwner(node);
        node.SetChild(2, child: slotTwo);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: node);
        _ = Assert.Throws<NullReferenceException>(() => node.SendMessage(ref message, sender: node));

        EngineNotice notice = new("NullSlotCheck", OwnedOnly: ownedOnly);
        _ = Assert.Throws<NullReferenceException>(() => EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice)));

        Assert.Equal(["slot-2"], messageTrace);
        Assert.Equal(messageTrace, walkTrace);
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
    public void NodeWalkMatchesSendMessageUnderMidWalkRemoval(bool isOwning, bool keepIndex, bool ownedOnly)
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];

        CustomNode BuildNode(bool isMessagePass)
        {
            CustomNode node = (isOwning, keepIndex) switch
            {
                (false, false) => new ObservableNode(null) { Holder = EngineFixture.Engine },
                (false, true) => new KeepIndexObservableNode(null) { Holder = EngineFixture.Engine },
                (true, false) => new OwningNode(null) { Holder = EngineFixture.Engine },
                (true, true) => new KeepIndexOwningNode(null) { Holder = EngineFixture.Engine },
            };

            ProofLeaf childZero = new("child-0", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
            ProofLeaf childOne = new("child-1", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
            bool removed = false;
            void RemoveMiddleOnce()
            {
                if (!removed)
                {
                    removed = true;
                    _ = node.RemoveChild(childOne);
                }
            }

            ProofLeaf childTwo = new(
                "child-2",
                owner: node,
                messageTrace: messageTrace,
                walkTrace: walkTrace,
                onMessageMutation: isMessagePass ? RemoveMiddleOnce : null,
                onWalkMutation: isMessagePass ? null : RemoveMiddleOnce);

            Assert.NotNull(childZero);
            Assert.NotNull(childTwo);
            return node;
        }

        CustomNode messageNode = BuildNode(isMessagePass: true);
        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: messageNode);
        messageNode.SendMessage(ref message, sender: messageNode);

        CustomNode walkNode = BuildNode(isMessagePass: false);
        EngineNotice notice = new("MidWalkRemoval", OwnedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            walkNode,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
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
        // _children.List[i] / _children[i] directly like SendMessage, not virtual GetChild(i).
        List<string> messageTrace = [];
        List<string> walkTrace = [];
        CustomNode node = isOwning
            ? new GetChildForbiddenOwningNode(null) { Holder = EngineFixture.Engine }
            : new GetChildForbiddenObservableNode(null) { Holder = EngineFixture.Engine };

        ProofLeaf first = new("first", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf second = new("second", owner: node, messageTrace: messageTrace, walkTrace: walkTrace);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: ownedOnly ? OwnedOnlyNoticeId : NonOwnedNoticeId, sender: node);
        node.SendMessage(ref message, sender: node);

        EngineNotice notice = new("DirectBackingList", OwnedOnly: ownedOnly);
        EngineWalk.WalkBelow<IProofEngineReceiver>(
            node,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(["second", "first"], walkTrace);
        Assert.NotNull(first);
        Assert.NotNull(second);
    }

    [Fact]
    public void EngineWalkTreeHonorsBeforeAfterAndStopBelowAcrossNestedDispatchers()
    {
        List<string> messageTrace = [];
        List<string> walkTrace = [];

        KeepIndexOwningNode root = new(null) { Holder = EngineFixture.Engine };
        ProofBranchNode continuedBranch = new("continued", owner: root, stopBelow: false, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf childInContinued = new("leaf-in-continued", owner: continuedBranch, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofBranchNode stoppedBranch = new("stopped", owner: root, stopBelow: true, messageTrace: messageTrace, walkTrace: walkTrace);
        ProofLeaf childInStopped = new("leaf-in-stopped", owner: stoppedBranch, messageTrace: messageTrace, walkTrace: walkTrace);

        EngineMessage.InitializeMessage(out EngineMessage message, messageId: OwnedOnlyNoticeId, sender: root);
        root.MessageProc(ref message, sender: root);

        EngineNotice notice = new("TreeWalk", OwnedOnly: true);
        EngineWalk.Walk<IProofEngineReceiver>(
            root,
            notice: notice,
            before: receiver => receiver.BeforeWalk(notice),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(
            ["stopped:before", "stopped:after", "continued:before", "leaf-in-continued", "continued:after"],
            walkTrace);
        Assert.NotNull(childInContinued);
        Assert.NotNull(childInStopped);
    }

    [Fact]
    public void MapFieldAskAskReferenceVisitAndFoldMatchSendMapFieldMessage()
    {
        List<string> askMessageTrace = [];
        List<string> askWalkTrace = [];
        MapField askField = new(null) { Holder = EngineFixture.Engine };
        _ = askField.AddHexSprite(new ProofHexSprite("low", priority: 10, messageTrace: askMessageTrace, walkTrace: askWalkTrace, intAnswer: 10), hexNumber: 2);
        _ = askField.AddHexSprite(new ProofHexSprite("mid", priority: 20, messageTrace: askMessageTrace, walkTrace: askWalkTrace, intAnswer: 20), hexNumber: 1);
        _ = askField.AddHexSprite(new ProofHexSprite("top-skip", priority: 30, messageTrace: askMessageTrace, walkTrace: askWalkTrace, intAnswer: null), hexNumber: 0);

        MapFieldMessage askMessage = new() { Result = 0 };
        askField.SendMapFieldMessage(ref askMessage);
        int? askResult = askField.Ask<IProofMapFieldReceiver, int>(static (receiver, visit) => receiver.AskAnswer(visit));

        Assert.Equal(20, askMessage.Result.Int);
        Assert.Equal(20, askResult);
        Assert.Equal(askMessageTrace, askWalkTrace);
        Assert.Equal(["top-skip:0", "mid:1"], askWalkTrace);

        List<string> referenceMessageTrace = [];
        List<string> referenceWalkTrace = [];
        MapField referenceField = new(null) { Holder = EngineFixture.Engine };
        _ = referenceField.AddHexSprite(new ProofHexSprite("low", priority: 10, messageTrace: referenceMessageTrace, walkTrace: referenceWalkTrace, textAnswer: "low-text"), hexNumber: 3);
        _ = referenceField.AddHexSprite(new ProofHexSprite("high", priority: 20, messageTrace: referenceMessageTrace, walkTrace: referenceWalkTrace, textAnswer: "high-text"), hexNumber: 0);

        MapFieldMessage referenceMessage = new() { Result = 0 };
        referenceField.SendMapFieldMessage(ref referenceMessage);
        string? referenceResult = referenceField.AskReference<IProofMapFieldReceiver, string>(static (receiver, visit) => receiver.AskText(visit));

        Assert.Equal("high-text", referenceMessage.Result.As<string>());
        Assert.Equal("high-text", referenceResult);
        Assert.Equal(referenceMessageTrace, referenceWalkTrace);

        // Visit visits every sprite in reverse order and skips indexes removed mid-walk.
        List<string> visitMessageTrace = [];
        List<string> visitWalkTrace = [];
        MapField BuildRemovalField(bool isMessagePass)
        {
            MapField field = new(null) { Holder = EngineFixture.Engine };
            ProofHexSprite low = new("low", priority: 10, messageTrace: visitMessageTrace, walkTrace: visitWalkTrace);
            ProofHexSprite mid = new("mid", priority: 20, messageTrace: visitMessageTrace, walkTrace: visitWalkTrace);
            void RemoveMid() => _ = field.RemoveHexSprite(mid);
            ProofHexSprite high = new(
                "high",
                priority: 30,
                messageTrace: visitMessageTrace,
                walkTrace: visitWalkTrace,
                onMessageMutation: isMessagePass ? RemoveMid : null,
                onWalkMutation: isMessagePass ? null : RemoveMid);
            _ = field.AddHexSprite(low, hexNumber: 4);
            _ = field.AddHexSprite(mid, hexNumber: 2);
            _ = field.AddHexSprite(high, hexNumber: 0);
            return field;
        }

        MapField visitMessageField = BuildRemovalField(isMessagePass: true);
        MapFieldMessage visitMessage = new() { Result = 0 };
        visitMessageField.SendMapFieldMessage(ref visitMessage);

        MapField visitWalkField = BuildRemovalField(isMessagePass: false);
        visitWalkField.Visit<IProofMapFieldReceiver>(static (receiver, visit) => receiver.Observe(visit));

        Assert.Equal(visitMessageTrace, visitWalkTrace);
    }

    [Fact]
    public void MapFieldFoldMatchesSendMapFieldMessageUnderAccumulationAndRemoval()
    {
        // Direct dispatch comparison for MapField.Fold against SendMapFieldMessage, covering
        // non-zero initial state, reverse sprite order, HexNumber propagation, and mid-walk removal.
        List<string> foldMessageTrace = [];
        List<string> foldWalkTrace = [];

        MapField BuildFoldField(bool isMessagePass)
        {
            MapField field = new(null) { Holder = EngineFixture.Engine };
            ProofHexSprite veryLow = new("very-low", priority: 5, messageTrace: foldMessageTrace, walkTrace: foldWalkTrace, foldDelta: 5);
            ProofHexSprite low = new("low", priority: 10, messageTrace: foldMessageTrace, walkTrace: foldWalkTrace, foldDelta: 10);
            ProofHexSprite mid = new("mid", priority: 20, messageTrace: foldMessageTrace, walkTrace: foldWalkTrace, foldDelta: 20);
            bool removed = false;
            void RemoveMidOnce()
            {
                if (!removed)
                {
                    removed = true;
                    _ = field.RemoveHexSprite(mid);
                }
            }

            ProofHexSprite high = new(
                "high",
                priority: 30,
                messageTrace: foldMessageTrace,
                walkTrace: foldWalkTrace,
                onMessageMutation: isMessagePass ? RemoveMidOnce : null,
                onWalkMutation: isMessagePass ? null : RemoveMidOnce,
                foldDelta: 30);

            _ = field.AddHexSprite(veryLow, hexNumber: 1);
            _ = field.AddHexSprite(low, hexNumber: 4);
            _ = field.AddHexSprite(mid, hexNumber: 2);
            _ = field.AddHexSprite(high, hexNumber: 0);
            return field;
        }

        MapField foldMessageField = BuildFoldField(isMessagePass: true);
        MapFieldMessageParameters initialParameters = default;
        initialParameters[0] = 100;
        MapFieldMessage foldMessage = new() { Param = initialParameters, Result = 0 };
        foldMessageField.SendMapFieldMessage(ref foldMessage);

        MapField foldWalkField = BuildFoldField(isMessagePass: false);
        int foldSum = foldWalkField.Fold<IProofMapFieldReceiver, int>(
            100,
            fold: static (sum, receiver, visit) => receiver.FoldStep(sum, visit: visit));

        Assert.Equal(foldMessage.Param[0].Int, foldSum);
        Assert.Equal(foldMessageTrace, foldWalkTrace);
        Assert.Equal(["high:0", "high:0", "low:4", "very-low:1"], foldWalkTrace);
        Assert.Equal(100 + 30 + 0 + 30 + 0 + 10 + 4 + 5 + 1, foldSum);
    }
}
