// Program: the parallel self-test run: one worker process per topic (the same exe, --self-test, the topic name in OVR_SELFTEST_WORKER), the strict verdict and the result text.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

internal static partial class Program
{
    /// <summary>What one worker reported (or, in the serial run, what one topic did).</summary>
    private sealed record TopicResult(string Name, long Ms, int Checks, int Sweeps, int Hits, int Stale, List<string> Bob);

    private sealed class WorkerOutcome
    {
        public int ExitCode = -1;
        public bool TimedOut;
        public string Output = "";
        public string? File;
        public string? StartError;
    }

    private const int WorkerLimitMs = 5 * 60 * 1000;
    // OVR_SELFTEST_JOBS=<n>: how many workers run at the same time.
    private static readonly int MaxWorkers = int.TryParse(Environment.GetEnvironmentVariable("OVR_SELFTEST_JOBS"), out int jobs) && jobs > 0 ? jobs : 8; // measured on 16 cores: 8 workers 21 s, 12 workers 18.4 s, 14 workers 17.7 s; the smaller one wins when the gap is under 4 s

    // The worker side: runs the one topic and writes its result lines (the parent only trusts a file with exactly one result and a matching end line).
    private static string RunWorkerTopic(string name)
    {
        EndWithParent();
        if (name.StartsWith(SweepJobPrefix)) return RunSweepSlice(int.Parse(name[SweepJobPrefix.Length..]));
        var topic = Topics.FirstOrDefault(t => t.Name == name) ?? throw new InvalidOperationException($"No topic named {name} in the table.");
        var run = RunTopic(topic);
        if (Failures.Count > 0) throw new InvalidOperationException($"{Failures.Count} checks failed:" + string.Concat(Failures.Select(f => "\n- " + f)));
        var text = new StringBuilder();
        text.Append($"Topic {name}: passed\n");
        text.Append($"@@RESULT name={name} checks={run.Checks} ms={run.Ms} sweeps={panelTargetSweeps} hits={panelTargetCacheHits} stale={panelTargetStale}\n");
        foreach (string line in BobQuietLines) text.Append("@@BOB ").Append(line.ReplaceLineEndings(" ")).Append('\n');
        text.Append($"@@END {name}\n");
        return text.ToString();
    }

