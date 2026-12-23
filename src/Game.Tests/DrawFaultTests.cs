using System.Globalization;
using System.Reflection;
using Aow.Game.Combat;
using Aow.Game.Draw;
using Aow.Game.Draw.Images;
using Aow.Game.UI.Controls;
using Aow.Game.UI.Grids;
using Aow.Game.UI.Windows;
using Aow.Game.World.Map;
using Aow.Graphics;
using Microsoft.Extensions.Logging;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 618. A failed draw is recorded once and then treated as finished
/// (docs/specs/deviations.md section 130).
/// These facts do not open a window and they do not start a frame loop.
/// </summary>
public sealed class DrawFaultTests
{
    private const int FrameCount = 100;

    [Fact]
    public void AFailedLowerWindowIsDrawnOnceSoItDoesNotCoverTheWindowAbove()
    {
        using Watch watch = new(reporting: true);
        using DataSurface surface = new(width: 80, height: 40, pixelFormatId: PixelFormat.Rgb555, palette: null);
        WindowManager manager = new(owner: null);
        ProbeWindow lower = new() { FailuresLeft = FrameCount };
        ProbeWindow upper = new();
        lower.SetOwner(manager);
        upper.SetOwner(manager);
        lower.WinWidth = 80;
        lower.WinHeight = 40;
        upper.WinWidth = 20;
        upper.WinHeight = 20;
        Ready(lower);
        Ready(upper);
        manager.IsDrawn = true;
        Ready(manager);
        for (int frame = 0; frame < 3; frame++)
        {
            manager.DrawSurface(surface);
        }

        Assert.Equal(1, lower.Attempts);
        Assert.Equal(1, upper.Attempts);
        Assert.True(lower.IsDrawn);
        Assert.True(upper.IsDrawn);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
        Assert.Contains("left that part out", watch.Shown[0], comparisonType: StringComparison.Ordinal);
        Assert.False(InputFault.StateUnknown);
    }

    [Fact]
    public void AControlThatFailsOnceIsDrawnAgainAfterItIsInvalidated()
    {
        using Watch watch = new(reporting: true);
        using DataSurface surface = new(width: 80, height: 40, pixelFormatId: PixelFormat.Rgb555, palette: null);
        ProbeControl bad = new() { FailuresLeft = 1 };
        ProbeControl good = new();
        WindowManager manager = Frame(bad, good, out ProbeWindow window);
        manager.DrawSurface(surface);
        for (int frame = 0; frame < 4; frame++)
        {
            manager.DrawSurface(surface);
        }

        Assert.Equal(1, bad.Attempts);
        Assert.Equal(0, bad.Completed);
        Assert.True(good.Completed >= 1);
        window.IsDrawn = false;
        manager.DrawSurface(surface);
        Assert.Equal(2, bad.Attempts);
        Assert.Equal(1, bad.Completed);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
        Assert.False(InputFault.StateUnknown);
    }

    [Fact]
    public void AThousandThrowsOfOneKindAreOneLogLineAndOneMessage()
    {
        using Watch watch = new(reporting: true);
        for (int i = 0; i < 1_000; i++)
        {
            try
            {
                throw new InvalidOperationException("same");
            }
            catch (Exception error)
            {
                Assert.Empty(watch.Shown);
                Assert.True(DrawFault.Record(error, itemKind: "Probe"));
            }
        }

        Assert.Equal(1, watch.ErrorCount);
        DrawFault.ShowPending();
        string message = Assert.Single(watch.Shown);
        Assert.Contains("openaow.log", message, comparisonType: StringComparison.Ordinal);
        Assert.False(InputFault.StateUnknown);
    }

