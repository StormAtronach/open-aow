using Aow.Engine.Nodes;
using Aow.Game.Draw;
using Aow.Game.World.Map;

namespace Aow.Game.Tests;

// Issue 349 P4 step A (p4-entry2.md item 6 exception):
// Proves that the section 2 typed walk helpers (MapField.Visit, Ask, AskReference, Fold,
// and the EngineWalk/ForEachBelow tree walk template) visit the exact same receivers in the
// exact same order, with the same KeepIndex null-child skip, Owner == this filter, and
// MapField snapshot under mutation, as the real SendMapFieldMessage and SendMessage
// dispatch overrides on ObservableNode, OwningNode, and MapField.
[Collection("Engine")]
[EngineState]
public sealed class WalkProofTests
{
    private const int NonOwnedNoticeId = 0x0001_0014;
    private const int OwnedOnlyNoticeId = 0x2002_0001;

    private enum Section2NodeWalk
    {
        Continue,
        StopBelow,
    }

    private readonly record struct Section2EngineNotice(string Name, bool OwnedOnly);

    private interface IProofEngineReceiver
    {
        Section2NodeWalk BeforeWalk(Section2EngineNotice notice) => Section2NodeWalk.Continue;

        void AfterWalk(Section2EngineNotice notice) { }
    }

    private interface IProofMapFieldReceiver
    {
        int? AskAnswer(MapFieldVisit visit) => null;

        string? AskText(MapFieldVisit visit) => null;

        void Observe(MapFieldVisit visit) { }
    }

    // Section 2 EngineWalk / ForEachBelow template from o349a/proposal.md, verified directly
    // against ObservableNode.SendMessage, OwningNode.SendMessage, and MapField.SendMessage.
    private static void ForEachBelowSection2(EngineObject node, Section2EngineNotice notice, Action<EngineObject> visit)
    {
        if (node is MapField field)
        {
            if (!notice.OwnedOnly)
            {
                for (int i = field.Count - 1; i >= 0; i--)
                {
                    HexSprite? sprite = field.HexSpriteList[i];
                    if (sprite is not null)
                    {
                        visit(sprite);
                    }
                }
            }
            else
            {
                int count = field.StoredCount;
                HexSprite?[] snapshot = new HexSprite?[count];
                for (int i = 0; i < count; i++)
                {
                    snapshot[i] = field.HexSpriteList[i];
                }

                for (int i = count - 1; i >= 0; i--)
                {
                    HexSprite? sprite = snapshot[i];
                    if (sprite is not null && sprite.Owner == field)
                    {
                        visit(sprite);
                    }
                }
            }

            return;
        }

        if (node is ObservableNode or OwningNode)
        {
            CustomNode container = (CustomNode)node;
            bool keepIndex = container.GetControlStyle().Contains(EngineServices.KeepIndex);
            for (int i = container.GetCount() - 1; i >= 0; i--)
            {
                EngineObject? child = container.GetChild(i);
                if (keepIndex && child is null)
                {
                    continue;
                }

                if (child is null)
                {
                    continue;
                }

                if (!notice.OwnedOnly || child.Owner == container)
                {
                    visit(child);
                }
            }

            return;
        }

        if (node is CustomNode custom)
        {
            for (int i = custom.Count - 1; i >= 0; i--)
            {
                EngineObject? child = custom.GetChild(i);
                if (child is not null && (!notice.OwnedOnly || child.Owner == custom))
                {
                    visit(child);
                }
            }
        }
    }

