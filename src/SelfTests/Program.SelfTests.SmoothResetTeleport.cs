// Self-tests: Smooth Reset is not for the teleport modes (Single Teleport, Circle, Sweep, Custom): IsUsable table, the wrist's grey bit per mode, no flight from the wrist or the controller, a mode change stops a flight.
using System.Numerics;

internal static partial class Program
{
    private static readonly TeleportMode[] SmoothTeleportModes = [TeleportMode.Teleport, TeleportMode.Circle, TeleportMode.Sweep, TeleportMode.Custom];
    private static readonly TeleportMode[] SmoothDragModes = [TeleportMode.SpaceDrag, TeleportMode.SpaceDrag3D, TeleportMode.Flight];

    private static void TestSmoothResetTeleport()
    {
        try
        {
            // IsUsable: every mode x gimmick on / off (Spiderman on or off): usable only with no gimmick and no teleport mode.
            bool table = true;
            foreach (var mode in Enum.GetValues<TeleportMode>())
                foreach (bool gimmick in new[] { false, true })
                    foreach (bool spiderman in new[] { false, true })
                    {
                        bool expected = !gimmick && !DashboardPanel.IsTeleportCategory(mode);
                        table &= Gimmicks.IsUsable(WristToggle.SmoothReset, gimmick, spiderman, teleportMode: DashboardPanel.IsTeleportCategory(mode)) == expected;
                    }
            Check(table && Gimmicks.IsUsable(WristToggle.SmoothReset, false, false) && !Gimmicks.IsUsable(WristToggle.SmoothReset, false, false, teleportMode: true) &&
                Gimmicks.IsUsable(WristToggle.DirectWalk, true, false, teleportMode: true) && Gimmicks.IsUsable(WristToggle.IdleBobbing, false, false, teleportMode: true),
                "Smooth Reset IsUsable: only with no gimmick and no teleport mode (every mode x gimmick on / off); other buttons are unchanged");

            // The wrist's grey bit.
            foreach (var mode in SmoothTeleportModes.Concat(SmoothDragModes))
            {
                using var wrist = new MainWindow(connectOnShow: false);
                wrist.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:SmoothReset"]);
                wrist.SelectMode(mode);
                bool grey = wrist.WristToggles().IsUnavailable(WristToggle.SmoothReset);
                Check(grey == DashboardPanel.IsTeleportCategory(mode), $"{mode}: the wrist's Smooth reset button is {(grey ? "grey" : "available")} ({(DashboardPanel.IsTeleportCategory(mode) ? "teleport mode" : "drag / flight mode")})");
            }

            // No flight from the wrist, an instant Reset from the controller (override on).
            foreach (var mode in SmoothTeleportModes)
            {
                using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
                using var twin = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
                rig.Window.SetReadyTextsForTest("untouched");
                rig.Window.Act(DashboardAction.WristSmoothReset);
                for (int tick = 0; tick < 20; tick++) rig.Tick();
                Check(!rig.Window.SmoothResetRunning && rig.Window.SmoothResetPhaseForTest != "Starting" && rig.Window.SmoothResetPhaseForTest != "Flying" && rig.Window.ReadyTextsForTest() == ("untouched", "untouched") && rig.Channel!.Velocity == Vector3.Zero && rig.Window.FlightMotionKindForTest == 0,
                    $"{mode}: the wrist press starts no flight and changes nothing");
                rig.Window.Act(DashboardAction.SmoothResetOnController);
                twin.Window.Act(DashboardAction.SmoothResetOnController);
                rig.Tick();
                rig.Tick(reset: PadPressed());
                twin.Tick();
                twin.Window.ResetPlaySpaceForTest();
                Check(!rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Calibration.Matches(twin.Calibration) && rig.Window.ReadyTextsForTest().Ready == twin.Window.ReadyTextsForTest().Ready,
                    $"{mode}: with Override Reset button on the Reset button resets at once (\"{rig.Window.ReadyTextsForTest().Ready}\")");
            }

            // Keep Space Drag active (plain, and with a gimmick page open: Tick shows UpdateInput Space Drag): the picked teleport mode still decides, the Reset is instant.
            foreach (var mode in SmoothTeleportModes)
                foreach (bool onGimmickPage in new[] { false, true })
                {
                    using var rig = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
                    using var twin = new SmoothResetRig(mode, SmoothTurned, SmoothFar);
                    foreach (var w in new[] { rig.Window, twin.Window })
                    {
                        w.Act(DashboardAction.KeepDragActive);
                        if (onGimmickPage) w.Act(DashboardAction.Gimmicks);
                        w.Act(DashboardAction.SmoothResetOnController);
                    }
                    bool pageDrag = rig.Window.PageDragNow == onGimmickPage;
                    rig.Tick();
                    rig.Tick(reset: PadPressed());
                    twin.Tick();
                    twin.Window.ResetPlaySpaceForTest();
                    Check(pageDrag && !rig.Window.SmoothResetRunning && SmoothAtStart(rig) && rig.Calibration.Matches(twin.Calibration),
                        $"{mode} with Keep Space Drag active{(onGimmickPage ? " on a gimmick page (Space Drag input)" : "")}: the Reset button resets at once");
                }

            // A running flight stops when a teleport mode is picked: no stuck state, flight block zero.
            foreach (var mode in SmoothTeleportModes)
            {
                using var rig = new SmoothResetRig(TeleportMode.SpaceDrag, SmoothTurned, SmoothFar);
                rig.Tick();
                bool began = SmoothBegin(rig, out long startAt, out var plan);
                SmoothTickUntil(rig, startAt, plan!.Duration / 3);
                rig.Window.SelectMode(mode);
                for (int tick = 0; tick < 5; tick++) rig.Tick();
                Check(began && !rig.Window.SmoothResetRunning && rig.Window.SmoothResetPhaseForTest != "Flying" && rig.Channel!.Velocity == Vector3.Zero && rig.Window.FlightMotionKindForTest == 0,
                    $"Switching to {mode} while flying stops the flight where it is (no stuck state, flight block zero)");
            }
        }
        finally { AppClock.TestNow = null; SmoothLegacyDriver = false; }
    }
}
