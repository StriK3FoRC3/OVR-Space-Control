// Self-tests: Swing (topic TestSwing): pivot and axis maths, the driver glue on SmoothResetRig's driver model (arm, re-arm, lost driver), Reset and Boost, the pause, Reset and the settings while it runs.
// The off paths, the wrist and the model itself are in Program.SelfTests.SwingOff.cs.
using System.Numerics;

internal static partial class Program
{
    private static readonly DashboardAction SwingToggle = DashboardAction.GimmickToggle + Gimmicks.SwingPage;
    /// <summary>Where the start offset of the Swing rigs puts the tracked space: moved on the floor, so ending "at the start" is more than ending at zero.</summary>
    private static readonly Vector3 SwingStart = new(.8f, 0, -.5f);

    /// <summary>SmoothResetRig with a Boost button.</summary>
    private sealed class SwingRig : IDisposable
    {
        public readonly SmoothResetRig Rig;
        public bool Boost, Select;

        public SwingRig(Vector3 start, bool bobbing = false, TeleportMode mode = TeleportMode.SpaceDrag3D, Quaternion? turned = null)
        {
            Rig = new SmoothResetRig(mode, turned ?? Quaternion.Identity, start, bobbing: bobbing);
            Window.BoostHeldForTest = () => Boost;
            Window.WristSelectHeldForTest = () => Select;
            Ticks(2);
        }

        public MainWindow Window => Rig.Window;
        public MemoryMappedViewAccessorOf View => new(Rig.Channel!.View);
        public RotationDriver Driver => Rig.Channel!.Driver;

        public void Ticks(int ticks, DigitalAction reset = default, DigitalAction action = default, bool dashboard = false)
        {
            for (int i = 0; i < ticks; i++) Rig.Tick(action, reset, dashboard: dashboard);
        }

        public void Seconds(double seconds, bool dashboard = false) => Ticks((int)Math.Round(seconds * 1000 / 11), dashboard: dashboard);

        /// <summary>One press of Reset (the changed tick, then <paramref name="held"/> more), and the release.</summary>
        public void PressReset(int held = 2)
        {
            Ticks(1, PadPressed());
            Ticks(held, PadHeld());
            Ticks(1);
        }

        /// <summary>One press of Boost, then <paramref name="seconds"/>.</summary>
        public void Push(double seconds = 1)
        {
            Boost = true;
            Ticks(3);
            Boost = false;
            Seconds(seconds);
        }

        public void On()
        {
            Window.Act(SwingToggle);
            Ticks(5);
        }

        /// <summary>The offset is back where the swing started, level.</summary>
        public bool AtStart(Vector3 start) => Vector3.Distance(Rig.Translation, start) < 1e-4f && RotationDegrees(Rig.Rotation) < .01;

        public void Dispose() => Rig.Dispose();
    }

    /// <summary>The swing block and the driver's answer, by name.</summary>
    private readonly record struct MemoryMappedViewAccessorOf(System.IO.MemoryMappedFiles.MemoryMappedViewAccessor Raw)
    {
        public int Command => Raw.ReadInt32(4);
        public int Sequence => Raw.ReadInt32(892);
        public int Epoch => Raw.ReadInt32(896);
        public int Flags => Raw.ReadInt32(900);
        public Vector3 Point => new(Raw.ReadSingle(904), Raw.ReadSingle(908), Raw.ReadSingle(912));
        public Vector3 Axis => new(Raw.ReadSingle(916), Raw.ReadSingle(920), Raw.ReadSingle(924));
        public float Omega2 => Raw.ReadSingle(928);
        public float Drag => Raw.ReadSingle(932);
        public float Brake => Raw.ReadSingle(936);
        public float Friction => Raw.ReadSingle(940);
        public float Zone => Raw.ReadSingle(944);
        public int Pushes => Raw.ReadInt32(948);
        public float PushRate => Raw.ReadSingle(952);
        public int Homes => Raw.ReadInt32(956);
        public int Ack => Raw.ReadInt32(960);
        public int State => Raw.ReadInt32(964);
        public float Angle => Raw.ReadSingle(968);
        public float Rate => Raw.ReadSingle(972);
    }

