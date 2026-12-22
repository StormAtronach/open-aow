namespace Aow.Headless;

internal sealed class FirstChanceExceptionDiagnostics
{
    private readonly SortedSet<string> _todos = [with(StringComparer.Ordinal)];
    private readonly HashSet<string> _exceptions = [];
    private readonly SortedSet<string> _runtimeErrors = [with(StringComparer.Ordinal)];
    private readonly SortedSet<string> _loadWindowExceptions = [with(StringComparer.Ordinal)];
    private readonly Lock _gate = new();

    public bool Add(string detail, bool gameplay, bool notImplemented)
    {
        lock (_gate)
        {
            if (notImplemented)
            {
                _ = _todos.Add(detail);
            }

            if (gameplay)
            {
                _ = _runtimeErrors.Add(detail);
            }

            return _exceptions.Add(detail);
        }
    }

    public void Check()
    {
        lock (_gate)
        {
            if (_todos.Count != 0)
            {
                throw new InvalidOperationException($"reached TODO: {string.Join("\n", values: _todos)}");
            }

            if (_runtimeErrors.Count != 0)
            {
                throw new InvalidOperationException($"gameplay exception: {string.Join("\n", values: _runtimeErrors)}");
            }
        }
    }

    public void AcceptLoad()
    {
        lock (_gate)
        {
            foreach (string detail in _runtimeErrors)
            {
                _ = _loadWindowExceptions.Add(detail);
            }

            _runtimeErrors.Clear();
        }
    }

    public string[] Todos
    {
        get
        {
            lock (_gate)
            {
                return [.. _todos];
            }
        }
    }

    public string[] RuntimeErrors
    {
        get
        {
            lock (_gate)
            {
                return [.. _runtimeErrors];
            }
        }
    }

    public string[] LoadWindowExceptions
    {
        get
        {
            lock (_gate)
            {
                return [.. _loadWindowExceptions];
            }
        }
    }

    public int TodoCount
    {
        get
        {
            lock (_gate)
            {
                return _todos.Count;
            }
        }
    }
}
