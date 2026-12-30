// Self-tests: Swing's Kick to push (topic TestSwingKick): push way and forward sign against the swing law, the kick detector, the foot choice, the glue on SwingRig with fed trackers, and the page and setting.
using System.Numerics;

internal static partial class Program
{
    private static void TestSwingKick()
    {
        KickWayChecks();
        KickDetectorChecks();
        KickFeetChecks();
        KickGlueChecks();
        KickBoostChecks();
        KickPageChecks();
    }

    private static void KickWayChecks()
    {
        var forces = new SwingForces(4, .03, 0, 0, .5, .3);
        double[] angles = [-7, -3, -1.5, -.3, -.051, -.049, 0, .049, .051, .3, 1.5, 3.5, 6.28];
        double[] rates = [-2, -.021, -.019, 0, .019, .021, 2];
        string wrong = "";
        foreach (double angle in angles)
            foreach (double rate in rates)
            {
                var swing = new SwingMotion();
                swing.Place(angle, rate);
                swing.Step(0, true, forces, 0, false, false); // only starts the clock
                swing.Step(.004, true, forces, 1, false, false);
                if (swing.Direction != SwingKick.PushWay(angle, rate)) wrong += $" ({angle}, {rate})";
            }
        Check(wrong == "", "PushWay is the way the swing law pushes, moving and at rest; wrong at:" + wrong);

        var up = Vector3.UnitY;
        bool sign = true;
        foreach (var look in new[] { -Vector3.UnitZ, Vector3.UnitX, Vector3.Normalize(new(1, -.4f, 2)) })
        {
            var axis = Swing.Axis(up, look, up)!.Value;
            var forward = SwingKick.Forward(axis, up);
            var moved = Vector3.Transform(-up * 2, Quaternion.CreateFromAxisAngle(axis, .1f)) + up * 2;
            sign &= Vector3.Distance(forward, Vector3.Normalize(new Vector3(look.X, 0, look.Z))) < 1e-5f && Vector3.Dot(moved, forward) > .1f;
        }
        Check(sign, "Forward is where the look goes and where a positive swing angle moves the seat");
    }

    private static void KickDetectorChecks()
    {
        // Each part: seconds, the speed along the swing and the push way during it; returns how many pushes came.
        static int Run(params (double Seconds, float Speed, int Way)[] parts)
        {
            var detector = new KickDetector();
            long now = 1000;
            float at = 0;
            int pushes = 0;
            foreach (var (seconds, speed, way) in parts)
                for (int i = 0; i < (int)Math.Round(seconds * 100); i++)
                {
                    now += 10;
                    at += speed * .01f;
                    if (detector.Step(now, at, way)) pushes++;
                }
            return pushes;
        }
        var rest = (.3, 0f, 1);
        Check(Run(rest, (.3, 2, 1), rest) == 1, "One kick is exactly one push");
        Check(Run((.3, 0, -1), (.3, 2, -1), (.6, 0, -1)) == 0, "A kick against the swing is no push");
        Check(Run((.3, 0, -1), (.2, 2, -1), (.1, 0, -1), (.5, 0, 1)) == 1, "A kick a little early pushes once when the swing turns");
        Check(Run((.3, 0, -1), (.2, 2, -1), (.5, 0, -1), (.5, 0, 1)) == 0, "A kick too early does not push");
        Check(Run(rest, (.3, 2, 1), (.3, .6f, 1), (.3, 2, 1), rest) == 1, "No second push until the foot has slowed down");
        Check(Run(rest, (.3, 2, 1), rest, (.3, 2, 1), rest) == 2, "The next kick after a rest pushes again");
        Check(Run(rest, (.3, 2, 1), (.3, -2, -1), (.3, 0, -1)) == 1, "Kick forward, then feet back as the swing turns back: exactly one push");
        Check(Run((.3, 0, -1), (.3, -2, -1), (.3, 0, -1)) == 0 && Run(rest, (.3, -2, 1), rest) == 0 && Run((.3, 0, -1), (.2, -2, -1), (.5, 0, 1)) == 0,
            "A backward leg move never pushes, on either swing way, and leaves no kick waiting");
        Check(Run(rest, (.3, -3, 1), (.3, 2, 1), rest) == 1, "A fast backward move does not block the forward kick right after it");
        Check(Run(rest, (.5, .9f, 1), (.5, -.9f, -1), rest) == 0, "Under 1 m/s is no kick");

        var gap = new KickDetector();
        bool fired = false;
        for (long now = 0; now <= 100; now += 10) fired |= gap.Step(now, 0, 1);
        fired |= gap.Step(400, 1, 1) || gap.Speed != 0;
        Check(!fired, "A gap over 250 ms is no kick");

        var dropped = new KickDetector();
        for (long now = 0; now <= 100; now += 10) dropped.Step(now, 0, -1);
        for (long now = 110; now <= 200; now += 10) dropped.Step(now, (now - 100) * .002f, -1);
        dropped.Reset();
        Check(!dropped.Step(210, .2f, 1), "Reset drops a kick that was waiting");

        var bad = new KickDetector();
        bool quiet = true;
        for (long now = 0; now <= 200; now += 10) quiet &= !bad.Step(now, 0, -1);
        for (long now = 210; now <= 300; now += 10) quiet &= !bad.Step(now, (now - 200) * .002f, -1); // a kick waits
        quiet &= !bad.Step(310, float.NaN, -1) && !bad.Step(320, float.PositiveInfinity, 1) && !bad.Step(330, 0, 1) && bad.Speed == 0;
        Check(quiet, "A forward that is not a number is no push and no exception");

        var moving = new KickDetector();
        moving.Reset();
        float at = 0;
        long clock = 0;
        int Feed(double seconds, float speed)
        {
            int pushes = 0;
            for (int i = 0; i < (int)Math.Round(seconds * 100); i++)
                if (moving.Step(clock += 10, at += speed * .01f, 1)) pushes++;
            return pushes;
        }
        int running = Feed(.5, 2), after = Feed(.3, 0) + Feed(.3, 2);
        Check(running == 0 && after == 1, $"After a Reset a leg that is still fast does not push until it has slowed down ({running}, {after})");

        // Two feet: the mean of their places.
        static int Feet(float left, float right) => Run((.3, 0, 1), (.3, (left + right) / 2, 1), (.3, 0, 1));
        Check(Feet(3, -3) == 0 && Feet(3, 0) == 1, "Walking on the spot is no push; one foot alone at 3 m/s is one");
    }

