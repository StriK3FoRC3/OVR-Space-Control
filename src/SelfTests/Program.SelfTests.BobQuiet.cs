// Program: self-test checks for the quiet hover (no chaperone call, no disk write while Idle Bobbing runs): the six idle states, the one that still writes, who may carry the bob (BobBlocker), 3D Space Drag's bob (press, stops), closeness to the old path.
using System.Numerics;

internal static partial class Program
{
    /// <summary>The measured counts of the quiet hover checks (one line per state); the result file ends with them.</summary>
    private static readonly List<string> BobQuietLines = [];

    private static void TestBobQuiet()
    {
        try
        {
            BobQuietChecks();
            BobBlockerChecks();
            BobTurn3DChecks();
            BobCloseChecks();
        }
        finally { AppClock.TestNow = null; }
    }

    /// <summary>A 3D Space Drag window after a hold and a release with these release settings: the real Finish writes the command and the glide gravity of the channel.</summary>
    private static BobRig NewTurn3DRig(int glideResistance, int spinResistance, int gravity, bool ceilingBounce, bool bobInDriver = true)
    {
        var rig = new BobRig(TeleportMode.SpaceDrag3D, bobInDriver);
        rig.Window.Set3DReleaseForTest(glideResistance, spinResistance, gravity, ceilingBounce);
        rig.Window.HoldForTest = _ => rig.Driver.Driver.Hold(1, 4, 0, 0, 100);
        rig.Tick(() => rig.Window.ControllerTurnStepForTest(1, false));
        rig.Tick(() => rig.Window.ControllerTurnStepForTest(0, true));
        return rig;
    }

    private static Action Turn3DStep(BobRig rig) => () => rig.Window.ControllerTurnStepForTest(0, false);

    /// <summary>3D Flight after a flight was held and released: the real release writes the command (-101 with Movement resistance 80); its glide is over.</summary>
    private static BobRig NewFlight3DRig(bool bobInDriver = true)
    {
        var rig = new BobRig(TeleportMode.Flight, bobInDriver);
        rig.Window.Act(DashboardAction.Flight3D);
        rig.Driver.Driver.Hold(1, 4, 0, 0, 100, rotationOnly: true);
        rig.Tick(() => rig.Window.UpdateFlyForTest(0, true, rig.Now));
        rig.Window.SetGlideForTest(true, true);
        return rig;
    }

    /// <summary>Waits until the bob owns the flight block (the still-wait of the Space Drag modes included), then runs 10 s of idle ticks and counts.</summary>
    private static (int Reads, int Shown, double Swing, int BadWrites, bool Owned) QuietWindow(BobRig rig, Action path)
    {
        for (int i = 0; i < 1000 && !rig.Window.BobStateForTest.Owns; i++) rig.Tick(path, 11);
        int reads = rig.Reads, shown = rig.Shown, bad = 0, ticks = 0;
        double low = double.MaxValue, high = double.MinValue;
        long until = rig.Now + 10_000;
        while (rig.Now < until)
        {
            if (rig.Tick(path, 8 + ticks++ % 7) > 1) bad++;
            double y = rig.Moved.Y;
            low = Math.Min(low, y);
            high = Math.Max(high, y);
        }
        return (rig.Reads - reads, rig.Shown - shown, high - low, bad, rig.Window.BobStateForTest.Owns);
    }

