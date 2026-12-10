// Program: --self-test entry (Test), the Check helper and the shared SelfTestContext; the checks live in Program.SelfTests.*.cs.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    // OVR_SELFTEST_ALL=1: Check collects the failed messages and the run ends with one failure that lists them all.
    private static readonly bool KeepGoing = Environment.GetEnvironmentVariable("OVR_SELFTEST_ALL") == "1";
    private static readonly List<string> Failures = [];

    private static void Check(bool condition, string test)
    {
        if (condition) return;
        if (!KeepGoing) throw new InvalidOperationException(test);
        Failures.Add(test);
    }

    // Values one self-test block hands to the next.
    private sealed class SelfTestContext
    {
        public Matrix34 Head;
        public Vector3 OldCorner;
        public CalibrationSnapshot Snapshot = null!;
        public CalibrationSnapshot Shifted = null!;
        public PanelState Panel;
        public PanelState WristPage;
    }

    private static string Test()
    {
        var ctx = new SelfTestContext();
        // Every topic's run time goes under the result text, slowest first, so a slow self-test names its topic.
        var times = new List<(long Ms, string Name)>();
        void Topic(Action run, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(run))] string name = "")
        {
            name = name.Replace("() => ", "");
            LitPattern.ResetVariants(); // the rerolls (a button turned on gets a new pattern) are static: every topic starts with the first pattern of each button
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                if (!KeepGoing) { run(); return; }
                try { run(); }
                catch (Exception ex) { Failures.Add($"{name}: {ex.GetType().Name}: {ex.Message}"); }
            }
            finally { times.Add((watch.ElapsedMilliseconds, name)); }
        }
        Topic(() => TestTargeting(ctx));
        Topic(() => TestPanelHits(ctx));
        Topic(() => TestWristGeometry(ctx));
        Topic(() => TestWristLayoutEditor(ctx));
        Topic(() => TestWristPressBob());
        Topic(() => TestPressBob(ctx));
        Topic(() => TestWristLook(ctx));
        Topic(() => TestAccentGradient(ctx));
        Topic(() => TestLitPattern());
        Topic(() => TestPatternAnimation(ctx));
        Topic(() => TestAnimationSavings());
        Topic(() => TestLitReroll());
        Topic(() => TestWristAccentGate());
        Topic(() => TestDashboardSetup());
        Topic(() => TestWristInfoBar(ctx));
        Topic(() => TestDashboardText(ctx));
        Topic(() => TestPanelFixes(ctx));
        Topic(() => TestCenterMarkerScale(ctx));
        Topic(() => TestAppVersion(ctx));
        Topic(() => TestSettingsBack());
        Topic(() => TestSpaceDragLayout(ctx));
        Topic(() => TestFlightSteering(ctx));
        Topic(() => TestCustomAndSettingsPages(ctx));
        Topic(() => TestPlaySpace(ctx));
        Topic(() => TestIdleBobbing(ctx));
        Topic(() => TestDirectWalk(ctx));
        Topic(() => TestInfoScroll(ctx));
        Topic(() => TestStickBlock());
        Topic(() => TestFloorOffsetAuto());
        Topic(() => TestGridFade());
        Topic(() => TestDriverLevel());
        Topic(() => TestUpright());
        Topic(() => TestUprightLive());
        Topic(() => TestFrameSync());
        Topic(() => TestTimerResolution());
        Topic(() => TestDesktopMoveGate());
        Topic(() => TestHeightLock());
        Topic(() => TestBobDriver());
        Topic(() => TestBobQuiet());
        Topic(() => TestBobSoftStart());
        Topic(() => TestPanelTargetGeometry(ctx));
        Topic(() => TestUniformSizes(ctx));
        Topic(() => TestTopBlock(ctx));
        Topic(() => TestHexInput(ctx));
        Topic(() => TestWallEdit());
        Topic(() => TestFloorGrid());
        Topic(() => TestWallGrid());
        Topic(() => TestOwnerDefaults()); // last: it starts windows from settings and puts the shared accent back
        if (Failures.Count > 0) throw new InvalidOperationException($"{Failures.Count} checks failed:" + string.Concat(Failures.Select(f => "\n- " + f)));
        return "All targeting, boundary, recovery, shared controls, Space Drag, Space Turn, custom pattern and settings checks passed." +
            $"\n{PanelTargetStats}" + string.Concat(BobQuietLines.Select(l => "\n" + l)) + $"\nTopic times ({times.Sum(t => t.Ms)} ms):" + string.Concat(times.OrderByDescending(t => t.Ms).Select(t => $"\n{t.Ms,8} ms  {t.Name}"));
    }
}
