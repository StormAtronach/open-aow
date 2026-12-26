// Translated from Engine.pas.
using System.Diagnostics;
using System.Globalization;
using Aow.Formats.Schema;
using Aow.Formats.Tree;
using Aow.Game;

using Aow.Rtl;

namespace Aow.Engine.Nodes;

// _owner
[DebuggerDisplay("{ToString(),nq}")]
public class EngineObject : IDisposable, IPersistable, IOwned, IAddressed
{
    // Engine.pas:2461
    public const int ClassId = 80;

    // The engine class descriptor of the instance's exact type, read once and cached.
    public EngineClass EngineClass => field ??= EngineClass.Of(GetType());

    public override string ToString() => Describe(() => string.Create(CultureInfo.InvariantCulture, handler: $"{GetType().Name} class={EngineClass.Of(GetType()).ClassId}"));

    protected string Describe(Func<string> describe)
    {
        try
        {
            return describe();
        }
        catch
        {
            return $"{GetType().Name} class=?";
        }
    }

    private protected EngineObject? ConstructionHolder { get; private set; }

    /// <summary>
    /// The stand-in for the object's Delphi address (issue 417), drawn from the address sequence
    /// the first time the game reads it: the animation phases, texture variants and Integer(Obj)
    /// reads take it. An object the game creates and never draws (a token event a replay injects,
    /// an AI scratch object) takes no number, so it moves no address of a drawn object. A first
    /// read moves the numbers of every object read after it, so the member is explicit and hidden
    /// from the debugger: only the readers that go through <see cref="ObjectAddress.Of"/> take one.
    /// </summary>
    [DebuggerBrowsable(DebuggerBrowsableState.Never)]
    int IAddressed.Address => field != 0 ? field : field = ObjectAddress.Next();

    // The Delphi pre-inherited statements run after capture and before any inherited body. The
    // owner reaches the hook before the base body assigns it to this instance.
    private protected virtual void InitializeBeforeInherited(CustomNode? owner) { }

    // The state the factory put into the construction context. It runs before InitializeBeforeInherited, and
    // only for an object that a context builds.
    private protected virtual void ReadConstructionState(object? state) { }

    public EngineObject(CustomNode? owner) : this(null, owner) { }

    private protected EngineObject(ConstructionContext? context, CustomNode? owner)
    {
        ConstructionHolder = context?.State as EngineObject;
        if (context is not null)
        {
            context.Capture(this);
            ReadConstructionState(context.State);
        }

        InitializeBeforeInherited(owner);
        SetOwner(owner);
    }

    private CustomNode? _owner;

    // Engine.pas:2487. The walk reads each owner through IOwned.
    internal string GetEngineObjectPath()
    {
        string path = GetType().Name;
        for (IOwner? owner = ((IOwned)this).Owner; owner is not null; owner = (owner as IOwned)?.Owner)
        {
            path = owner.GetType().Name + "\\" + path;
        }

        return path;
    }

    // Engine.pas:2442
    public virtual int ClassVersion() => 0;

    // Engine.pas:2563
    public virtual ControlStyles GetControlStyle() => EngineServices.Stored;

    // Engine.pas:2568
    public virtual void SetOwner(CustomNode? owner)
    {
        if (owner != _owner)
        {
            CheckOwner(owner);
            if (owner is null)
            {
                RememberEngine();
            }

            _ = (_owner?.RemoveChild(this));

            _owner = owner;
            _ = (_owner?.AddChild(this));
            if (owner is not null)
            {
                RememberEngine();
            }
        }
    }

    // The node through which a node without an owner reaches its engine: the engine for what it
    // registers, creates, loads or copies, a node for the node its constructor keeps in a field.
    // A node reaches its engine through its owner, and without an owner through its holder.
    public EngineObject? Holder { get; set; }

    // The holder for a node this node creates without an owner: the engine once this node reaches
    // it, else this node, through which the created node reaches the engine later. The engine
    // itself keeps a holder walk short and stops it from looping through a node that comes to own
    // its creator (a troop creates the army sprite that then holds it).
    public EngineObject CreationHolder() => (EngineObject?)FindEngine() ?? this;

    // Engine.pas:2558. The original walks the owners only and reads the engine global where a node
    // has no owner.
    // The walk tries, in order: the owner chain, the engine this node reached through its latest
    // owner, and the holder it took at construction. A child whose map has already detached reaches
    // the map's remembered engine through the map. A walk that loops stops.
    [ThreadStatic]
    private static int s_engineDepth;