    private static void KickFeetChecks()
    {
        var up = Vector3.UnitY;
        var head = new Vector3(0, 1.7f, 0);
        static KickDevice Device(uint index, float height, string type = "vive_tracker_waist", int kind = 3, bool tracked = true) => new(index, kind, type, tracked, new(0, height, 0));
        var roles = SwingKick.ChooseFeet([Device(3, .9f), Device(4, .1f), Device(7, .1f, "vive_tracker_right_FOOT"), Device(5, 1.4f, "vive_tracker_left_foot"), Device(9, .1f, "x_foot")], head, up);
        Check(roles.ByRole && roles.Feet.SequenceEqual(new uint[] { 5, 7 }), "Foot roles win, the two lowest indexes first");
        var low = SwingKick.ChooseFeet([Device(3, 1.0f), Device(4, .4f), Device(5, .1f), Device(6, .2f), Device(7, 1.2f)], head, up);
        Check(!low.ByRole && low.Feet.SequenceEqual(new uint[] { 5, 6 }), "Without roles: the two lowest trackers");
        Check(SwingKick.ChooseFeet([Device(3, 1.0f)], head, up).Feet.Length == 0, "A tracker less than 0.9 m below the head is no foot");
        Check(SwingKick.ChooseFeet([Device(1, 0, "a_foot", kind: 2), Device(3, 0, "a_foot", tracked: false), Device(4, 0, kind: 2)], head, up).Feet.Length == 0 &&
            SwingKick.ChooseFeet([], head, up).Feet.Length == 0, "Untracked devices and other classes are never feet; no trackers, no feet");
    }

    /// <summary>A Swing rig with two foot trackers that stand still on the body until kicked.</summary>
    private sealed class KickRig : IDisposable
    {
        public readonly SwingRig Swing = new(SwingStart);
        /// <summary>How far the feet are moved along the swing (m).</summary>
        public float Reach;
        /// <summary>The connected trackers, their place from the head (the reach is added), and the head.</summary>
        public readonly List<(uint Index, Vector3 Place, string Type, bool Tracked)> Trackers =
            [(3, new(-.15f, -1.2f, 0), "vive_tracker_left_foot", true), (4, new(.15f, -1.2f, 0), "vive_tracker_right_foot", true)];
        public bool HeadTracked = true, Trail;
        public Vector3 HeadOff;
        /// <summary>How often the app asked for the poses.</summary>
        public int Asked;
        private (Quaternion Rotation, Vector3 Translation)? last;

