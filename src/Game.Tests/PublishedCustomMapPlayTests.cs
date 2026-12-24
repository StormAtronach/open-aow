using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aow.Headless;

namespace Aow.Game.Tests;

[CollectionDefinition("Published custom maps", DisableParallelization = true)]
public sealed class PublishedCustomMapCollection
{
}

/// <summary>
/// Every published map starts with its seats as stored and the AI plays every human seat
/// through --cpu-humans. PlayerType stays human. The seed is HostRequest.ShippedSeed.
/// Invariant checks stay on. PlayTurns is 1. The class fixture starts all sixteen children
/// when the class starts, at most five at a time, and each row waits for its own child.
/// The 2026-12-19 probe played Athendore,
/// the map with the most army placements, for one turn in 36 seconds on Windows.
/// The Linux run recorded in done-linux.log played each map in 45 seconds to 1 minute
/// 25 seconds, about 17 minutes for the sixteen maps. Round trip took 14 seconds to
/// 1 minute 17 seconds. Draw took 12 seconds to 1 minute 8 seconds. Hearwood took
/// 1 minute 4 seconds to play, 1 minute 6 seconds to round-trip and 1 minute 7 seconds
/// to draw. An Uneasy Silence is accepted when dropped_objects holds exactly one unit,
/// resource 64 (issue 595). The host records that finished run as partial-load.
/// Any other drop fails the test. The failure text names the issue.
/// The round trip and the draw each load the map on their own. They do not share a session.
/// </summary>
[Collection("Published custom maps")]
public sealed class PublishedCustomMapPlayTests : IClassFixture<PublishedMapInstallGuard>, IClassFixture<PublishedCustomMapPlayTests.PlayStart>
{
    // One turn. Athendore took 36 seconds on Windows and 1 minute 25 seconds on Linux.
    private const int PlayTurns = 1;

    // Linux play reached 1 minute 25 seconds. A map that stays up past five minutes is stopped and named.
    private static readonly TimeSpan s_mapLimit = TimeSpan.FromMinutes(5);

    private readonly PlayStart _play;

    public PublishedCustomMapPlayTests(PublishedMapInstallGuard guard, PlayStart play)
    {
        _ = guard;
        _play = play;
    }

    public static IEnumerable<object[]> Maps()
    {
        foreach (string name in TestData.PublishedMapNames)
        {
            yield return new object[] { name };
        }
    }

    [InstalledManifestTheory]
    [MemberData(nameof(Maps))]
    public void PlaysWithEverySeatDrivenByTheAi(string mapName)
    {
        List<string> problems = _play.Wait(mapName);
        Assert.True(problems.Count == 0, userMessage: string.Join(Environment.NewLine, values: problems));
    }

    /// <summary>
    /// Starts every published map as the class starts. Five children run at a time.
    /// Each row waits for the child it names. A child that stays up past five minutes is stopped.
    /// </summary>
    public sealed class PlayStart : IDisposable
    {
        private const int ParallelChildren = 5;

        private readonly Dictionary<string, PlayChild> _runs = [with(StringComparer.Ordinal)];

        private readonly Lock _startGate = new();

        private SemaphoreSlim? _gate;

        private bool _started;

        public List<string> Wait(string mapName)
        {
            Start();
            return _runs.TryGetValue(mapName, out PlayChild? child)
                ? child.Task.GetAwaiter().GetResult()
                : [$"{mapName} was not started."];
        }

        public void Dispose()
        {
            foreach (PlayChild child in _runs.Values)
            {
                try
                {
                    _ = child.Task.GetAwaiter().GetResult();
                }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    // The row already reported the failure. Cleanup still deletes the other directories.
                }

                try
                {
                    Directory.Delete(child.Output, recursive: true);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                }
            }

            _gate?.Dispose();
        }

        // The first row starts every map. The install guard has already taken its snapshot,
        // because the test method runs after both class fixtures are constructed.
        private void Start()
        {
            lock (_startGate)
            {
                if (_started)
                {
                    return;
                }

                _started = true;
                if (InstalledManifestGate.Missing(InstalledSave.ConfiguredRoot, playedSave: false) is not null)
                {
                    return;
                }

                string dll = typeof(Program).Assembly.Location;
                _gate = new SemaphoreSlim(ParallelChildren, maxCount: ParallelChildren);
                SemaphoreSlim gate = _gate;
                foreach (string name in TestData.PublishedMapNames)
                {
                    string output = Directory.CreateTempSubdirectory("openaow-published-play-").FullName;
                    _runs[name] = new PlayChild(output, task: Task.Run(async () =>
                    {
                        await gate.WaitAsync().ConfigureAwait(false);
                        try
                        {
                            List<string> problems = [];
                            Run(dll, mapName: name, output: output, problems: problems);
                            return problems;
                        }
                        finally
                        {
                            _ = gate.Release();
                        }
                    }));
                }
            }
        }

        private sealed class PlayChild(string output, Task<List<string>> task)
        {
            public string Output { get; } = output;