    private static void WalkSection2<TReceiver>(
        EngineObject node,
        Section2EngineNotice notice,
        Func<TReceiver, Section2NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class
    {
        TReceiver? receiver = node as TReceiver;
        if (receiver is null || before(receiver) == Section2NodeWalk.Continue)
        {
            ForEachBelowSection2(node, notice: notice, visit: below => WalkSection2(below, notice: notice, before: before, after: after));
        }

        if (receiver is not null)
        {
            after(receiver);
        }
    }

    private static void WalkBelowSection2<TReceiver>(
        EngineObject node,
        Section2EngineNotice notice,
        Func<TReceiver, Section2NodeWalk> before,
        Action<TReceiver> after)
        where TReceiver : class => ForEachBelowSection2(
            node,
            notice: notice,
            visit: below => WalkSection2(below, notice: notice, before: before, after: after));

    private sealed class KeepIndexObservableNode(CustomNode? owner) : ObservableNode(owner)
    {
        public override ControlStyles GetControlStyle() => base.GetControlStyle() | EngineServices.KeepIndex;
    }

    private sealed class KeepIndexOwningNode(CustomNode? owner) : OwningNode(owner)
    {
        public override ControlStyles GetControlStyle() => base.GetControlStyle() | EngineServices.KeepIndex;
    }

    private sealed class ProofLeaf(string name, CustomNode? owner, List<string> messageTrace, List<string> walkTrace)
        : EngineObject(owner), IProofEngineReceiver
    {
        public string Name { get; } = name;

        public override void MessageProc(ref EngineMessage message, EngineObject? sender)
        {
            base.MessageProc(ref message, sender);
            messageTrace.Add(Name);
        }

        public Section2NodeWalk BeforeWalk(Section2EngineNotice notice) => Section2NodeWalk.Continue;

        public void AfterWalk(Section2EngineNotice notice) => walkTrace.Add(Name);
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

        public Section2NodeWalk BeforeWalk(Section2EngineNotice notice)
        {
            walkTrace.Add($"{Name}:before");
            return stopBelow ? Section2NodeWalk.StopBelow : Section2NodeWalk.Continue;
        }

        public void AfterWalk(Section2EngineNotice notice) => walkTrace.Add($"{Name}:after");
    }

    private sealed class ProofHexSprite(
        string name,
        int priority,
        List<string> messageTrace,
        List<string> walkTrace,
        Action? onMessageMutation = null,
        Action? onWalkMutation = null,
        int? intAnswer = null,
        string? textAnswer = null)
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

        public Section2NodeWalk BeforeWalk(Section2EngineNotice notice) => Section2NodeWalk.Continue;

        public void AfterWalk(Section2EngineNotice notice)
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
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ObservableNodeSendMessageMatchesSection2Walk(bool keepIndex, bool ownedOnly)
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

        Section2EngineNotice notice = new("ProofNotice", OwnedOnly: ownedOnly);
        WalkBelowSection2<IProofEngineReceiver>(
            node,
            notice: notice,
            before: static (receiver) => receiver.BeforeWalk(new("ProofNotice", OwnedOnly: false)),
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
    public void OwningNodeSendMessageMatchesSection2Walk(bool keepIndex, bool ownedOnly)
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

        Section2EngineNotice notice = new("ProofNotice", OwnedOnly: ownedOnly);
        WalkBelowSection2<IProofEngineReceiver>(
            node,
            notice: notice,
            before: static receiver => receiver.BeforeWalk(new("ProofNotice", OwnedOnly: false)),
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
    public void MapFieldSendMessageNonOwnedMatchesSection2WalkOrder()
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

        Section2EngineNotice notice = new("NonOwned", OwnedOnly: false);
        WalkBelowSection2<IProofEngineReceiver>(
            field,
            notice: notice,
            before: static receiver => receiver.BeforeWalk(new("NonOwned", OwnedOnly: false)),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(["high-owned", "mid-shared", "low-owned"], walkTrace);
    }

    [Fact]
    public void MapFieldSendMessageOwnedSnapshotMatchesSection2WalkUnderMutation()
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
        Section2EngineNotice notice = new("OwnedSnapshot", OwnedOnly: true);
        WalkBelowSection2<IProofEngineReceiver>(
            walkField,
            notice: notice,
            before: static receiver => receiver.BeforeWalk(new("OwnedSnapshot", OwnedOnly: true)),
            after: receiver => receiver.AfterWalk(notice));

        Assert.Equal(messageTrace, walkTrace);
        Assert.Equal(["high-owned", "low-owned"], walkTrace);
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

        Section2EngineNotice notice = new("TreeWalk", OwnedOnly: true);
        WalkSection2<IProofEngineReceiver>(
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

        MapFieldMessage askMsg = new() { Result = 0 };
        askField.SendMapFieldMessage(ref askMsg);
        int? askResult = askField.Ask<IProofMapFieldReceiver, int>(static (receiver, visit) => receiver.AskAnswer(visit));

        Assert.Equal(20, askMsg.Result.Int);
        Assert.Equal(20, askResult);
        Assert.Equal(askMessageTrace, askWalkTrace);
        Assert.Equal(["top-skip:0", "mid:1"], askWalkTrace);

        List<string> refMessageTrace = [];
        List<string> refWalkTrace = [];
        MapField refField = new(null) { Holder = EngineFixture.Engine };
        _ = refField.AddHexSprite(new ProofHexSprite("low", priority: 10, messageTrace: refMessageTrace, walkTrace: refWalkTrace, textAnswer: "low-text"), hexNumber: 3);
        _ = refField.AddHexSprite(new ProofHexSprite("high", priority: 20, messageTrace: refMessageTrace, walkTrace: refWalkTrace, textAnswer: "high-text"), hexNumber: 0);

        MapFieldMessage refMsg = new() { Result = 0 };
        refField.SendMapFieldMessage(ref refMsg);
        string? refResult = refField.AskReference<IProofMapFieldReceiver, string>(static (receiver, visit) => receiver.AskText(visit));

        Assert.Equal("high-text", refMsg.Result.As<string>());
        Assert.Equal("high-text", refResult);
        Assert.Equal(refMessageTrace, refWalkTrace);

        // Visit and Fold visit every sprite in reverse order and skip indexes removed mid-walk.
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

        MapField visitMsgField = BuildRemovalField(isMessagePass: true);
        MapFieldMessage visitMsg = new() { Result = 0 };
        visitMsgField.SendMapFieldMessage(ref visitMsg);

        MapField visitWalkField = BuildRemovalField(isMessagePass: false);
        visitWalkField.Visit<IProofMapFieldReceiver>(static (receiver, visit) => receiver.Observe(visit));

        Assert.Equal(visitMessageTrace, visitWalkTrace);

        List<string> foldTrace = [];
        MapField foldField = new(null) { Holder = EngineFixture.Engine };
        _ = foldField.AddHexSprite(new ProofHexSprite("a", priority: 10, messageTrace: [], walkTrace: foldTrace), hexNumber: 1);
        _ = foldField.AddHexSprite(new ProofHexSprite("b", priority: 20, messageTrace: [], walkTrace: foldTrace), hexNumber: 2);
        int sum = foldField.Fold<IProofMapFieldReceiver, int>(0, fold: static (acc, receiver, visit) =>
        {
            receiver.Observe(visit);
            return acc + visit.HexNumber;
        });

        Assert.Equal(3, sum);
        Assert.Equal(["b:2", "a:1"], foldTrace);
    }
}
