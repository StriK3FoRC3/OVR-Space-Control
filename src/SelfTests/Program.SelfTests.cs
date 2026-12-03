// Program: --self-test entry (Test), the Check helper and the shared SelfTestContext; the checks live in Program.SelfTests.*.cs.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static void Check(bool condition, string test)
    {
        if (!condition) throw new InvalidOperationException(test);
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
        TestTargeting(ctx);
        TestPanelHits(ctx);
        TestWristGeometry(ctx);
        TestWristLayoutEditor(ctx);
        TestWristPressBob();
        TestDashboardText(ctx);
        TestSpaceDragLayout(ctx);
        TestFlightSteering(ctx);
        TestCustomAndSettingsPages(ctx);
        TestPlaySpace(ctx);
        TestIdleBobbing(ctx);
        TestDirectWalk(ctx);
        TestInfoScroll(ctx);
        TestStickBlock();
        TestFloorOffsetAuto();
        TestGridFade();
        TestDriverLevel();
        TestFrameSync();
        return "All targeting, boundary, recovery, shared controls, Space Drag, Space Turn, custom pattern and settings checks passed.";
    }
}
