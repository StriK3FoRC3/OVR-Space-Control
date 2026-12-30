// Self-tests: the swing law (topic TestSwingLaw): Swing.cs's copy against the driver's golden runs, period, energy, foot brake, pushes, pause and settle. Pure: no window, no channel.
using System.Numerics;

internal static partial class Program
{
    /// <summary>A swing and its own pose clock (1/90 s per pose); the first pose has been taken.</summary>
    private sealed class LawRun
    {
        public readonly SwingMotion Motion = new();
        private int pose;

        public LawRun(SwingForces forces)
        {
            Motion.Home();
            Motion.Step(0, true, forces, 0, false, false);
        }

        public void Pose(SwingForces forces, uint pushes = 0, bool settle = false, bool pause = false, bool head = true) =>
            Motion.Step(++pose / 90.0, head, forces, pushes, settle, pause);

        public void Seconds(SwingForces forces, double seconds, Action<SwingMotion>? each = null)
        {
            for (int i = (int)Math.Round(seconds * 90); i > 0; i--)
            {
                Pose(forces);
                each?.Invoke(Motion);
            }
        }
    }

    private static void TestSwingLaw()
    {
        SwingGoldenChecks();
        SwingMotionChecks();
        SwingBrakeChecks();
        SwingBrakeRestChecks();
        SwingPushChecks();
        SwingSettleChecks();
    }

    private static void SwingGoldenChecks()
    {
        // The driver's golden runs (NativeDriver/PoseTests.cpp 909 / 910): one push from exact rest, poses every 1/90 s; then the same with the foot brake from 3 s on.
        var forces = new SwingForces(3.924f, .03f, 0, 0, .4510f, .28f);
        (double[] Plain, double[] Braked) = (new double[6], new double[2]);
        foreach (bool brake in new[] { false, true })
        {
            var run = new LawRun(forces);
            var now = forces;
            for (int k = 1; k <= (brake ? 540 : 900); k++)
            {
                run.Pose(now, k == 1 ? 1u : 0);
                if (!brake && k is 90 or 270 or 900) (Plain[k == 90 ? 0 : k == 270 ? 2 : 4], Plain[k == 90 ? 1 : k == 270 ? 3 : 5]) = (run.Motion.Angle, run.Motion.Rate);
                if (brake && k == 270) now = forces with { Brake = .75f, Friction = 1.2f };
            }
            if (brake) (Braked[0], Braked[1]) = (run.Motion.Angle, run.Motion.Rate);
        }
        double[] wantPlain = [.13614, -.00517577, -.0894464, .193754, .061419, .200691], wantBraked = [-.0682355, 0];
        Check(Plain.Zip(wantPlain).All(pair => Math.Abs(pair.First - pair.Second) < 1e-4), "Swing law, golden run A (1 s, 3 s, 10 s) as the driver: " + string.Join(", ", Plain.Select(value => value.ToString("0.000000"))));
        Check(Math.Abs(Braked[0] - wantBraked[0]) < 1e-4 && Braked[1] == 0, $"Swing law, golden run B (braked, 6 s) as the driver, rate exactly 0: {Braked[0]:0.000000}, {Braked[1]}");
        Check(Math.Abs(Swing.Omega2(2.5f) - forces.Omega2) < 1e-5 && Math.Abs(Swing.PushRate(2.5f, 100) - forces.PushRate) < 1e-6 && Math.Abs(Swing.Zone(2.5f) - forces.Zone) < 1e-4 && Swing.Drag == .03f,
            "The golden numbers are the app's own for a 3 m pivot (2.5 m rope), Boost 100 %, brake 50 %");
    }