        public KickRig(bool kick = true)
        {
            var rig = Swing.Rig;
            Window.KickPosesForTest = () =>
            {
                Asked++;
                var axis = Swing.View.Axis;
                var along = axis == Vector3.Zero ? Vector3.Zero : SwingKick.Forward(axis, Vector3.UnitY) * Reach;
                var now = (rig.Rotation, rig.Translation);
                var (turn, shift) = Trail ? last ?? now : now; // trailing: SteamVR's poses still have the offset of the call before
                last = now;
                Vector3 Seen(Vector3 raw) => Vector3.Transform(raw, turn) + shift;
                return (HeadTracked, Seen(rig.RawHead) + HeadOff, [.. Trackers.Select(foot => new KickDevice(foot.Index, 3, foot.Type, foot.Tracked, Seen(rig.RawHead + foot.Place + along)))]);
            };
            if (kick) Window.Act(DashboardAction.SwingKick);
        }

        public MainWindow Window => Swing.Window;
        public int Pushes => Swing.View.Pushes;
        public string Line => Window.SystemInfoForTest().Split('\n').First(text => text.StartsWith("Swing kick: ")).Trim();

        /// <summary>Both feet move at 2 m/s (forward; a negative <paramref name="step"/> is back) for <paramref name="ticks"/> ticks, then still; returns the pushes that came. <paramref name="at"/> runs before each tick.</summary>
        public int Kick(bool dashboard = false, int ticks = 18, Action<int>? at = null, float step = .022f)
        {
            int before = Pushes;
            for (int i = 0; i < ticks; i++)
            {
                at?.Invoke(i);
                Reach += step;
                Swing.Ticks(1, dashboard: dashboard);
            }
            Swing.Ticks(10, dashboard: dashboard);
            return Pushes - before;
        }

        /// <summary>The driver stands still from here and says it swings forward, so a forward kick pushes unless the app holds it back.</summary>
        public void HoldSwinging()
        {
            Swing.Rig.PosesRun = false;
            Swing.View.Raw.Write(964, 1);
            Swing.View.Raw.Write(968, .1f);
            Swing.View.Raw.Write(972, .5f);
            Swing.Ticks(20);
        }

        /// <summary>Gets the swing going with Boost, which only pushes with the switch off; the switch is as before afterwards.</summary>
        public void Pump(int pushes, double seconds)
        {
            Window.Act(DashboardAction.SwingKick);
            for (int i = 0; i < pushes; i++) Swing.Push(seconds);
            Window.Act(DashboardAction.SwingKick);
        }

        public void Dispose() => Swing.Dispose();
    }

