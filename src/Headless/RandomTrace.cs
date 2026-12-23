using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Aow.Engine.Nodes;
using Aow.Game.AI.Groups;
using Aow.Game.Commands;
using Aow.Game.World.Map;
using Aow.Game.World.Movement;
using Aow.Rtl;

namespace Aow.Headless;

internal sealed class RandomTrace(string path, Func<long> frame) : IDisposable
{
    private readonly StreamWriter _writer = new(path) { NewLine = "\n", AutoFlush = true };
    // Keyed by the method handle, a value: a MethodBase key takes the method's identity hash on
    // the game thread (issue 417).
    private readonly Dictionary<RuntimeMethodHandle, string?> _sources = [];

    public void Save(int day) => _writer.WriteLine(JsonSerializer.Serialize(new { kind = "save", day, frame = frame() }));

    public void Line(MapCoordinate location, int direction, int over, int count) => _writer.WriteLine(JsonSerializer.Serialize(new
    { kind = "line", frame = frame(), location = StoredCoordinateImage.From(location).ToInt32(), direction, over, count }));

    public void Cost(int cost, int used) => _writer.WriteLine(JsonSerializer.Serialize(new
    { kind = "cost", frame = frame(), cost, used }));

    public void Path(MoveTokenEvent move) => _writer.WriteLine(JsonSerializer.Serialize(new
    {
        kind = "path",
        frame = frame(),
        path = Enumerable.Range(0, move.Path.Count).Select(index => unchecked((uint)PathStepImage.From(move.Path.List[index]).ToInt32()))
    }));

    public void Sort(DelphiList<EngineObject> list, Delegate compare)
    {
        if (compare.Method.Name is not ("CompareAIGroupTargetPriority" or "CompareTargetSetupPriority"))
        {
            return;
        }

        _writer.WriteLine(JsonSerializer.Serialize(new
        {
            kind = "targets",
            frame = frame(),
            compare = compare.Method.Name,
            targets = Enumerable.Range(0, list.Count).Select(index =>
            {
                AIGroupControlTarget target = (AIGroupControlTarget)list[index]!;
                return new
                {
                    location = StoredCoordinateImage.From(target.Location).ToInt32(),
                    points = target.MovePoints,
                    priority = target.Data.Priority,
                    a = target.DataA,
                    b = target.DataB,
                    status = (ulong)target.Status
                };
            })
        }));
    }

    public void Rounding(double value, int result, int singleResult)
    {
        StackFrame? caller = new StackTrace(1, fNeedFileInfo: true).GetFrames()
            .FirstOrDefault(stackFrame => stackFrame.GetMethod()?.DeclaringType?.Assembly.GetName().Name == "Aow.Game");
        _writer.WriteLine(JsonSerializer.Serialize(new
        {
            kind = "rounding",
            frame = frame(),
            value,
            result,
            singleResult,
            caller = Name(caller),
            source = Source(caller)
        }));
    }

    public void Record(RandomTraceEvent entry)
    {
        StackFrame[] stack = [.. new StackTrace(1, fNeedFileInfo: true).GetFrames().Where(stackFrame => stackFrame.GetMethod()?.DeclaringType?.Assembly.GetName().Name == "Aow.Game")];
        bool map = stack.FirstOrDefault()?.GetMethod() is { Name: "Random", DeclaringType.Name: nameof(StrategicMap) };
        StackFrame? caller = stack.Skip(map ? 1 : 0).FirstOrDefault();
        _writer.WriteLine(JsonSerializer.Serialize(new
        {
            frame = frame(),
            kind = entry.Kind,
            map,
            argument = entry.Argument,
            result = entry.Result,
            before = unchecked((uint)entry.Before),
            after = unchecked((uint)entry.After),
            caller = Name(caller),
            source = Source(caller),
            stack = stack.Take(8).Select(stackFrame => new { method = Name(stackFrame), source = Source(stackFrame) })
        }));
    }

    private static string? Name(StackFrame? frame) => frame?.GetMethod() is { } method
        ? $"{method.DeclaringType?.Name}.{method.Name}" : null;

    private string? Source(StackFrame? frame)
    {
        if (frame?.GetMethod() is not { } method)
        {
            return null;
        }

        if (_sources.TryGetValue(method.MethodHandle, out string? source))
        {
            return source;
        }

        if (frame.GetFileName() is { } file && File.Exists(file))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = Math.Min(frame.GetFileLineNumber() - 1, lines.Length - 1); i >= 0; i--)
            {
                Match match = Regex.Match(lines[i], pattern: @"// (\S+\.pas:\d+)", options: RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    source = match.Groups[1].Value;
                    break;
                }
            }
        }
        _sources[method.MethodHandle] = source;
        return source;
    }

    public void Dispose() => _writer.Dispose();
}
