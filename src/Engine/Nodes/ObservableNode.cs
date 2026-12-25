// Translated from Engine.pas.
using System.Runtime.InteropServices;
using Aow.Formats.Tree;
using Aow.Game;
using Aow.Rtl;
using static Aow.Rtl.DelphiAssert;

namespace Aow.Engine.Nodes;

// Engine.TEChangeNotifyNode (16 bytes): +8 FChildren, FUpdateCount. Changed on child changes
public class ObservableNode(CustomNode? owner) : CustomNode(owner)
{

    // Engine.pas:7246
    public new const int ClassId = 265;

    // The child slots. Every write of a child goes through AddChild, SetChild or the members
    // below, so the child check in CheckChild sees each child that enters. Dispose nulls the
    // list. IsDisposed is the read of that state. Every other read runs on a live node and uses !.
    private EngineObjectList? _children = [];

    internal bool IsDisposed => _children is null;

    // Engine.pas:7212
    public override void Dispose()
    {
        BeginUpdate().KeepRaised();
        base.Dispose();
        _children!.Dispose();
        // The mark that IsDisposed reads.
        _children = null;
    }

    // Engine.pas:7220
    public override void Clear()
    {
        int index = Count - 1;
        EngineObject? child;
        for (; index >= 0; index -= 1)
        {
            child = _children!.List[index];
            if (child is not null && child.Owner == this)
            {
                if (!child.GetControlStyle().Contains(EngineServices.Shared))
                {
                    child.Dispose();
                }
                else
                {
                    child.Clear();
                }
            }
        }

        index = Count - 1;
        for (; index >= 0; index -= 1)
        {
            child = _children!.List[index];
            if (child is not null)
            {
                if (!(child.Owner == this && child.GetControlStyle().Contains(EngineServices.Shared)))
                {
                    _ = RemoveChild(child);
                }
            }
        }

        index = _children!.Count - 1;
        while (index >= 0 && _children!.List[index] is null)
        {
            _children!.Delete(index);
            index -= 1;
        }

        if (UpdateCount == 0)
        {
            EmitReset();
        }
    }

    // Engine.pas:7251
    public override EngineObject? GetChild(int index) => _children!.List[index];

    // Engine.pas:7256
    public override void SetChild(int index, EngineObject? child)
    {
        CheckChild(child);
        EngineObject? previous = index >= 0 && index < Count ? _children!.List[index] : null;
        while (index >= Count)
        {
            _ = _children!.Add(null);
        }

        _children![index] = child;
        if (UpdateCount == 0)
        {
            Emit(ObservableChange.Replaced(index, item: child, previous: previous));
        }
    }

    // Engine.pas:7263
    public override void Assign(EngineObject source, GameEngine? engine)
    {
        using UpdateBatch batch = BeginUpdate();
        base.Assign(source, engine);
    }

    // Engine.pas:7270
    public void LockChanged() => UpdateCount += 1;

    // Engine.pas:7275
    public void UnlockChanged() => UpdateCount -= 1;

    // Engine.pas:7280
    // Subclasses react in OnChange. Emit runs that reaction and then raises CollectionChanged,
    // so the event follows every change even when the reaction does not call the base method.
    public event EventHandler<CollectionChangedEventArgs>? CollectionChanged;

    // A child's own state changed (Troop.Changed tells its holder). The holder reacts in OnChange
    // and the event names the child.
    internal void NotifyChildChanged(EngineObject child) => Emit(ObservableChange.ItemChanged(_children!.IndexOf(child), item: child));

    protected virtual void OnChange()
    {
    }

    protected void RaiseChange(ObservableChange change) => Emit(change);

    private void Emit(ObservableChange change)
    {
        OnChange();
        CollectionChanged?.Invoke(this, e: new CollectionChangedEventArgs(change));
    }

    // The children changed as a whole: a batch ended or the list was compacted.
    private void EmitReset() => Emit(ObservableChange.Reset());