    private static void TestSwing()
    {
        SwingMathChecks();
        SwingArmChecks();
        SwingButtonChecks();
        SwingWhileOnChecks();
        SwingOffChecks();
        SwingWristChecks();
        SwingGateChecks(); // the status text, the head lag, the wrist trigger, the refusals, pivot and axis, the arm's gates (Program.SelfTests.SwingOff.cs)
        SwingModelChecks();
        SwingDirectionChecks();
        SwingRopeChecks();
        SwingTextChecks();
    }

    private static void SwingRopeChecks()
    {
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-4f;
        var pivot = new Vector3(1, 3, 2);
        var rest = Swing.Rope(pivot, Vector3.UnitX, Vector3.UnitY, 2.5f, 0);
        var led = Swing.Rope(pivot, Vector3.UnitX, Vector3.UnitY, 2.5f, .1f);
        var forward = new Vector3(0, 2.5f * (1 - MathF.Cos(.1f)), -2.5f * MathF.Sin(.1f));
        Check(rest.Length == 3 && Near(rest[0].From, new(.7f, 3, 2)) && Near(rest[0].To, new(1.3f, 3, 2)) && Near(rest[1].From, rest[0].From) && Near(rest[1].To, new(.7f, .5f, 2)) &&
            Near(rest[2].From, rest[0].To) && Near(rest[2].To, new(1.3f, .5f, 2)),
            "The rope is a 0.6 m bar at the pivot across the swing and a rope from each end down to the seat height");
        Check(led[0] == rest[0] && Near(led[1].To, rest[1].To + forward) && Near(led[2].To, rest[2].To + forward), "The lead turns the ropes ahead about the pivot; the bar stays");

        var eye = new Vector3(1, 1.7f, 4);
        var quad = Swing.RopeQuad(rest[1].From, rest[1].To, eye);
        var onLine = Swing.RopeQuad(Vector3.Zero, Vector3.UnitY, new(0, 5, 0));
        Check(quad is { Length: 2.5f } q && Near(q.Pose.Position, (rest[1].From + rest[1].To) / 2) && Near(q.Pose.Rotate(Vector3.UnitX), -Vector3.UnitY) &&
            Vector3.Dot(q.Pose.Rotate(Vector3.UnitZ), eye - q.Pose.Position) > 0 && MathF.Abs(Vector3.Dot(q.Pose.Rotate(Vector3.UnitY), eye - q.Pose.Position)) < 1e-4f &&
            onLine is { } flat && float.IsFinite(flat.Pose.Rotate(Vector3.UnitZ).LengthSquared()) && Swing.RopeQuad(pivot, pivot, eye) is null,
            "A rope line's quad lies along the line and faces the eye; an eye on the line still gives a quad, a line without length none");

        using var swing = new SwingRig(SwingStart);
        var view = swing.View;
        var rig = swing.Rig;
        bool off = swing.Window.SwingRopeShown(.011f) is null;
        swing.On();
        var origin = rig.Space.CurrentCalibration().Origin;
        Vector3 Shown(Vector3 raw) => origin.Unrotate(Vector3.Transform(raw, rig.Rotation) + rig.Translation - origin.Position);
        var still = swing.Window.SwingRopeShown(.011f)!.Value;
        swing.Push(.6);
        var moving = swing.Window.SwingRopeShown(0)!.Value;
        var want = Swing.Rope(view.Point, view.Axis, Vector3.UnitY, 2.5f, 0);
        Check(off && view.Rate != 0 && moving.Lines.Zip(want).All(pair => Near(pair.First.From, Shown(pair.Second.From)) && Near(pair.First.To, Shown(pair.Second.To))) &&
            Near(moving.Lines[0].From, still.Lines[0].From) && Near(moving.Lines[0].To, still.Lines[0].To) && Vector3.Distance(moving.Lines[1].To, still.Lines[1].To) > .05f,
            $"The shown rope goes through the driver's offset: the bar stays, the ropes swing with you (rate {view.Rate:0.000}, moved {Vector3.Distance(moving.Lines[1].To, still.Lines[1].To):0.000} m)");
        var ahead = swing.Window.SwingRopeShown(.1f)!.Value;
        Vector3 Down((Vector3 From, Vector3 To) line) => Vector3.Normalize(line.To - line.From);
        float between = MathF.Acos(Math.Clamp(Vector3.Dot(Down(ahead.Lines[1]), Down(moving.Lines[1])), -1, 1));
        Check(MathF.Abs(between - MathF.Abs(view.Rate) * .1f) < 2e-3f && Vector3.Dot(Down(ahead.Lines[1]) - Down(moving.Lines[1]), Down(moving.Lines[1]) - Down(still.Lines[1])) * MathF.Sign(view.Rate * view.Angle) > 0,
            $"The rope leads by the swing's speed times the frame time ({between:0.0000} rad at {view.Rate:0.000} rad/s)");
    }

