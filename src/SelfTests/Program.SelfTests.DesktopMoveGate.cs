// Program self-tests: DesktopMoveGate (16 ms rule, pending flag) and a desktop colour slider drag that renders the panel once per 16 ms window.

internal static partial class Program
{
    private static void TestDesktopMoveGate()
    {
        var gate = new DesktopMoveGate();
        Check(!gate.Flush(0) && !gate.Pending, "Desktop move gate: nothing pending means no extra render");
        Check(gate.Move(1000) && !gate.Pending, "Desktop move gate: the first move renders at once");
        Check(!gate.Move(1005) && gate.Pending, "Desktop move gate: a move inside 16 ms does not render and stays pending");
        Check(!gate.Move(1015) && !gate.Flush(1015) && gate.Pending, "Desktop move gate: still pending at 15 ms");
        Check(gate.Flush(1016) && !gate.Pending, "Desktop move gate: the pending move renders after 16 ms");
        Check(!gate.Flush(1100), "Desktop move gate: no second render after the flush");
        Check(!gate.Move(1020) && gate.Pending, "Desktop move gate: the window starts at the flush render");
        gate.Rendered(1021);
        Check(!gate.Pending && !gate.Flush(5000), "Desktop move gate: a refresh by another path clears pending");
        Check(gate.Move(5000), "Desktop move gate: a long pause renders the next move at once");
        Check(!gate.Move(5001) && gate.Flush(long.MaxValue / 2) && !gate.Pending, "Desktop move gate: a huge clock jump leaves no stuck state");
        Check(gate.Move(10) && !gate.Pending, "Desktop move gate: a clock that went back does not stick");

        using var ui = new MainWindow(connectOnShow: false);
        ui.Act(DashboardAction.Settings);
        ui.Act(DashboardAction.PickCenterColor);
        ui.StartDesktopColorDragForTest(0);
        int before = ui.PanelRendersNow;
        ui.DesktopMoveForTest(0, 100_000);
        Check(ui.PanelRendersNow == before + 1, "Desktop slider drag: the first move renders the panel");
        int shown = ui.PanelStateNow.PlaySpaceCenterColor;
        ui.DesktopMoveForTest(900, 100_003);
        ui.DesktopMoveForTest(1000, 100_006);
        ui.DesktopMoveForTest(1100, 100_009);
        Check(ui.PanelRendersNow == before + 1, "Desktop slider drag: a burst inside 16 ms renders the panel only once");
        Check(ui.PanelStateNow.PlaySpaceCenterColor != shown, "Desktop slider drag: the value follows the mouse at once");
        ui.DesktopTickForTest(100_010);
        Check(ui.PanelRendersNow == before + 1, "Desktop slider drag: a tick inside 16 ms does not render");
        ui.DesktopTickForTest(100_016);
        Check(ui.PanelRendersNow == before + 2, "Desktop slider drag: the tick after 16 ms shows the last position");
        ui.DesktopTickForTest(100_040);
        Check(ui.PanelRendersNow == before + 2, "Desktop slider drag: no extra render when nothing is pending");

        // A drag whose release never comes ends: lost mouse capture ends a desktop drag only, a gone VR pointer ends a VR drag only.
        ui.StartDesktopColorDragForTest(1);
        ui.VrPointerGoneForTest();
        Check(ui.ColorDragOnNow, "Colour drag: a gone VR pointer leaves a desktop drag alone");
        ui.CaptureLostForTest();
        Check(!ui.ColorDragOnNow, "Colour drag: lost mouse capture ends the desktop drag");
        ui.StartVrColorDragForTest(1);
        ui.CaptureLostForTest();
        Check(ui.ColorDragOnNow, "Colour drag: lost mouse capture leaves a VR drag alone");
        ui.VrPointerGoneForTest();
        Check(!ui.ColorDragOnNow, "Colour drag: a gone VR pointer (dashboard hidden or not active) ends the VR drag");
    }
}