    // A batch disposes by calling EndUpdate. A default batch does nothing, so a conditional
    // update is `using var batch = loading ? BeginUpdate() : default`. Nested batches dispose
    // from the inside out and the count reaches zero once.
    public readonly struct UpdateBatch : IDisposable
    {
        // Null in a default batch.
        private readonly ObservableNode? _node;
        // The exception of a catch block that the batch runs in, 0 without one.
        private readonly nint _outerException;

        internal UpdateBatch(ObservableNode node)
        {
            _node = node;
            _outerException = Marshal.GetExceptionPointers();
        }

        /// <summary>The count stays raised past this batch. Another method ends the update, or it ends with the node.</summary>
        public void KeepRaised()
        {
        }

        // The reaction to the end of a batch can throw. It does not hide the exception that ended the batch.
        public void Dispose()
        {
            nint exception = Marshal.GetExceptionPointers();
            bool isUnwinding = exception != 0 && exception != _outerException;
            try
            {
                _node?.EndUpdate();
            }
            catch (Exception error) when (isUnwinding)
            {
                HostLog.Fallback(RtlHost.Logger, error: error, location: "update batch");
            }
        }

        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public override bool Equals(object? obj)
            => throw new NotSupportedException("UpdateBatch does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("UpdateBatch does not support identity hashing on the game thread (issue 417).");
    }

    // Engine.pas:7284
    public UpdateBatch BeginUpdate()
    {
        UpdateCount += 1;
        return new UpdateBatch(this);
    }

    // Engine.pas:7957
    public void EndUpdate()
    {
        Assert(UpdateCount > 0, message: "Invalid UpdateCount Usage", file: "Engine.pas", line: 7959);
        UpdateCount -= 1;
        if (UpdateCount == 0)
        {
            EmitReset();
        }
    }

    // Engine.pas:7964
    public void Sort(Comparison<EngineObject?> compare)
    {
        using UpdateBatch batch = BeginUpdate();
        _children!.Sort(compare);
    }

    // Keeps the order of equal items. Reflecting pool ordering is the only caller.
    public void SortStable(Comparison<EngineObject?> compare)
    {
        using UpdateBatch batch = BeginUpdate();
        _children!.SortStable(compare);
    }

    // Engine.pas:7971
    public override void MainPersist(IPersister persister)
    {
        using UpdateBatch batch = persister.Loading ? BeginUpdate() : default;
        base.MainPersist(persister);
    }

    // Engine.pas:7978
    public override int GetCount() => _children!.Count;

    // Engine.pas:7983. Reads _children.List[i] (non-owned) and _children[i] (owned), skipping null
    // slots only under KeepIndex and throwing NullReferenceException otherwise.
    protected internal override void ForEachBelow(EngineNotice notice, Action<EngineObject> visit)
    {
        EngineObjectList children = _children!;
        if (GetControlStyle().Contains(EngineServices.KeepIndex))
        {
            if (!notice.OwnedOnly)
            {
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    if (children.List[i] is { } node)
                    {
                        visit(node);
                    }
                }
            }
            else
            {
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    if (children.List[i] is not null)
                    {
                        EngineObject node = children[i]!;
                        if (node.Owner == this)
                        {
                            visit(node);
                        }
                    }
                }
            }
        }
        else
        {
            if (!notice.OwnedOnly)
            {
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    EngineObject node = children.List[i] ?? throw new NullReferenceException();
                    visit(node);
                }
            }
            else
            {
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    EngineObject node = children[i] ?? throw new NullReferenceException();
                    if (node.Owner == this)
                    {
                        visit(node);
                    }
                }
            }
        }
    }

    // Engine.pas:8080
    public override int RemoveChild(EngineObject? child)
    {
        int result;
        if (GetControlStyle().Contains(EngineServices.KeepIndex))
        {
            result = _children!.IndexOf(child);
            if (result != -1)
            {
                _children!.List[result] = null;
            }
        }
        else
        {
            result = _children!.Remove(child);
        }

        if (UpdateCount == 0)
        {
            Emit(ObservableChange.Removed(result, item: child));
        }

        return result;
    }

    // Engine.pas:8092
    public override int AddChild(EngineObject? child)
    {
        CheckChild(child);
        _ = _children!.Add(child);
        if (UpdateCount == 0)
        {
            Emit(ObservableChange.Added(_children!.Count - 1, item: child));
        }

        return _children!.Count - 1;
    }

    // Engine.pas:8099
    // In range the list indexer returns List[i]. EngineClass caches on the children the loop would cache.
    public override EngineObject? FindChild(int classId) => _children!.FirstOrDefault(child => child is not null && classId == child.EngineClass.ClassId);

    // Engine.pas:8117. FindLastIndex walks the indexer from the last slot, as the loop does.
    public override int FindChildIndex(EngineObject? child) => _children!.FindLastIndex(candidate => candidate == child);

    public int UpdateCount { get; private set; }

    // The child in slot index, with the range check of TList.Get. GetChild reads the slot without it.
    public EngineObject? GetChildInRange(int index) => _children![index];

    // The index selects the child. A child of another class throws, the same way the call site did.
    // The slot is a filled one. A reader of a list with empty slots reads the untyped form and tests it.
    public T GetChildInRange<T>(int index) where T : EngineObject => (T)GetChildInRange(index)!;

    // The first slot that holds the child, or -1. FindChildIndex searches from the last slot.
    public int IndexOfChild(EngineObject? child) => _children!.IndexOf(child);

    // The members below reorder or drop child slots as the original's direct writes of FChildren
    // do: no change notification, no reference count, no release.
    public void SortChildren(Comparison<EngineObject?> compare) => _children!.Sort(compare);

    // Keeps the order of equal children.
    public void SortChildrenStable(Comparison<EngineObject?> compare) => _children!.SortStable(compare);

    // The same sorts with a comparer of the child type a typed list admits. The lists that sort this
    // way hold no empty slot, so their comparers take none.
    public void SortChildren<T>(Comparison<T> compare)
        where T : EngineObject => _children!.Sort(compare!);

    public void SortChildrenStable<T>(Comparison<T> compare)
        where T : EngineObject => _children!.SortStable(compare!);

    public void MoveChild(int current, int target) => _children!.Move(current, target: target);

    public void ExchangeChildren(int first, int second) => _children!.Exchange(first, second: second);

    // Removes the first slot that holds the child and returns its index, or -1.
    public virtual int DropChild(EngineObject child) => _children!.Remove(child);

    protected void DeleteChildAt(int index) => _children!.Delete(index);

    // Removes the empty slots.
    public void PackChildren() => _children!.Pack();

    // Drops every slot without disposing or releasing a child.
    public virtual void ClearChildren() => _children!.Clear();

    // Appends the child after the check AddChild makes, for an AddChild override that keeps its
    // own bookkeeping.
    protected int AppendChild(EngineObject child)
    {
        CheckChild(child);
        return _children!.Add(child);
    }

    // Writes the child into slot index after the check, padding the slots before it with empty
    // ones. The previous child of the slot is not disposed or released.
    protected void PlaceChild(int index, EngineObject? child)
    {
        CheckChild(child);
        while (index >= Count)
        {
            _ = _children!.Add(null);
        }

        _children!.List[index] = child;
    }
}
