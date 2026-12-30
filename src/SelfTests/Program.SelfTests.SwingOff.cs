// Self-tests: Swing's off paths, the wrist's grey rules, the arm's gates and the driver model's swing step (part of topic TestSwing).
using System.Numerics;
using System.Reflection;

internal static partial class Program
{
    /// <summary>A rig in mid-swing: on, pushed, a second later.</summary>
    private static SwingRig Swinging()
    {
        var swing = new SwingRig(SwingStart);
        swing.On();
        swing.Push();
        return swing;
    }

    private static void SwingOffChecks()
    {
        // The wrist's button: settle flag, still on, about 2 s; then off with epoch 0, at the start, the mode back. Boost and Reset do nothing meanwhile.
        using (var swing = Swinging())
        {
            var view = swing.View;
            var window = swing.Window;
            bool swinging = MathF.Abs(view.Angle) + MathF.Abs(view.Rate) > .05f && !swing.AtStart(SwingStart);
            window.Act(SwingToggle);
            swing.Ticks(3);
            bool settling = window.SwingSwitchedOn && window.IsGimmickOn && view.Flags == 1 && view.State == 2 && view.Epoch != 0 && window.PanelStateNow.Status == "Swing is coming to rest.";
            int pushes = view.Pushes;
            swing.Boost = true;
            swing.Ticks(1, PadPressed());
            swing.Ticks(3, PadHeld());
            swing.Ticks(1, PadPressed());
            swing.Ticks(1);
            swing.Boost = false;
            bool ignored = view.Pushes == pushes && view.Homes == 0 && view.Brake == 0 && view.Command == 2 && window.SwingSwitchedOn;
            swing.Seconds(1.5);
            bool notYet = window.SwingSwitchedOn;
            swing.Seconds(.6);
            Check(swinging && settling && ignored && notYet && !window.SwingSwitchedOn && !window.IsGimmickOn && view.Epoch == 0 && swing.AtStart(SwingStart) && window.PanelStateNow.Mode == TeleportMode.SpaceDrag3D &&
                window.PanelStateNow.Status == "Swing off.",
                "Off by the wrist button: an eased settle of 2 s (Boost and Reset do nothing), then off at the low point and the mode is back");
        }

        using (var swing = Swinging())
        {
            swing.Window.Act(SwingToggle);
            swing.Seconds(.5);
            swing.Window.Act(SwingToggle);
            bool atOnce = !swing.Window.SwingSwitchedOn && swing.View.Epoch == 0;
            swing.Ticks(3);
            Check(atOnce && swing.AtStart(SwingStart), "A second press ends the settle at once");
        }

        using (var swing = new SwingRig(SwingStart))
        {
            swing.On();
            swing.Window.Act(SwingToggle);
            Check(!swing.Window.SwingSwitchedOn && swing.View.Epoch == 0, "A swing that hangs at rest goes off at once");
        }

        using (var swing = Swinging())
        {
            swing.Window.Act(SwingToggle);
            swing.Rig.PosesRun = false;
            swing.Seconds(5.9);
            bool waits = swing.Window.SwingSwitchedOn;
            swing.Seconds(.2);
            Check(waits && !swing.Window.SwingSwitchedOn && swing.View.Epoch == 0, "No state 3 within 6 s: off at once");
        }

        using (var swing = Swinging())
        {
            swing.Window.Act(SwingToggle);
            swing.Ticks(2);
            swing.Window.AssumeDriverReady(false);
            swing.Ticks(1);
            Check(!swing.Window.SwingSwitchedOn && swing.View.Epoch == 0, "The driver lost while settling: off at once");
        }

        using (var swing = Swinging())
        {
            swing.Window.Act(SwingToggle);
            swing.Ticks(2);
            swing.Window.DisconnectForTest();
            Check(!swing.Window.SwingSwitchedOn && swing.View.Epoch == 0, "A disconnect while settling: off at once");
        }

        using (var swing = Swinging())
        {
            swing.Window.Act(SwingToggle);
            swing.Seconds(2.5, dashboard: true);
            Check(!swing.Window.SwingSwitchedOn && swing.View.Epoch == 0 && swing.AtStart(SwingStart), "The settle runs with the dashboard open too");
        }

        // A mode choice in mid-swing: back at the low point at once.
        using (var swing = Swinging())
        {
            swing.Window.SelectMode(TeleportMode.Flight);
            bool atOnce = !swing.Window.SwingSwitchedOn && swing.View.Epoch == 0;
            swing.Ticks(3);
            Check(atOnce && swing.AtStart(SwingStart) && swing.Window.PanelStateNow.Mode == TeleportMode.Flight, "A mode choice in mid-swing puts you back at the low point and changes the mode");
        }

        // Another gimmick: the same, and its level waits for the homed offset (nothing is turned or folded away).
        foreach (int page in new[] { Gimmicks.FreezePage, Gimmicks.RubberBandPage, Gimmicks.DirectWalkPage })
        {
            using var swing = Swinging();
            var rig = swing.Rig;
            int shown = rig.Shown;
            swing.Window.Act(DashboardAction.GimmickToggle + page);
            bool waits = !swing.Window.SwingSwitchedOn && swing.View.Epoch == 0 && swing.Window.DriverLevellingNow && !swing.AtStart(SwingStart);
            bool turned = false;
            for (int i = 0; i < 150; i++)
            {
                swing.Ticks(1);
                turned |= swing.View.Command is 0 or 4;
            }
            Check(waits && !turned && !swing.Window.DriverLevellingNow && swing.AtStart(SwingStart) && rig.Shown == shown && Gimmicks.All[page].IsOn(swing.Window),
                $"Switching from a swing to {Gimmicks.All[page].Name} ends at the start offset: its level waits for two publishes and finds nothing to do (waits {waits}, turned {turned}, offset {rig.Translation})");
        }
    }