    private static void SwingBrakeRestChecks()
    {
        const double degree = Math.PI / 180;
        // Brake held from 40 degrees at rest, poses every 1/90 s: when it last was off the low point or moving, the longest near-stand off the low point, and whether a top ever grew.
        static (double Calm, double Still, bool Grew) Run(SwingForces forces, double seconds)
        {
            var run = new LawRun(forces);
            run.Motion.Place(40 * degree, 0);
            double time = 0, rest = 0, still = 0, longest = 0, top = 40 * degree, way = 0;
            bool grew = false;
            run.Seconds(forces, seconds, motion =>
            {
                time += 1 / 90.0;
                if (Math.Abs(motion.Angle) >= .5 * degree || Math.Abs(motion.Rate) >= .01) rest = time;
                still = Math.Abs(motion.Rate) < .01 && Math.Abs(motion.Angle) > degree ? still + 1 / 90.0 : 0;
                longest = Math.Max(longest, still);
                if (way != 0 && Math.Sign(motion.Rate) == -way) // turned: a top
                {
                    grew |= Math.Abs(motion.Angle) > top + 1e-4;
                    top = Math.Abs(motion.Angle);
                }
                if (motion.Rate != 0) way = Math.Sign(motion.Rate);
            });
            return (rest, longest, grew);
        }

        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var report = new List<string>();
        bool rests = true, moving = true, shrinks = true, oldStuck = false;
        foreach (float rope in new[] { .5f, 2f, 8f })
            foreach (int percent in new[] { 25, 50, 100 })
            {
                var forces = new SwingForces(Swing.Omega2(rope), Swing.Drag, Swing.BrakeRate(rope, percent), 0, Swing.Zone(rope), Swing.PushRate(rope, 100));
                var now = Run(forces, 90);
                // A long rope at small angles turns slowly by itself: at 1 degree gravity needs this long to take the rate from -0.01 to 0.01 rad/s.
                double natural = .02 / (forces.Omega2 * Math.Sin(degree));
                report.Add(string.Create(ci, $"{rope} m {percent} %: rest {now.Calm:0.0} s, still {now.Still:0.00} s"));
                rests &= now.Calm <= 30;
                moving &= now.Still < Math.Max(.3, natural);
                shrinks &= !now.Grew;
                var old = forces with { Brake = Math.Min(1.5, 2 * Math.Sqrt(forces.Omega2)) * percent / 100, Friction = 6 / rope * percent / 100.0 };
                oldStuck |= Run(old, 90).Still >= Math.Max(.3, natural);
            }
        string all = string.Join("; ", report);
        Check(rests, "Brake held from 40 degrees: at rest at the low point (under 0.5 degrees and 0.01 rad/s) within 30 s for every rope and strength: " + all);
        Check(moving, "The brake never leaves the swing standing tilted (rate under 0.01 rad/s past 1 degree for no longer than 0.3 s, or a long rope's own turn): " + all);
        Check(oldStuck, "Control: the old brake (constant friction) does stand tilted");
        Check(shrinks, "With the brake held and no push no top of the swing is higher than the one before: " + all);
    }

