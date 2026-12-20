using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aow.Headless;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

/// <summary>
/// Issue 577: the handover of a play by email turn to the next human seat, played through in the
/// headless host. Each run loads the oracle's two-seat turn file as the local seat, ends the seat's
/// turn, and presses a button of the send dialog for the next seat
/// (TPBEMPlayerControl.SendEmailGameCallBack, PlayerC.PAS:938). Exit (mode 2) ends the game.
/// Manual (mode 1) saves the next seat's turn file to EmailOut and ends the game, and the next seat
/// then loads that file. Automated (mode 0) needs the SMTP service the port does not have, so the
/// game says so and asks again in mode 1, as after a failed send.
/// </summary>
public sealed class PbemSendHostTests(ITestOutputHelper output)
{
    private const string GameName = "oracle-pbem";

    // The text of SmtpSender.NotAvailableText, as the host's dialog log records it.
    private const string SmtpNotAvailableText = "Sending games by e-mail (SMTP) is not available in this version.";

    private static readonly TimeSpan s_runLimit = TimeSpan.FromMinutes(10);

    [PbemTurnFact]
    public void ExitEndsTheGameAfterTheHandover()
    {
        string folder = NewFolder("exit");
        JsonElement pbem = Run(folder, send: "exit");

        Assert.Equal("exit", pbem.GetProperty("send").GetString());
        Assert.True(pbem.GetProperty("exited").GetBoolean());
        AssertHandedToTheOtherSeat(pbem);
        Assert.False(Directory.Exists(Path.Combine(folder, "EmailOut")));
        Delete(folder);
    }

    [PbemTurnFact]
    public void ManualSaveWritesTheNextSeatsTurnFileToEmailOutAndTheNextSeatLoadsIt()
    {
        string folder = NewFolder("manual");
        JsonElement pbem = Run(folder, send: "manual");

        Assert.Equal("manual", pbem.GetProperty("send").GetString());
        Assert.True(pbem.GetProperty("exited").GetBoolean());
        AssertHandedToTheOtherSeat(pbem);
        string manualFile = pbem.GetProperty("manual_file").GetString() ?? "";
        Assert.EndsWith($"EmailOut\\{GameName}.asg", manualFile, comparisonType: StringComparison.OrdinalIgnoreCase);
        string written = Path.Combine(folder, "EmailOut", $"{GameName}.asg");
        Assert.True(File.Exists(written), userMessage: $"no turn file at {written}");
        Assert.Contains(Dialogs(folder), text => text == "Game successfully saved.");
        // The game message names the file where the player finds it to attach it: the host path
        // in the user directory, which is the run folder here (platform.md section 9).
        List<string?> messages = [.. pbem.GetProperty("messages").EnumerateArray().Select(static message => message.GetString())];
        Assert.Contains($"{written} saved", collection: messages);

        // The next seat receives the file and plays its turn from it.
        string next = NewFolder("manual-next");
        JsonElement nextPbem = Run(next, send: null, turnFile: written);
        Assert.Equal(pbem.GetProperty("handoff_player").GetInt32(), nextPbem.GetProperty("seat").GetInt32());
        Assert.True(nextPbem.GetProperty("handed_off").GetBoolean());
        Delete(next);
        Delete(folder);
    }

    [PbemTurnFact]
    public void AutomatedSendSaysSmtpIsMissingAndAsksAgainForAManualSend()
    {
        string folder = NewFolder("automated");
        JsonElement pbem = Run(folder, send: "automated");

        Assert.Equal("automated", pbem.GetProperty("send").GetString());
        Assert.False(pbem.GetProperty("exited").GetBoolean());
        AssertHandedToTheOtherSeat(pbem);
        Assert.Equal(1, pbem.GetProperty("retry_mode").GetInt32());
        Assert.Contains(Dialogs(folder), text => text == SmtpNotAvailableText);
        Delete(folder);
    }

    private static void AssertHandedToTheOtherSeat(JsonElement pbem)
    {
        int seat = pbem.GetProperty("seat").GetInt32();
        int next = pbem.GetProperty("handoff_player").GetInt32();
        Assert.NotEqual(seat, next);
        Assert.InRange(next, 1, 2);
    }

    private static string NewFolder(string name) => Directory.CreateTempSubdirectory($"openaow-pbem-{name}-").FullName;