            public Task<List<string>> Task { get; } = task;
        }
    }

    private static void Run(string dll, string mapName, string output, List<string> problems)
    {
        ProcessStartInfo start = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(dll) ?? Environment.CurrentDirectory,
        };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add("--load");
        start.ArgumentList.Add(TestData.RequireMap(mapName));
        start.ArgumentList.Add("--out");
        start.ArgumentList.Add(output);
        start.ArgumentList.Add("--game-root");
        start.ArgumentList.Add(InstalledSave.Root);
        start.ArgumentList.Add("--seed");
        start.ArgumentList.Add(HostRequest.ShippedSeed.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add("--turns");
        start.ArgumentList.Add(PlayTurns.ToString(CultureInfo.InvariantCulture));
        start.ArgumentList.Add("--cpu-humans");
        using Process process = new() { StartInfo = start };
        StringBuilder outputText = new();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                AppendBounded(outputText, line: e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                AppendBounded(outputText, line: e.Data);
            }
        };
        Assert.True(process.Start(), userMessage: $"{mapName} did not start.");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (!process.WaitForExit(s_mapLimit))
        {
            process.Kill(entireProcessTree: true);
            _ = process.WaitForExit(milliseconds: 15_000);
            problems.Add($"{mapName} timed out after {s_mapLimit.TotalMinutes.ToString("0", provider: CultureInfo.InvariantCulture)} minutes.");
            problems.Add(outputText.ToString());
            return;
        }

        process.WaitForExit();
        RequireRun(mapName, exitCode: process.ExitCode, outputDirectory: output, tail: outputText.ToString(), problems: problems);
    }

    private static void RequireRun(string mapName, int exitCode, string outputDirectory, string tail, List<string> problems)
    {
        if (exitCode != 0 && !(PublishedMapUnitGap.IsMap(mapName) && exitCode == 1))
        {
            problems.Add($"{mapName} exited {exitCode.ToString(CultureInfo.InvariantCulture)}.");
        }

        string runPath = Path.Combine(outputDirectory, "run.json");
        if (!File.Exists(runPath))
        {
            problems.Add($"{mapName} wrote no run.json.");
            problems.Add(tail);
            return;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(runPath));
        JsonElement root = document.RootElement;
        RequireFlag(problems, mapName: mapName, root: root, property: "cpu_humans");
        RequireFlag(problems, mapName: mapName, root: root, property: "complete");
        if (root.TryGetProperty("error", out JsonElement error) && error.ValueKind != JsonValueKind.Null)
        {
            problems.Add($"{mapName} error: {Trim(error.ToString())}");
        }

        RequireEmpty(problems, mapName: mapName, root: root, property: "invariant_violations");
        RequireEmpty(problems, mapName: mapName, root: root, property: "gameplay_exceptions");
        RequireEmpty(problems, mapName: mapName, root: root, property: "reached_todos");
        if (PublishedMapUnitGap.IsMap(mapName))
        {
            PublishedMapUnitGap.RequirePlayRecord(problems, mapName: mapName, dropped: root.TryGetProperty("dropped_objects", out JsonElement dropped) ? dropped : default);
        }
        else
        {
            RequireEmpty(problems, mapName: mapName, root: root, property: "dropped_objects");
        }

        RequireEmpty(problems, mapName: mapName, root: root, property: "debug_failures");
        if (!root.TryGetProperty("invariant_checks", out JsonElement checks)
            || !checks.TryGetProperty("enabled", out JsonElement enabled)
            || enabled.ValueKind != JsonValueKind.True)
        {
            problems.Add($"{mapName} invariant checks are off.");
        }

        // A finished turn loop that dropped a child is partial-load. An Uneasy Silence drops one
        // unit, so that is its outcome. Every other map loads clean and is played.
        string expectedOutcome = PublishedMapUnitGap.IsMap(mapName) ? RunOutcome.PartialLoad : RunOutcome.Played;
        if (!root.TryGetProperty("outcome", out JsonElement outcome) || outcome.GetString() != expectedOutcome)
        {
            problems.Add($"{mapName} outcome is {expectedOutcome} and the record says {outcome}.");
        }

        if (!root.TryGetProperty("requested_turns", out JsonElement turns) || turns.GetInt32() != PlayTurns)
        {
            problems.Add($"{mapName} requested_turns is not {PlayTurns.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (!root.TryGetProperty("seed", out JsonElement seed) || seed.GetInt32() != HostRequest.ShippedSeed)
        {
            problems.Add($"{mapName} seed is not {HostRequest.ShippedSeed.ToString(CultureInfo.InvariantCulture)}.");
        }

        if (problems.Count > 0)
        {
            problems.Add(tail);
        }
    }

    private static void RequireFlag(List<string> problems, string mapName, JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.True)
        {
            problems.Add($"{mapName} {property} is not true.");
        }
    }

    private static void RequireEmpty(List<string> problems, string mapName, JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 0)
        {
            problems.Add($"{mapName} {property} is not empty.");
        }
    }

    private static void AppendBounded(StringBuilder text, string line)
    {
        _ = text.AppendLine(line);
        if (text.Length > 12_000)
        {
            _ = text.Remove(startIndex: 0, length: text.Length - 8_000);
        }
    }

    private static string Trim(string text)
        => text.Length <= 2_000 ? text : text[..2_000];
}