    // A walk through plain owners takes one step per node, and an override that calls the base walk
    // takes two. The deepest chains in the tree run from a node on the map through its army or sprite,
    // the map field, the map level, the map container and the map to the engine, about a dozen steps
    // with the two-step overrides of the map level and the map container. The limit only stops a
    // loop, so it leaves room for the deeper editor and UI chains of later slices.
    private const int MaxEngineDepth = 128;

    // The engine this node last reached through an owner. Every attach to an owner that reaches an
    // engine refreshes it, and so does a detach while the owner still reaches one. A detach never
    // clears it, so a node that left its owner still reaches the engine of its latest owner.
    private GameEngine? _rememberedEngine;

    // Every node of a running game reaches the engine, so the return is not null and its readers
    // read on. The walk of a node that has no owner, no holder and no remembered engine still ends
    // at null. A reader that runs for such a node asks FindEngine.
    public virtual GameEngine GetEngine()
    {
        if (s_engineDepth > MaxEngineDepth)
        {
            // The walk loops, and each caller in the loop goes on to its next source.
            return null!;
        }

        s_engineDepth++;
        try
        {
            // Null is left to FindEngine and to the walk itself, as the comment above says.
            return WalkEngine()!;
        }
        finally
        {
            s_engineDepth--;
        }
    }

    /// <summary>The engine this node reaches, or null when it reaches none. The same walk as <see cref="GetEngine"/>.</summary>
    public GameEngine? FindEngine() => GetEngine();

    // The base walk, without this node's override. A holder that is the engine answers itself.
    private GameEngine? WalkEngine()
        => _owner?.FindEngine() ?? _rememberedEngine ?? (Holder is null || ReferenceEquals(Holder, this) ? null : Holder.FindEngine());

    // Engine.pas:2590
    // The stored fields. MainPersist is the stored image.
    public virtual void PersistFields(IPersister persister)
    {
    }

    void IPersistable.Persist(IPersister persister)
    {
        if (TreePersistenceRefusal(GetType()) is string reason)
        {
            throw new InvalidOperationException(reason);
        }

        MainPersist(persister);
    }

    /// <summary>
    /// Null when the class persists through the tree. Every engine class does (issue 185 PE-4-a).
    /// </summary>
    public static string? TreePersistenceRefusal(Type? type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return null;
    }

    // Engine.pas:2594
    public virtual void MainPersist(IPersister persister)
    {
        if (persister.Loading)
        {
            Clear();
            if (FindEngine() is null && persister.Factory is IEnginePersistableFactory factory)
            {
                _rememberedEngine = factory.Engine;
            }
        }

        PersistFields(persister);
    }

    // Engine.pas:2447
    public virtual int AddRef() => throw new NotSupportedException("Reference counting not supported");

    // Engine.pas:2452
    public virtual int Release() => throw new NotSupportedException("Reference counting not supported");

    // Engine.pas:2457
    public virtual void Clear()
    {
    }

    // Engine.pas:2511
    // The original compares the images WriteEObject writes. Two objects of one class whose trees
    // are equal write equal images (persistence-tree.md 13).
    public virtual bool Compare(EngineObject objectValue, GameEngine? engine)
    {
        if (EngineClass.ClassId != objectValue.EngineClass.ClassId)
        {
            return false;
        }

        EnginePersistableFactory factory = new(engine);
        SchemaClass schemaClass = FormatSchema.Current.Get(factory.ClassName(this));
        ObjectNode left = TreeWriter.WriteObject(this, factory: factory);
        ObjectNode right = TreeWriter.WriteObject(objectValue, factory: factory);
        ProjectedMembers.Omit(left, classValue: schemaClass, schema: FormatSchema.Current);
        ProjectedMembers.Omit(right, classValue: schemaClass, schema: FormatSchema.Current);
        return left.ValueEquals(right);
    }

    // Engine.pas:2466
    public virtual EditorClass Editor()
    {
        EditorClass? result = null;
        GameEngine? engine = FindEngine();
        if (engine is not null)
        {
            // The walk ends at EngineObject, so it meets no type without a base.
            for (Type? type = GetType(); type != typeof(EngineObject) && result is null; type = type!.BaseType)
            {
                result = engine.Editors.FindEditor(EngineClass.Of(type).ClassId);
            }
        }

        result ??= EditorClass.Of<EngineObjectEditor>();

        return result;
    }

