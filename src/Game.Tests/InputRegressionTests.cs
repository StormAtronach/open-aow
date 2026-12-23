using System.Reflection;
using Aow.Game.Host;
using Aow.Platform;

namespace Aow.Game.Tests;

public sealed class InputRegressionTests
{
    [Theory]
    [InlineData(4, (ushort)'A')]
    [InlineData(25, (ushort)'V')]
    [InlineData(29, (ushort)'Z')]
    [InlineData(30, (ushort)'1')]
    [InlineData(39, (ushort)'0')]
    public void HotkeysUseTheScancodeWhenTheLayoutHasNoLatinKeycode(int scancode, ushort expected)
        => Assert.Equal(expected, InputMapper.VirtualKey(keycode: 0, scancode));

    [Fact]
    public void RepeatedAltEnterIsDeliveredOnlyOnTheFirstKeyDown()
    {
        InputMapper mapper = new();
        KeySink sink = new();
        Key(mapper, repeat: false, sink);
        Key(mapper, repeat: true, sink);
        Key(mapper, repeat: true, sink);

        Assert.Equal(1, sink.Downs);
    }

    [Fact]
    public void CommandVUsesTheTranslatedKeyOnMacOS()
    {
        Assert.True(CommandV(1084, scancode: 25, modifiers: 3_072, macOS: true));
        Assert.True(CommandV('v', scancode: 25, modifiers: 3_072, macOS: true));
        Assert.False(CommandV(1084, scancode: 24, modifiers: 3_072, macOS: true));
        Assert.False(CommandV('x', scancode: 24, modifiers: 3_072, macOS: true));
        Assert.False(CommandV('v', scancode: 25, modifiers: 0, macOS: true));
        Assert.False(CommandV('v', scancode: 25, modifiers: 3_072, macOS: false));
    }

    private static bool CommandV(int keycode, int scancode, int modifiers, bool macOS)
    {
        MethodInfo method = typeof(InputMapper).GetMethods(bindingAttr: BindingFlags.Static | BindingFlags.NonPublic).Single(method => method.Name == "IsCommandV");
        object?[] arguments = method.GetParameters().Length == 4
            ? [keycode, scancode, modifiers, macOS]
            : [keycode, modifiers, macOS];
        return (bool)(method.Invoke(null, parameters: arguments) ?? false);
    }

    private static void Key(InputMapper mapper, bool repeat, IDisplayEvents sink)
    {
        MethodInfo method = typeof(InputMapper).GetMethods().Single(method => method.Name == nameof(InputMapper.Key));
        object?[] arguments = method.GetParameters().Length == 6
            ? [0, 40, 256, true, repeat, sink]
            : [0, 40, 256, true, sink];
        _ = method.Invoke(mapper, parameters: arguments);
    }

    private sealed class KeySink : IDisplayEvents
    {
        internal int Downs { get; private set; }

        public void KeyDown(ushort key, ShiftStates shift)
        {
            Assert.Equal(13, key);
            Assert.True(shift.Contains(ShiftStates.Alt));
            Downs++;
        }
    }
}
