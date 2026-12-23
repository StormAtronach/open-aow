using System.Reflection;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Platform;

namespace Aow.Game.Tests;

[Collection("Engine")]
public sealed class ControlsReview533Tests
{
    [Fact]
    public void ModalWindowBlocksWheelOverALowerListOutsideItsBounds()
    {
        WindowManager manager = new(null);
        manager.SetOverlayPriorityImmediately(10);
        Window lower = new(null);
        Place(lower, owner: manager, 0, 0, 400, 300, priority: 10);
        ListBox list = new(null);
        Place(list, owner: lower, 0, 0, 100, 40);
        list.VisibleRows = 2;
        for (int i = 0; i < 6; i++)
        {
            _ = list.Items.Add($"item{i}");
        }

        Window modal = new(null) { Modal = true };
        Place(modal, owner: manager, 200, 200, 50, 50, priority: 10);

        Assert.False(manager.CheckMouseWheel(-1, shift: ShiftStates.None, 20, 20));
        Assert.Equal(0, list.FirstShownItem);
    }

    [Fact]
    public void MemoMapsAWrappedCursorThroughTheLinesBeforeIt()
    {
        using Memo memo = new(null);
        memo.Items = Strings("ab", "cdef");
        ReplaceLines(memo, "a", "b", "cd", "ef");
        SetField(memo, "_currentLine", 2);
        SetField(memo, "_currentColumn", 1);

        memo.CurrentToReal();

        Assert.Equal(1, GetField<int>(memo, name: "_realLine"));
        Assert.Equal(1, GetField<int>(memo, name: "_realColumn"));
    }

    [Fact]
    public void MemoTypingAtAWrappedLineEndInsertsWithoutCopyingACharacter()
    {
        using Memo memo = EditableMemo("abcd");
        ReplaceLines(memo, "ab", "cd");
        SetField(memo, "_currentLine", 1);
        SetField(memo, "_currentColumn", 2);
        SetField(memo, "_realLine", 0);
        SetField(memo, "_realColumn", 2);
        byte key = Cp1252.Byte('X');

        memo.CheckKeyPress(ref key);

        Assert.Equal("abXcd", memo.Items[0]);
    }

    [Fact]
    public void MemoKeyPressUsesTheKeyPressSlot()
    {
        using Memo memo = EditableMemo("a");
        int keyPresses = 0;
        memo.CharacterTyped += (_, _) => keyPresses++;
        byte key = Cp1252.Byte('b');

        memo.CheckKeyPress(ref key);
        Assert.Equal(1, keyPresses);

        using Memo keyDownOnly = EditableMemo("a");
        keyDownOnly.KeyPressed += (_, _) => { };
        key = Cp1252.Byte('b');
        Exception? error = Record.Exception(() => keyDownOnly.CheckKeyPress(ref key));

        Assert.Null(error);
    }

    [Fact]
    public void EditRightArrowScrollsWhenTheCursorPassesTheVisibleWidth()
    {
        using Edit edit = EditableEdit("abcdef", width: 15);
        edit.FirstChar = 5;
        SetField(edit, "_cursorPosition", 2);
        ushort key = 37;
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);
        Assert.Equal(4, edit.FirstChar);