    // Q: the user's complaint. 10 s of idle ticks through the tick's own update methods: no readCalibration, no showPreview, the bob really swings, one write per tick at most.
    private static void BobQuietChecks()
    {
        // The default bob: intensity 10 cm swings 10 cm up and down (FlightSteering.HoverOffset), one cycle in 6 s.
        double expected = 0;
        for (float phase = 0; phase < 4; phase += .01f) expected = Math.Max(expected, FlightSteering.HoverOffset(phase, AppSettings.DefaultBobbingIntensity));
        var states = new (string Name, Func<BobRig> Make, Func<BobRig, Action> Path, int Command)[]
        {
            ("Q1 Flight Mode 3D after a flight", () => NewFlight3DRig(), rig => BobPathStep(rig, "Flight idle"), -101),
            ("Q2 3D Space Drag, glide 0, spin 0, gravity 0, ceiling bounce", () => NewTurn3DRig(0, 0, 0, true), Turn3DStep, -1),
            ("Q3 3D Space Drag, default resistances", () => NewTurn3DRig(100, 100, 0, false), Turn3DStep, 2),
            ("Q4 Space Drag idle", () => NewBobRig(TeleportMode.SpaceDrag, "Space Drag idle"), rig => BobPathStep(rig, "Space Drag idle"), 0),
            ("Q5 Teleport tab idle", () => NewBobRig(TeleportMode.Teleport, "Teleport (Normal) idle"), rig => BobPathStep(rig, "Teleport (Normal) idle"), 0),
            ("Q6 Keep Space Drag active idle", () => NewBobRig(TeleportMode.Teleport, "Keep Space Drag active idle"), rig => BobPathStep(rig, "Keep Space Drag active idle"), 0),
        };
        foreach (var (name, make, path, command) in states)
        {
            using var rig = make();
            int commandNow = rig.Driver.View.ReadInt32(4);
            var step = path(rig);
            var (reads, shown, swing, bad, owned) = QuietWindow(rig, step);
            BobQuietLines.Add($"Quiet hover {name}: command {commandNow}, readCalibration {reads}, showPreview {shown}, swing {swing * 1000:0.0} mm, ticks with 2+ writes {bad}");
            Check(command == 0 || commandNow == command, $"Quiet hover ({name}): the state is the real one (the driver's command is {commandNow}, expected {command})");
            Check(reads == 0 && shown == 0, $"Quiet hover ({name}): 10 s of idle ticks make no readCalibration call ({reads}) and no showPreview call ({shown})");
            Check(owned && Math.Abs(swing - expected) < .005, $"Quiet hover ({name}): the bob really runs in the driver (owned {owned}, swing {swing * 1000:0.0} mm of {expected * 1000:0.0} mm)");
            Check(bad == 0, $"Quiet hover ({name}): the flight block is written at most once per tick ({bad} ticks with more)");
        }

        // Q7: with gravity in the driver's glide the bob stays with the app (the gravity would pull the height back on every pose): the one case that still calls showPreview.
        using var gravity = NewTurn3DRig(100, 100, 100, false);
        int gravityCommand = gravity.Driver.View.ReadInt32(4), channelGravity = gravity.Driver.Driver.GlideGravity;
        var (gravityReads, gravityShown, gravitySwing, _, gravityOwned) = QuietWindow(gravity, Turn3DStep(gravity));
        BobQuietLines.Add($"Quiet hover Q7 3D Space Drag with gravity: command {gravityCommand}, glide gravity {channelGravity}, readCalibration {gravityReads}, showPreview {gravityShown}, swing {gravitySwing * 1000:0.0} mm");
        Check(gravityCommand < 0 && channelGravity != 0, $"Quiet hover (Q7): the state is a glide with gravity (command {gravityCommand}, gravity {channelGravity})");
        Check(!gravityOwned && gravityShown > 500 && Math.Abs(gravitySwing - expected) < .005, $"Quiet hover (Q7): with gravity in the glide the app moves the play space as before (showPreview {gravityShown}, swing {gravitySwing * 1000:0.0} mm), the driver's flight block is left alone");
    }

    // B: who may carry the bob. From 16 the driver holds a controller; below 0 it glides and only gravity pulls the height back; 0..15 leave a flight offset alone.
    private static void BobBlockerChecks()
    {
        using var rig = new BobRig(TeleportMode.SpaceDrag);
        rig.Tick(() => { });
        var cases = new (int Command, int Gravity, bool Driver)[]
        {
            (-1, 0, true), (-101, 0, true), (-1, 100, false), (-101, -50, false), (-1, 1, false), (-30, 0, true),
            (16, 0, false), (18, 0, false), (16 + 64 * 3 + 5, 0, false),
            (0, 0, true), (2, 0, true), (3, 0, true), (4, 0, true), (15, 0, true), (2, 100, true), (3, 100, true),
        };
        foreach (var path in new[] { BobPath.SpaceDrag, BobPath.Teleport, BobPath.KeepActive, BobPath.Flight, BobPath.Turn3D })
            foreach (var (command, gravity, driver) in cases)
            {
                rig.Driver.View.Write(4, command);
                rig.Driver.View.Write(48, gravity);
                string? blocker = rig.Window.BobBlockerForTest(path);
                Check((blocker is null) == driver, $"BobBlocker ({path}): command {command}, glide gravity {gravity} -> {(driver ? "driver" : "app")} (got {blocker ?? "driver"})");
            }
        Check(rig.Window.BobBlockerForTest(BobPath.None) is not null, "BobBlocker: no path, no driver");
        // 3D Space Drag with gravity 3D set keeps the bob with the app whatever the command is (as before the driver carried this path).
        using var turn = new BobRig(TeleportMode.SpaceDrag3D);
        turn.Tick(() => { });
        turn.Driver.View.Write(4, 3);
        bool free = turn.Window.BobBlockerForTest(BobPath.Turn3D) is null;
        turn.Window.Set3DReleaseForTest(100, 100, 50, false);
        bool held = turn.Window.BobBlockerForTest(BobPath.Turn3D) is not null && turn.Window.BobBlockerForTest(BobPath.SpaceDrag) is null;
        Check(free && held, $"BobBlocker (Turn3D): without 3D gravity the driver may carry it, with 3D gravity the app keeps it (free {free}, held {held})");
    }

