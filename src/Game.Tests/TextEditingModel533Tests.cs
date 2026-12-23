using System.Reflection;
using Aow.Game.Draw.Images;
using Aow.Game.Host;
using Aow.Game.UI.Controls;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
public sealed class TextEditingModel533Tests
{
    private const int WrapWidth = 3;

    private enum ActionKind
    {
        Type,
        Paste,
        Enter,
        Backspace,
        Delete,
        Home,
        End,
        Left,
        Right,
        Up,
        Down,
    }

    private readonly record struct EditorAction(ActionKind Kind, string Text);

    private sealed class TextModel(string text, int cursor, int? maxChars)
    {
        internal string Text { get; private set; } = text;
        internal int Cursor { get; private set; } = cursor;
        private bool AcceptsInput { get; set; } = true;

        internal void Apply(EditorAction action, bool memo)
        {
            if (!memo && !AcceptsInput)
            {
                return;
            }

            switch (action.Kind)
            {
                case ActionKind.Type:
                    Insert(action.Text, limit: !memo);
                    break;
                case ActionKind.Paste:
                    if (!memo)
                    {
                        Insert(action.Text, limit: true);
                    }

                    // Memo has no paste branch in the original.
                    break;
                case ActionKind.Enter:
                    if (memo)
                    {
                        Text = Text[..Cursor] + "\n" + Text[Cursor..];
                        Cursor++;
                    }
                    else
                    {
                        // Edit Enter raises Return and drops focus. It does not insert a line break.
                        AcceptsInput = false;
                    }

                    break;
                case ActionKind.Backspace:
                    if (Cursor > 0)
                    {
                        Text = Text.Remove(Cursor - 1, count: 1);
                        Cursor--;
                    }

                    break;
                case ActionKind.Delete:
                    if (Cursor < Text.Length)
                    {
                        Text = Text.Remove(Cursor, count: 1);
                    }

                    break;
                case ActionKind.Left:
                    Cursor = Math.Max(0, Cursor - 1);
                    break;
                case ActionKind.Right:
                    Cursor = Math.Min(Text.Length, Cursor + 1);
                    break;
                case ActionKind.Up:
                    if (memo)
                    {
                        MoveVertical(-1);
                    }

                    break;
                case ActionKind.Down:
                    if (memo)
                    {
                        MoveVertical(1);
                    }

                    break;
                case ActionKind.Home:
                case ActionKind.End:
                    // The original has no Home or End case in Memo or Edit. Both keys are no-ops.
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action.Kind));
            }
        }

        private void Insert(string inserted, bool limit)
        {
            string accepted = "";
            foreach (char c in inserted)
            {
                if (Cp1252.IsMapped(c) && Cp1252.Byte(c) >= 32 && (!limit || maxChars is null || Text.Length + accepted.Length < maxChars))
                {
                    accepted += c;
                }
            }

            Text = Text[..Cursor] + accepted + Text[Cursor..];
            Cursor += accepted.Length;
        }

        private void MoveVertical(int direction)
        {
            List<string> paragraphs = [.. Text.Split('\n')];
            List<string> lines = WrappedLines(paragraphs);
            (int line, int column) = CurrentFromReal(paragraphs, lines);
            line = Math.Clamp(line + direction, 0, lines.Count - 1);
            column = Math.Min(column, lines[line].Length);
            Cursor = RealFromCurrent(paragraphs, lines, currentLine: line, currentColumn: column);
        }

        private (int Line, int Column) CurrentFromReal(List<string> paragraphs, List<string> lines)
        {
            int realLine = 0;
            int realColumn = Cursor;
            while (realLine < paragraphs.Count - 1 && realColumn > paragraphs[realLine].Length)
            {
                realColumn -= paragraphs[realLine].Length + 1;
                realLine++;
            }

            int currentLine = 0;
            int currentColumn = 0;
            int length = paragraphs[0].Length;
            int paragraph = 0;
            while (paragraph < realLine)
            {
                currentColumn += lines[currentLine].Length;
                if (currentColumn >= length)
                {
                    currentColumn = 0;
                    paragraph++;
                    length = paragraphs[paragraph].Length;
                }

                currentLine++;
            }

            int column = 0;
            while (currentLine < lines.Count - 1 && column + lines[currentLine].Length < realColumn)
            {
                column += lines[currentLine].Length;
                currentLine++;
            }

            return (currentLine, realColumn - column);
        }

        private static int RealFromCurrent(List<string> paragraphs, List<string> lines, int currentLine, int currentColumn)
        {
            int absolute = 0;
            int consumed = 0;
            int length = paragraphs[0].Length;
            int paragraph = 0;
            for (int i = 0; i < currentLine; i++)
            {
                absolute += lines[i].Length;
                consumed += lines[i].Length;
                if (consumed >= length)
                {
                    absolute++;
                    paragraph++;
                    length = paragraphs[paragraph].Length;
                    consumed = 0;
                }
            }

            return absolute + currentColumn;
        }
    }

    private sealed class InputSink : IDisplayEvents
    {
        internal List<ShiftStates> Shifts { get; } = [];

        public void MouseDown(MouseButton button, ShiftStates shift, int x, int y) => Shifts.Add(shift);
        public void MouseMove(ShiftStates shift, int x, int y) => Shifts.Add(shift);
        public void MouseWheel(int steps, ShiftStates shift, int x, int y) => Shifts.Add(shift);
        public void KeyDown(ushort key, ShiftStates shift) => Shifts.Add(shift);
    }

    [Fact]
    public void MemoEditingSequencesMatchThePlainTextModel()
    {
        string[] texts = ["abcd", "ab cd ef", "", "ab\n\ncd", "ab ", "abcd ef"];
        int[] cursors = [2, 6, 0, 3, 2, 4];
        IClipboardService previous = RtlHost.Clipboard;
        try
        {
            for (int scenario = 0; scenario < texts.Length; scenario++)
            {
                using Memo memo = CreateMemo(texts[scenario]);
                TextModel model = new(texts[scenario], cursor: cursors[scenario], maxChars: null);
                SetRealCursor(memo, model.Cursor);
                if (scenario == 0)
                {
                    ReplaceLines(memo, values: ["ab", "cd"]);
                    SetField(memo, "_currentLine", 0);
                    SetField(memo, "_currentColumn", 2);
                }

                EditorAction[] actions = [.. Actions(seed: 5_331 + scenario, count: 60)];
                if (scenario == 0)
                {
                    actions = [new EditorAction(ActionKind.Enter, Text: ""), .. actions];
                }

                AssertMemoState(memo, model, scenario, step: -1, kind: ActionKind.Home);
                for (int step = 0; step < actions.Length; step++)
                {
                    EditorAction action = actions[step];
                    model.Apply(action, memo: true);
                    Apply(memo, action);
                    AssertMemoState(memo, model, scenario, step, action.Kind);
                }
            }
        }
        finally
        {
            RtlHost.Clipboard = previous;
        }
    }

    [Fact]
    public void EditEditingSequencesMatchThePlainTextModel()
    {
        string[] texts = ["abcd", "ab cd ef", "", "ab\n\ncd", "ab ", "abcd ef"];
        int[] cursors = [2, 6, 0, 3, 2, 4];
        IClipboardService previous = RtlHost.Clipboard;
        try
        {
            for (int scenario = 0; scenario < texts.Length; scenario++)
            {
                using Edit edit = CreateEdit(texts[scenario]);
                TextModel model = new(texts[scenario], cursor: cursors[scenario], maxChars: 6);
                SetEditCursor(edit, model.Cursor);
                EditorAction[] actions = [.. Actions(seed: 5_341 + scenario, count: 60)];
                for (int step = 0; step < actions.Length; step++)
                {
                    EditorAction action = actions[step];
                    model.Apply(action, memo: false);
                    Apply(edit, action);
                    string message = $"scenario {scenario}, step {step}, {action.Kind}";
                    Assert.Equal(model.Text, edit.Text);
                    Assert.Equal(model.Cursor, edit.FirstChar - 1 + GetField<int>(edit, name: "_cursorPosition"));
                    Assert.True(model.Cursor >= 0 && model.Cursor <= model.Text.Length, userMessage: message);
                }
            }
        }
        finally
        {
            RtlHost.Clipboard = previous;
        }
    }

    [Fact]
    public void CommandAffectsOnlyVOnMacOS()
    {
        InputMapper mapper = new();
        InputSink sink = new();
        DisplayViewport viewport = new(100, 100, Scale: 1, 0, 0, 100, 100);
        mapper.SetModifiers(1_024);
        mapper.Button(1, down: true, milliseconds: 0, 10, 10, viewport, sink);
        mapper.Motion(10, 10, state: 1, viewport, sink);
        mapper.Wheel(1, direction: 0, 10, 10, viewport, sink);
        mapper.Key('x', scancode: 0, keyModifiers: 1_024, down: true, repeat: false, sink);

        Assert.DoesNotContain(ShiftStates.Ctrl, collection: sink.Shifts);
        Assert.True(InputMapper.IsCommandV('V', scancode: 25, modifiers: 1_024, macOS: true));
        Assert.True(InputMapper.IsCommandV('v', scancode: 25, modifiers: 1_024, macOS: true));
        Assert.False(InputMapper.IsCommandV('X', scancode: 24, modifiers: 1_024, macOS: true));
        Assert.False(InputMapper.IsCommandV('V', scancode: 25, modifiers: 1_024, macOS: false));
    }

    private static IEnumerable<EditorAction> Actions(int seed, int count)
    {
        Random random = new(seed);
        string[] typed = ["X", "é", "1", " "];
        string[] pasted = ["c\n☃déf", "", "YZ", "\n"];
        for (int i = 0; i < count; i++)
        {
            ActionKind kind = (ActionKind)random.Next(11);
            string text = kind == ActionKind.Type
                ? typed[random.Next(typed.Length)]
                : kind == ActionKind.Paste ? pasted[random.Next(pasted.Length)] : "";
            yield return new EditorAction(kind, text);
        }
    }

    private static Memo CreateMemo(string text)
    {
        Memo memo = new(null)
        {
            Font = new ImageLibraryFont(null!),
            NoFrame = true,
            Valid = true,
            Redraw = true,
            ItemHeight = 10,
        };
        memo.SetWinWidthWithoutInvalidate(WrapWidth * 7);
        memo.SetWinHeightWithoutInvalidate(40);
        memo.Items = Strings(values: text.Split('\n'));
        return memo;
    }

    private static Edit CreateEdit(string text)
    {
        Edit edit = new(null)
        {
            Font = new ImageLibraryFont(null!),
            Valid = true,
            Redraw = true,
            Text = text,
            MaxChars = 6,
        };
        edit.SetWinWidthWithoutInvalidate(100);
        edit.SetWinHeightWithoutInvalidate(20);
        return edit;
    }

    private static DelphiStringList Strings(params string[] values)
    {
        DelphiStringList strings = [];
        foreach (string value in values)
        {
            _ = strings.Add(value);
        }

        return strings;
    }

    private static List<string> WrappedLines(List<string> paragraphs)
    {
        List<string> lines = [];
        foreach (string paragraph in paragraphs)
        {
            lines.Add("");
            string current = "";
            int start = 0;
            for (int i = 0; i < paragraph.Length; i++)
            {
                if (paragraph[i] != ' ' && i != paragraph.Length - 1)
                {
                    continue;
                }

                string segment = paragraph[start..(i + 1)];
                if (current.Length + segment.Length > WrapWidth)
                {
                    lines.Add(segment);
                    current = segment;
                }
                else
                {
                    current += segment;
                    lines[^1] = current;
                }

                start = i + 1;
            }
        }

        return lines;
    }

    private static void Apply(Memo memo, EditorAction action)
    {
        if (action.Kind is ActionKind.Type or ActionKind.Enter or ActionKind.Backspace)
        {
            byte key = action.Kind == ActionKind.Enter ? (byte)13 : action.Kind == ActionKind.Backspace ? (byte)8 : Cp1252.Byte(action.Text[0]);
            memo.CheckKeyPress(ref key);
            return;
        }

        if (action.Kind == ActionKind.Paste)
        {
            RtlHost.Clipboard = new MemoryClipboard { Text = action.Text };
        }

        ushort keyDown = action.Kind switch
        {
            ActionKind.Type => 0,
            ActionKind.Paste => 'V',
            ActionKind.Enter => 0,
            ActionKind.Backspace => 0,
            ActionKind.Delete => 46,
            ActionKind.Home => 36,
            ActionKind.End => 35,
            ActionKind.Left => 37,
            ActionKind.Right => 39,
            ActionKind.Up => 38,
            ActionKind.Down => 40,
            _ => 0,
        };
        memo.CheckKeyDown(ref keyDown, shift: action.Kind == ActionKind.Paste ? ShiftStates.Ctrl : ShiftStates.None);
    }

    private static void Apply(Edit edit, EditorAction action)
    {
        if (action.Kind is ActionKind.Type or ActionKind.Enter or ActionKind.Backspace)
        {
            byte key = action.Kind == ActionKind.Enter ? (byte)13 : action.Kind == ActionKind.Backspace ? (byte)8 : Cp1252.Byte(action.Text[0]);
            edit.CheckKeyPress(ref key);
            return;
        }

        if (action.Kind == ActionKind.Paste)
        {
            RtlHost.Clipboard = new MemoryClipboard { Text = action.Text };
        }

        ushort keyDown = action.Kind switch
        {
            ActionKind.Type => 0,
            ActionKind.Paste => 'V',
            ActionKind.Enter => 0,
            ActionKind.Backspace => 0,
            ActionKind.Delete => 46,
            ActionKind.Home => 36,
            ActionKind.End => 35,
            ActionKind.Left => 37,
            ActionKind.Right => 39,
            ActionKind.Up => 38,
            ActionKind.Down => 40,
            _ => 0,
        };
        edit.CheckKeyDown(ref keyDown, shift: action.Kind == ActionKind.Paste ? ShiftStates.Ctrl : ShiftStates.None);
    }

    private static void AssertMemoState(Memo memo, TextModel model, int scenario, int step, ActionKind kind)
    {
        string message = $"scenario {scenario}, step {step}, {kind}";
        Assert.True(model.Text == string.Join('\n', values: memo.Items), userMessage: message + " text");
        Assert.True(model.Cursor == RealCursor(memo), userMessage: message + " real cursor");
        Assert.True(model.Cursor == WrappedCursor(memo), userMessage: $"{message} wrapped cursor, expected {model.Cursor}, actual {WrappedCursor(memo)}, text {model.Text}");
        Assert.True(model.Cursor >= 0 && model.Cursor <= model.Text.Length, userMessage: message);
    }

    private static int RealCursor(Memo memo)
    {
        int absolute = 0;
        int realLine = GetField<int>(memo, name: "_realLine");
        for (int i = 0; i < realLine; i++)
        {
            absolute += memo.Items[i].Length + 1;
        }

        return absolute + GetField<int>(memo, name: "_realColumn");
    }

    private static int WrappedCursor(Memo memo)
    {
        int absolute = 0;
        int consumed = 0;
        int length = memo.Items[0].Length;
        int paragraph = 0;
        int currentLine = GetField<int>(memo, name: "_currentLine");
        for (int i = 0; i < currentLine; i++)
        {
            absolute += memo.Lines[i].Length;
            consumed += memo.Lines[i].Length;
            if (consumed >= length)
            {
                absolute++;
                paragraph++;
                length = memo.Items[paragraph].Length;
                consumed = 0;
            }
        }

        return absolute + GetField<int>(memo, name: "_currentColumn");
    }

    private static void SetRealCursor(Memo memo, int cursor)
    {
        int line = 0;
        while (line < memo.Items.Count - 1 && cursor > memo.Items[line].Length)
        {
            cursor -= memo.Items[line].Length + 1;
            line++;
        }

        SetField(memo, "_realLine", line);
        SetField(memo, "_realColumn", cursor);
        memo.RealToCurrent();
    }

    private static void SetEditCursor(Edit edit, int cursor)
    {
        edit.FirstChar = 1;
        SetField(edit, "_cursorPosition", cursor);
    }

    private static void ReplaceLines(Memo memo, params string[] values)
    {
        memo.Lines.Clear();
        foreach (string value in values)
        {
            _ = memo.Lines.Add(value);
        }
    }

    private static void SetField(object target, string name, object value)
        => target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static T GetField<T>(object target, string name)
        => (T)target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;
}