    private static void SwingTextChecks()
    {
        var gimmicks = InfoPages.Topics.First(topic => topic.Title == "Gimmicks");
        Check(gimmicks.Paragraphs.Any(p => p.StartsWith("Swing hangs you") && p.Contains("Boost gives one short push") && p.Contains("Hold Reset to brake") && p.Contains("Press Reset twice quickly") &&
            p.Contains("Pivot height (cm)") && p.Contains("Boost strength (%)") && p.Contains("Brake strength (%)")), "The Info page tells about Swing in the Gimmicks topic: push, brake, double press and the three settings");

        using var swing = new SwingRig(SwingStart);
        swing.On();
        swing.Push(.6);
        var view = swing.View;
        string line = swing.Window.SystemInfoForTest().Split('\n').First(text => text.StartsWith("Swing: ")).Trim();
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        Check(line.StartsWith("Swing: on True, settling False,") && line.Contains($"epoch {view.Epoch}, driver ack {view.Ack}, driver state 1 ") &&
            view.Rate != 0 && line.Contains(string.Create(ci, $"angle {view.Angle:0.000} rad, rate {view.Rate:0.000} rad/s")), "The debug report has a Swing line with epoch, ack, state, angle and rate: " + line);
    }

    private static void SwingMathChecks()
    {
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-5f;
        var up = Vector3.UnitY;
        var head = new Vector3(1, 1.7f, 2);
        var (high, rope) = Swing.Pivot(head, up, Vector3.Zero, 3);
        var (low, shortRope) = Swing.Pivot(head, up, Vector3.Zero, 2);
        var (tall, longRope) = Swing.Pivot(new(0, 5, 0), up, Vector3.Zero, 3);
        var (raised, raisedRope) = Swing.Pivot(head, up, new(7, 1, -3), 3);
        Check(Near(high, new(1, 3, 2)) && Math.Abs(rope - 2.5f) < 1e-5f && Near(low, new(1, 2.2f, 2)) && Math.Abs(shortRope - 1.7f) < 1e-5f && Near(tall, new(0, 5.5f, 0)) && Math.Abs(longRope - 5) < 1e-5f &&
            Near(raised, new(1, 4, 2)) && Math.Abs(raisedRope - 2.5f) < 1e-5f,
            "The pivot is straight above the head at Pivot height over the floor, at least 0.5 m above the head; the rope ends at the seat, 0.5 m above the floor");

        // A positive angle moves the head, hanging under the pivot, forward.
        bool forward = true;
        foreach (var (yaw, pitch) in new[] { (0f, 0f), (1.2f, .5f), (-2.5f, -1f), (3f, 1.2f) })
        {
            var look = Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0);
            var ahead = Vector3.Transform(-Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(yaw, 0, 0));
            var axis = Swing.Axis(up, Vector3.Transform(-Vector3.UnitZ, look), Vector3.Transform(Vector3.UnitY, look));
            forward &= axis is { } found && Math.Abs(found.Length() - 1) < 1e-5f && Math.Abs(Vector3.Dot(found, up)) < 1e-5f &&
                Vector3.Distance(Vector3.Transform(-up, Quaternion.CreateFromAxisAngle(found, .1f)) + up, ahead * MathF.Sin(.1f) + up * (1 - MathF.Cos(.1f))) < 1e-5f;
        }
        var level = Swing.Axis(up, -Vector3.UnitZ, up);
        var down = Swing.Axis(up, -up, -Vector3.UnitZ);
        var over = Swing.Axis(up, up, Vector3.UnitZ);
        var nearlyDown = Swing.Axis(up, new(.1f, -1, 0), -Vector3.UnitZ);
        Check(forward && level is { } ax && Near(ax, Vector3.UnitX) && down is { } d && Near(d, Vector3.UnitX) && over is { } o && Near(o, Vector3.UnitX) && nearlyDown is { } nd && Near(nd, Vector3.UnitX) &&
            Swing.Axis(up, -up, up) is null,
            "The axis is horizontal across the look, a positive angle goes forward; looking nearly straight down or up takes the head's up vector (or minus it)");

