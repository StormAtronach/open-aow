#nullable enable
using Aow.Game.Draw.Images;

using Aow.Rtl;
using Aow.Rtl.Host;
using Aow.Rtl.Localize;

namespace Aow.Game.Layout;

// The layout code performs local fixups and calls Loaded explicitly. This list holds only
// references to modules that have not finished construction yet.
public sealed class LayoutSession
{
    private sealed record Fixup(string Module, Action<Component> Apply)
    {
        // Equals and GetHashCode throw so a hash of this value cannot take an identity hash on the game thread (issue 417).
        public bool Equals(Fixup? other)
            => throw new NotSupportedException("Fixup does not support value equality or identity hashing (issue 417).");

        public override int GetHashCode()
            => throw new NotSupportedException("Fixup does not support identity hashing on the game thread (issue 417).");
    }

    private readonly Dictionary<string, Component> _modules = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, List<Fixup>> _applied = [with(HostNameComparer.OrdinalIgnoreCase)];
    private readonly List<Fixup> _pending = [];

    public static LayoutSession Default { get; } = new();
    public bool FireCreateEvents { get; init; } = true;
    public IReadOnlyDictionary<string, Component> Modules => _modules;
    public int PendingFixups => _pending.Count;

    public void Begin(Component root)
    {
        if (_modules.Values.Contains(root))
        {
            throw new InvalidOperationException("Layout already initialized");
        }
        // FileName setters read image headers during loading. The registry must exist before
        // the first resource component is built, including callers that load one module.
        Startup.InitializeSelected(["ImageLib"]);
        BeginRead(root);
    }

    // VCL sets csLoading and csReading before the reader creates a component. The port sets
    // them right after construction. No constructor body reads ComponentState, so the order is
    // not observable. Loaded clears csLoading.
    public void BeginRead(Component component)
        => component.ComponentState = component.ComponentState | ComponentStates.Loading | ComponentStates.Reading;

    public void EndRead(Component component)
        => component.ComponentState &= ~ComponentStates.Reading;

    // The module failure boundary. Application.CreateForm publishes the global before the
    // constructor runs and clears it when the constructor raises, and the failed module is
    // destroyed with every component it owns. Earlier modules stay as they are. OnCreate runs
    // inside InitializeComponent, so its failures reach this boundary as well. Delphi 3 differs
    // here: TDataModule.Create hands an OnCreate exception to Application.HandleException and
    // keeps the module.
    public void Load<T>(T module, Action<T?> publish) where T : Component, ILayoutModule
    {
        publish(module);
        try
        {
            module.InitializeComponent(this);
        }
        catch (Exception error)
        {
            if (_modules.TryGetValue(module.Name, out Component? resolved) && ReferenceEquals(resolved, module))
            {
                _ = _modules.Remove(module.Name);
                if (_applied.Remove(module.Name, out List<Fixup>? applied))
                {
                    // A replacement receives the fixups the failed module consumed (deviations.md section 112).
                    _pending.InsertRange(0, collection: applied);
                }
            }

            publish(null);
            try
            {
                module.Dispose();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(error, cleanup);
            }
            throw;
        }
    }

    public void Defer<T>(string module, Action<T> apply) where T : Component
    {
        if (_modules.TryGetValue(module, out Component? ready))
        {
            apply((T)ready);
        }
        else
        {
            _pending.Add(new(module, component => apply((T)component)));
        }
    }

    public void Resolve(Component root)
    {
        if (!_modules.TryAdd(root.Name, root))
        {
            throw new InvalidOperationException($"Duplicate module {root.Name}");
        }

        for (int i = 0; i < _pending.Count;)
        {
            Fixup fixup = _pending[i];
            if (_modules.TryGetValue(fixup.Module, out Component? module))
            {
                fixup.Apply(module);
                if (!_applied.TryGetValue(fixup.Module, out List<Fixup>? applied))
                {
                    applied = [];
                    _applied.Add(fixup.Module, applied);
                }

                applied.Add(fixup);
                _pending.RemoveAt(i);
            }
            else
            {
                i++;
            }
        }
    }

    public void Complete()
    {
        if (_pending.Count != 0)
        {
            throw new InvalidOperationException($"{_pending.Count} unresolved references, first module {_pending[0].Module}");
        }

        foreach (Component module in _modules.Values)
        {
            for (int index = 0; index < module.ComponentCount; index++)
            {
                if (module.Components[index] is IvCustomTranslator translator)
                {
                    translator.Translate();
                }
            }
        }
    }

    public static void ReadImageData(CustomImageLibrary library, byte[] data)
    {
        using MemoryStream stream = new();
        stream.WriteBuffer(data);
        stream.Position = 0;
        library.LoadFromStream(stream);
    }
}