    // C: Action pressed mid-bob in 3D Space Drag, the other stops. Every stop writes a zero velocity once, the phase is kept, the bob follows the old path's height.
    private static void BobTurn3DChecks()
    {
        using var rig = NewTurn3DRig(0, 0, 0, true);
        using var reference = NewTurn3DRig(0, 0, 0, true, bobInDriver: false);
        var idle = Turn3DStep(rig);
        var referenceIdle = Turn3DStep(reference);
        double worst = 0;
        void Both(Action step, Action referenceStep, out int writes)
        {
            writes = rig.Tick(step);
            reference.Tick(referenceStep);
            worst = Math.Max(worst, Vector3.Distance(rig.Moved, reference.Moved));
        }
        // The still-wait: nothing is written for 300 ms, then the run starts with one write.
        long released = rig.Now;
        int writesBeforeRun = 0, writesFirst = -1;
        for (int i = 0; i < 200 && !rig.Window.BobStateForTest.Owns; i++) { Both(idle, referenceIdle, out writesFirst); if (!rig.Window.BobStateForTest.Owns) writesBeforeRun += writesFirst; }
        long waited = rig.Now - released;
        for (int i = 0; i < 150; i++) Both(idle, referenceIdle, out _);
        float phase = rig.Window.HoverPhaseForTest;
        bool running = rig.Window.BobStateForTest.Owns && rig.Driver.Velocity.LengthSquared() > 0 && phase > 0;
        // Action pressed (the driver holds): one zero write, no more, the phase stays.
        Both(() => rig.Window.ControllerTurnStepForTest(1, false), () => reference.Window.ControllerTurnStepForTest(1, false), out int pressWrites);
        bool stopped = !rig.Window.BobStateForTest.Owns && rig.Driver.Velocity == Vector3.Zero && rig.Driver.View.ReadInt32(4) >= 16 && rig.Window.HoverPhaseForTest == phase;
        int heldWrites = 0;
        for (int i = 0; i < 30; i++) { Both(() => rig.Window.ControllerTurnStepForTest(1, false), () => reference.Window.ControllerTurnStepForTest(1, false), out int writes); heldWrites += writes; }
        // Released: the still-wait again, then the bob runs through the driver from where the phase was.
        Both(() => rig.Window.ControllerTurnStepForTest(0, true), () => reference.Window.ControllerTurnStepForTest(0, true), out int releaseWrites);
        long releasedAgain = rig.Now;
        int waitWrites = 0, runWrites = -1;
        for (int i = 0; i < 200 && !rig.Window.BobStateForTest.Owns; i++) { Both(idle, referenceIdle, out runWrites); if (!rig.Window.BobStateForTest.Owns) waitWrites += runWrites; }
        long waitedAgain = rig.Now - releasedAgain;
        float resumed = rig.Window.HoverPhaseForTest;
        for (int i = 0; i < 300; i++) Both(idle, referenceIdle, out _);
        Check(waited is >= 300 and < 500 && writesBeforeRun == 0 && writesFirst == 1, $"3D Space Drag bob: after the release nothing is written during the still-wait ({waited} ms, {writesBeforeRun} writes), then one write starts the run ({writesFirst})");
        Check(running && pressWrites == 1 && stopped && heldWrites == 0, $"3D Space Drag bob: Action pressed mid-bob writes one zero velocity ({pressWrites} writes, stopped {stopped}) and nothing while held ({heldWrites})");
        Check(releaseWrites == 0 && waitedAgain is >= 300 and < 500 && waitWrites == 0 && runWrites == 1 && rig.Window.BobStateForTest.Owns, $"3D Space Drag bob: after the release the bob waits {waitedAgain} ms ({waitWrites} writes) and runs through the driver again ({runWrites} write at the start)");
        Check(MathF.Abs(resumed - phase) < .1f && rig.Window.BobStateForTest.Owns, $"3D Space Drag bob: the hover phase is kept over the press ({phase:0.000} -> {resumed:0.000})");
        Check(worst < .002 && rig.Shown == 0, $"3D Space Drag bob: through a press and a release the user ends up where the old path put them, within 2 mm (worst {worst * 1000:0.00} mm, showPreview {rig.Shown})");

        // The other stops: one zero write, the driver's command as the stop leaves it, then quiet; the next run starts again.
        var stops = new (string Name, Action<BobRig> Stop, Func<BobRig, bool> After)[]
        {
            ("Idle Bobbing off", r => { r.Window.Act(DashboardAction.IdleHoverBobbing); r.Window.ControllerTurnStepForTest(0, false); }, r => r.Driver.View.ReadInt32(4) == -1),
            ("dashboard open (CancelAction)", r => r.Window.CancelActionForTest(), r => r.Driver.View.ReadInt32(4) == 3),
            ("mode switch", r => r.Window.SelectMode(TeleportMode.Teleport), r => r.Driver.View.ReadInt32(4) == 3),
            ("Reset", r => r.Window.ResetPlaySpaceForTest(), r => !r.Window.BobServoForTest.Started),
        };
        foreach (var (name, stop, after) in stops)
        {
            using var stopping = NewTurn3DRig(0, 0, 0, true);
            var stoppingIdle = Turn3DStep(stopping);
            for (int i = 0; i < 400; i++) stopping.Tick(stoppingIdle);
            bool was = stopping.Window.BobStateForTest.Owns && stopping.Driver.Velocity.LengthSquared() > 0;
            int stopWrites = stopping.Tick(() => stop(stopping));
            int quiet = 0;
            for (int i = 0; i < 20; i++) quiet += stopping.Tick(() => { });
            Check(was && stopWrites <= 1 && !stopping.Window.BobStateForTest.Owns && stopping.Driver.Velocity == Vector3.Zero && quiet == 0 && after(stopping),
                $"3D Space Drag bob stop ({name}): the bob lets go with at most one zero write ({stopWrites}), nothing after it ({quiet})");
            Check(was && stopWrites == 1 || name == "Reset", $"3D Space Drag bob stop ({name}): the zero velocity is written that same tick ({stopWrites} writes)");
        }
    }

