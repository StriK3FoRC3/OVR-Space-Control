// Program: --self-test entry (Test), the Check helper and the shared SelfTestContext; the checks live in Program.SelfTests.*.cs.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    // OVR_SELFTEST_ALL=1: Check collects the failed messages and the run ends with one failure that lists them all.
    private static readonly bool KeepGoing = Environment.GetEnvironmentVariable("OVR_SELFTEST_ALL") == "1";
    private static readonly List<string> Failures = [];
    // OVR_SELFTEST_ONLY=<text>: only the topics whose name contains the text run (a quick loop while working on one topic; a full run is still the verdict).
    private static readonly string? OnlyTopic = Environment.GetEnvironmentVariable("OVR_SELFTEST_ONLY");

    private static int ChecksRun;

    private static void Check(bool condition, string test)
    {
        Interlocked.Increment(ref ChecksRun);
        if (condition) return;
        if (!KeepGoing) throw new InvalidOperationException(test);
        Failures.Add(test);
    }

    // The values the topics used to get from the topics before them, built here with no checks, so every topic runs alone (a fresh copy per topic).
    private sealed class SelfTestContext
    {
        public Matrix34 Head;
        public Vector3 OldCorner;
        public CalibrationSnapshot Snapshot = null!;
        public CalibrationSnapshot Shifted = null!;
        public PanelState Panel;
        public PanelState WristPage;

        public static SelfTestContext Create()
        {
            var snapshot = new CalibrationSnapshot(
                new Matrix34(0, 0, 1, 4, 0, 1, 0, 0, -1, 0, 0, 2),
                [new Vector3(1, 0, -1)]);
            var panel = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true);
            return new SelfTestContext
            {
                Head = new Matrix34(1, 0, 0, 1, 0, 1, 0, 1.7f, 0, 0, 1, 0),
                Snapshot = snapshot,
                Shifted = snapshot.Shift(new Vector3(3, 0, -2)),
                OldCorner = snapshot.Origin.Position + snapshot.Origin.Rotate(snapshot.Corners[0]),
                Panel = panel,
                WristPage = panel with { SettingsOpen = true, WristSettingsOpen = true }
            };
        }
    }

    /// <summary>One self-test topic: the exact name, what it runs, a rough cost in seconds (the parallel run starts the costly ones first) and whether it must run alone (timing).</summary>
    /// Sweeps: the topic needs the PanelTargets sweep of every state in AllPanelStates (185 sweeps, 25 s in one process): the parallel run sweeps them once, spread over the workers, before it starts the topic.
    private sealed record SelfTestTopic(string Name, Action<SelfTestContext> Run, int Cost = 1, bool Alone = false, bool Sweeps = false);

    // In the order of the old serial run. A name is the old topic name plus a part where one topic was split: OVR_SELFTEST_ONLY=TestSnapRoll still runs all its parts.
    private static readonly SelfTestTopic[] Topics =
    [
        new("TestTargeting", TestTargeting),
        new("TestPanelHits", TestPanelHits),
        new("TestWristGeometry", TestWristGeometry),
        new("TestWristLayoutEditor", TestWristLayoutEditor, 7),
        new("TestWristEditorSpace", TestWristEditorSpace, 6),
        new("TestWristPictureGlide", TestWristPictureGlide, 3),
        new("TestWristPressBob", _ => TestWristPressBob()),
        new("TestPressBobPure", _ => TestPressBobPure()),
        new("TestPressBobDrawing", TestPressBobDrawing, 10),
        new("TestPressBobPixels", TestPressBobPixels, 10),
        new("TestPressBobRules", TestPressBobRules, 5, Sweeps: true),
        new("TestPressBobLive", TestPressBobLive, 5),
        new("TestWristLook", TestWristLook),
        new("TestAccentGradient", TestAccentGradient),
        new("TestLitPattern", _ => TestLitPattern()),
        new("TestPatternAnimation", TestPatternAnimation),
        new("TestAnimationSavings", _ => TestAnimationSavings()),
        new("TestLitReroll", _ => TestLitReroll()),
        new("TestWristAccentGate", _ => TestWristAccentGate()),
        new("TestDashboardSetup", _ => TestDashboardSetup()),
        new("TestSteamVrSession", _ => TestSteamVrSession()),
        new("TestWristInfoBar", TestWristInfoBar),
        new("TestDashboardText", TestDashboardText),
        new("TestPanelFixes", TestPanelFixes, Sweeps: true),
        new("TestCenterMarkerScale", TestCenterMarkerScale),
        new("TestAppVersion", TestAppVersion),
        new("TestSettingsMigration", TestSettingsMigration),
        new("TestSettingsBack", _ => TestSettingsBack()),
        new("TestSpaceDragLayout", TestSpaceDragLayout),
        new("TestFlightSteering", TestFlightSteering),
        new("TestCustomAndSettingsPages", TestCustomAndSettingsPages),
        new("TestPlaySpace", TestPlaySpace, 8),
        new("TestPlaySpaceGimmicks", _ => UiGimmickChecks(Path.Combine(Path.GetTempPath(), $"space-teleporter-test-{Guid.NewGuid():N}.json")), 5),
        new("TestIdleBobbing", TestIdleBobbing),
        new("TestDirectWalk", TestDirectWalk),
        new("TestSnapRollCore", _ => { SnapRollCoreChecks(); SnapRollRollChecks(); SnapRollTimingChecks(); SnapRollQueueChecks(); SnapRollRefusalChecks(); }, 4),
        new("TestSnapRollCancel", _ => { SnapRollCancelChecks(); SnapRollMotionChecks(); }, 4),
        new("TestSnapRollUi", _ => { SnapRollSettingsChecks(); SnapRollPageChecks(); SnapRollWristChecks(); }, 4),
        new("TestSnapRollUpright", _ => { SnapRollUprightChecks(); SnapRollResetChecks(); SnapRollFixChecks(); }, 4),
        new("TestSnapRollDirection", _ => SnapRollDirectionChecks(), 3),
        new("TestSnapRollDelay", _ => SnapRollDelayChecks(), 3),
        new("TestSnapRollJoin", _ => SnapRollJoinChecks(), 3),
        new("TestSnapRollPoint", _ => SnapRollPointChecks(), 3),
        new("TestSnapRollAbsolute", _ => SnapRollAbsoluteChecks(), 4),
        new("TestSnapRollOffset", _ => SnapRollOffsetChecks(), 4),
        new("TestInfoScroll", TestInfoScroll),
        new("TestStickBlock", _ => TestStickBlock()),
        new("TestFloorOffsetAuto", _ => TestFloorOffsetAuto()),
        new("TestGridFade", _ => TestGridFade()),
        new("TestDriverLevel", _ => TestDriverLevel()),
        new("TestUpright", _ => TestUpright()),
        new("TestUprightLive", _ => TestUprightLive()),
        new("TestFrameSync", _ => TestFrameSync(), Alone: true), // times its own loops against the clock
        new("TestTimerResolution", _ => TestTimerResolution(), Alone: true), // measures Thread.Sleep(1) of a minimized window
        new("TestDesktopMoveGate", _ => TestDesktopMoveGate()),
        new("TestRecenter", _ => TestRecenter()),
        new("TestDebugClear", TestDebugClear),
        new("TestHeightLock", _ => TestHeightLock()),
        new("TestBobDriver", _ => TestBobDriver()),
        new("TestBobQuiet", _ => TestBobQuiet()),
        new("TestBobSoftStart", _ => TestBobSoftStart()),
        new("TestBobBig", _ => TestBobBig()),
        new("TestPanelTargetGeometry", TestPanelTargetGeometry, 5, Sweeps: true),
        new("TestUniformSizes", TestUniformSizes, 5, Sweeps: true),
        new("TestTopBlock", TestTopBlock, 5, Sweeps: true),
        new("TestHexInput", TestHexInput),
        new("TestWallEdit", _ => TestWallEdit()),
        new("TestFloorGrid", _ => TestFloorGrid()),
        new("TestWallGrid", _ => TestWallGrid()),
        new("TestSmoothReset", _ => TestSmoothReset()),
        new("TestSmoothResetSettings", _ => TestSmoothResetSettings()),
        new("TestSmoothResetLive", _ => TestSmoothResetLive()),
        new("TestSmoothResetTeleport", _ => TestSmoothResetTeleport()),
        new("TestSmoothResetHandover", _ => TestSmoothResetHandover()),
        new("TestRubberBand", _ => TestRubberBand(), 5),
        new("TestResetOffset", TestResetOffset),
        new("TestResetOffsetAdvanced", TestResetOffsetAdvanced),
        new("TestResetOffsetHeadset", TestResetOffsetHeadset),
        new("TestFreeze", _ => TestFreeze(), 3),
        new("TestSwingPage", _ => TestSwingPage()),
        new("TestSwingLaw", _ => TestSwingLaw()),
        new("TestSwing", _ => TestSwing(), 4),
        new("TestSwingKick", _ => TestSwingKick()),
        new("TestOwnerDefaults", _ => TestOwnerDefaults()), // it starts windows from settings and changes the shared accent: with one process per topic that stays in its own process
    ];

    /// <summary>What one topic did: its time and how many checks it ran.</summary>
    private readonly record struct TopicRun(long Ms, int Checks);

    /// <summary>Runs one topic in this process: first pattern of every button, its own context, the test clock put back after it. With OVR_SELFTEST_ALL=1 a throw is collected instead of ending the run.</summary>
    private static TopicRun RunTopic(SelfTestTopic topic)
    {
        long? savedClock = AppClock.TestNow;
        LitPattern.ResetVariants(); // the rerolls (a button turned on gets a new pattern) are static: every topic starts with the first pattern of each button
        // As in the old one-process run: the topics up to TestAccentGradient start with the built-in purple, every later one with the accent of a fresh install.
        if (Array.IndexOf(Topics, topic) > Array.FindIndex(Topics, t => t.Name == "TestAccentGradient")) InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
        int checksBefore = ChecksRun;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var ctx = SelfTestContext.Create();
            if (!KeepGoing) { topic.Run(ctx); return new TopicRun(watch.ElapsedMilliseconds, ChecksRun - checksBefore); }
            try { topic.Run(ctx); }
            catch (Exception ex) { Failures.Add($"{topic.Name}: {ex.GetType().Name}: {ex.Message}"); }
        }
        finally { AppClock.TestNow = savedClock; }
        return new TopicRun(watch.ElapsedMilliseconds, ChecksRun - checksBefore);
    }

    // OVR_SELFTEST_ONLY: one text or several separated by commas; a topic runs when its name contains any of them.
    private static List<SelfTestTopic> SelectTopics(string? only)
    {
        var parts = (only ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return [.. Topics.Where(t => parts.Length == 0 || parts.Any(p => t.Name.Contains(p)))];
    }

    private static string Test()
    {
        if (Environment.GetEnvironmentVariable("OVR_SELFTEST_WORKER") is { Length: > 0 } worker) return RunWorkerTopic(worker);
        var selected = SelectTopics(OnlyTopic);
        if (selected.Count == 0) throw new InvalidOperationException($"No topic matches OVR_SELFTEST_ONLY={OnlyTopic}: nothing ran.");
        return Environment.GetEnvironmentVariable("OVR_SELFTEST_SERIAL") == "1" ? RunSerialTopics(selected) : RunParallelTopics(selected);
    }

    // OVR_SELFTEST_SERIAL=1: every topic in this process in table order (for debugging).
    private static string RunSerialTopics(List<SelfTestTopic> selected)
    {
        var wall = System.Diagnostics.Stopwatch.StartNew();
        var results = new List<TopicResult>();
        foreach (var topic in selected)
        {
            int bobBefore = BobQuietLines.Count;
            var run = RunTopic(topic);
            results.Add(new TopicResult(topic.Name, run.Ms, run.Checks, panelTargetSweeps, panelTargetCacheHits, panelTargetStale, [.. BobQuietLines.Skip(bobBefore)]));
        }
        if (Failures.Count > 0) throw new InvalidOperationException($"{Failures.Count} checks failed:" + string.Concat(Failures.Select(f => "\n- " + f)));
        // The PanelTargets counters of this one process are already the sum.
        var last = results[^1];
        return ResultText(selected.Count, results, last.Sweeps, last.Hits, last.Stale, wall.ElapsedMilliseconds);
    }
}