        Check(Math.Abs(Swing.Omega2(.5f) - 19.62f) < 1e-4f && Math.Abs(Swing.PushRate(2.5f, 300) - .84f) < 1e-6f && Math.Abs(Swing.BrakeRate(2.5f, 100) - 2 * MathF.Sqrt(9.81f / 2.5f)) < 1e-5f &&
            Math.Abs(Swing.BrakeRate(100, 100) - 2 * MathF.Sqrt(.0981f)) < 1e-5f && Math.Abs(Swing.BrakeRate(.5f, 50) - MathF.Sqrt(19.62f)) < 1e-5f && Swing.BrakeRate(2.5f, 0) == 0 &&
            Math.Abs(Swing.Zone(.5f) - MathF.PI / 3) < 1e-5f,
            "omega2, push, foot brake (twice the swing's frequency at 100 %; 0 % is no brake) and the zone follow the rope");
    }

    private static void SwingArmChecks()
    {
        using var swing = new SwingRig(SwingStart);
        var view = swing.View;
        var rig = swing.Rig;
        var window = swing.Window;
        bool idle = view.Epoch == 0 && window.SwingRopeNow is null;
        view.Raw.Write(768, 5); // a band left in the channel
        window.Act(SwingToggle);
        swing.Ticks(5);
        var forward = Vector3.Transform(-Vector3.UnitZ, rig.RawOrientation);
        var axis = Vector3.Normalize(Vector3.Cross(Vector3.Normalize(new Vector3(forward.X, 0, forward.Z)), Vector3.UnitY));
        var pivot = new Vector3(rig.RawHead.X, 3, rig.RawHead.Z);
        Check(idle && window.IsGimmickOn && window.PanelStateNow.Mode == TeleportMode.SpaceDrag && view.Epoch != 0 && view.Flags == 0 && view.Command == 2 && view.Ack == view.Epoch && view.State == 1 &&
            view.Raw.ReadInt32(768) == 0 && Vector3.Distance(view.Point, pivot) < 1e-4f && Vector3.Distance(view.Axis, axis) < 1e-4f,
            $"Swing arms with command 2, a new epoch, the pivot above the unmoved head over the real floor and the axis across the look; the band goes first (pivot {view.Point}, axis {view.Axis})");
        Check(Math.Abs(view.Omega2 - 9.81f / 2.5f) < 1e-5f && view.Drag == .03f && view.Brake == 0 && view.Friction == 0 && Math.Abs(view.Zone - Swing.Zone(2.5f)) < 1e-6f && Math.Abs(view.PushRate - .28f) < 1e-6f &&
            window.SwingRopeNow is { Rope: 2.5f } shown && shown.Pivot == view.Point && shown.Axis == view.Axis,
            "The block has the rope's omega2, drag and zone, no brake, the push rate; the rope is to be shown");

        // Action does nothing: no drag, the offset stays, nothing is armed again.
        var offset = rig.Translation;
        int epoch = view.Epoch, shownBefore = rig.Shown;
        swing.Ticks(1, action: PadPressed());
        for (int i = 0; i < 20; i++)
        {
            rig.RawHead.X += .01f;
            swing.Ticks(1, action: PadHeld());
        }
        swing.Ticks(2);
        Check(rig.Translation == offset && rig.Shown == shownBefore && view.Command == 2 && view.Epoch == epoch, "Action does nothing while Swing is on");

        // An acked epoch with state 0 (a hold has the offset): arm again with a new epoch.
        view.Raw.Write(4, 17);
        swing.Ticks(4);
        bool idleDriver = view.State == 0 && view.Epoch > epoch;
        int held = view.Epoch;
        view.Raw.Write(4, 2);
        swing.Ticks(5);
        Check(idleDriver && view.State == 1 && view.Ack == view.Epoch && view.Epoch >= held, "An epoch the driver acks with state 0 is armed again with a new one");

        // No ack (the driver runs no pose): the same block is sent again after 500 ms.
        rig.PosesRun = false;
        window.Act(DashboardAction.SwingPivotUp); // the change takes the old swing back; the arm waits for two publishes or 500 ms
        swing.Ticks(2);
        for (int i = 0; i < 100 && view.Epoch == 0; i++) swing.Ticks(1);
        int sequence = view.Sequence;
        epoch = view.Epoch;
        swing.Ticks(40);
        bool waited = view.Sequence == sequence;
        swing.Ticks(10);
        Check(epoch != 0 && waited && view.Sequence == sequence + 2 && view.Epoch == epoch, "A block the driver does not ack for 500 ms is sent again with the same epoch");
        rig.PosesRun = true;
        swing.Ticks(5);

        // A lost driver: the flag stays on, the rope hides; a reopened channel is cleared and armed again.
        epoch = view.Epoch;
        int generation = swing.Driver.Generation;
        view.Raw.Write(524, Environment.TickCount - 10000);
        swing.Driver.PollNow();
        swing.Ticks(2);
        bool lost = !swing.Driver.Connected && window.SwingSwitchedOn && window.SwingRopeNow is null;
        view.Raw.Write(524, Environment.TickCount);
        swing.Driver.PollNow();
        bool cleared = view.Epoch == 0;
        swing.Ticks(6);
        Check(lost && cleared && swing.Driver.Generation == generation + 1 && view.Epoch == epoch + 1 && view.State == 1,
            "A lost driver leaves Swing on without its rope; the reopened channel is cleared and Swing arms again with a new epoch");

        // With the driver lost Reset is the normal Reset again.
        window.AssumeDriverReady(false);
        swing.PressReset();
        bool reset = view.Command == 0 && view.Epoch == 0 && window.SwingSwitchedOn && window.SwingRopeNow is null;
        window.AssumeDriverReady(true);
        swing.Ticks(8);
        Check(reset && view.Epoch == epoch + 2 && view.State == 1 && view.Command == 2, "Without the driver Reset is the normal Reset; back again, Swing arms with a new epoch");

        // A tilted offset is levelled first: nothing is armed while the level runs; the button then is a plain off.
        using var tilted = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .3f), new Vector3(.2f, .4f, 0));
        var block = tilted.Channel!.View;
        tilted.Window.Act(SwingToggle);
        for (int i = 0; i < 30; i++) tilted.Tick();
        bool waits = tilted.Window.DriverLevellingNow && block.ReadInt32(896) == 0 && tilted.Window.SwingRopeNow is null;
        for (int i = 0; i < 100; i++) tilted.Tick();
        bool armed = !tilted.Window.DriverLevellingNow && block.ReadInt32(896) != 0 && block.ReadInt32(964) == 1;
        tilted.Window.Act(SwingToggle);
        using var early = new SmoothResetRig(TeleportMode.SpaceDrag3D, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .3f), new Vector3(.2f, .4f, 0));
        early.Window.Act(SwingToggle);
        early.Tick();
        early.Window.Act(SwingToggle);
        Check(waits && armed && !early.Window.SwingSwitchedOn && !early.Window.IsGimmickOn,
            "A tilted offset is turned upright and folded first, Swing arms after the level; pressed again while it levels, the button is a plain off");
    }

    private static void SwingButtonChecks()
    {
        using var swing = new SwingRig(SwingStart);
        var view = swing.View;
        var rig = swing.Rig;

        // Boost: a press is one push, however long it is held; one held from before the start is none.
        swing.Boost = true;
        swing.On();
        swing.Ticks(20);
        bool before = view.Pushes == 0 && view.Angle == 0;
        swing.Boost = false;
        swing.Ticks(2);
        swing.Boost = true;
        swing.Ticks(30);
        bool once = view.Pushes == 1 && view.Angle > .01f;
        swing.Boost = false;
        swing.Ticks(2);
        swing.Push(0);
        Check(before && once && view.Pushes == 2, "A Boost press is one push (held: still one; held from before the start: none), the next press the next");

        // Boost held across the dashboard is no press.
        swing.Seconds(.5);
        swing.Ticks(3, dashboard: true);
        swing.Boost = true;
        swing.Ticks(5, dashboard: true);
        swing.Ticks(10);
        bool across = view.Pushes == 2;
        swing.Boost = false;
        swing.Ticks(2);
        Check(across, "Boost held across the dashboard does not count");

        // Reset held = the foot brake; one press never resets the play space.
        swing.Seconds(1);
        var origin = rig.Calibration.Origin;
        int shown = rig.Shown, epoch = view.Epoch;
        swing.Ticks(1, PadPressed());
        swing.Ticks(3, PadHeld());
        float brake = view.Brake, friction = view.Friction;
        int command = view.Command;
        swing.Ticks(2);
        Check(Math.Abs(brake - MathF.Sqrt(view.Omega2)) < 1e-5f && friction == 0 && view.Brake == 0 && view.Friction == 0 && command is (2 or 3) && view.Epoch == epoch && view.Homes == 0 &&
            rig.Shown == shown && rig.Calibration.Origin == origin && MathF.Abs(view.Angle) + MathF.Abs(view.Rate) > .001f,
            $"Reset held writes the brake words and release takes them back; a single press resets nothing (brake {brake}, friction {friction})");

        // Two presses within 0.4 s: back to the low point, and the still-held second press does not brake.
        swing.Seconds(1);
        swing.PressReset();
        swing.Ticks(5);
        swing.Ticks(1, PadPressed());
        swing.Ticks(5, PadHeld());
        bool home = view.Homes == 1 && view.Brake == 0 && view.Friction == 0 && view.Angle == 0 && view.Rate == 0 && view.State == 1 && swing.AtStart(SwingStart) && view.Epoch == epoch &&
            rig.Window.PanelStateNow.Status == "Back at the swing's low point.";
        swing.Ticks(2);
        swing.PressReset();
        bool brakesAgain = view.Homes == 1;
        swing.Seconds(.5);
        swing.Ticks(1, PadPressed());
        swing.Ticks(2, PadHeld());
        Check(home && brakesAgain && view.Homes == 1 && view.Brake > 0, "A double press is the home count, with no brake while the second is held; presses 0.5 s apart are two brakes");
        swing.Ticks(2);

        // The dashboard pauses: flag, no brake, the angle stands; closing it lets it swing on; a half-done double press is forgotten.
        swing.Push(.7);
        swing.PressReset();
        swing.Ticks(3, dashboard: true);
        float angle = view.Angle;
        swing.Ticks(30, PadHeld(), dashboard: true);
        bool paused = view.Flags == 2 && view.State == 4 && view.Brake == 0 && view.Friction == 0 && view.Angle == angle && view.Rate == 0 && MathF.Abs(angle) > .001f && view.Epoch == epoch;
        swing.Ticks(2);
        swing.Ticks(1, PadPressed());
        swing.Ticks(1);
        bool forgotten = view.Homes == 1;
        swing.Seconds(.5);
        Check(paused && forgotten && view.Flags == 0 && view.State == 1 && view.Angle != angle && rig.Window.SwingSwitchedOn,
            "The dashboard pauses the swing (its command 3 does not end it), no brake and no double press there; closed, it swings on");
    }

    private static void SwingWhileOnChecks()
    {
        using var swing = new SwingRig(SwingStart);
        var view = swing.View;
        var rig = swing.Rig;
        var window = swing.Window;
        swing.On();
        swing.Push();

        // Changed Pivot height: home, then a new swing with the new rope.
        int epoch = view.Epoch;
        window.Act(DashboardAction.SwingPivotUp);
        swing.Ticks(1);
        bool taken = view.Epoch == 0;
        swing.Ticks(6);
        Check(taken && view.Epoch == epoch + 1 && Math.Abs(view.Point.Y - 3.1f) < 1e-4f && Math.Abs(view.Omega2 - 9.81f / 2.6f) < 1e-5f && view.Angle == 0 && view.State == 1 && swing.AtStart(SwingStart),
            $"A changed Pivot height puts you at rest and arms the new rope at once (pivot {view.Point.Y}, angle {view.Angle})");
        window.Act(DashboardAction.SwingBoostUp);
        swing.Ticks(2);
        Check(view.Epoch == epoch + 1 && Math.Abs(view.PushRate - Swing.PushRate(2.6f, 110)) < 1e-6f, "A changed Boost strength goes into the same swing");

        // Dashboard Reset while on: the swing is taken back, the driver sees the Reset, then a new swing.
        swing.Push();
        epoch = view.Epoch;
        window.Act(DashboardAction.Reset);
        bool gone = view.Epoch == 0 && view.Command == 0;
        swing.Ticks(1);
        bool waits = view.Epoch == 0;
        swing.Ticks(8);
        Check(gone && waits && view.Epoch == epoch + 1 && view.Command == 2 && view.State == 1 && swing.AtStart(Vector3.Zero) && window.SwingSwitchedOn,
            "Reset while swinging: epoch 0, the Reset is seen first, then Swing arms again at the start");

        // A Reset Offset slot's tilt is left out; its height, place and turn are kept.
        swing.Push();
        int before = view.Raw.ReadInt32(704 + 8);
        window.ResetPlaySpaceForTest(new ResetPose(0, 0, 0, 0, 20, 0));
        swing.Ticks(8);
        Check(RotationDegrees(rig.Rotation) < .01 && view.Raw.ReadInt32(704 + 8) == before && view.State == 1 && !window.PanelStateNow.Status.Contains("driver"),
            "A Reset Offset tilt is ignored while Swing is on (no SET, the view stays level)");

        // Clear play space takes the block back; the gimmick stays on and arms again.
        epoch = view.Epoch;
        window.Act(DashboardAction.DebugClearPlaySpace);
        bool cleared = view.Epoch == 0;
        swing.Ticks(8);
        Check(cleared && window.SwingSwitchedOn && view.Epoch == epoch + 1 && view.State == 1, "Clear play space takes the swing back; it stays on and arms again");

        // Idle bobbing does not run while swinging.
        using var bob = new SwingRig(Vector3.Zero, bobbing: true, mode: TeleportMode.SpaceDrag);
        bob.On();
        bool off = !bob.Window.BobbingNow;
        float highest = 0;
        for (int i = 0; i < 200; i++)
        {
            bob.Ticks(1);
            highest = Math.Max(highest, Math.Abs(bob.Rig.Space.Offset.Y) + bob.Rig.Translation.Length());
        }
        bob.Window.Act(SwingToggle);
        Check(off && highest < 1e-5f && bob.Window.BobbingNow, $"Idle bobbing rests while Swing is on and is back afterwards (moved {highest:0.00000} m)");
    }
}