    // A parent that is killed from outside cannot stop its workers: each worker ends itself when the parent is gone (exit code 3, so it never counts as a pass).
    private static void EndWithParent()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("OVR_SELFTEST_PARENT"), out int parent)) return;
        new Thread(() =>
        {
            try { using var process = Process.GetProcessById(parent); process.WaitForExit(); }
            catch (ArgumentException) { } // already gone
            Environment.Exit(3);
        }) { IsBackground = true }.Start();
    }

    // The PanelTargets sweeps (every 2nd pixel of the panel through HitTarget, 185 states, 25 s in one process) are shared between the topics that need them:
    // before those start, SweepSlices workers each sweep every 8th state of AllPanelStates and write the targets to a file; a topic reads them into its cache
    // (PanelTargets then checks every cached sweep as it always did: each target still answers at its first point and a coarse sweep finds nothing new).
    private const string SweepFolderVariable = "OVR_SELFTEST_SWEEPS";
    private const string SweepJobPrefix = "PanelSweeps";
    private const int SweepSlices = 8;
    private static bool sweepsPreloaded;

    private static void PreloadSweeps()
    {
        sweepsPreloaded = true;
        if (Environment.GetEnvironmentVariable(SweepFolderVariable) is not { Length: > 0 } folder || !Directory.Exists(folder)) return;
        var states = AllPanelStates(SelfTestContext.Create().Panel);
        foreach (string file in Directory.GetFiles(folder, "sweeps-*.bin"))
            try
            {
                using var reader = new BinaryReader(File.OpenRead(file));
                var loaded = new List<(int Index, TargetSweep Sweep)>();
                while (reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    int index = reader.ReadInt32(), count = reader.ReadInt32();
                    var sweep = new TargetSweep([], []);
                    for (int i = 0; i < count; i++)
                    {
                        sweep.Targets.Add(((DashboardAction)reader.ReadInt32(), new Rectangle(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32())));
                        sweep.FirstHits.Add(new Point(reader.ReadInt32(), reader.ReadInt32()));
                    }
                    loaded.Add((index, sweep));
                }
                foreach (var (index, sweep) in loaded)
                    if (index < states.Count) PanelTargetsCache[states[index]] = sweep;
            }
            catch (Exception) { } // a file that cannot be read just means these states are swept here
    }

    private static string RunSweepSlice(int slice)
    {
        var states = AllPanelStates(SelfTestContext.Create().Panel);
        string folder = Environment.GetEnvironmentVariable(SweepFolderVariable) ?? throw new InvalidOperationException($"{SweepFolderVariable} is not set.");
        string temp = Path.Combine(folder, $"sweeps-{slice}.tmp");
        int swept = 0;
        using (var writer = new BinaryWriter(File.Create(temp)))
            for (int i = slice; i < states.Count; i += SweepSlices)
            {
                var sweep = SweepPanelTargets(states[i], PanelTargetStep);
                writer.Write(i);
                writer.Write(sweep.Targets.Count);
                for (int t = 0; t < sweep.Targets.Count; t++)
                {
                    var (action, bounds) = sweep.Targets[t];
                    writer.Write((int)action);
                    writer.Write(bounds.X); writer.Write(bounds.Y); writer.Write(bounds.Width); writer.Write(bounds.Height);
                    writer.Write(sweep.FirstHits[t].X); writer.Write(sweep.FirstHits[t].Y);
                }
                swept++;
            }
        File.Move(temp, Path.Combine(folder, $"sweeps-{slice}.bin"), true); // a reader never sees half a file
        string name = SweepJobPrefix + slice;
        return $"Sweep slice {slice}: {swept} states\n@@RESULT name={name} checks={swept} ms=0 sweeps={swept} hits=0 stale=0\n@@END {name}\n";
    }

    private static string RunParallelTopics(List<SelfTestTopic> selected)
    {
        var wall = Stopwatch.StartNew();
        string folder = Path.Combine(Path.GetTempPath(), "ovr-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var running = new ConcurrentDictionary<Process, byte>();
        var outcomes = new ConcurrentDictionary<string, WorkerOutcome>();
        // The sweep slices are jobs of their own (not topics); the topics that need the sweeps wait until every slice has ended.
        var slices = selected.Any(t => t.Sweeps) ? Enumerable.Range(0, SweepSlices).Select(i => new SelfTestTopic(SweepJobPrefix + i, _ => { }, 100)).ToList() : new List<SelfTestTopic>();
        using var slicesDone = new CountdownEvent(Math.Max(slices.Count, 1));
        if (slices.Count == 0) slicesDone.Signal();
        void KillAll()
        {
            foreach (var process in running.Keys)
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
        }
        var onExit = new EventHandler((_, _) => KillAll());
        AppDomain.CurrentDomain.ProcessExit += onExit;
        try
        {
            // The costly topics first, so the slowest one does not start last; the timing-sensitive ones then run alone, one after the other, at normal priority.
            var queue = new ConcurrentQueue<SelfTestTopic>(slices.Concat(selected.Where(t => !t.Alone).OrderByDescending(t => t.Cost)));
            var threads = Enumerable.Range(0, Math.Min(MaxWorkers, queue.Count)).Select(_ => new Thread(() =>
            {
                while (queue.TryDequeue(out var topic))
                {
                    bool slice = topic.Name.StartsWith(SweepJobPrefix);
                    if (topic.Sweeps) slicesDone.Wait();
                    outcomes[topic.Name] = RunWorker(topic, folder, running, ProcessPriorityClass.BelowNormal); // the user may be in VR
                    if (slice) slicesDone.Signal();
                }
            }) { IsBackground = true }).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
            foreach (var topic in selected.Where(t => t.Alone))
                outcomes[topic.Name] = RunWorker(topic, folder, running, ProcessPriorityClass.Normal);
        }
        finally
        {
            KillAll();
            AppDomain.CurrentDomain.ProcessExit -= onExit;
            try { Directory.Delete(folder, true); } catch { }
        }

        var results = new List<TopicResult>();
        var sliceResults = new List<TopicResult>();
        var problems = new List<string>();
        foreach (var topic in slices.Concat(selected))
        {
            if (!outcomes.TryGetValue(topic.Name, out var outcome)) { problems.Add($"{topic.Name}: never ran"); continue; }
            var result = ParseWorker(topic.Name, outcome, out string? problem);
            if (result is null) problems.Add($"{topic.Name}: {problem}");
            else (topic.Name.StartsWith(SweepJobPrefix) ? sliceResults : results).Add(result);
        }
        if (problems.Count > 0)
            throw new InvalidOperationException($"{problems.Count} of {selected.Count} topics failed:" + string.Concat(problems.Select(p => "\n- " + p)));
        var all = results.Concat(sliceResults).ToList();
        return ResultText(selected.Count, results, all.Sum(r => r.Sweeps), all.Sum(r => r.Hits), all.Sum(r => r.Stale), wall.ElapsedMilliseconds);
    }

    private static WorkerOutcome RunWorker(SelfTestTopic topic, string folder, ConcurrentDictionary<Process, byte> running, ProcessPriorityClass priority)
    {
        var outcome = new WorkerOutcome();
        string file = Path.Combine(folder, topic.Name + ".txt");
        try
        {
            var info = new ProcessStartInfo(Environment.ProcessPath ?? throw new InvalidOperationException("The exe path is unknown."))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            info.ArgumentList.Add("--self-test");
            info.ArgumentList.Add(file);
            info.Environment["OVR_SELFTEST_WORKER"] = topic.Name;
            info.Environment["OVR_SELFTEST_PARENT"] = Environment.ProcessId.ToString();
            info.Environment[SweepFolderVariable] = folder;
            info.Environment.Remove("OVR_SELFTEST_ONLY");
            info.Environment.Remove("OVR_SELFTEST_SERIAL");
            var output = new StringBuilder();
            using var process = new Process { StartInfo = info };
            process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (output) output.AppendLine(e.Data); };
            process.Start();
            running[process] = 0;
            try { process.PriorityClass = priority; } catch { }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(WorkerLimitMs))
            {
                outcome.TimedOut = true;
                try { process.Kill(entireProcessTree: true); } catch { }
                process.WaitForExit(10000);
            }
            else process.WaitForExit(); // lets the output readers finish
            outcome.ExitCode = process.HasExited ? process.ExitCode : -1;
            running.TryRemove(process, out _);
            lock (output) outcome.Output = output.ToString();
        }
        catch (Exception ex) { outcome.StartError = ex.GetType().Name + ": " + ex.Message; }
        try { if (File.Exists(file)) outcome.File = File.ReadAllText(file); } catch (Exception ex) { outcome.StartError ??= "result file unreadable: " + ex.Message; }
        return outcome;
    }

    /// <summary>The one place that says a worker passed: exit code 0 and a file with exactly one result of this topic's name and exactly one end line of it, last. Anything else is a failure with the reason.</summary>
    private static TopicResult? ParseWorker(string name, WorkerOutcome outcome, out string? problem)
    {
        string Detail()
        {
            string printed = string.IsNullOrWhiteSpace(outcome.Output) ? "" : "; printed: " + Clip(outcome.Output);
            string written = string.IsNullOrWhiteSpace(outcome.File) ? "; no result file text" : "; result file: " + Clip(outcome.File);
            return $"exit code {outcome.ExitCode}{printed}{written}";
        }
        static string Clip(string text) => text.Length > 1500 ? text[..1500].Trim() + " ..." : text.Trim();
        problem = null;
        if (outcome.StartError is not null) { problem = "the worker could not run (" + outcome.StartError + ")"; return null; }
        if (outcome.TimedOut) { problem = $"no end within {WorkerLimitMs / 1000} s, killed; " + Detail(); return null; }
        if (outcome.ExitCode != 0) { problem = "failed; " + Detail(); return null; }
        if (outcome.File is null) { problem = "wrote no result file; " + Detail(); return null; }
        var lines = outcome.File.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
        var results = lines.Where(l => l.StartsWith("@@RESULT ")).ToList();
        if (results.Count != 1 || lines.Count(l => l.StartsWith("@@END ")) != 1 || lines[^1] != "@@END " + name)
        {
            problem = "no single finished result (" + results.Count + " result lines); " + Detail();
            return null;
        }
        var values = results[0]["@@RESULT ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        if (!values.TryGetValue("name", out string? reported) || reported != name ||
            !long.TryParse(values.GetValueOrDefault("ms"), out long ms) || !int.TryParse(values.GetValueOrDefault("checks"), out int checks) ||
            !int.TryParse(values.GetValueOrDefault("sweeps"), out int sweeps) || !int.TryParse(values.GetValueOrDefault("hits"), out int hits) || !int.TryParse(values.GetValueOrDefault("stale"), out int stale))
        {
            problem = "the result line does not match the topic: " + results[0];
            return null;
        }
        if (checks <= 0) { problem = "the topic ran no checks"; return null; }
        return new TopicResult(name, ms, checks, sweeps, hits, stale, [.. lines.Where(l => l.StartsWith("@@BOB ")).Select(l => l["@@BOB ".Length..])]);
    }

    // The text of a pass (serial and parallel alike). A run with OVR_SELFTEST_ONLY says so and does not claim the full sentence.
    private static string ResultText(int ran, List<TopicResult> results, int sweeps, int hits, int stale, long wallMs)
    {
        var text = new StringBuilder();
        if (OnlyTopic is { Length: > 0 })
            text.Append($"Only {ran} of {Topics.Length} topics ran (OVR_SELFTEST_ONLY={OnlyTopic}): passed.");
        else
            text.Append("All targeting, boundary, recovery, shared controls, Space Drag, Space Turn, custom pattern and settings checks passed.");
        text.Append($"\nTopics: {ran} of {Topics.Length}, checks run: {results.Sum(r => r.Checks)}");
        text.Append($"\nPanelTargets: {sweeps} sweeps, {hits} cache hits, {stale} stale refreshes");
        foreach (string line in results.SelectMany(r => r.Bob)) text.Append('\n').Append(line);
        text.Append($"\nTopic times ({results.Sum(r => r.Ms)} ms):");
        foreach (var r in results.OrderByDescending(r => r.Ms)) text.Append($"\n{r.Ms,8} ms  {r.Name}");
        text.Append($"\nWall time: {wallMs} ms");
        return text.ToString();
    }
}
