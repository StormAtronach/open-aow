using Aow.Game.Host;
using Aow.Headless;

namespace Aow.Game.Tests;

public sealed class HeadlessReview533Tests
{
    [Fact]
    public void CampaignDaySavesBlockOutputReuse()
    {
        string output = Path.Combine(Path.GetTempPath(), $"open-aow-headless-output-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(output);
        try
        {
            File.WriteAllText(Path.Combine(output, "day-01.acg"), contents: "campaign");
            IOException error = Assert.Throws<IOException>(() => Program.CheckOutput(output));
            Assert.Equal("output already contains day saves", error.Message);
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [Fact]
    public void FinalCleanupClearsEveryTurnHook()
    {
        try
        {
            HeadlessHooks.AfterNewDay = static _ => { };
            HeadlessHooks.Tactical = true;
            HeadlessHooks.TacticalBattles = 3;

            Program.ResetHooks();

            Assert.Null(HeadlessHooks.AfterNewDay);
            Assert.False(HeadlessHooks.Tactical);
            Assert.Equal(0, HeadlessHooks.TacticalBattles);
        }
        finally
        {
            HeadlessHooks.AfterNewDay = null;
            HeadlessHooks.Tactical = false;
            HeadlessHooks.TacticalBattles = 0;
        }
    }

    [Fact]
    public void CanonicalInputPathsUseCaseSensitiveComparison()
        => Assert.False(RunFiles.SameCanonicalInput("Save.asg", "save.asg"));

    [Fact]
    public async Task FirstChanceDiagnosticsAllowConcurrentWritersAndReaders()
    {
        FirstChanceExceptionDiagnostics diagnostics = new();
        const int count = 2_000;
        using Barrier barrier = new(3);
        Exception? failure = null;
        Task writer = Task.Run(() => Run(() =>
        {
            barrier.SignalAndWait();
            for (int i = 0; i < count; i++)
            {
                _ = diagnostics.Add($"error-{i:D4}", gameplay: true, notImplemented: true);
            }
        }));
        Task reader = Task.Run(() => Run(() =>
        {
            barrier.SignalAndWait();
            for (int i = 0; i < count; i++)
            {
                _ = diagnostics.Todos;
                _ = diagnostics.RuntimeErrors;
            }
        }));
        barrier.SignalAndWait();
        await Task.WhenAll(writer, reader);

        Assert.Null(failure);
        Assert.Equal(count, diagnostics.TodoCount);
        return;

        void Run(Action body)
        {
            try
            {
                body();
            }
            catch (Exception error)
            {
                failure = error;
            }
        }
    }

    [Fact]
    public void HeadlessClipboardKeepsTextInMemory()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"open-aow-headless-clipboard-{Guid.NewGuid():N}");
        string root = Path.Combine(directory, "game");
        string output = Path.Combine(directory, "out");
        _ = Directory.CreateDirectory(root);
        _ = Directory.CreateDirectory(output);
        try
        {
            HeadlessHost host = new(root, output, settings: null);
            MemoryClipboard clipboard = Assert.IsType<MemoryClipboard>(host.Clipboard);
            clipboard.Text = "pasted text";

            Assert.Equal("pasted text", host.Clipboard.Text);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
