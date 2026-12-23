using System.Diagnostics;
using System.Reflection;
using Aow.Rtl.Host;

namespace Aow.Rtl;

// One record for a draw the game can skip. The key is the item kind, the exception type and the
// first port frame outside the throw helpers and outside ImageDraw. The playable host logs each
// key once and tells the player once, after the frame, with InputFault.DrawLeftOut. A test host
// leaves Reporting false.
public static class DrawFault
{
    public const int KeyCap = 64;
    private static readonly AsyncLocal<TestScope?> s_scope = new();

    private static TestScope Process { get; } = new(previous: null);
    private static TestScope Current => s_scope.Value ?? Process;
    public static bool Reporting { get => Current.Reporting; set => Current.Reporting = value; }
    public static Action<string>? ShowMessage { get => Current.ShowMessage; set => Current.ShowMessage = value; }
    public static string? LogPath { get => Current.LogPath; set => Current.LogPath = value; }

    public static bool Record(Exception error, string itemKind)
    {
        if (!Reporting)
        {
            return false;
        }
        string key = itemKind + " " + error.GetType().Name + " " + PlaceOf(error);
        if (!Current.Remember(key))
        {
            return true;
        }
        HostLog.HostError(RtlHost.Logger, error: error, location: key);
        Current.Queue(InputFault.DrawLeftOut + (string.IsNullOrEmpty(LogPath) ? InputFault.DrawLogName : LogPath) + ".");
        return true;
    }

    public static void ShowPending()
    {
        string? text = Current.Take();
        if (text is null)
        {
            return;
        }
        try
        {
            ShowMessage?.Invoke(text);
        }
        catch (Exception shown)
        {
            HostLog.HostError(RtlHost.Logger, error: shown, location: "DrawFault.ShowPending");
        }
    }

    internal static void ResetForGame() => Current.ClearKeys();

    internal static IDisposable IsolateForTests()
    {
        TestScope installed = new(s_scope.Value);
        s_scope.Value = installed;
        return installed;
    }

    private static string PlaceOf(Exception error)
    {
        foreach (StackFrame frame in new StackTrace(error, fNeedFileInfo: false).GetFrames() ?? [])
        {
            MethodBase? method = frame.GetMethod();
            Type? type = method?.DeclaringType;
            if (type is null || method is null || !Counts(type, methodName: method.Name))
            {
                continue;
            }
            return type.Name + "." + method.Name;
        }
        return "unknown";
    }

    private static bool Counts(Type type, string methodName)
        => (type.FullName ?? "").AsSpan().StartsWith("Aow.")
            && !methodName.AsSpan().StartsWith("Throw")
            && type.Name is not ("TacticalArithmetic" or "DrawFault" or "ImageDraw");

    private sealed class TestScope(TestScope? previous) : IDisposable
    {
        private readonly List<string> _keys = [];
        private bool _capNoted;
        private bool _told;
        private string? _pending;

        public bool Reporting { get; set; }
        public Action<string>? ShowMessage { get; set; }
        public string? LogPath { get; set; }

        public bool Remember(string key)
        {
            if (_keys.Contains(key))
            {
                return false;
            }

            if (_keys.Count < KeyCap)
            {
                _keys.Add(key);
                return true;
            }
            if (!_capNoted)
            {
                _capNoted = true;
                HostLog.Error(RtlHost.Logger, text: "Further draw errors are not logged.");
            }
            return false;
        }

        public void Queue(string text)
        {
            if (_told)
            {
                return;
            }
            _told = true;
            _pending = text;
        }

        public string? Take()
        {
            string? text = _pending;
            _pending = null;
            return text;
        }

        public void ClearKeys()
        {
            _keys.Clear();
            _capNoted = false;
        }

        public void Dispose()
        {
            if (s_scope.Value == this)
            {
                s_scope.Value = previous;
            }
        }
    }
}
