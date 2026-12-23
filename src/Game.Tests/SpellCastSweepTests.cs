using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Aow.Headless;
using Xunit.Abstractions;

namespace Aow.Game.Tests;

// Every registered spell is cast in a child process. A hang is killed through the held process and the sweep continues.
// The child loads Scenario/Custom/Mountain Clash.hsm from the installed game. The host makes every seat except the independent player CPU type 1, turn based, on the shipped seed.
public sealed class SpellCastSweepTests(ITestOutputHelper output)
{
    // Wide of the measured casts. A loaded machine stays inside this bound. The report states the measured maximum.
    private static readonly TimeSpan s_spellLimit = TimeSpan.FromSeconds(120);

    // Map load and the token settle before the first cast. The per-spell limit starts at the start line.
    private static readonly TimeSpan s_startupLimit = TimeSpan.FromMinutes(5);

    // After the done line the child still writes run.json. A child that stays up past this is a problem.
    private static readonly TimeSpan s_shutdownGrace = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan s_killWait = TimeSpan.FromSeconds(15);

    // A spell with no fixture target is named here with the reason. The list is empty: every listed spell has a target.
    private static readonly Dictionary<string, string> s_noTargetReasons = [];

    // A spell whose effect this host cannot reach is named here with the reason. The list is empty.
    // Ooze places its sprite on the ranged token once the effect reports done, and that sprite is part of the digest.
    private static readonly Dictionary<string, string> s_unseenEffectReasons = [];

    // A flooding hang writes faster than this list can grow. The head keeps the cast start and the tail keeps the hung line.
    private const int StoredHeadCount = 2_000;

    private const int StoredTailCount = 2_000;

