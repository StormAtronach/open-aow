using Aow.Game.Host;
using Aow.Rtl;

namespace Aow.Platform;

/// <summary>iOS prototype: input delivered at given presented frames, read from a script such as
/// <c>120:click:426,280;200:rclick:100,100;260:key:27;300:move:10,10;320:drag:100,100,300,100</c>.</summary>
public sealed class ScriptedInput
{
    private readonly Queue<(long Frame, Action<IDisplayEvents> Action)> _steps = [];

    public int PointerX { get; private set; } = -1;
    public int PointerY { get; private set; } = -1;

    public static ScriptedInput Parse(string script)
    {
        ScriptedInput input = new();
        List<(long Frame, Action<IDisplayEvents> Action)> steps = [];
        foreach (string entry in script.Split(';', options: StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = entry.Split(':');
            long frame = long.Parse(parts[0], provider: System.Globalization.CultureInfo.InvariantCulture);
            int[] values = parts.Length > 2 ? [.. parts[2].Split(',').Select(text => int.Parse(text, provider: System.Globalization.CultureInfo.InvariantCulture))] : [];
            switch (parts[1])
            {
                case "move":
                    steps.Add((frame, sink => input.Move(sink, values[0], values[1])));
                    break;
                case "click" or "rclick":
                    MouseButton button = parts[1] == "click" ? MouseButton.Left : MouseButton.Right;
                    steps.Add((frame, sink => input.Press(sink, button: button, values[0], values[1])));
                    steps.Add((frame + 3, sink => input.Release(sink, button: button, values[0], values[1])));
                    break;
                case "drag":
                    steps.Add((frame, sink => input.Press(sink, button: MouseButton.Left, values[0], values[1])));
                    for (int i = 1; i <= 10; i++)
                    {
                        int x = values[0] + ((values[2] - values[0]) * i / 10);
                        int y = values[1] + ((values[3] - values[1]) * i / 10);
                        steps.Add((frame + (2 * i), sink => input.Move(sink, x, y)));
                    }

                    steps.Add((frame + 22, sink => input.Release(sink, button: MouseButton.Left, values[2], values[3])));
                    break;
                case "key":
                    steps.Add((frame, sink => sink.KeyDown((ushort)values[0], shift: ShiftStates.None)));
                    steps.Add((frame + 2, sink => sink.KeyUp(values[0], shift: ShiftStates.None)));
                    break;
                default:
                    throw new ArgumentException($"Unknown scripted input '{entry}'.");
            }
        }

        foreach ((long Frame, Action<IDisplayEvents> Action) step in steps.OrderBy(step => step.Frame))
        {
            input._steps.Enqueue(step);
        }

        return input;
    }

    public void Deliver(long frame, IDisplayEvents sink)
    {
        while (_steps.TryPeek(out (long Frame, Action<IDisplayEvents> Action) step) && step.Frame <= frame)
        {
            _ = _steps.Dequeue();
            step.Action(sink);
        }
    }

    private void Move(IDisplayEvents sink, int x, int y)
    {
        (PointerX, PointerY) = (x, y);
        sink.MouseMove(shift: ShiftStates.None, x, y);
    }

    private void Press(IDisplayEvents sink, MouseButton button, int x, int y)
    {
        Move(sink, x, y);
        sink.MouseDown(button, shift: button == MouseButton.Left ? ShiftStates.Left : ShiftStates.Right, x, y);
    }

    private void Release(IDisplayEvents sink, MouseButton button, int x, int y)
    {
        Move(sink, x, y);
        sink.MouseUp(button, shift: ShiftStates.None, x, y);
    }
}