    // D: on the new paths and commands the seen position follows the old path's bob within 2 mm, one write per tick, no showPreview.
    private static void BobCloseChecks()
    {
        var cases = new (string Name, TeleportMode Mode, int Command, Func<BobRig, Action> Path)[]
        {
            ("Turn3D with command -1", TeleportMode.SpaceDrag3D, -1, Turn3DStep),
            ("Flight with command -101", TeleportMode.Flight, -101, rig => () => rig.Window.UpdateFlyForTest(0, false, rig.Now)),
        };
        foreach (var (name, mode, command, makePath) in cases)
        {
            using var rig = new BobRig(mode);
            using var reference = new BobRig(mode, bobInDriver: false);
            rig.Driver.View.Write(4, command);
            reference.Driver.View.Write(4, command);
            var path = makePath(rig);
            var referencePath = makePath(reference);
            int badWrites = 0, firstOwned = -1;
            double worst = 0;
            for (int i = 0; i < 2000; i++)
            {
                int ms = 8 + i % 7;
                int writes = rig.Tick(path, ms);
                reference.Tick(referencePath, ms);
                if (rig.Window.BobStateForTest.Owns && firstOwned < 0) firstOwned = i;
                if (firstOwned >= 0)
                {
                    if (writes != 1) badWrites++;
                    worst = Math.Max(worst, Vector3.Distance(rig.Moved, reference.Moved));
                }
            }
            Check(firstOwned >= 0 && rig.Shown == 0 && badWrites == 0, $"Bob closeness ({name}): the bob runs in the driver from tick {firstOwned}, one write per tick ({badWrites} off), no showPreview ({rig.Shown})");
            Check(reference.Shown > 500 && worst < .002, $"Bob closeness ({name}): the user ends up where the old path put them, within 2 mm (worst {worst * 1000:0.00} mm; the old path made {reference.Shown} showPreview calls)");
        }
    }
}