    // Engine.pas:2529
    // The original writes the source with WriteEObject and reads the image into this object with
    // ReadEObject. The source's tree loads into this object the same way: the load clears it
    // first, a member the source leaves out takes its fallback, and a failure goes to the load's
    // handler, of which a copy has none (persistence-tree.md 13).
    public virtual void Assign(EngineObject source, GameEngine? engine)
    {
        EnginePersistableFactory factory = new(engine);
        TreeReader.ReadObject(TreeWriter.WriteObject(source, factory: factory), objectValue: this, factory: factory);
    }

    /// <summary>
    /// Visits the nodes below this object for a typed engine walk, in reverse child order: the
    /// loops of the original SendMessage (Engine.pas:2674) and the extra nodes an override sends to.
    /// </summary>
    protected internal virtual void ForEachBelow(EngineNotice notice, Action<EngineObject> visit)
    {
    }

    /// <summary>
    /// Runs this object's after-children step for a typed engine walk, with the forwards its
    /// original message procedure called on objects that are not its children, in their place
    /// before or after that step. The default has no forwards. The after step runs every class
    /// level of the object at once, so a forward before it holds only while no ancestor handles a
    /// family notice, and a forward after it only while no descendant does
    /// (EngineNoticeTests.EveryForwardKeepsItsPlaceAgainstTheOtherClassLevels).
    /// </summary>
    protected internal virtual void ForEachForward(EngineNotice notice, Action<EngineObject> visit, Action runAfterChildren)
        => runAfterChildren();

    /// <summary>
    /// Runs a typed engine walk through this object. An override guards the whole visit of the
    /// object (its before step, the nodes below it, its forwards and its after step), as the
    /// original message procedure did around its base call.
    /// </summary>
    protected internal virtual void GuardWalk(EngineNotice notice, Action walkNode) => walkNode();

    // Engine.pas:2578
    public virtual void SetArrayOwner(CustomNode owner, int index)
    {
        CheckOwner(owner);
        _ = (_owner?.RemoveChild(this));

        _owner = owner;
        _owner.SetChild(index, child: this);
        RememberEngine();
    }

    // Engine.pas:2436
    public virtual void Dispose() => SetOwner(null);

    // Engine.pas:2543
    // A new object of this class loads the tree of this one, as Assign loads it.
    public EngineObject Copy(GameEngine? engine)
    {
        EnginePersistableFactory factory = new(engine);
        ObjectNode tree = TreeWriter.WriteObject(this, factory: factory);
        EngineObject result = EngineClass.CreateInstance(null, holder: engine);
        TreeReader.ReadObject(tree, objectValue: result, factory: factory);
        result.AfterCopy();
        return result;
    }

    protected virtual void AfterCopy()
    {
    }

    // A copy of this object, typed by the caller. Copy preserves the runtime
    // class, so the typed copy keeps the single cast.
    public T Copy<T>(GameEngine? engine) where T : EngineObject => (T)Copy(engine);

    public CustomNode? Owner { get => _owner; set => SetOwner(value); }

    // AcceptsOwner admits only T, so the cast never fails. The readers of a typed owner run while
    // the object is attached. Null of a detached object passes through, for the readers that test.
    protected T GetOwner<T>() where T : CustomNode => (T)_owner!;

    IOwner? IOwned.Owner => _owner;

    protected internal void SetOwnerWithoutNotify(CustomNode? owner)
    {
        CheckOwner(owner);
        if (owner is null)
        {
            RememberEngine();
        }

        _owner = owner;
        if (owner is not null)
        {
            RememberEngine();
        }
    }

    // Keep the engine the owner chain reaches now, so a later break in the chain still finds it. The
    // holder keeps its construction meaning.
    private void RememberEngine()
    {
        if (_owner?.FindEngine() is { } engine)
        {
            _rememberedEngine = engine;
        }
    }

    /// <summary>
    /// Whether this object takes the owner. A class with a typed owner (IOwned of its owner type)
    /// overrides it. SetOwner, SetArrayOwner and SetOwnerWithoutNotify are the only writes of the
    /// owner, and each checks it here, so the typed owner read needs no check of its own. The
    /// loader passes every owner through one of them.
    /// </summary>
    protected virtual bool AcceptsOwner(CustomNode owner) => true;

    private void CheckOwner(CustomNode? owner)
    {
        if (owner is not null && !AcceptsOwner(owner))
        {
            throw new ArgumentException($"{GetType().Name} does not take an owner of type {owner.GetType().Name}.", paramName: nameof(owner));
        }
    }

    public string EngineObjectPath => GetEngineObjectPath();
}
