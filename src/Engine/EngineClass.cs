using Aow.Engine.Nodes;

using Aow.Rtl;

namespace Aow.Engine;

// The engine's class descriptor: one per TEObject descendant, registered in inheritance order by
// ClassRegistry from a module initializer. It carries the saved class id and the creation
// delegate. The base class and the inheritance tests come from Type. Descriptors are not TObjects
// and registration allocates no instance. A node created without an owner gets the creator as its
// holder: a class whose constructor reads the engine takes the holder as a constructor argument,
// any other class gets it right after construction
public sealed class EngineClass
{
    private static readonly Catalog<TypeKey, EngineClass> s_catalog = new("engine class");
    private static readonly List<EngineClass> s_aliases = [];
    // A Func<CustomNode, EngineObject>, or a Func<CustomNode, EngineObject, EngineObject> for a class
    // that takes its holder in the constructor. The registered delegate itself, so a recording
    // names the registry's own creation code.
    private readonly Delegate _create;

    private EngineClass(Type type, int classId, Delegate create)
    {
        Type = type;
        ClassId = classId;
        _create = create;
    }

    public Type Type { get; }
    public int ClassId { get; }
    public string StorageKey => NameTable.Stored(Type);

    // A null owner makes a detached node, and every engine class constructor takes one. The registered
    // delegates state a non-null owner only because many constructors still declare it that way. The
    // creators pass a holder, and a class that reads its engine in the constructor fails without one.
    public EngineObject CreateInstance(CustomNode? owner, EngineObject? holder) => _create switch
    {
        Func<CustomNode, EngineObject, EngineObject> held => held(owner!, holder!),
        Func<CustomNode, EngineObject> plain => Held(plain(owner!), holder),
        _ => throw new InvalidOperationException($"Unknown creation delegate of {Type.Name}"),
    };

    // The caller supplies the class's base type, so the cast preserves the single runtime check.
    public T Create<T>(CustomNode? owner, EngineObject? holder) where T : EngineObject
        => (T)CreateInstance(owner, holder: holder);

    public override string ToString() => StorageKey;

    // Every registered descriptor in registration order. Aliases are the folded engine ids.
    public static IReadOnlyList<EngineClass> All => s_catalog.All;

    // Class ids 17 and 65537 construct GameEngine. The type catalog keeps id 131073.
    internal static IReadOnlyList<EngineClass> Aliases => s_aliases;

    public static EngineClass Of<T>() where T : EngineObject => Of(typeof(T));

    // Null is the base type of object, which no engine class walk reaches. The lookup fails on it.
    public static EngineClass Of(Type? type) => s_catalog[type!];

    // The base class registers first, so a walk up Type.BaseType finds a descriptor at every step.
    public static EngineClass Register<T>(int classId, Func<CustomNode, T> create)
        where T : EngineObject => Add(typeof(T), classId, create);

    // The form for a class whose constructor reads the engine and takes the holder itself.
    public static EngineClass Register<T>(int classId, Func<CustomNode, EngineObject, T> create)
        where T : EngineObject => Add(typeof(T), classId, create);

    // The constructor takes an owner that is an engine object outside the custom node parameter.
    // The factory checks that class. A wrong owner throws, and a null owner stays null.
    public static EngineClass RegisterFor<T, TOwner>(int classId, Func<TOwner, T> create)
        where T : EngineObject
        where TOwner : EngineObject
        => Register(classId, create: owner => create(AdaptOwner<TOwner>(owner)));

    private static TOwner AdaptOwner<TOwner>(CustomNode owner) where TOwner : EngineObject
    {
        EngineObject value = owner;
        return (TOwner)value;
    }

    private static EngineClass Add(Type type, int classId, Delegate create)
    {
        ArgumentNullException.ThrowIfNull(create);
        if (type != typeof(EngineObject))
        {
            _ = Of(type.BaseType);
        }

        return s_catalog.Add(type, new EngineClass(type, classId, create));
    }

    private static EngineObject Held(EngineObject node, EngineObject? holder)
    {
        if (holder is not null)
        {
            node.Holder ??= holder;
        }

        return node;
    }

    // A second class id for a type that the catalog already names. The folded engine keeps
    // 131073 on the type and records 17 and 65537 here. Each alias still constructs that type.
    internal static EngineClass Alias<T>(int classId, Func<CustomNode, T> create)
        where T : EngineObject
    {
        Type type = typeof(T);
        ArgumentNullException.ThrowIfNull(create);
        if (type != typeof(EngineObject))
        {
            _ = Of(type.BaseType);
        }

        EngineClass alias = new(type, classId, create);
        s_aliases.Add(alias);
        return alias;
    }
}