    private static void KickGlueChecks()
    {
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Swing.Seconds(.3);
            int before = kick.Pushes, first = kick.Kick();
            string line = kick.Line;
            Check(first == 1 && kick.Pushes == before + 1 && MathF.Abs(kick.Swing.View.Rate) > 0, $"A kick at rest raises the block's push count by one ({first})");
            Check(line.StartsWith("Swing kick: on True, feet 3/4 by role, last speed "), "The debug report has the kick line: " + line);
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Swing.Seconds(.3);
            int back = kick.Kick(step: -.022f), then = kick.Kick();
            Check(back == 0 && then == 1, $"At rest at the low point: feet moving back is no push, the forward kick after it is one ({back}, {then})");
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Pump(3, .8);
            int before = kick.Pushes;
            float most = 0;
            for (int i = 0; i < 40; i++)
            {
                kick.Swing.Seconds(.1);
                most = MathF.Max(most, MathF.Abs(kick.Swing.View.Angle));
            }
            Check(kick.Pushes == before && most > .2f, $"The swing's own turning with still feet is no push (swung {most:0.00} rad)");
        }
        using (var kick = new KickRig(kick: false))
        {
            kick.Swing.On();
            kick.Swing.Seconds(.3);
            Check(kick.Kick() == 0 && kick.Asked == 0, $"Switch off: a kick does nothing and the poses are never read ({kick.Asked})");
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.HoldSwinging();
            int held = kick.Kick();
            kick.Swing.Seconds(.3);
            int open = kick.Kick(dashboard: true);
            kick.Swing.Seconds(.3);
            kick.Swing.View.Raw.Write(964, 4);
            int paused = kick.Kick();
            Check(held == 1 && open == 0 && paused == 0, $"With the driver held swinging a kick pushes, not with the dashboard open, not when the driver does not say it swings ({held}, {open}, {paused})");
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Pump(1, .6);
            kick.HoldSwinging();
            kick.Window.Act(SwingToggle); // the wrist button: settle
            kick.Swing.View.Raw.Write(964, 1);
            kick.Swing.Ticks(20);
            bool settling = kick.Window.SwingSwitchedOn && kick.Swing.View.Flags == 1;
            int pushes = kick.Kick();
            Check(settling && pushes == 0, $"No push while the swing settles, even with the driver still saying it swings ({pushes})");
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Swing.Seconds(.3);
            kick.HeadTracked = false;
            int lost = kick.Kick();
            kick.HeadTracked = true;
            kick.Swing.Seconds(.3);
            kick.HeadOff = new(0, float.PositiveInfinity, 0);
            int head = kick.Kick();
            kick.HeadOff = default;
            kick.Swing.Seconds(.3);
            var left = kick.Trackers[0];
            var right = kick.Trackers[1];
            kick.Trackers[0] = left with { Place = new(float.NaN, 0, 0) };
            kick.Swing.Seconds(.3); // one foot less resets the detector: the other has to be seen still first
            int one = kick.Kick();
            kick.Trackers[1] = right with { Place = new(0, float.NegativeInfinity, 0) };
            int none = kick.Kick();
            Check(lost == 0 && head == 0 && one == 1 && none == 0,
                $"A lost or infinite head is no push; a foot with a bad position counts as not tracked (the other still kicks, both bad: nothing) ({lost}, {head}, {one}, {none})");
        }
        using (var kick = new KickRig())
        {
            kick.Swing.On();
            kick.Swing.Seconds(.3);
            var left = kick.Trackers[0];
            int pushes = kick.Kick(ticks: 36, at: i => kick.Trackers[0] = left with { Tracked = i != 14 });
            Check(pushes == 1, $"A kick running across a tracking flicker pushes once, not again ({pushes})");
        }
        KickHomeChecks();
        KickFootChangeChecks();
    }

    private static void KickBoostChecks()
    {
        using var kick = new KickRig();
        kick.Swing.On();
        bool said = kick.Window.PanelStateNow.Status == MainWindow.SwingOnKickText;
        kick.Swing.Seconds(.3);
        int before = kick.Pushes;
        kick.Swing.Push(.5);
        int on = kick.Pushes - before, kicked = kick.Kick();
        Check(said && on == 0 && kicked == 1, $"Switch on: Boost does not push, a kick still does, and switching Swing on says so ({said}, {on}, {kicked})");

        kick.Window.Act(DashboardAction.SwingKick);
        before = kick.Pushes;
        kick.Swing.Push(.5);
        Check(kick.Pushes == before + 1, $"Switch off: the same Boost press is one push ({kick.Pushes - before})");

        kick.Window.Act(DashboardAction.SwingKick);
        kick.Swing.Ticks(3);
        before = kick.Pushes;
        kick.Swing.Boost = true;
        kick.Swing.Ticks(3);
        kick.Window.Act(DashboardAction.SwingKick);
        kick.Swing.Ticks(10);
        int held = kick.Pushes - before;
        kick.Swing.Boost = false;
        kick.Swing.Ticks(3);
        kick.Swing.Push(.5);
        Check(held == 0 && kick.Pushes == before + 1, $"A Boost held while the switch goes off is no press; the next press is one push ({held}, {kick.Pushes - before})");
    }

    private static void KickHomeChecks()
    {
        using var kick = new KickRig();
        kick.Swing.On();
        kick.Pump(4, .8);
        kick.Swing.Seconds(.5); // the feet are chosen and seen still again
        kick.Trail = true;
        for (int i = 0; i < 400 && MathF.Abs(kick.Swing.View.Angle) < .3f; i++) kick.Swing.Ticks(1);
        float angle = kick.Swing.View.Angle;
        int homes = kick.Swing.View.Homes, pushes = kick.Pushes;
        kick.Swing.PressReset();
        kick.Swing.PressReset();
        float after = kick.Swing.View.Angle;
        kick.Swing.Seconds(1);
        Check(MathF.Abs(angle) >= .3f && kick.Swing.View.Homes == homes + 1 && MathF.Abs(after) < .05f && kick.Pushes == pushes,
            $"A home from {angle:0.00} rad with poses one tick behind is no push ({kick.Pushes - pushes})");
    }

    private static void KickFootChangeChecks()
    {
        using var kick = new KickRig();
        var right = kick.Trackers[1];
        kick.Trackers.RemoveAt(1);
        kick.Swing.On();
        kick.Swing.Seconds(.3);
        string one = kick.Line;
        kick.Trackers.Add(right);
        kick.Swing.Seconds(.55);
        string two = kick.Line;
        kick.Trackers.RemoveAt(0);
        kick.Swing.Seconds(.55);
        string gone = kick.Line;
        Check(one.Contains("feet 3 by role") && two.Contains("feet 3/4 by role") && gone.Contains("feet 4 by role"),
            $"A second foot that wakes up is added within 500 ms, a disconnected one is dropped: {one} | {two} | {gone}");

        using var waist = new KickRig();
        waist.Trackers.Clear();
        waist.Trackers.Add((5, new(0, -.7f, 0), "vive_tracker_waist", true));
        waist.Swing.On();
        waist.Swing.Seconds(.3);
        var state = waist.Window.PanelStateNow;
        bool none = state.SwingKickNoFeet && DashboardPanel.GimmickHintText(state).Contains("No foot trackers found.") && waist.Line.Contains("feet none");
        waist.Trackers[0] = (5, new(0, -1.1f, 0), "vive_tracker_waist", true);
        waist.Swing.Seconds(.55);
        Check(none && !waist.Window.PanelStateNow.SwingKickNoFeet && waist.Line.Contains("feet 5 by height"), "A waist tracker 0.7 m under the head is no foot, one 1.1 m under it is: " + waist.Line);
    }

    private static void KickPageChecks()
    {
        int page = Gimmicks.SwingPage;
        using var kick = new KickRig(kick: false);
        var window = kick.Window;
        window.Act(DashboardAction.Gimmicks);
        window.Act(DashboardAction.GimmickItem + page);
        var off = window.PanelStateNow;
        var row = DashboardPanel.GimmickRows(off).First(cell => cell.Action == DashboardAction.SwingKick);
        Check((int)DashboardAction.SwingKick == 2436 && row.Kind == RowKind.Switch && row.Label == "Kick to push" && !row.On && ClickCentreGives(off, DashboardAction.SwingKick) &&
            DashboardPanel.GimmickHintText(off).Contains("Kick forward to push the swing. Needs foot trackers."), "The Swing page has the Kick to push switch, off, with its hint");

        var feet = kick.Trackers.ToArray();
        kick.Trackers.Clear();
        window.Act(DashboardAction.SwingKick);
        kick.Swing.On();
        var none = window.PanelStateNow;
        kick.Trackers.AddRange(feet);
        kick.Swing.Seconds(.7);
        var found = window.PanelStateNow;
        Check(none is { SwingKick: true, SwingKickNoFeet: true } && DashboardPanel.GimmickHintText(none).Contains("No foot trackers found.") &&
            found is { SwingKick: true, SwingKickNoFeet: false } && DashboardPanel.GimmickHintText(found).Contains("Kick forward as you swing forward: one push. Boost does not push."),
            "The hint says when no foot trackers are found, and changes when they appear");

        foreach (var state in new[] { off, none, found })
        {
            DashboardPanel.TextOverflows.Clear();
            using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
            using (var graphics = Graphics.FromImage(bitmap))
                DashboardPanel.DrawSwingPage(graphics, state);
            var fit = DashboardPanel.GimmickPageFit(state);
            Check(DashboardPanel.TextOverflows.Count == 0 && fit.Bottom <= DashboardPanel.GimmickPageBottom && !fit.HintInSidebar,
                $"The Swing page fits with Kick to push (bottom {fit.Bottom}): " + string.Join("; ", DashboardPanel.TextOverflows.Distinct()));
        }

        string path = Path.Combine(Path.GetTempPath(), $"ovr-swing-kick-{Guid.NewGuid():N}.json");
        try
        {
            var file = new SettingsFile(path);
            window.UseSettingsFileForTest(file);
            window.ClearSaveScheduleForTest();
            window.SaveScheduledSettingsForTest();
            window.Act(DashboardAction.SwingKick);
            bool offSaved = !window.SettingsNow.SwingKick && window.SaveScheduledNow;
            window.Act(DashboardAction.SwingKick);
            window.SaveScheduledSettingsForTest();
            using var started = new MainWindow(connectOnShow: false);
            started.ApplySavedForTest(file.Load());
            Check(!new AppSettings().SwingKick && !AppSettings.FreshDefaults.SwingKick && offSaved && file.Load().SwingKick && started.SettingsNow.SwingKick,
                "Kick to push is off by default, and a press saves it and loads again");
        }
        finally
        {
            window.UseSettingsFileForTest(null!);
            try { File.Delete(path); } catch (IOException) { }
        }
    }
}