    // Scanner.Draw asks for fog picture 0. The highlight helper is the same ImageDraw.Required call
    // DrawMap makes for picture 1. The two places are two records (deviations.md section 130).
    [Fact]
    public void AMissingFogPictureAndAMissingHighlightPictureAreTwoRecords()
    {
        using Watch watch = new(reporting: true);
        using DataSurface surface = new(width: 8, height: 8, pixelFormatId: PixelFormat.Rgb555, palette: null);
        Scanner scanner = new(owner: null!)
        {
            Valid = true,
            Visible = true,
            WinWidth = 8,
            WinHeight = 8,
        };
        LockedSurface locked = default;
        _ = surface.Lock(ref locked);
        try
        {
            scanner.Draw(locked);
        }
        finally
        {
            _ = surface.Unlock();
        }

        try
        {
            MissingHighlightPicture();
        }
        catch (Exception error)
        {
            Assert.True(DrawFault.Record(error, itemKind: nameof(Scanner)));
        }

        string logged = string.Join('\n', values: watch.Texts);
        Assert.Contains("Host error in Scanner InvalidOperationException Scanner.Draw", logged, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Host error in Scanner InvalidOperationException DrawFaultTests.MissingHighlightPicture", logged, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("ImageDraw", logged, comparisonType: StringComparison.Ordinal);
        Assert.Equal(2, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
        Assert.False(InputFault.StateUnknown);
    }

    [Fact]
    public void AFailedBattleEffectNewFrameIsDoneAndTheStateIsUnknown()
    {
        using Watch watch = new(reporting: true);
        BattleEffectSprite effect = new(owner: null)
        {
            EffectType = BattleEffectType.Arrow,
            Path = null!,
        };
        for (int frame = 0; frame < FrameCount; frame++)
        {
            effect.NewFrame(sender: null, e: EventArgs.Empty);
        }

        Assert.True(effect.Done);
        Assert.True(InputFault.StateUnknown);
        Assert.Equal(1, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
    }

    [Fact]
    public void AThrowingMapSpriteIsLeftOutAndTheNextSpriteIsDrawn()
    {
        using Watch watch = new(reporting: true);
        GameMap map = new(owner: null);
        ProbeSprite badStatic = new(fail: true);
        ProbeSprite badDynamic = new(fail: true);
        ProbeSprite good = new(fail: false);
        _ = map.StaticVisibleHexSprite.AddChild(good);
        _ = map.StaticVisibleHexSprite.AddChild(badStatic);
        _ = map.DynamicVisibleHexSprite.AddChild(badDynamic);
        LockedSurface locked = default;
        for (int frame = 0; frame < FrameCount; frame++)
        {
            map.DrawStaticHexSprite(in locked);
            map.DrawDynamicHexSprite(in locked);
        }

        Assert.Equal(FrameCount, badStatic.Shows);
        Assert.Equal(FrameCount, badDynamic.Shows);
        Assert.Equal(FrameCount, good.Shows);
        Assert.Equal(1, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
        Assert.False(InputFault.StateUnknown);
    }

    [Fact]
    public void ATestHostRethrowsALabelDraw()
    {
        using Watch watch = new(reporting: false);
        Label label = new(owner: null!)
        {
            Valid = true,
            Visible = true,
        };
        _ = Assert.ThrowsAny<Exception>(() => label.Draw(default));
        Assert.Empty(watch.Shown);
        Assert.Equal(0, watch.ErrorCount);
    }

    [Fact]
    public void ALabelThatThrowsOnEveryDrawIsOneRecord()
    {
        using Watch watch = new(reporting: true);
        Label label = new(owner: null!)
        {
            Valid = true,
            Visible = true,
        };
        for (int frame = 0; frame < FrameCount; frame++)
        {
            label.Draw(default);
            Assert.Empty(watch.Shown);
        }

        Assert.Equal(1, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
    }

    [Fact]
    public void ADifferentThrowPlaceIsANewRecord()
    {
        using Watch watch = new(reporting: true);
        RecordAt(FailAtThrowHere);
        RecordAt(FailThroughThrowPicture);
        string logged = string.Join('\n', values: watch.Texts);
        Assert.Contains("ThrowHere", logged, comparisonType: StringComparison.Ordinal);
        Assert.Contains("OtherPlace", logged, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("ThrowPicture", logged, comparisonType: StringComparison.Ordinal);
        Assert.Equal(2, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
    }

    [Fact]
    public void TheKeyListStopsAtTheCap()
    {
        using Watch watch = new(reporting: true);
        for (int i = 0; i < DrawFault.KeyCap + 5; i++)
        {
            try
            {
                throw new InvalidOperationException("cap");
            }
            catch (Exception error)
            {
                Assert.True(DrawFault.Record(error, itemKind: "Item" + i.ToString(CultureInfo.InvariantCulture)));
            }
        }

        Assert.Equal(DrawFault.KeyCap, watch.ErrorCount);
        Assert.Contains(watch.Texts, text => text.Contains("Further draw errors are not logged.", comparisonType: StringComparison.Ordinal));
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
    }

    [Fact]
    public void ANewGameClearsTheKeysAndKeepsTheOneMessage()
    {
        using Watch watch = new(reporting: true);
        RecordAt(FailAtThrowHere);
        DrawFault.ResetForGame();
        RecordAt(FailAtThrowHere);
        Assert.Equal(2, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
    }

    [Fact]
    public void AScannerStripFailureDoesNotHoldTheLaterStrips()
    {
        using Watch watch = new(reporting: true);
        using DataSurface surface = new(width: 8, height: 8, pixelFormatId: PixelFormat.Rgb555, palette: null);
        Scanner scanner = new(owner: null!)
        {
            Valid = true,
            Visible = true,
            Aligned = true,
            Sized = true,
            IsDrawn = true,
            MapDrawSteps = 4,
            UpdateStep = 0,
        };
        SetField(scanner, name: "_mapSurface", value: surface);
        SetField(scanner, name: "_objectSurface", value: surface);
        SetField(scanner, name: "_mapWidth", value: 4);
        SetField(scanner, name: "_mapHeight", value: 4);
        for (int frame = 0; frame < 4; frame++)
        {
            scanner.Update();
        }

        Assert.Equal(4, scanner.UpdateStep);
        Assert.Equal(1, watch.ErrorCount);
        DrawFault.ShowPending();
        _ = Assert.Single(watch.Shown);
        Assert.False(InputFault.StateUnknown);
    }

    private static void RecordAt(Action fail)
    {
        try
        {
            fail();
        }
        catch (Exception error)
        {
            Assert.True(DrawFault.Record(error, itemKind: "Probe"));
        }
    }

    private static void FailAtThrowHere() => throw new InvalidOperationException("here");

    private static void FailThroughThrowPicture() => OtherPlace();

    private static void OtherPlace() => ThrowPicture();

    private static void ThrowPicture() => throw new InvalidOperationException("picture");

    private static void MissingHighlightPicture() => _ = ImageDraw.Required(null, index: 1);

    private static WindowManager Frame(ProbeControl bad, ProbeControl good, out ProbeWindow window)
    {
        WindowManager manager = new(owner: null);
        window = new ProbeWindow();
        window.SetOwner(manager);
        window.WinWidth = 80;
        window.WinHeight = 40;
        bad.SetOwner(window);
        bad.WinWidth = 10;
        bad.WinHeight = 10;
        good.SetOwner(window);
        good.WinWidth = 10;
        good.WinHeight = 10;
        Ready(bad);
        Ready(good);
        Ready(window);
        manager.IsDrawn = true;
        Ready(manager);
        return manager;
    }

    private static void Ready(UIComponent component)
    {
        component.Valid = true;
        component.Sized = true;
        component.Aligned = true;
        component.Visible = true;
    }

    private static void SetField(object target, string name, object? value)
    {
        FieldInfo field = target.GetType().GetField(name, bindingAttr: BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(target.GetType().FullName, fieldName: name);
        field.SetValue(target, value);
    }

    private sealed class Watch : IDisposable
    {
        private readonly IDisposable _input = InputFault.IsolateForTests();

        private readonly IDisposable _faults = DrawFault.IsolateForTests();

        private readonly IDisposable _logs;

        private readonly RememberingLogger _logger = new();

        public Watch(bool reporting)
        {
            _logs = RtlHost.IsolateLoggerFactory(new RememberingFactory(_logger));
            DrawFault.Reporting = reporting;
            DrawFault.ShowMessage = Shown.Add;
        }

        public List<string> Shown { get; } = [];

        public IReadOnlyList<string> Texts => _logger.Texts;

        public int ErrorCount => _logger.Errors;

        public void Dispose()
        {
            _logs.Dispose();
            _faults.Dispose();
            _input.Dispose();
        }
    }

    private sealed class ProbeControl : Control
    {
        public ProbeControl() : base(owner: null)
        {
        }

        public int Attempts { get; private set; }

        public int Completed { get; private set; }

        public int FailuresLeft { get; set; }

        public override void Draw(LockedSurface lockedSurface)
        {
            Attempts++;
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("control");
            }

            Completed++;
        }
    }

    private sealed class ProbeWindow : BaseWindow
    {
        public ProbeWindow() : base(owner: null)
        {
        }

        public int Attempts { get; private set; }

        public int FailuresLeft { get; set; }

        public override void Draw(LockedSurface lockedSurface)
        {
            Attempts++;
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("window");
            }
        }
    }

    private sealed class ProbeSprite(bool fail) : HexSprite(owner: null)
    {
        public int Shows { get; private set; }

        public override void Show(int pixelXSurface, int pixelYSurface, in LockedSurface lockedSurface)
        {
            Shows++;
            if (fail)
            {
                throw new InvalidOperationException("sprite");
            }
        }
    }

    private sealed class RememberingLogger : ILogger
    {
        public List<string> Texts { get; } = [];

        public int Errors { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            string text = formatter(state, exception);
            Texts.Add(text);
            if (logLevel == LogLevel.Error && exception is not null)
            {
                Errors++;
            }
        }
    }

    private sealed class RememberingFactory(RememberingLogger logger) : ILoggerFactory
    {
        public ILogger CreateLogger(string categoryName) => logger;

        public void AddProvider(ILoggerProvider provider)
        {
        }

        public void Dispose()
        {
        }
    }
}