    private void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"run folder stayed {folder} ({error.GetType().Name})");
        }
    }

    private static List<string> Dialogs(string folder)
        => [.. File.ReadAllLines(Path.Combine(folder, "dialogs.jsonl"))
            .Where(static line => line.Length != 0)
            .Select(static line => (JsonDocument.Parse(line).RootElement.GetProperty("Text").GetString() ?? "").TrimEnd('\r', '\n'))];

    // One host process on a turn file, set up as a seat's first turn of a PBEM chain: the file in
    // the run's EmailIn, no email game list yet, and the serial number value that says so.
    private JsonElement Run(string folder, string? send, string? turnFile = null)
    {
        string root = ConfiguredPaths.RequireConfiguredFullGameRoot();
        string emailIn = Path.Combine(folder, "EmailIn");
        _ = Directory.CreateDirectory(emailIn);
        string turn = Path.Combine(emailIn, $"{GameName}.asg");
        File.Copy(turnFile ?? PbemTurnFactAttribute.TurnFile, destFileName: turn);
        File.WriteAllBytes(Path.Combine(emailIn, "egames.pfs"), bytes: Encoding.ASCII.GetBytes("OpenAoW oracle: this seat has no email game list yet.\n"));
        string settings = Path.Combine(folder, "settings.json");
        File.WriteAllText(settings, contents: "{\"General/Serial number\": \"none\"}\n");

        string dll = typeof(Program).Assembly.Location;
        ProcessStartInfo startInfo = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(dll) ?? Environment.CurrentDirectory,
        };
        foreach (string argument in new[]
        {
            dll, "--load", turn, "--out", folder, "--settings", settings, "--game-root", root,
            "--seed", HostRequest.ShippedSeed.ToString(CultureInfo.InvariantCulture), "--turns", "0", "--pbem",
        })
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (send is not null)
        {
            startInfo.ArgumentList.Add("--pbem-send");
            startInfo.ArgumentList.Add(send);
        }

        output.WriteLine($"run folder {folder}");
        StringBuilder log = new();
        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("The host process did not start.");
        process.OutputDataReceived += (_, args) => Append(log, line: args.Data);
        process.ErrorDataReceived += (_, args) => Append(log, line: args.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(s_runLimit))
        {
            process.Kill(entireProcessTree: true);
            _ = process.WaitForExit(TimeSpan.FromSeconds(15));
            Assert.Fail($"The host ran longer than {s_runLimit}.\n{Tail(log)}");
        }

        process.WaitForExit();
        string runFile = Path.Combine(folder, "run.json");
        Assert.True(File.Exists(runFile), userMessage: $"no run.json, exit {process.ExitCode}\n{Tail(log)}");
        JsonElement run = JsonDocument.Parse(File.ReadAllText(runFile)).RootElement;
        string error = run.GetProperty("error").ValueKind == JsonValueKind.Null ? "" : run.GetProperty("error").GetString() ?? "";
        output.WriteLine($"exit {process.ExitCode}, complete {run.GetProperty("complete")}, error {error}");
        Assert.True(process.ExitCode == 0 && error.Length == 0, userMessage: $"exit {process.ExitCode}: {error}\n{Tail(log)}");
        Assert.True(run.GetProperty("complete").GetBoolean());
        Assert.Equal(0, run.GetProperty("reached_todos").GetArrayLength());
        Assert.Equal(0, run.GetProperty("gameplay_exceptions").GetArrayLength());
        return run.GetProperty("pbem");
    }

    private static void Append(StringBuilder log, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (log)
        {
            _ = log.AppendLine(line);
        }
    }

    private static string Tail(StringBuilder log)
    {
        lock (log)
        {
            string text = log.ToString();
            return text.Length <= 4_000 ? text : text[^4_000..];
        }
    }

    /// <summary>Runs where the installed game and the oracle's PBEM turn file are present.</summary>
    public sealed class PbemTurnFactAttribute : FactAttribute
    {
        public static string TurnFile => Path.Combine(ConfiguredPaths.ConfiguredOracleRoot ?? "", "inputs", "pbem.asg");

        public PbemTurnFactAttribute()
        {
            if (ConfiguredPaths.ConfiguredFullGameRoot is null)
            {
                Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
            }
            else if (!File.Exists(TurnFile))
            {
                Skip = $"The oracle's PBEM turn file is absent: {TurnFile}. Set {ConfiguredPaths.OracleRootVariable}.";
            }
        }
    }
}
