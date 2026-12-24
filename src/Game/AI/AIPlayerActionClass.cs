using Aow.Engine;
using Aow.Engine.Nodes;

using Aow.Game.Session;
using Aow.Rtl;

namespace Aow.Game.AI;

// One explicit registration per action class keeps descriptor identity in the game lists.
public sealed class AIPlayerActionClass
{
    private static readonly Catalog<TypeKey, AIPlayerActionClass> s_catalog = new("AI player action class");
    private readonly Func<int> _priority;

    private AIPlayerActionClass(EngineClass engineClass, Func<int> priority, AIPlayerProcessPhases supportedPhases)
    {
        Class = engineClass;
        _priority = priority;
        SupportedPhases = supportedPhases;
    }

    public EngineClass Class { get; }
    public string StorageKey => Class.StorageKey;
    // Abstract base actions register without invoking their abstract priority getter.
    public int Priority => _priority();
    public AIPlayerProcessPhases SupportedPhases { get; }

    public AIPlayerAction CreateInstance(CustomNode? owner, EngineObject holder) => Class.Create<AIPlayerAction>(owner, holder: holder);

    public static AIPlayerActionClass Register<T>() where T : AIPlayerAction, IAIPlayerActionClass
        => s_catalog.Add(typeof(T), new AIPlayerActionClass(EngineClass.Of<T>(), priority: static () => T.Priority, T.SupportedPhases));

    public static AIPlayerActionClass Of<T>() where T : AIPlayerAction, IAIPlayerActionClass => s_catalog[typeof(T)];
    public static AIPlayerActionClass Of(Type type) => s_catalog[type];

    public static IReadOnlyList<AIPlayerActionClass> All => s_catalog.All;
}
