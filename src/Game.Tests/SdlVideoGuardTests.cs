using System.Diagnostics;
using Aow.Platform;

namespace Aow.Game.Tests;

/// <summary>
/// The SDL start guard fails a video start off the child entry thread, and it fails every audio
/// open. These tests run in the parent test host, so none of them is the recorded child thread.
/// </summary>
public sealed class SdlVideoGuardTests
{
    [Fact]
    public void AParentCallToTheChildMainFailsAtTheGuard()
    {
        TextWriter previous = Console.Out;
        StringWriter writer = new();
        Console.SetOut(writer);
        try
        {
            int code = SdlWindowTestHost.Main(
            [
                "--sdl-window-test",
                "Aow.Game.Tests.MissingWindowTest",
                "Missing",
            ]);
            Assert.Equal(1, code);
            string text = writer.ToString();
            Assert.Contains("reached SDL video", text, comparisonType: StringComparison.Ordinal);
            Assert.Contains("Use [SdlWindowFact]", text, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(previous);
        }
    }

    [Fact]
    public void AnEnvironmentVariableDoesNotPassTheGuard()
    {
        string? previous = Environment.GetEnvironmentVariable(SdlDisplayHost.WindowTestProcessVariable);
        try
        {
            Environment.SetEnvironmentVariable(SdlDisplayHost.WindowTestProcessVariable, value: "parent");
            InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
                () => SdlTestStartGuard.Guard!.Invoke(SdlSubsystemStart.Video));
            Assert.Contains("reached SDL video", exception.Message, comparisonType: StringComparison.Ordinal);
            Assert.Contains(nameof(AnEnvironmentVariableDoesNotPassTheGuard), exception.Message, comparisonType: StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SdlDisplayHost.WindowTestProcessVariable, value: previous);
        }
    }

    [Fact]
    public void AClearAndASecondInstallAreRefused()
    {
        InvalidOperationException clear = Assert.Throws<InvalidOperationException>(() => SdlTestStartGuard.Install(null!));
        Assert.Contains("clear", clear.Message, comparisonType: StringComparison.Ordinal);
        InvalidOperationException second = Assert.Throws<InvalidOperationException>(() => SdlTestStartGuard.Install(static _ => { }));
        Assert.Contains("one install", second.Message, comparisonType: StringComparison.Ordinal);
        InvalidOperationException stillGuarded = Assert.Throws<InvalidOperationException>(
            () => SdlTestStartGuard.Guard!.Invoke(SdlSubsystemStart.Video));
        Assert.Contains("Use [SdlWindowFact]", stillGuarded.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void TheAudioConstructorIsRefused()
    {
        using AudioMixer mixer = new();
        NotSupportedException exception = Assert.Throws<NotSupportedException>(
            () => new SdlAudioOutput(mixer, settings: default, muted: true));
        Assert.Contains("audio", exception.Message, comparisonType: StringComparison.OrdinalIgnoreCase);
        Assert.Contains(nameof(TheAudioConstructorIsRefused), exception.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAsyncStateMachineNamesTheTest()
    {
        // Yield returns from this method. The continuation is only the state machine MoveNext,
        // which is the async shape a routed window test has after it yields.
        await Task.Yield();
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => SdlTestStartGuard.Guard!.Invoke(SdlSubsystemStart.Video));
        Assert.Contains(nameof(AnAsyncStateMachineNamesTheTest), exception.Message, comparisonType: StringComparison.Ordinal);
        Assert.DoesNotContain("an unknown test", exception.Message, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecondEntryRecordThrows()
    {
        string assembly = typeof(SdlWindowTestHost).Assembly.Location;
        Assert.NotEqual(0, assembly.Length);
        ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(assembly);
        start.ArgumentList.Add("--record-entry-twice");
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("The entry-record child did not start.");
        Task<string> outputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> errorTask = process.StandardError.ReadToEndAsync();
        Assert.True(process.WaitForExit(30_000));
        string output = await outputTask;
        string error = await errorTask;
        Assert.Equal(0, process.ExitCode);
        Assert.Contains("The child entry thread is already recorded.", output + error, comparisonType: StringComparison.Ordinal);
    }

    [Fact]
    public void AStartWithNoTestOnTheStackNamesTheThread()
    {
        InvalidOperationException? found = null;
        int threadId = 0;
        Thread thread = new(() =>
        {
            threadId = Environment.CurrentManagedThreadId;
            try
            {
                SdlTestStartGuard.Guard!.Invoke(SdlSubsystemStart.Video);
            }
            catch (InvalidOperationException exception)
            {
                found = exception;
            }
        });
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        Assert.NotNull(found);
        string message = found.Message;
        Assert.Contains("an unknown test", message, comparisonType: StringComparison.Ordinal);
        // The parent does not record a Windows main thread, so the sentence says that thread is
        // not known. Linux and macOS read the fact from the operating system, and this fresh
        // thread is not the main thread.
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains($"Thread {threadId}. The main thread is not known on Windows.", message, comparisonType: StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains($"Thread {threadId} is not the process main thread", message, comparisonType: StringComparison.Ordinal);
        }

        Assert.Contains($"Process {Environment.ProcessId}", message, comparisonType: StringComparison.Ordinal);
        Assert.Contains("Use [SdlWindowFact]", message, comparisonType: StringComparison.Ordinal);
    }
}