    /// <summary>Whether <paramref name="caller"/> of the window has a call of <paramref name="callee"/> in its code: the rigs run their own tick, so a call missing from the real one would not show there.</summary>
    private static bool WindowCalls(string caller, string callee)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var code = typeof(MainWindow).GetMethod(caller, flags)!.GetMethodBody()!.GetILAsByteArray()!;
        int token = typeof(MainWindow).GetMethod(callee, flags)!.MetadataToken;
        for (int at = 0; at + 4 < code.Length; at++)
            if (code[at] == 0x28 && BitConverter.ToInt32(code, at + 1) == token) return true; // 0x28 = call
        return false;
    }

    private static void SwingGateChecks()
    {
        Check(WindowCalls("TickCore", "UpdateFreeze") && WindowCalls("TickCore", "UpdateSwing"), "The real tick runs Freeze's and Swing's update");

        // The dashboard's status text goes when the dashboard closes.
        using (var swing = new SwingRig(SwingStart))
        {
            swing.On();
            swing.Ticks(3, dashboard: true);
            bool told = swing.Window.PanelStateNow.Status == "Close the SteamVR dashboard to use Action.";
            swing.Ticks(2);
            var (ready, status) = swing.Window.ReadyTextsForTest();
            Check(told && status == ready && status != "Close the SteamVR dashboard to use Action.", "After the dashboard the status is the ready text again while swinging: " + status);
        }

        // The apps see the head two publishes late: the arm after a home still puts the pivot above the unmoved head.
        using (var swing = new SwingRig(SwingStart))
        {
            var view = swing.View;
            var rig = swing.Rig;
            rig.HeadLag = 2;
            swing.On();
            swing.Push(.6);
            float changedAt = view.Angle;
            swing.Window.Act(DashboardAction.SwingPivotUp);
            swing.Ticks(12);
            var pivot = view.Point;
            swing.Push(.6);
            float resetAt = view.Angle;
            swing.Window.Act(DashboardAction.Reset);
            swing.Ticks(12);
            Check(MathF.Abs(changedAt) > .03f && MathF.Abs(resetAt) > .03f && Vector3.Distance(pivot, new(rig.RawHead.X, 3.1f, rig.RawHead.Z)) < 1e-4f &&
                Vector3.Distance(view.Point, new(rig.RawHead.X, 3.1f, rig.RawHead.Z)) < 1e-4f,
                $"With the head two publishes late, a Pivot height change and a Reset in mid-swing arm at the exact pivot (angles {changedAt:0.000}, {resetAt:0.000} rad; pivots {pivot}, {view.Point}, head {rig.RawHead})");
        }

        // The wrist's select and Boost share a trigger: held on from a wrist click it is no push when the laser leaves the menu.
        using (var swing = new SwingRig(SwingStart))
        {
            var view = swing.View;
            swing.On();
            swing.Ticks(2);
            swing.Select = true; // the laser is on the menu: its action set takes the trigger, Boost reads up
            swing.Ticks(3);
            (swing.Select, swing.Boost) = (false, true); // off the menu, the trigger still held
            swing.Ticks(10);
            int held = view.Pushes;
            swing.Boost = false;
            swing.Ticks(2);
            swing.Boost = true;
            swing.Ticks(3);
            Check(held == 0 && view.Pushes == 1, $"A wrist click whose trigger is still held off the menu is no push ({held}); released and pressed again it is one ({view.Pushes})");
        }

        // The dashboard's Show boundaries switch and the Idle Bobbing page's switch refuse while Swing is on.
        using (var swing = new SwingRig(SwingStart))
        {
            var window = swing.Window;
            swing.On();
            var settings = window.SettingsNow;
            bool grids = window.PanelStateNow.ShowDragGrids;
            window.Act(DashboardAction.ShowDragGrids);
            bool gridsRefused = window.PanelStateNow.ShowDragGrids == grids && window.PanelStateNow.Status == "Turn Swing off to change Show boundaries.";
            window.Act(DashboardAction.IdleHoverBobbing);
            Check(gridsRefused && window.SettingsNow.IdleBobbing == settings.IdleBobbing && window.PanelStateNow.Status == "Turn Swing off to change Idle bobbing.",
                "Show boundaries and the Idle Bobbing page's switch refuse with a text while Swing is on and change nothing");
        }

        // The pivot height counts from the real floor, also in a raised play space.
        using (var swing = new SwingRig(Vector3.Zero))
        {
            var view = swing.View;
            var rig = swing.Rig;
            swing.On();
            float before = view.Point.Y;
            swing.Window.ResetPlaySpaceForTest(new ResetPose(0, 1, 0, 0, 0, 0));
            swing.Ticks(10);
            float raised = Vector3.Distance(rig.Calibration.Origin.Position, rig.Start.Origin.Position);
            Check(MathF.Abs(before - 3) < 1e-4f && MathF.Abs(raised - 1) < 1e-4f && view.State == 1 && MathF.Abs(view.Point.Y - 3) < 1e-4f,
                $"In a play space raised by {raised:0.00} m the pivot is still Pivot height over the real floor ({before:0.000} m, then {view.Point.Y:0.000} m)");
        }

        // The axis and the pivot undo the driver's offset: a start offset with a yaw.
        using (var swing = new SwingRig(SwingStart, turned: Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.1f)))
        {
            var view = swing.View;
            var rig = swing.Rig;
            swing.On();
            var forward = Vector3.Transform(-Vector3.UnitZ, rig.RawOrientation);
            var axis = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new Vector3(forward.X, 0, forward.Z)), Vector3.UnitY));
            Check(RotationDegrees(rig.Rotation) > 60 && Vector3.Distance(view.Axis, axis) < 1e-4f && Vector3.Distance(view.Point, new(rig.RawHead.X, 3, rig.RawHead.Z)) < 1e-4f,
                $"With a turned start offset the axis and the pivot are in the raw frame (axis {view.Axis}, wanted {axis}; pivot {view.Point})");
        }

        // The arm's gates. A SET the driver has not run yet:
        using (var swing = new SwingRig(Vector3.Zero))
        {
            var view = swing.View;
            swing.Rig.PosesRun = false;
            swing.Window.Act(SwingToggle);
            bool sent = swing.Driver.SetOffsetTurn(7, Vector3.UnitY, 0, Vector3.Zero);
            swing.Ticks(20);
            bool held = view.Epoch == 0 && swing.Driver.TurnSetPending;
            swing.Rig.PosesRun = true;
            swing.Ticks(8);
            Check(sent && held && view.Epoch != 0, "Swing does not arm while a turn SET is pending");
        }

        // A Reset the driver has not seen yet:
        using (var swing = new SwingRig(Vector3.Zero))
        {
            var view = swing.View;
            swing.Rig.PosesRun = false;
            swing.Window.Act(DashboardAction.Reset);
            swing.Window.Act(SwingToggle);
            swing.Ticks(100);
            bool held = view.Epoch == 0 && !swing.Driver.ResetSeen;
            swing.Rig.PosesRun = true;
            swing.Ticks(8);
            Check(held && view.Epoch != 0, "Right after a Reset Swing arms only once the driver has seen it");
        }

        // An offset that is half written:
        using (var swing = new SwingRig(SwingStart))
        {
            var view = swing.View;
            swing.Rig.PosesRun = false;
            int sequence = view.Raw.ReadInt32(60);
            view.Raw.Write(60, sequence | 1);
            swing.Window.Act(SwingToggle);
            swing.Ticks(20);
            bool held = view.Epoch == 0;
            view.Raw.Write(60, sequence);
            swing.Ticks(3);
            Check(sequence != 0 && held && view.Epoch != 0, "Swing does not arm on an offset it cannot read consistently");
        }

        // A garbage but finite head at the arm (the pivot is beyond the driver's limit): nothing is written and it stays on; good data again arms it and a Boost swings.
        using (var swing = new SwingRig(SwingStart))
        {
            var view = swing.View;
            var rig = swing.Rig;
            var head = rig.RawHead;
            rig.RawHead = head + new Vector3(200000, 0, 0);
            swing.Ticks(2);
            swing.On();
            string status = swing.Window.PanelStateNow.Status;
            swing.Ticks(20);
            bool refused = view.Epoch == 0 && view.Command == 2 && view.Raw.ReadInt32(768) == 0 && swing.Window.SwingSwitchedOn && swing.Window.SwingRopeNow is null && swing.Window.PanelStateNow.Status == status;
            rig.RawHead = head;
            swing.Ticks(8);
            bool armed = view.Epoch != 0 && view.Ack == view.Epoch && view.State == 1 && swing.Window.SwingRopeNow is not null && Vector3.Distance(view.Point, new(head.X, 3, head.Z)) < 1e-4f;
            int epoch = view.Epoch;
            swing.Push(.6);
            Check(refused && armed && view.Epoch == epoch && MathF.Abs(view.Angle) > .03f,
                $"A pivot the driver refuses is armed again from good data and Boost swings (refused {refused}, armed {armed}, epoch {epoch}, angle {view.Angle:0.000} rad, pivot {view.Point})");
        }

        // To Australian mode in mid-swing, with a lift in the offset the swing started from (moved in under the swing): home first, then the level folds that start offset.
        using (var swing = Swinging())
        {
            var view = swing.View;
            var rig = swing.Rig;
            rig.Translation.Y += .3f;
            swing.Ticks(2);
            var lifted = SwingStart + new Vector3(0, .3f, 0);
            var calibration = rig.Calibration.Origin;
            swing.Window.Act(DashboardAction.GimmickToggle + Gimmicks.AustralianPage);
            bool waits = !swing.Window.SwingSwitchedOn && view.Epoch == 0 && swing.Window.DriverLevellingNow && !swing.AtStart(lifted);
            Vector3? homed = null;
            bool early = false;
            for (int i = 0; i < 150; i++)
            {
                swing.Ticks(1);
                if (homed is not null) continue;
                if (swing.AtStart(lifted)) homed = rig.AppSeen;
                else early |= view.Command is 0 or 4;
            }
            Check(waits && !early && homed is { } seen && Vector3.Distance(rig.AppSeen, seen) < .002f && !swing.Window.DriverLevellingNow && swing.AtStart(Vector3.Zero) &&
                rig.Calibration.Origin != calibration && swing.Window.AustralianSwitchedOn,
                $"Switching from a swing to Australian mode ends on the start offset first, then the level folds it into the play space (waits {waits}, early {early}, homed {homed is not null}, offset {rig.Translation})");
        }
    }

    private static void SwingWristChecks()
    {
        foreach (var toggle in new[] { WristToggle.Boundaries, WristToggle.IdleBobbing, WristToggle.ResetOffset })
            Check(Gimmicks.IsUsable(toggle, true, false) && !Gimmicks.IsUsable(toggle, true, false, swingOn: true), $"{toggle} works with a gimmick, not with Swing");
        Check(Gimmicks.IsUsable(WristToggle.Swing, true, false, swingOn: true) && Gimmicks.IsUsable(WristToggle.Freeze, true, false, swingOn: true), "The gimmicks' own buttons work while Swing is on");

        using var swing = new SwingRig(Vector3.Zero);
        var window = swing.Window;
        WristToggle[] greyed = [WristToggle.IdleBobbing, WristToggle.Walls, WristToggle.Boundaries, WristToggle.FloorBounce, WristToggle.CeilingBounce, WristToggle.Upright, WristToggle.SmoothReset,
            WristToggle.ResetOffset, WristToggle.RollForward45, WristToggle.RollBack45, WristToggle.RollForward90, WristToggle.RollBack90];
        window.SetWristGrid(8, 3, [.. greyed.Select(toggle => $"toggle:{toggle}"), "toggle:Swing"]);
        swing.On();
        var toggles = window.WristToggles();
        var entries = window.WristLayoutNow.Entries;
        int bob = entries.ToList().FindIndex(entry => entry.Toggle == WristToggle.IdleBobbing), own = entries.ToList().FindIndex(entry => entry.Toggle == WristToggle.Swing);
        Check(greyed.All(toggles.IsUnavailable) && !toggles.IsUnavailable(WristToggle.Swing) && toggles.IsOn(WristToggle.Swing) && window.WristHoverable(bob, toggles) == -1 && window.WristHoverable(own, toggles) == own,
            "While Swing is on every other toggle is greyed (Idle bobbing loses its hover too); the Swing button is not");
        var before = window.SettingsNow;
        bool grids = window.PanelStateNow.ShowDragGrids;
        window.Act(DashboardAction.WristBobbingAll);
        window.Act(DashboardAction.ShowDragGrids);
        window.Act(DashboardAction.WristResetOffset);
        var after = window.SettingsNow;
        Check(after.IdleBobbing == before.IdleBobbing && window.PanelStateNow.ShowDragGrids == grids && after.ResetOffsetSlot == before.ResetOffsetSlot,
            "Idle bobbing, Show boundaries and the Offset button do nothing while Swing is on");
        window.Act(SwingToggle);
        toggles = window.WristToggles();
        window.Act(DashboardAction.WristBobbingAll);
        window.Act(DashboardAction.ShowDragGrids);
        Check(!toggles.IsUnavailable(WristToggle.IdleBobbing) && window.WristHoverable(bob, toggles) == bob && window.SettingsNow.IdleBobbing != before.IdleBobbing && window.PanelStateNow.ShowDragGrids != grids,
            "Off again, they work");
    }

    private static void SwingModelChecks()
    {
        // The driver model's own rules (the app never writes these): a new epoch over a running swing homes it first; command 0 leaves it hanging at rest; a dead app clears it for good.
        using var swing = Swinging();
        var view = swing.View;
        var rig = swing.Rig;
        var driver = swing.Driver;
        var block = new RotationDriver.SwingBlock(500, false, false, view.Point, view.Axis, view.Omega2, 0, 0, 0, view.Zone, 0, view.PushRate, 0);
        swing.Window.UseSpaceForTest(rig.Space);
        rig.Window.AssumeDriverReady(false); // the window writes nothing from here on
        swing.Ticks(2);
        driver.SetSwing(block);
        rig.DriverRuns(3);
        bool homed = view.Ack == 500 && view.State == 1 && view.Angle == 0 && swing.AtStart(SwingStart);
        driver.SetSwing(block with { PushCount = 1 });
        rig.DriverRuns(90);
        bool moved = view.Angle != 0 && !swing.AtStart(SwingStart);
        driver.StopSwing();
        rig.DriverRuns(2);
        bool stopped = view.Ack == 0 && view.State == 0 && swing.AtStart(SwingStart);
        Check(homed && moved && stopped, "Model: a new epoch homes a running swing first; epoch 0 homes it");

        driver.SetSwing(block with { Epoch = 501 });
        rig.DriverRuns(2);
        driver.SetSwing(block with { Epoch = 501, PushCount = 1 });
        rig.DriverRuns(45);
        view.Raw.Write(4, 0);
        rig.DriverRuns(3);
        view.Raw.Write(4, 2);
        rig.DriverRuns(10);
        bool rest = view.State == 1 && view.Angle == 0 && view.Rate == 0 && swing.AtStart(Vector3.Zero);
        rig.BandAppDead = true;
        rig.DriverRuns(2);
        bool dead = view.Ack == 0 && view.State == 0;
        rig.BandAppDead = false;
        rig.DriverRuns(5);
        Check(rest && dead && view.Ack == 0, "Model: after command 0 the swing hangs at rest at zero; a dead app clears it and the stale block does not run again");
    }
}