    [SpellSweepFact]
    public void EveryRegisteredSpellCastsThroughThePlayerPath()
    {
        string root = ConfiguredPaths.ConfiguredFullGameRoot ?? "";
        string save = MountainClashPath(root);
        string dll = typeof(Program).Assembly.Location;
        string folder = Directory.CreateTempSubdirectory("openaow-spell-sweep-").FullName;
        output.WriteLine($"sweep folder {folder}");
        List<string> lines = [];
        List<string> problems = [];
        Stopwatch sweepWatch = Stopwatch.StartNew();
        int nextIndex = 0;
        bool done = false;
        while (!done)
        {
            RunChild(
                dll,
                root: root,
                save: save,
                folder: folder,
                fromIndex: nextIndex,
                lines: lines,
                problems: problems,
                nextIndex: ref nextIndex,
                done: ref done);
        }

        sweepWatch.Stop();
        RequireCompletion(lines, problems: problems);
        RequireListedEffects(lines, problems: problems);
        RequireOozePlaced(lines, problems: problems);
        RequireNoInvalidRandom(lines, problems: problems);
        WriteSummary(lines, elapsed: sweepWatch.Elapsed);
        Assert.True(problems.Count == 0, userMessage: string.Join(Environment.NewLine, values: problems));
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"sweep folder stayed {folder} ({error.GetType().Name})");
        }
    }

    // Player and battle AI both cast Terror in a tactical battle. The panicked units are the eligible ones, and a success shows the Hit pose.
    [SpellSweepFact]
    public void TerrorPanicsTheRightUnitsForThePlayerAndTheBattleAi()
    {
        string root = ConfiguredPaths.ConfiguredFullGameRoot ?? "";
        string save = MountainClashPath(root);
        string dll = typeof(Program).Assembly.Location;
        string folder = Directory.CreateTempSubdirectory("openaow-terror-check-").FullName;
        output.WriteLine($"terror folder {folder}");
        ProcessStartInfo startInfo = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(dll) ?? Environment.CurrentDirectory,
        };
        startInfo.ArgumentList.Add(dll);
        startInfo.ArgumentList.Add("--terror-check");
        startInfo.ArgumentList.Add("--load");
        startInfo.ArgumentList.Add(save);
        startInfo.ArgumentList.Add("--out");
        startInfo.ArgumentList.Add(folder);
        startInfo.ArgumentList.Add("--game-root");
        startInfo.ArgumentList.Add(root);
        startInfo.ArgumentList.Add("--seed");
        startInfo.ArgumentList.Add(HostRequest.ShippedSeed.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("--turns");
        startInfo.ArgumentList.Add("0");
        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("The terror check process did not start.");
        output.WriteLine($"child {process.Id.ToString(CultureInfo.InvariantCulture)}");
        List<string> lines = [];
        object gate = new();
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is null)
            {
                return;
            }

            lock (gate)
            {
                lines.Add(args.Data);
            }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is null)
            {
                return;
            }

            lock (gate)
            {
                lines.Add("STDERR: " + args.Data);
            }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        bool exited = process.WaitForExit(milliseconds: (int)s_startupLimit.TotalMilliseconds);
        if (!exited && !TryStop(process))
        {
            Assert.Fail($"kill failed child {process.Id.ToString(CultureInfo.InvariantCulture)}");
        }

        if (!exited)
        {
            Assert.Fail("the terror check passed the startup limit");
        }

        process.WaitForExit();
        foreach (string line in lines)
        {
            if (line.StartsWith("SPELL-SWEEP: terror ", comparisonType: StringComparison.Ordinal) || line.StartsWith("STDERR:", comparisonType: StringComparison.Ordinal))
            {
                output.WriteLine(line);
            }
        }

        Assert.Equal(0, process.ExitCode);
        Assert.DoesNotContain(lines, static line => line.StartsWith("SPELL-SWEEP: terror throw ", comparisonType: StringComparison.Ordinal));
        AssertTerrorSeat(lines, seat: "player");
        AssertTerrorSeat(lines, seat: "ai");
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            output.WriteLine($"terror folder stayed {folder} ({error.GetType().Name})");
        }
    }

    private static void AssertTerrorSeat(List<string> lines, string seat)
    {
        string? found = null;
        foreach (string line in lines)
        {
            if (line.StartsWith($"SPELL-SWEEP: terror seat={seat} ", comparisonType: StringComparison.Ordinal))
            {
                found = line;
                break;
            }
        }

        if (found is not string terrorLine)
        {
            Assert.Fail($"no terror line for {seat}");
            return;
        }

        Assert.Contains(" eligible=yes", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" hit=yes", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" fearless=no", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" death=no", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" machine=no", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" already=yes", terrorLine, comparisonType: StringComparison.Ordinal);
        Assert.Contains(" already-hit=no", terrorLine, comparisonType: StringComparison.Ordinal);
    }

    private void RunChild(
        string dll,
        string root,
        string save,
        string folder,
        int fromIndex,
        List<string> lines,
        List<string> problems,
        ref int nextIndex,
        ref bool done)
    {
        // A local function cannot assign a ref parameter, so resumeAt is the copy Accept writes and each return copies it back.
        int resumeAt = nextIndex;
        ProcessStartInfo startInfo = new("dotnet")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(dll) ?? Environment.CurrentDirectory,
        };
        startInfo.ArgumentList.Add(dll);
        startInfo.ArgumentList.Add("--spell-sweep");
        startInfo.ArgumentList.Add("--load");
        startInfo.ArgumentList.Add(save);
        // A killed child can leave a day save behind. The next child gets a fresh folder, because the host refuses an output that already holds one.
        string childFolder = Path.Combine(folder, "from-" + fromIndex.ToString(CultureInfo.InvariantCulture));
        _ = Directory.CreateDirectory(childFolder);
        startInfo.ArgumentList.Add("--out");
        startInfo.ArgumentList.Add(childFolder);
        startInfo.ArgumentList.Add("--game-root");
        startInfo.ArgumentList.Add(root);
        startInfo.ArgumentList.Add("--seed");
        startInfo.ArgumentList.Add(HostRequest.ShippedSeed.ToString(CultureInfo.InvariantCulture));
        startInfo.ArgumentList.Add("--turns");
        startInfo.ArgumentList.Add("0");
        if (fromIndex > 0)
        {
            startInfo.ArgumentList.Add("--spell-from");
            startInfo.ArgumentList.Add(fromIndex.ToString(CultureInfo.InvariantCulture));
        }

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException("The spell sweep process did not start.");
        output.WriteLine($"child {process.Id.ToString(CultureInfo.InvariantCulture)} from {fromIndex.ToString(CultureInfo.InvariantCulture)}");
        object gate = new();
        Queue<string> pending = new();
        process.OutputDataReceived += (_, args) =>
        {
            if (args.Data is null)
            {
                return;
            }

            lock (gate)
            {
                pending.Enqueue(args.Data);
            }
        };
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is null)
            {
                return;
            }

            lock (gate)
            {
                pending.Enqueue("STDERR: " + args.Data);
            }
        };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        Stopwatch limitWatch = Stopwatch.StartNew();
        TimeSpan limit = s_startupLimit;
        int? activeIndex = null;
        string activeName = "";
        int lastIndex = -1;
        string lastName = "";
        bool childDone = false;
        bool readersFlushed = false;
        bool sweepDone = false;
        bool restartAtNext = false;
        while (!childDone)
        {
            // The limit is checked on every pass. A cast that keeps the queue full still dies at the limit.
            if (limitWatch.Elapsed > limit)
            {
                if (!TryStop(process))
                {
                    problems.Add($"kill failed child {process.Id.ToString(CultureInfo.InvariantCulture)} index {(activeIndex is int hungIndex ? hungIndex : -1).ToString(CultureInfo.InvariantCulture)} name {activeName}");
                }

                if (activeIndex is int hung)
                {
                    string hungLine = $"hung index={hung.ToString(CultureInfo.InvariantCulture)} name={activeName}";
                    StoreLine(lines, line: "SPELL-SWEEP: " + hungLine);
                    output.WriteLine(hungLine);
                    problems.Add(hungLine);
                    resumeAt = hung + 1;
                    nextIndex = resumeAt;
                    return;
                }

                problems.Add($"the child {process.Id.ToString(CultureInfo.InvariantCulture)} produced no cast before the startup limit");
                done = true;
                return;
            }

            string? line = null;
            lock (gate)
            {
                if (pending.Count > 0)
                {
                    line = pending.Dequeue();
                }
            }

            if (line is null)
            {
                if (process.HasExited)
                {
                    if (!readersFlushed)
                    {
                        process.WaitForExit();
                        readersFlushed = true;
                        continue;
                    }

                    lock (gate)
                    {
                        if (pending.Count > 0)
                        {
                            continue;
                        }
                    }

                    if (activeIndex is int unfinished)
                    {
                        problems.Add($"throw {unfinished.ToString(CultureInfo.InvariantCulture)} {activeName}: the child exited {process.ExitCode.ToString(CultureInfo.InvariantCulture)}");
                        resumeAt = unfinished + 1;
                        nextIndex = resumeAt;
                        return;
                    }

                    problems.Add($"the child exited {process.ExitCode.ToString(CultureInfo.InvariantCulture)} before it finished");
                    done = true;
                    return;
                }

                Thread.Sleep(20);
                continue;
            }

            Accept(line);
            if (restartAtNext)
            {
                nextIndex = resumeAt;
                if (!TryStop(process))
                {
                    problems.Add($"kill failed after throw child {process.Id.ToString(CultureInfo.InvariantCulture)} index {(resumeAt - 1).ToString(CultureInfo.InvariantCulture)}");
                }

                return;
            }
        }

        bool leftInGrace = process.HasExited || process.WaitForExit(milliseconds: (int)s_shutdownGrace.TotalMilliseconds);
        if (!leftInGrace)
        {
            problems.Add($"shutdown index={lastIndex.ToString(CultureInfo.InvariantCulture)} name={lastName} the child stayed up past the grace period");
            if (!TryStop(process))
            {
                problems.Add($"kill failed during shutdown index={lastIndex.ToString(CultureInfo.InvariantCulture)} name={lastName}");
            }
        }

        if (process.HasExited)
        {
            process.WaitForExit();
        }

        DrainPending();
        done = sweepDone;
        if (done && process.HasExited && process.ExitCode != 0)
        {
            problems.Add($"exit code {process.ExitCode.ToString(CultureInfo.InvariantCulture)} index={lastIndex.ToString(CultureInfo.InvariantCulture)} name={lastName}");
        }

        void Accept(string line)
        {
            StoreLine(lines, line: line);
            output.WriteLine(line);
            if (line.StartsWith("SPELL-SWEEP: start ", comparisonType: StringComparison.Ordinal))
            {
                activeIndex = ReadIndex(line);
                activeName = ReadName(line);
                lastIndex = activeIndex ?? -1;
                lastName = activeName;
                limitWatch.Restart();
                limit = s_spellLimit;
                return;
            }

            if (line.StartsWith("SPELL-SWEEP: throw ", comparisonType: StringComparison.Ordinal) && ReadIndex(line) < 0)
            {
                problems.Add(line);
                return;
            }

            if (line.StartsWith("SPELL-SWEEP: end ", comparisonType: StringComparison.Ordinal)
                || line.StartsWith("SPELL-SWEEP: no-target ", comparisonType: StringComparison.Ordinal))
            {
                NoteProblems(line, lines: lines, problems: problems);
                activeIndex = null;
                limitWatch.Restart();
                limit = s_startupLimit;
                return;
            }

            if (line.StartsWith("SPELL-SWEEP: throw-end ", comparisonType: StringComparison.Ordinal))
            {
                NoteProblems(line, lines: lines, problems: problems);
                activeIndex = null;
                int thrownIndex = ReadIndex(line);
                if (thrownIndex >= 0)
                {
                    resumeAt = thrownIndex + 1;
                    restartAtNext = true;
                }

                return;
            }

            if (line.StartsWith("SPELL-SWEEP: halt ", comparisonType: StringComparison.Ordinal)
                || line.StartsWith("SPELL-SWEEP: invariant ", comparisonType: StringComparison.Ordinal)
                || line.StartsWith("SPELL-SWEEP: unlisted ", comparisonType: StringComparison.Ordinal)
                || line.StartsWith("SPELL-SWEEP: battle-open ", comparisonType: StringComparison.Ordinal))
            {
                problems.Add(line);
                return;
            }

            if (line.StartsWith("SPELL-SWEEP: coverage ", comparisonType: StringComparison.Ordinal))
            {
                Match registered = Regex.Match(line, pattern: @"registered=(\d+)");
                Match distinct = Regex.Match(line, pattern: @"distinct=(\d+)");
                if (!registered.Success || !distinct.Success
                    || registered.Groups[1].Value != distinct.Groups[1].Value)
                {
                    problems.Add(line);
                }

                return;
            }

            if (line == "SPELL-SWEEP: done")
            {
                childDone = true;
                sweepDone = true;
            }
        }

        void DrainPending()
        {
            while (true)
            {
                string? queued = null;
                lock (gate)
                {
                    if (pending.Count == 0)
                    {
                        break;
                    }

                    queued = pending.Dequeue();
                }

                if (queued is not null)
                {
                    Accept(queued);
                }
            }
        }
    }

    // Past the cap, the oldest line after the head is dropped, so the tail stays the newest lines.
    private static void StoreLine(List<string> lines, string line)
    {
        lines.Add(line);
        if (lines.Count > StoredHeadCount + StoredTailCount)
        {
            lines.RemoveAt(StoredHeadCount);
        }
    }

    private static void NoteProblems(string line, List<string> lines, List<string> problems)
    {
        // A finished cast with an unchanged digest is a miss. The unseen list stays empty, so effect=no fails.
        // An open effect means the cast did not finish.
        if ((line.Contains(" effect=no", comparisonType: StringComparison.Ordinal) || line.Contains(" effect=open", comparisonType: StringComparison.Ordinal))
            && !s_unseenEffectReasons.ContainsKey(ReadName(line)))
        {
            problems.Add(line);
        }

        if (line.StartsWith("SPELL-SWEEP: no-target ", comparisonType: StringComparison.Ordinal)
            && (ReadIndex(line) < 0 || !s_noTargetReasons.ContainsKey(ReadName(line))))
        {
            problems.Add(line);
        }

        if (!line.StartsWith("SPELL-SWEEP: throw-end ", comparisonType: StringComparison.Ordinal))
        {
            return;
        }

        int index = ReadIndex(line);
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].StartsWith($"SPELL-SWEEP: throw index={index.ToString(CultureInfo.InvariantCulture)} ", comparisonType: StringComparison.Ordinal))
            {
                problems.Add(lines[i]);
                return;
            }
        }
    }

    private static void RequireCompletion(List<string> lines, List<string> problems)
    {
        int listed = -1;
        foreach (string line in lines)
        {
            Match match = Regex.Match(line, pattern: @"^SPELL-SWEEP: counts .*listed=(\d+)");
            if (!match.Success)
            {
                continue;
            }

            listed = int.Parse(match.Groups[1].Value, provider: CultureInfo.InvariantCulture);
            break;
        }

        if (listed < 0)
        {
            problems.Add("the child printed no counts line");
            return;
        }

        int[] terminalCounts = new int[listed];
        foreach (string line in lines)
        {
            if (!IsSpellTerminal(line))
            {
                continue;
            }

            int index = ReadIndex(line);
            if (index < 0 || index >= listed)
            {
                problems.Add("terminal outside the list: " + line);
                continue;
            }

            terminalCounts[index]++;
        }

        int terminalCount = 0;
        for (int index = 0; index < terminalCounts.Length; index++)
        {
            terminalCount += terminalCounts[index];
            if (terminalCounts[index] != 1)
            {
                problems.Add($"index {index.ToString(CultureInfo.InvariantCulture)} has {terminalCounts[index].ToString(CultureInfo.InvariantCulture)} terminal lines");
            }
        }

        if (terminalCount != listed)
        {
            problems.Add($"completion terminals={terminalCount.ToString(CultureInfo.InvariantCulture)} listed={listed.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private static bool IsSpellTerminal(string line)
        => line.StartsWith("SPELL-SWEEP: hung ", comparisonType: StringComparison.Ordinal)
            || line.StartsWith("SPELL-SWEEP: end ", comparisonType: StringComparison.Ordinal)
            || line.StartsWith("SPELL-SWEEP: throw-end ", comparisonType: StringComparison.Ordinal)
            || (line.StartsWith("SPELL-SWEEP: no-target ", comparisonType: StringComparison.Ordinal) && ReadIndex(line) >= 0);

    private static void RequireListedEffects(List<string> lines, List<string> problems)
    {
        foreach ((string name, string reason) in s_unseenEffectReasons)
        {
            bool found = false;
            foreach (string line in lines)
            {
                if (IsOpenOrEmptyEffect(line) && ReadName(line) == name)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                problems.Add($"unseen list names {name} ({reason}) and the sweep has no effect=no line for it");
            }
        }

        foreach ((string name, string reason) in s_noTargetReasons)
        {
            bool found = false;
            foreach (string line in lines)
            {
                if (line.StartsWith("SPELL-SWEEP: no-target ", comparisonType: StringComparison.Ordinal) && ReadName(line) == name)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                problems.Add($"no-target list names {name} ({reason}) and the sweep has no no-target line for it");
            }
        }
    }

    // Ooze places TacticalBattleOozeHexSprite when the effect reports done. That sprite is in the digest.
    private static void RequireOozePlaced(List<string> lines, List<string> problems)
    {
        string? ooze = null;
        foreach (string line in lines)
        {
            if (line.StartsWith("SPELL-SWEEP: end ", comparisonType: StringComparison.Ordinal) && ReadName(line) == "Ooze")
            {
                ooze = line;
            }
        }

        if (ooze is null)
        {
            problems.Add("Ooze has no end line");
            return;
        }

        if (!ooze.Contains(" effect=yes", comparisonType: StringComparison.Ordinal))
        {
            problems.Add(ooze);
        }
    }

    // StrategicMap.Random logs this outside synchronized play and returns 0. A player cast does not meet it.
    private static void RequireNoInvalidRandom(List<string> lines, List<string> problems)
    {
        int count = 0;
        foreach (string line in lines)
        {
            if (line.Contains("Invalid AoWHSMap.Random use", comparisonType: StringComparison.Ordinal))
            {
                count++;
            }
        }

        if (count > 0)
        {
            problems.Add($"invalid random use count={count.ToString(CultureInfo.InvariantCulture)}");
        }
    }

    private static bool IsOpenOrEmptyEffect(string line)
        => line.Contains(" effect=no", comparisonType: StringComparison.Ordinal)
            || line.Contains(" effect=open", comparisonType: StringComparison.Ordinal);

    private static int ReadIndex(string line)
    {
        Match match = Regex.Match(line, pattern: @"index=(-?\d+)");
        return match.Success ? int.Parse(match.Groups[1].Value, provider: CultureInfo.InvariantCulture) : -1;
    }

    private static string ReadName(string line)
    {
        int nameAt = line.LastIndexOf(" name=", comparisonType: StringComparison.Ordinal);
        return nameAt < 0 ? "" : line[(nameAt + " name=".Length)..];
    }

    private void WriteSummary(List<string> lines, TimeSpan elapsed)
    {
        string? counts = lines.FirstOrDefault(static line => line.StartsWith("SPELL-SWEEP: counts ", comparisonType: StringComparison.Ordinal));
        output.WriteLine(counts ?? "SPELL-SWEEP: counts missing");
        string? coverage = lines.FirstOrDefault(static line => line.StartsWith("SPELL-SWEEP: coverage ", comparisonType: StringComparison.Ordinal));
        output.WriteLine(coverage ?? "SPELL-SWEEP: coverage missing");
        long maxMilliseconds = 0;
        foreach (string line in lines)
        {
            Match match = Regex.Match(line, pattern: @"\sms=(\d+)");
            if (match.Success)
            {
                maxMilliseconds = Math.Max(maxMilliseconds, long.Parse(match.Groups[1].Value, provider: CultureInfo.InvariantCulture));
            }

            if (line.StartsWith("SPELL-SWEEP: no-target ", comparisonType: StringComparison.Ordinal)
                || line.StartsWith("SPELL-SWEEP: unlisted ", comparisonType: StringComparison.Ordinal))
            {
                output.WriteLine(line);
            }
        }

        if (s_noTargetReasons.Count == 0)
        {
            output.WriteLine("no-target allowlist empty");
        }

        foreach ((string name, string reason) in s_noTargetReasons)
        {
            output.WriteLine($"no-target allow name={name} reason={reason}");
        }

        if (s_unseenEffectReasons.Count == 0)
        {
            output.WriteLine("unseen effects empty");
        }

        foreach ((string name, string reason) in s_unseenEffectReasons)
        {
            output.WriteLine($"unseen effect name={name} reason={reason}");
        }

        int listed = -1;
        int terminalCount = 0;
        Match listedMatch = Regex.Match(counts ?? "", pattern: @"listed=(\d+)");
        if (listedMatch.Success)
        {
            listed = int.Parse(listedMatch.Groups[1].Value, provider: CultureInfo.InvariantCulture);
            foreach (string line in lines)
            {
                if (IsSpellTerminal(line))
                {
                    terminalCount++;
                }
            }
        }

        output.WriteLine($"completion terminals={terminalCount.ToString(CultureInfo.InvariantCulture)} listed={listed.ToString(CultureInfo.InvariantCulture)}");
        output.WriteLine($"measured max ms {maxMilliseconds.ToString(CultureInfo.InvariantCulture)}");
        output.WriteLine($"spell limit ms {s_spellLimit.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)}");
        output.WriteLine($"startup limit ms {s_startupLimit.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)}");
        output.WriteLine($"sweep ms {elapsed.TotalMilliseconds.ToString(CultureInfo.InvariantCulture)}");
    }

    private static string MountainClashPath(string root)
        => Path.Combine(root, "Scenario", "Custom", "Mountain Clash.hsm");

    public sealed class SpellSweepFactAttribute : FactAttribute
    {
        public SpellSweepFactAttribute()
        {
            string? root = ConfiguredPaths.ConfiguredFullGameRoot;
            if (string.IsNullOrEmpty(root))
            {
                Skip = ConfiguredPaths.MissingGameRootEnvironmentMessage;
                return;
            }

            if (!Directory.Exists(root))
            {
                Skip = $"Shipped directory is absent: {root}. Set {ConfiguredPaths.GameRootVariable} to the game installation.";
                return;
            }

            string scenario = MountainClashPath(root);
            if (!File.Exists(scenario))
            {
                Skip = $"The scenario Mountain Clash is absent: {scenario}.";
                return;
            }

            if (InstalledManifestGate.Missing(root, playedSave: false) is { } shipped)
            {
                Skip = shipped;
            }
        }
    }

    private static bool TryStop(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The process had already exited, or its handle was already closed.
        }

        try
        {
            return process.WaitForExit(milliseconds: (int)s_killWait.TotalMilliseconds);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