        key = 39;
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);
        edit.CheckKeyDown(ref key, shift: ShiftStates.None);

        Assert.Equal(5, edit.FirstChar);
        Assert.Equal(2, GetField<int>(edit, name: "_cursorPosition"));
    }

    [Fact]
    public void EditPasteFiltersCharactersAndHonorsTheLengthLimit()
    {
        IClipboardService previous = RtlHost.Clipboard;
        try
        {
            RtlHost.Clipboard = new MemoryClipboard { Text = "c\n☃déf" };
            using Edit edit = EditableEdit("ab", width: 100);
            edit.MaxChars = 5;
            edit.FirstChar = 1;
            SetField(edit, "_cursorPosition", 1);
            ushort key = 'V';

            edit.CheckKeyDown(ref key, shift: ShiftStates.Ctrl);

            Assert.Equal("acdéb", edit.Text);
            Assert.Equal(4, GetField<int>(edit, name: "_cursorPosition"));
        }
        finally
        {
            RtlHost.Clipboard = previous;
        }
    }

    [Fact]
    public void EditWithoutWidthHandlesPasteKeyAndClick()
    {
        IClipboardService previous = RtlHost.Clipboard;
        try
        {
            RtlHost.Clipboard = new MemoryClipboard { Text = "pasted" };
            using Window window = new(null);
            using Edit edit = EditableEdit("", width: 0);
            edit.Window = window;
            edit.Visible = true;
            edit.FirstChar = 1;
            edit.Valid = true;
            SetField(edit, name: "_cursorPosition", value: 0);
            Assert.Equal("pasted", RtlHost.Clipboard.Text);
            Assert.True(edit.Editable && edit.Redraw && edit.Valid && edit.Visible, userMessage: $"Editable={edit.Editable} Redraw={edit.Redraw} Valid={edit.Valid} Visible={edit.Visible}");
            ushort key = 'V';
            edit.CheckKeyDown(ref key, shift: ShiftStates.Ctrl);
            Assert.Equal("pasted", edit.Text);
            AssertLegalScroll(edit);

            key = 39;
            edit.CheckKeyDown(ref key, shift: ShiftStates.None);
            AssertLegalScroll(edit);

            edit.CheckMouseDown(MouseButton.Left, shift: default, X: 0, Y: 0);
            AssertLegalScroll(edit);
        }
        finally
        {
            RtlHost.Clipboard = previous;
        }
    }

    [Fact]
    public void CommandVIsThePasteShortcutOnMacOS()
    {
        Assert.True(InputMapper.IsCommandV('V', scancode: 25, modifiers: 1_024, macOS: true));
        Assert.False(InputMapper.IsCommandV('V', scancode: 25, modifiers: 1_024, macOS: false));
        Assert.False(InputMapper.IsCommandV('X', scancode: 24, modifiers: 1_024, macOS: true));
    }

    [Fact]
    public void ListBoxHitTestingUsesTheTopEdgeHeight()
    {
        WindowManager manager = new(null);
        Window window = new(null);
        Place(window, owner: manager, 0, 0, 200, 100);
        ListBox list = new(null);
        Place(list, owner: window, 0, 0, 100, 80);
        InterfaceImageLibrary frame = new(null);
        for (int i = 0; i < 8; i++)
        {
            Picture16 image = new(frame);
            image.SetWidth(1);
            image.SetHeight(i == 0 ? 10 : i == 1 ? 4 : 1);
            frame.SetImage(i, image);
        }

        list.ImageLibraryFrame = frame;
        SetField(list, "_textOnly", 0);
        _ = list.Items.Add("zero");
        _ = list.Items.Add("one");
        _ = list.Items.Add("two");
        list.Selected = 0;

        list.CheckMouseDown(MouseButton.Left, shift: ShiftStates.None, 1, 15);

        Assert.Equal(1, list.Selected);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ShowingAPanelClearsItsHiddenMark(bool emulate, bool expectedHidden)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        WindowManager manager = new(null);
        Window window = new(null);
        Place(window, owner: manager, 0, 0, 200, 100);
        Panel panel = new(null);
        Place(panel, owner: window, 0, 0, 100, 80);
        panel.Valid = true;
        panel.Aligned = true;
        panel.Sized = true;
        panel.Visible = false;

        panel.Visible = true;

        // deviations.md section 96
        Assert.Equal(expectedHidden, actual: panel.IsHidden);
    }

    [Fact]
    public void ScannerDropsBothSurfacesOnAPixelFormatChange()
    {
        Component owner = new();
        Scanner scanner = new(owner);
        DataSurface map = new(2, 2, pixelFormatId: PixelFormat.Rgb555, palette: null);
        DataSurface objects = new(2, 2, pixelFormatId: PixelFormat.Rgb555, palette: null);
        SetField(scanner, "_mapSurface", map);
        SetField(scanner, "_objectSurface", objects);

        scanner.ResetSurfaces(PixelFormat.Rgb565);

        Assert.Null(map.Data);
        Assert.Null(objects.Data);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovedMaskedWindowUsesTheNewRightFrameAndTheOldTopFrame(bool emulate)
    {
        using EmulatedOriginalBugs emulation = new(isOn: emulate);
        TestWindow window = new();
        window.SetWinLeftWithoutInvalidate(80);
        window.SetWinTopWithoutInvalidate(50);
        window.SetWinWidthWithoutInvalidate(80);
        window.SetWinHeightWithoutInvalidate(60);
        window.BackRectangle = new SizedRectangle(100, 50, 80, 60);
        window.SetFrames(left: 4, top: 5, right: 6, bottom: 7);

        Rect[] rectangles = WindowManager.MovedLeftMaskedRectangles(window);

        // deviations.md section 97
        Assert.Equal(
            [
                new Rect(emulate ? 86 : 154, 50, 180, 110),
                new Rect(100, 50, 180, emulate ? 57 : 55),
                new Rect(100, emulate ? 57 : 55, 180, 110),
            ],
            rectangles);
    }

    private static Memo EditableMemo(string text)
    {
        Memo memo = new(null)
        {
            Font = new ImageLibraryFont(null!),
            NoFrame = true,
            Valid = true,
            Redraw = true,
            ItemHeight = 10,
        };
        memo.SetWinWidthWithoutInvalidate(100);
        memo.SetWinHeightWithoutInvalidate(40);
        memo.Items = Strings(text);
        return memo;
    }

    private static void AssertLegalScroll(Edit edit)
    {
        Assert.InRange(edit.FirstChar, 1, edit.Text.Length + 1);
        Assert.InRange(GetField<int>(edit, name: "_shownChars"), 0, edit.Text.Length);
        Assert.InRange(GetField<int>(edit, name: "_cursorPosition"), 0, edit.Text.Length);
    }

    private static Edit EditableEdit(string text, int width)
    {
        Edit edit = new(null)
        {
            Font = new ImageLibraryFont(null!),
            Valid = true,
            Redraw = true,
            Text = text,
        };
        edit.SetWinWidthWithoutInvalidate(width);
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

    private static void ReplaceLines(Memo memo, params string[] values)
    {
        memo.Lines.Clear();
        foreach (string value in values)
        {
            _ = memo.Lines.Add(value);
        }
    }

    private static void Place(UIComponent component, UIComponent owner, int left, int top, int width, int height, int priority = 0)
    {
        component.SetWinLeftWithoutInvalidate(left);
        component.SetWinTopWithoutInvalidate(top);
        component.SetWinWidthWithoutInvalidate(width);
        component.SetWinHeightWithoutInvalidate(height);
        component.SetPriorityWithoutReorder(priority);
        component.SetOwner(owner);
    }

    private static void SetField(object target, string name, object value)
        => target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

    private static T GetField<T>(object target, string name)
        => (T)target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private sealed class TestWindow : Window
    {
        internal TestWindow() : base(null)
        {
        }

        internal void SetFrames(int left, int top, int right, int bottom)
        {
            FrameLeft = left;
            FrameTop = top;
            FrameRight = right;
            FrameBottom = bottom;
        }
    }
}