    private static void SwingMotionChecks()
    {
        var free = new SwingForces(3.924, 0, 0, 0, .451, .28);
        var run = new LawRun(free);
        run.Motion.Place(.02, 0);
        var crossings = new List<double>();
        double before = .02;
        int pose = 0;
        run.Seconds(free, 20, motion =>
        {
            pose++;
            if (before < 0 && motion.Angle >= 0) crossings.Add((pose - motion.Angle / (motion.Angle - before)) / 90.0);
            before = motion.Angle;
        });
        double period = (crossings[^1] - crossings[0]) / (crossings.Count - 1), wanted = 2 * Math.PI / Math.Sqrt(free.Omega2);
        Check(Math.Abs(period / wanted - 1) < .01, $"A small swing takes 2 pi / sqrt(omega2): {period:0.000} s, wanted {wanted:0.000} s");

        run = new LawRun(free);
        run.Motion.Place(2.5, 0);
        double Energy(SwingMotion motion) => motion.Rate * motion.Rate / 2 + free.Omega2 * (1 - Math.Cos(motion.Angle));
        double start = Energy(run.Motion), worst = 0;
        run.Seconds(free, 10, motion => worst = Math.Max(worst, Math.Abs(Energy(motion) / start - 1)));
        Check(worst < .01, $"Without drag the energy of a big swing is kept within 1 % over 10 s (worst {worst:P3})");
        run = new LawRun(free);
        run.Motion.Place(1, 0);
        double top = 0;
        run.Seconds(free with { Drag = .03 }, 60);
        run.Seconds(free with { Drag = .03 }, 4, motion => top = Math.Max(top, Math.Abs(motion.Angle)));
        Check(top is > 0 and < .5, $"With the air drag a swing left alone dies out slowly (1 rad is {top:0.000} rad after a minute)");

        // Pause: the angle stays, the rate is 0, state 4; afterwards it goes on from speed 0, and the pose that ends the pause moves nothing.
        run = new LawRun(free);
        run.Motion.Place(.5, 1);
        for (int i = 0; i < 90; i++) run.Pose(free, pause: true);
        bool held = run.Motion is { Angle: .5, Rate: 0, State: 4 };
        run.Pose(free);
        bool wakes = run.Motion is { Angle: .5, Rate: 0, State: 1 };
        run.Pose(free);
        Check(held && wakes && run.Motion.Rate < 0 && run.Motion.Angle < .5 && run.Motion.Rate > -.05, "Pause holds the angle; afterwards the swing goes on from speed 0");

        // A long gap between poses moves at most 0.1 s; a pose without a headset moves nothing.
        SwingMotion Gap(double seconds)
        {
            var motion = new SwingMotion();
            motion.Home();
            motion.Step(0, true, free, 0, false, false);
            motion.Place(.5, 0);
            motion.Step(seconds, true, free, 0, false, false);
            return motion;
        }
        var gap = Gap(1);
        var tenth = Gap(.1);
        run = new LawRun(free);
        run.Motion.Place(.5, 1);
        for (int i = 0; i < 9; i++) run.Pose(free, head: false);
        Check(gap.Angle == tenth.Angle && gap.Rate == tenth.Rate && gap.Angle < .5 && run.Motion is { Angle: .5, Rate: 1 }, "A pose gap of 1 s moves like 0.1 s; a pose without a valid headset moves nothing");
    }

    private static void SwingBrakeChecks()
    {
        // Almost no gravity, so only the brake changes the speed.
        var flat = new SwingForces(.01, 0, 0, 0, .451, .28);
        var braked = flat with { Brake = .75, Friction = 1.2 };
        var run = new LawRun(braked);
        run.Motion.Place(0, .5);
        double last = .5;
        bool slows = true;
        run.Seconds(braked, 2, motion =>
        {
            slows &= motion.Rate >= 0 && motion.Rate <= last;
            last = motion.Rate;
        });
        Check(slows && last == 0, "The foot brake only ever slows: the speed falls to exactly 0 and never reverses");

        var outside = new LawRun(flat);
        var outsideBraked = new LawRun(braked);
        outside.Motion.Place(1.5, .2);
        outsideBraked.Motion.Place(1.5, .2);
        outside.Seconds(flat, .5);
        outsideBraked.Seconds(braked, .5);
        Check(outside.Motion.Angle == outsideBraked.Motion.Angle && outside.Motion.Rate == outsideBraked.Motion.Rate && outside.Motion.Rate > .19, "Outside the zone the foot brake does nothing");

        var real = new SwingForces(3.924, .03, .75, 1.2, .451, .28);
        run = new LawRun(real);
        run.Motion.Place(.02, 0);
        run.Seconds(real, 5);
        Check(run.Motion.Rate == 0 && Math.Abs(run.Motion.Angle - .02) < .001, $"The foot brake holds a slow swing still at the low point (angle {run.Motion.Angle:0.0000}, rate {run.Motion.Rate})");

        var limits = new SwingForces(3.924, .03, 50, 200, .451, .28);
        run = new LawRun(limits);
        run.Motion.Place(0, 20);
        bool stable = true;
        run.Seconds(limits, 3, motion => stable &= double.IsFinite(motion.Rate) && motion.Rate is >= 0 and <= 20 && motion.Angle is >= 0 and < 1);
        Check(stable && run.Motion.Rate < .001, $"At the top limits (50 1/s, 200 rad/s^2, 20 rad/s) the brake stays stable (rate {run.Motion.Rate})");
    }

    private static void SwingPushChecks()
    {
        var forces = new SwingForces(3.924, 0, 0, 0, .451, .28);
        var run = new LawRun(forces);
        run.Pose(forces, 1);
        bool latched = run.Motion.Direction == 1;
        run.Seconds(forces, .39);
        Check(latched && run.Motion is { Budget: 0, Direction: 0 } && run.Motion.Rate is > .2 and < .29, $"One push from exact rest adds its speed forward over 0.4 s (rate {run.Motion.Rate:0.000})");

        double Pushed(double angle, double rate)
        {
            var swing = new LawRun(forces);
            swing.Motion.Place(angle, rate);
            swing.Pose(forces, 1);
            return swing.Motion.Direction;
        }
        Check(Pushed(.03, 0) == 1 && Pushed(.3, 0) == -1 && Pushed(-.3, 0) == 1 && Pushed(0, -.5) == -1 && Pushed(.3, .5) == 1,
            "A push goes the way the swing moves; at rest forward at the low point (also from a small positive angle), else toward it");

        double Waiting(params uint[] counts)
        {
            var swing = new LawRun(forces);
            foreach (uint count in counts) swing.Pose(forces, count, head: false);
            return Math.Round(swing.Motion.Budget / forces.PushRate, 6);
        }
        Check(Waiting(2) == 2 && Waiting(3) == 3 && Waiting(4) == 1 && Waiting(uint.MaxValue) == 1 && Waiting(2, 2) == 3,
            "Waiting pushes: the count's difference (over 3, or a count that went back, is one push), at most three in all");

        double Dropped(bool settle)
        {
            var swing = new LawRun(forces);
            swing.Pose(forces, 1, head: false);
            swing.Pose(forces, settle: settle, pause: !settle);
            bool waiting = swing.Motion.Budget == 0 && swing.Motion.Direction == 0;
            swing.Pose(forces, 1, settle: settle, pause: !settle);
            return waiting ? swing.Motion.Budget : -1;
        }
        Check(Dropped(true) == 0 && Dropped(false) == 0, "Settle and pause drop the waiting pushes and take none");

        var strong = forces with { PushRate = .84 };
        run = new LawRun(strong);
        double far = 0;
        for (int i = 0; i < 60; i++)
        {
            run.Pose(strong, 1);
            run.Seconds(strong, .7, motion => far = Math.Max(far, Math.Abs(motion.Angle)));
        }
        Check(far > Math.PI, $"Enough pushes take the swing over the top (farthest {far:0.00} rad)");
    }

    private static void SwingSettleChecks()
    {
        var forces = new SwingForces(3.924, .03, 0, 0, .451, .28);
        foreach (var (angle, rate, pause) in new[] { (.8, 0.0, false), (.4, 10.0, false), (Math.PI - .01, 0.0, false), (-1.0, -2.0, true) })
        {
            var run = new LawRun(forces);
            run.Motion.Place(angle, rate);
            for (int i = 0; i < 179; i++) run.Pose(forces, settle: true, pause: pause);
            bool easing = run.Motion.State == 2;
            run.Pose(forces, settle: true, pause: pause);
            double target = 2 * Math.PI * Math.Round((angle + rate * .3) / (2 * Math.PI), MidpointRounding.AwayFromZero);
            bool done = run.Motion is { State: 3, Rate: 0 } && run.Motion.Angle == target;
            run.Seconds(forces, .2); // without the flag it swings again
            Check(easing && done && run.Motion.State == 1, $"Settle from {angle:0.00} rad at {rate:0.0} rad/s{(pause ? " with pause set" : "")} ends exactly on the low point after 2.0 s (not before)");
        }
    }
}
