// Program: self-test checks for Spiderman mode (facing wall, turn math, landing, wall switches, touch, hand-over from Australian mode, page, settings, wrist items).
using System.Numerics;

internal static partial class Program
{
    private static void SpidermanChecks()
    {
        static bool Near(Vector3 a, Vector3 b, float tolerance = .001f) => Vector3.Distance(a, b) < tolerance;
        // A 4 x 4 m room: north, east, south, west walls in the order they were placed, every normal pointing inward (like Space Drag's walls).
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        var turnedOrigin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        Vector3 Standing(Vector3 tracking) => turnedOrigin.Unrotate(tracking - turnedOrigin.Position);
        Vector3 StandingDirection(SpaceFlip flip, Vector3 standingDirection) => turnedOrigin.Unrotate(flip.Rotate(turnedOrigin.Rotate(standingDirection)));
        SpidermanView ViewAt(Vector3 standingHead, Vector3 forward, float offset = .3f) => new(turnedOrigin, standingHead, forward, turnedOrigin.Transform(standingHead), offset);

        // The mode starts on the floor; most checks need the user on the wall they face, which is on followed by a press of Next wall (the same moment, so the timing is the turn's).
        SpaceFlip? OnWall(SpidermanFlipper mode, IReadOnlyList<DragWall> set, long at, SpidermanView view, int flipMs, int delayMs, float ceiling = 0)
        {
            mode.Step(true, true, set, ceiling, at, () => view, flipMs, delayMs, out _);
            mode.NextWall(set.Count);
            mode.Step(true, true, set, ceiling, at, () => view, flipMs, delayMs, out var onWall);
            return onWall;
        }

        // The user stays 1.4 m tall whatever the test turned the seen world by: the offset is set so the head's real height (the flip taken out) is that.
        Func<SpidermanView?> Tall(SpidermanFlipper mode, SpidermanView view) => () => view with { Offset = mode.RealHeadHeight(view with { Offset = 0 }) - 1.4f };

        // The wall the user faces: the first wall the horizontal forward ray hits from the inside, otherwise the one most squarely in front.
        Vector3 head = new(0, 1.7f, 0);
        bool facing = SpidermanFlipper.FacingWall(room, head, new(0, 0, -1)) == 0 && SpidermanFlipper.FacingWall(room, head, new(-1, 0, 0)) == 3 &&
            SpidermanFlipper.FacingWall(room, head, new(1, .6f, -.5f)) == 1 && SpidermanFlipper.FacingWall(room, head, new(0, .9f, 1)) == 2 &&
            SpidermanFlipper.FacingWall([room[0], new DragWall(new(0, 4, -5), new(0, 0, 1))], new(0, 1.7f, -3), new(0, 0, -1)) == 1 && SpidermanFlipper.FacingWall(room, head, new(0, 1, 0)) == 0;
        DragWall[] behind = [room[2], room[3]];
        bool fallback = SpidermanFlipper.FacingWall(behind, head, new(0, 0, -1)) == 1 && SpidermanFlipper.FacingWall([room[0]], head, new(0, 0, 1)) == 0;
        Check(facing && fallback, "Turning on picks the wall the user faces (nearest hit along the horizontal forward ray, from the inside, ahead); with none hit, the wall most squarely in front");

        // Turn on: no turn, the user starts upright on the floor (identity flip, head fixed, standing height kept); turning on the floor works from the start.
        var flipper = new SpidermanFlipper();
        long clock = 10_000;
        int viewCalls = 0;
        SpidermanView? Seen(SpidermanView view) { viewCalls++; return view; }
        var start = ViewAt(head, new(0, 0, -1));
        bool idle = !flipper.Step(false, true, room, 0, clock, () => Seen(start), 0, 1000, out _) && viewCalls == 0 && !flipper.Active;
        bool waits = !flipper.Step(true, false, room, 0, clock, () => Seen(start), 0, 1000, out _) && !flipper.Active;
        // No walls placed: it starts the same way, upright on the floor (the walls are placed while it is on).
        var bare = new SpidermanFlipper();
        waits &= bare.Step(true, true, [], 0, clock, () => Seen(start), 0, 1000, out var bareFlip) && bare.Active && bare.OnFloor && bare.Event == "on" && bareFlip is { } bareOn && SpidermanFlipper.AxisAngle(bareOn.Rotation).Angle < .001f;
        bool began = flipper.Step(true, true, room, 0, clock, () => Seen(start), 0, 1000, out var turnedOn) && flipper.Active && !flipper.Turning && flipper.Event == "on" && flipper.OnFloor && !flipper.OnCeiling &&
            turnedOn is { } onFlip && SpidermanFlipper.AxisAngle(onFlip.Rotation).Angle < .001f && Near(StandingDirection(onFlip, Vector3.UnitY), Vector3.UnitY) && Near(Standing(onFlip.Apply(start.SeenHead)), head) &&
            MathF.Abs(flipper.RestDistance - 1.4f) < .001f && Near(flipper.SurfaceNormal(room), Vector3.UnitY) && flipper.GravityDelayed(clock + 999) && !flipper.GravityDelayed(clock + 1000);
        var yawOnFloor = flipper.Compose(Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), .5f), start.SeenHead);
        bool floorTurns = yawOnFloor is { } floorYaw && MathF.Abs(SpidermanFlipper.AxisAngle(floorYaw.Rotation).Angle - .5f) < .001f && Near(Standing(floorYaw.Apply(start.SeenHead)), head);
        Check(idle && waits && began && floorTurns, "Turning on does not turn the user: they start upright on the floor (identity flip, head fixed, gravity delay counted from the press, also with no walls), and turning on the floor works at once");
        bool nothingWhileSettled = !flipper.Step(true, true, room, 0, clock + 5, () => Seen(start), 0, 1000, out _);
        bool noBlindStart = !new SpidermanFlipper().Step(true, true, room, 0, clock, () => null, 0, 1000, out _);
        Check(nothingWhileSettled && noBlindStart, "Settled it costs nothing, and the mode does not start without a tracked head");
        // Next wall from the floor is the old "on" turn: 90 degrees about Y x the facing wall's normal, up becomes its normal, the head stays, the real floor lies one standing height behind it.
        var fromStart = new SpidermanFlipper();
        fromStart.Step(true, true, room, 0, clock, () => Seen(start), 0, 1000, out _);
        bool nextStarted = fromStart.NextWall(4) == SpidermanNext.Started;
        bool turnedToWall = fromStart.Step(true, true, room, 0, clock, () => Seen(start), 0, 1000, out var wallTurn) && fromStart.Event == "next" && fromStart.Wall == 0 && !fromStart.OnFloor && wallTurn is { } nextFlip &&
            Near(StandingDirection(nextFlip, Vector3.UnitY), room[0].Normal) && Near(Standing(nextFlip.Apply(start.SeenHead)), head) &&
            MathF.Abs(SpidermanFlipper.AxisAngle(nextFlip.Rotation).Angle - MathF.PI / 2) < .001f && fromStart.GravityDelayed(clock + 999) && !fromStart.GravityDelayed(clock + 1000);
        var flatFloor = turnedOrigin.Transform(new Vector3(head.X, .3f, head.Z)); // the real floor under the head (the user stands .3 m up)
        Check(nextStarted && turnedToWall && Near(Standing(wallTurn!.Value.Apply(flatFloor)), head - room[0].Normal * 1.4f) && Near(StandingDirection(wallTurn.Value, -room[0].Normal), Vector3.UnitY),
            "Next wall from the starting floor turns the world 90 degrees about the head so up becomes the facing wall's inward normal (head fixed), the real floor lies one standing height behind the head, and the user faces up the wall");

        // The feet stay on the surface: the rest distance is the head's real height above the real floor now (the flip taken out), so sitting and crouching do not lift or sink the user.
        // The view of a head whose real (physical) standing position is given, as seen through the flip (the head is then in standing coordinates of the origin).
        SpidermanView SeenThrough(SpaceFlip? flip, Vector3 physicalStanding, Matrix34 origin, float offset)
        {
            Vector3 seen = (flip ?? SpaceFlip.None).Apply(turnedOrigin.Transform(physicalStanding));
            return new(origin, origin.Unrotate(seen - origin.Position), new(0, 0, -1), seen, offset);
        }
        Vector3 standHead = new(0, 1.4f, 0), sitHead = new(0, .9f, 0);
        var standView = ViewAt(standHead, new(0, 0, -1), 0);
        var seatedView = ViewAt(sitHead, new(0, 0, -1), 0);
        var sitter = new SpidermanFlipper();
        sitter.Step(true, true, room, 0, 70_000, () => standView, 0, 1000, out _);
        bool sameAsOld = MathF.Abs(sitter.RealHeadHeight(standView) - (standView.Head.Y - standView.Offset)) < .0001f && MathF.Abs(sitter.RestDistance - 1.4f) < .001f &&
            MathF.Abs(sitter.RealHeadHeight(ViewAt(head, new(0, 0, -1))) - 1.4f) < .0001f;
        sitter.Step(true, true, room, 0, 71_500, () => seatedView, 0, 1000, out _);
        bool sitsOnFloor = MathF.Abs(sitter.RestDistance - .9f) < .001f && MathF.Abs(sitter.SurfaceDistance(room, seatedView.Head) - sitter.RestDistance) < .002f && sitter.OnFloor && !sitter.Turning;
        sitter.Step(true, true, room, 0, 71_600, () => null, 0, 1000, out _);
        bool keepsUntracked = MathF.Abs(sitter.RestDistance - .9f) < .001f;
        sitter.Step(true, true, room, 0, 71_700, () => standView, 0, 1000, out _);
        bool standsUp = MathF.Abs(sitter.RestDistance - 1.4f) < .001f && MathF.Abs(sitter.SurfaceDistance(room, standView.Head) - sitter.RestDistance) < .002f;
        // On a wall (a flip that is not None): the physical head 0.5 m lower lowers the rest by 0.5 and the distance from the wall by the same, so the difference does not change.
        var onWallSit = new SpidermanFlipper();
        var wallFlip0 = OnWall(onWallSit, room, 72_000, standView, 0, 1000);
        var wallStand = SeenThrough(wallFlip0, standHead, turnedOrigin, 0);
        onWallSit.Step(true, true, room, 0, 72_010, () => wallStand, 0, 1000, out _);
        float wallDifference = onWallSit.SurfaceDistance(room, wallStand.Head) - onWallSit.RestDistance;
        var wallSeated = SeenThrough(wallFlip0, sitHead, turnedOrigin, 0);
        onWallSit.Step(true, true, room, 0, 72_020, () => wallSeated, 0, 1000, out _);
        bool sitsOnWall = !wallFlip0!.Value.IsNone && !onWallSit.OnFloor && !onWallSit.OnCeiling && MathF.Abs(onWallSit.RestDistance - .9f) < .001f && Near(StandingDirection(wallFlip0.Value, Vector3.UnitY), room[0].Normal) &&
            MathF.Abs(wallStand.Head.Z - wallSeated.Head.Z - .5f) < .001f && MathF.Abs(onWallSit.SurfaceDistance(room, wallSeated.Head) - onWallSit.RestDistance - wallDifference) < .002f;
        // Moving the play space (any direction) moves the standing head and the offset by the same amount: the real height does not change, on the floor or on a wall.
        var moved = turnedOrigin.Translate(new(.3f, .7f, -.4f));
        float movedOffsetY = turnedOrigin.Unrotate(turnedOrigin.Position - moved.Position).Y;
        var seatedMoved = SeenThrough(null, sitHead, moved, movedOffsetY);
        var wallMoved = SeenThrough(wallFlip0, sitHead, moved, movedOffsetY);
        bool moveKeepsRest = MathF.Abs(sitter.RealHeadHeight(seatedMoved) - sitter.RealHeadHeight(seatedView)) < .0001f && MathF.Abs(movedOffsetY + .7f) < .0001f &&
            MathF.Abs(onWallSit.RealHeadHeight(wallMoved) - onWallSit.RealHeadHeight(wallSeated)) < .0001f && MathF.Abs(onWallSit.RealHeadHeight(wallMoved) - .9f) < .0001f;
        // Starting crouched: the rest follows when the user stands up (the feet do not sink); the ceiling's minimum grows with the tallest standing height (never under the head).
        var crouched = new SpidermanFlipper();
        var crouchView = ViewAt(new(0, .8f, 0), new(0, 0, -1), 0);
        crouched.Step(true, true, room, 1.0f, 73_000, () => crouchView, 0, 1000, out _);
        float crouchCeiling = crouched.CeilingHeight;
        crouched.Step(true, true, room, 1.0f, 73_100, () => standView, 0, 1000, out _);
        bool noSink = MathF.Abs(crouched.RestDistance - 1.4f) < .001f && MathF.Abs(crouched.SurfaceDistance(room, standView.Head) - crouched.RestDistance) < .002f &&
            MathF.Abs(crouchCeiling - 1.4f) < .001f && MathF.Abs(crouched.CeilingHeight - 2.0f) < .001f;
        // Sitting down again does not lower it (only the tallest height counts).
        crouched.Step(true, true, room, 1.0f, 73_200, () => crouchView, 0, 1000, out _);
        noSink &= MathF.Abs(crouched.RestDistance - .8f) < .001f && MathF.Abs(crouched.CeilingHeight - 2.0f) < .001f;
        // A touch slide lands the feet with the live rest: seated, the east wall is reached from .35 m and the slide is the seated height minus that.
        var seatedTouch = new SpidermanFlipper();
        seatedTouch.Step(true, true, room, 0, 74_000, () => standView, 0, 1000, out _);
        seatedTouch.Step(true, true, room, 0, 75_500, () => ViewAt(new(1.65f, .9f, -.6f), new(0, 0, -1), 0), 0, 1000, out _);
        bool touchSeated = seatedTouch.Event == "touch" && seatedTouch.Wall == 1 && Near(seatedTouch.Slide, room[1].Normal * (.9f - .35f), .002f);
        Check(sameAsOld && sitsOnFloor && keepsUntracked && standsUp, "The rest distance is the head's real height now: unchanged from the old formula with no flip, lowered by sitting so the distance from the surface minus the rest stays 0 (no lift), kept while the head is untracked, back up when standing");
        Check(sitsOnWall && moveKeepsRest, "On a wall (flip not None) the physical head 0.5 m lower lowers the rest by 0.5 and the wall distance by the same, and moving the play space (any direction) leaves the real head height unchanged");
        Check(noSink && touchSeated, "Starting crouched then standing up does not sink the feet (the rest follows; the ceiling's minimum grows to the tallest standing height + 0.6 m and stays there when sitting again), and a touch slide uses the live rest");

        // Eased turn: the head never moves, 45 degrees a quarter way in (smoothstep: less), exactly 90 at the flip time, gravity from the press and never before the turn is done.
        var eased = new SpidermanFlipper();
        long easedAt = 50_000;
        float lastAngle = 0;
        bool headStays = true, rising = true;
        eased.Step(true, true, room, 0, easedAt, () => ViewAt(head, new(0, 0, -1)), 1000, 400, out _);
        eased.NextWall(4);
        for (int ms = 0; ms <= 1000; ms += 50)
        {
            eased.Step(true, true, room, 0, easedAt + ms, () => ViewAt(head, new(0, 0, -1)), 1000, 400, out var rolling);
            headStays &= rolling is { } roll && Near(Standing(roll.Apply(start.SeenHead)), head);
            float angle = rolling is { } r ? SpidermanFlipper.AxisAngle(r.Rotation).Angle * 180 / MathF.PI : 0;
            rising &= angle >= lastAngle - .01f;
            lastAngle = angle;
            if (ms == 250) rising &= angle < 45f;
            if (ms == 500) rising &= MathF.Abs(angle - 45f) < .5f;
        }
        Check(headStays && rising && MathF.Abs(lastAngle - 90f) < .01f && !eased.Turning && eased.GravityDelayed(easedAt + 999) && !eased.GravityDelayed(easedAt + 1000),
            "With a flip time the turn eases in and out about the head (45 degrees half way) and is exactly 90 degrees at the flip time, with gravity waiting for it");
        var longDelay = new SpidermanFlipper();
        OnWall(longDelay, room, easedAt, ViewAt(head, new(0, 0, -1)), 500, 3000);
        Check(longDelay.GravityDelayed(easedAt + 2999) && !longDelay.GravityDelayed(easedAt + 3000),
            "A gravity delay longer than the flip time counts from the press");

        // Gravity: falls along the wall to the standing height and lands without bouncing; closer than that the user is pushed out; 0 % never moves.
        bool Lands(float startDistance, float rest, out float seconds, out bool overshot, int pull = SpidermanFlipper.GravityPercent)
        {
            // The same step ApplySpaceDragGravity runs in the user's frame (up = the wall's normal): Space Drag's fall, the landing on the wall plane, lifted out when sunk.
            float offset = startDistance - rest, speed = 0, glide = 0;
            seconds = 0;
            overshot = false;
            for (int i = 0; i < 2000; i++)
            {
                float delta = 0;
                MainWindow.Fall(1, -9.80665f * pull / 100f, .016f, ref delta, ref speed);
                glide = MainWindow.SettleOnSurface(1, pull, false, false, .016f, offset, 0, ref delta, ref speed, glide, liftOut: true);
                offset += delta;
                seconds += .016f;
                overshot |= offset < -.0001f && startDistance > rest;
                if (MathF.Abs(offset) < .0001f && speed == 0) return true;
            }
            return false;
        }
        bool noGravityNoFall = !Lands(3f, 1.4f, out float heldFor, out _, 0) && heldFor > 30f;
        Check(Lands(3f, 1.4f, out float fallSeconds, out bool bounced) && !bounced && fallSeconds is > .4f and < .8f && Lands(.9f, 1.4f, out _, out _) && noGravityNoFall &&
            Lands(1.4f, 1.4f, out float already, out _) && already < .02f,
            "Gravity pulls the head to the standing height from the wall plane in about half a second, stops exactly there (no bounce), lifts a head sunk into the wall out, and does nothing at 0 %");

        // Next wall: the next placed wall in order, wrapping; a turn about the vertical through the head, on top of the current flip; the same way round for opposite walls.
        var switcher = new SpidermanFlipper();
        long switchAt = 80_000;
        bool notOn = switcher.NextWall(4) == SpidermanNext.NotOn;
        var first = OnWall(switcher, room, switchAt, ViewAt(head, new(0, 0, -1)), 0, 1000);
        bool oneWall = switcher.NextWall(1) == SpidermanNext.OneWall && switcher.NextWall(4) == SpidermanNext.Started && switcher.NextWall(4) == SpidermanNext.Busy;
        bool stepped = switcher.Step(true, true, room, 0, switchAt + 100, () => ViewAt(head, new(0, 0, -1)), 0, 1000, out var second) && switcher.Event == "next" && switcher.Wall == 1 && second is { } secondFlip &&
            Near(StandingDirection(secondFlip, Vector3.UnitY), room[1].Normal) && Near(Standing(secondFlip.Apply(start.SeenHead)), head) &&
            Near(StandingDirection(secondFlip, -room[0].Normal), Vector3.UnitY) && Near(StandingDirection(secondFlip, -Vector3.UnitY), -room[1].Normal) &&
            MathF.Abs(SpidermanFlipper.AxisAngle(Quaternion.Normalize(secondFlip.Rotation * Quaternion.Conjugate(first!.Value.Rotation))).Angle - MathF.PI / 2) < .001f;
        bool wraps = true;
        var current = second;
        int expected = 1;
        for (int press = 0; press < 4; press++)
        {
            switcher.NextWall(4);
            switcher.Step(true, true, room, 0, switchAt + 200 + press * 100, () => ViewAt(head, new(0, 0, -1)), 0, 1000, out current);
            expected = (expected + 1) % 4;
            wraps &= switcher.Wall == expected && current is { } turned && Near(StandingDirection(turned, Vector3.UnitY), room[expected].Normal) && Near(Standing(turned.Apply(start.SeenHead)), head);
        }
        bool opposite = MathF.Abs(SpidermanFlipper.YawBetween(room[0].Normal, room[2].Normal) - MathF.PI) < .0001f && MathF.Abs(SpidermanFlipper.YawBetween(room[2].Normal, room[0].Normal) - MathF.PI) < .0001f &&
            MathF.Abs(SpidermanFlipper.YawBetween(room[0].Normal, room[1].Normal) + MathF.PI / 2) < .0001f && MathF.Abs(SpidermanFlipper.YawBetween(room[1].Normal, room[0].Normal) - MathF.PI / 2) < .0001f;
        Check(notOn && oneWall && stepped && wraps && opposite,
            "Next wall turns 90 degrees about the vertical through the head to the next placed wall (wrapping), the head fixed and facing kept, opposite walls always the same way round; a press while pressed or off, or with one wall, does nothing");
        // A press during a turn is ignored (not queued).
        var busy = new SpidermanFlipper();
        OnWall(busy, room, switchAt, ViewAt(head, new(0, 0, -1)), 1000, 500);
        bool ignoredWhileTurning = busy.NextWall(4) == SpidermanNext.Busy;
        busy.Step(true, true, room, 0, switchAt + 1000, () => ViewAt(head, new(0, 0, -1)), 1000, 500, out _);
        bool ignoredStays = !busy.Step(true, true, room, 0, switchAt + 1010, () => ViewAt(head, new(0, 0, -1)), 1000, 500, out _) && busy.Wall == 0;
        bool acceptedAfter = busy.NextWall(4) == SpidermanNext.Started;
        busy.Step(true, true, room, 0, switchAt + 1020, () => ViewAt(head, new(0, 0, -1)), 1000, 500, out _);
        bool secondBusy = busy.Turning && busy.Wall == 1 && busy.NextWall(4) == SpidermanNext.Busy && busy.GravityDelayed(switchAt + 2019) && !busy.GravityDelayed(switchAt + 2020);
        Check(ignoredWhileTurning && ignoredStays && acceptedAfter && secondBusy,
            "A press of Next wall during a turn is ignored (not queued); the next one after it works, and the delay counts from that press and never before the turn ends");

        // A press while the head is untracked is kept and turns as soon as the head is tracked again.
        var lost = new SpidermanFlipper();
        OnWall(lost, room, switchAt, ViewAt(head, new(0, 0, -1)), 0, 1000);
        bool startedLost = lost.NextWall(4) == SpidermanNext.Started;
        bool noTurnLost = !lost.Step(true, true, room, 0, switchAt + 50, () => null, 0, 1000, out _) && lost.Wall == 0;
        bool turnsLater = lost.Step(true, true, room, 0, switchAt + 100, () => ViewAt(head, new(0, 0, -1)), 0, 1000, out _) && lost.Wall == 1;
        Check(startedLost && noTurnLost && turnsLater, "A Next wall press is kept while the head is untracked and turns on the next tracked tick");

        // Touch: on wall 0 the head comes within 40 cm of the east wall: the world turns to it and the user slides along its normal so the feet end on it, no jump, no gravity delay.
        var touching = new SpidermanFlipper();
        long touchAt = 200_000;
        Vector3 onNorth = new(0, 1.7f, -.6f); // 1.4 m from the north wall's plane (the standing height), 2 m from the east wall
        var northFlip = OnWall(touching, room, touchAt, ViewAt(onNorth, new(0, 0, -1)), 400, 1000);
        touching.Step(true, true, room, 0, touchAt + 400, () => ViewAt(onNorth, new(0, 0, -1)), 400, 1000, out northFlip);
        Vector3 nearEast = new(1.65f, 1.7f, -.6f); // 35 cm from the east wall
        bool lockedFirst = !touching.Step(true, true, room, 0, touchAt + 900, () => ViewAt(nearEast, new(0, 0, -1)), 400, 1000, out _) && touching.Wall == 0;
        Vector3 seenAtTouch = turnedOrigin.Transform(nearEast);
        bool touched = touching.Step(true, true, room, 0, touchAt + 1500, () => ViewAt(nearEast, new(0, 0, -1)), 400, 1000, out var touchFlip) && touching.Event == "touch" && touching.Wall == 1 && touching.Turning;
        Vector3 slid = touching.Slide;
        float lastDistance = 0;
        bool slideSteady = touched && Near(slid, Vector3.Zero, .001f);
        for (int ms = 20; ms <= 400; ms += 20)
        {
            touching.Step(true, true, room, 0, touchAt + 1500 + ms, () => ViewAt(nearEast, new(0, 0, -1)), 400, 1000, out touchFlip);
            slid += touching.Slide;
            slideSteady &= touching.Wall == 1 && Vector3.Dot(touching.Slide, room[1].Normal) >= -1e-6f && Vector3.Distance(slid, Vector3.Zero) >= lastDistance - 1e-5f;
            lastDistance = Vector3.Distance(slid, Vector3.Zero);
        }
        Vector3 landed = nearEast + slid;
        Vector3 realBefore = Vector3.Transform(seenAtTouch - northFlip!.Value.Translation, Quaternion.Conjugate(northFlip.Value.Rotation));
        Check(lockedFirst && touched && slideSteady && !touching.Turning && Near(slid, room[1].Normal * (1.4f - .35f), .002f) && MathF.Abs(room[1].Distance(landed) - 1.4f) < .002f &&
            !touching.GravityDelayed(touchAt + 1500) && Near(StandingDirection(touchFlip!.Value, Vector3.UnitY), room[1].Normal) && Near(touchFlip.Value.Apply(realBefore), seenAtTouch, .002f),
            "Touching another wall (within 40 cm) turns to it and slides the user along its normal over the same time until the feet are on it: no jump, no fall, no gravity delay, head fixed in the turn; not within a second of a switch");

        // Hysteresis: a wall that was within 60 cm when a switch happened is not touch-picked until the head has been farther than that from it.
        var armed = new SpidermanFlipper();
        long armedAt = 300_000;
        Vector3 byNorth = new(1.2f, 1.7f, -1.7f); // 30 cm from the north wall, facing east
        OnWall(armed, room[..2], armedAt, ViewAt(byNorth, new(1, 0, 0)), 0, 1000);
        bool startedOnEast = armed.Wall == 1;
        bool stuck = !armed.Step(true, true, room[..2], 0, armedAt + 3000, () => ViewAt(byNorth, new(1, 0, 0)), 0, 1000, out _) && armed.Wall == 1;
        bool farther = !armed.Step(true, true, room[..2], 0, armedAt + 3100, () => ViewAt(byNorth with { Z = -1.3f }, new(1, 0, 0)), 0, 1000, out _) && armed.Wall == 1;
        bool pickedAgain = armed.Step(true, true, room[..2], 0, armedAt + 3200, () => ViewAt(byNorth with { Z = -1.65f }, new(1, 0, 0)), 0, 1000, out _) && armed.Wall == 0 && armed.Event == "touch";
        var pingPong = new SpidermanFlipper();
        OnWall(pingPong, room[..2], armedAt, ViewAt(new(1.2f, 1.7f, -1.0f), new(1, 0, 0)), 0, 1000);
        pingPong.Step(true, true, room[..2], 0, armedAt + 2100, () => ViewAt(new(1.2f, 1.7f, -1.65f), new(1, 0, 0)), 0, 1000, out _); // touches north
        int wallAfterTouch = pingPong.Wall;
        bool noPingPong = true;
        for (int ms = 0; ms < 900; ms += 30) noPingPong &= !pingPong.Step(true, true, room[..2], 0, armedAt + 2100 + ms + 30, () => ViewAt(new(1.65f, 1.7f, -.6f), new(1, 0, 0)), 0, 1000, out _);
        Check(startedOnEast && stuck && farther && pickedAgain && wallAfterTouch == 0 && noPingPong && pingPong.Wall == 0,
            "A wall the head was within 60 cm of at a switch is touch-picked again only after the head has been farther than 60 cm from it, and never within a second of a switch");

        // The floor (the plane Y = 0, normal +Y): touching it from a wall turns the user upright again (the "on" turn undone), touching a wall or pressing Next from the floor turns them onto a wall.
        Vector3 lowHead = new(0, .3f, -.6f), highHead = new(0, 1.7f, -.6f); // on the north wall: 30 cm / 1.7 m above the floor
        var highView = ViewAt(highHead, new(0, 0, -1));
        var lowView = ViewAt(lowHead, new(0, 0, -1));
        Vector3 Finish(SpidermanFlipper flipper, IReadOnlyList<DragWall> set, long began, int flipMs, SpidermanView view, ref SpaceFlip? flip, float ceiling = 0)
        {
            Vector3 slidTotal = flipper.Slide;
            for (int ms = 20; ms <= flipMs; ms += 20)
            {
                flipper.Step(true, true, set, ceiling, began + ms, () => view, flipMs, 1000, out flip);
                slidTotal += flipper.Slide;
            }
            return slidTotal;
        }
        float AngleOf(SpaceFlip flip) => SpidermanFlipper.AxisAngle(flip.Rotation).Angle;
        var onFloor = new SpidermanFlipper();
        long floorAt = 900_000;
        var flipOnWall = OnWall(onFloor, room, floorAt, highView, 400, 1000);
        onFloor.Step(true, true, room, 0, floorAt + 400, () => highView, 400, 1000, out flipOnWall);
        bool floorLocked = !onFloor.Step(true, true, room, 0, floorAt + 900, () => lowView, 400, 1000, out _) && !onFloor.OnFloor;
        bool toFloor = onFloor.Step(true, true, room, 0, floorAt + 1500, () => lowView, 400, 1000, out var floorFlip) && onFloor.Event == "floor" && onFloor.OnFloor && onFloor.Turning;
        Vector3 floorSlide = Finish(onFloor, room, floorAt + 1500, 400, lowView, ref floorFlip);
        Vector3 realBeforeFloor = Vector3.Transform(lowView.SeenHead - flipOnWall!.Value.Translation, Quaternion.Conjugate(flipOnWall.Value.Rotation));
        Check(floorLocked && toFloor && !onFloor.Turning && onFloor.OnFloor && Near(floorSlide, Vector3.UnitY * 1.1f, .002f) && !onFloor.GravityDelayed(floorAt + 1500) &&
            AngleOf(floorFlip!.Value) < .001f && Near(StandingDirection(floorFlip.Value, Vector3.UnitY), Vector3.UnitY) && Near(floorFlip.Value.Apply(realBeforeFloor), lowView.SeenHead, .002f) &&
            Near(onFloor.SurfaceNormal(room), Vector3.UnitY) && MathF.Abs(onFloor.SurfaceDistance(room, lowHead + floorSlide) - onFloor.RestDistance) < .002f,
            "Touching the floor from a wall (not within a second of a switch) turns the user upright again (the flip is back to the identity), slides the head up to the standing height, no gravity delay, the head fixed in the turn");
        // On -> Next -> floor: the flip is a pure yaw (up maps to up).
        var viaNext = new SpidermanFlipper();
        long nextAt = 950_000;
        OnWall(viaNext, room, nextAt, highView, 0, 1000);
        viaNext.NextWall(4);
        viaNext.Step(true, true, room, 0, nextAt + 100, () => highView, 0, 1000, out var eastFlip);
        bool onEast = viaNext.Wall == 1 && Near(StandingDirection(eastFlip!.Value, Vector3.UnitY), room[1].Normal);
        bool viaNextFloor = viaNext.Step(true, true, room, 0, nextAt + 1200, () => lowView, 0, 1000, out var yawFlip) && viaNext.OnFloor && viaNext.Event == "floor";
        var (yawAxis, yawAngle) = SpidermanFlipper.AxisAngle(yawFlip!.Value.Rotation);
        Check(onEast && viaNextFloor && Near(StandingDirection(yawFlip.Value, Vector3.UnitY), Vector3.UnitY) && MathF.Abs(yawAngle - MathF.PI / 2) < .001f &&
            MathF.Abs(MathF.Abs(Vector3.Dot(yawAxis, turnedOrigin.Rotate(Vector3.UnitY))) - 1) < .001f,
            "On, then Next wall, then the floor: the flip is a pure 90 degree yaw about the vertical (it maps up to up)");
        // Floor -> touched wall: the "on" turn from the current flip, up becomes that wall's normal, the feet slid onto it.
        Vector3 nearEastFloor = new(1.65f, 1.4f, -.6f);
        var eastView = ViewAt(nearEastFloor, new(0, 0, -1));
        bool floorWallLocked = !onFloor.Step(true, true, room, 0, floorAt + 2500, Tall(onFloor, eastView), 400, 1000, out _) && onFloor.OnFloor;
        bool toWall = onFloor.Step(true, true, room, 0, floorAt + 3000, Tall(onFloor, eastView), 400, 1000, out var wallFlip) && onFloor.Event == "touch" && onFloor.Wall == 1 && !onFloor.OnFloor && onFloor.Turning;
        Vector3 wallSlide = Finish(onFloor, room, floorAt + 3000, 400, eastView, ref wallFlip);
        Check(floorWallLocked && toWall && !onFloor.Turning && Near(StandingDirection(wallFlip!.Value, Vector3.UnitY), room[1].Normal) && Near(wallSlide, room[1].Normal * (1.4f - .35f), .002f) &&
            !onFloor.GravityDelayed(floorAt + 3000) && Near(wallFlip.Value.Apply(Vector3.Transform(eastView.SeenHead - floorFlip!.Value.Translation, Quaternion.Conjugate(floorFlip.Value.Rotation))), eastView.SeenHead, .002f) &&
            MathF.Abs(AngleOf(wallFlip.Value) - MathF.PI / 2) < .001f,
            "Touching a wall from the floor turns to it (+90 degrees about the horizontal axis, up becomes the wall's normal) and slides the user along its normal onto it, no gravity delay");
        // Arming: the floor is not picked while the head has not been above 60 cm since the last switch, nor within a second of one; then it is.
        var floorArming = new SpidermanFlipper();
        long armAt = 1_000_000;
        OnWall(floorArming, room, armAt, ViewAt(new(0, .5f, -.6f), new(0, 0, -1)), 0, 1000);
        bool notArmed = !floorArming.Step(true, true, room, 0, armAt + 1500, () => lowView, 0, 1000, out _) && !floorArming.OnFloor;
        bool rises = !floorArming.Step(true, true, room, 0, armAt + 1600, () => ViewAt(new(0, .7f, -.6f), new(0, 0, -1)), 0, 1000, out _) && !floorArming.OnFloor;
        bool armedNow = floorArming.Step(true, true, room, 0, armAt + 1700, () => lowView, 0, 1000, out _) && floorArming.OnFloor;
        var floorLock = new SpidermanFlipper();
        OnWall(floorLock, room, armAt, highView, 0, 1000);
        bool lockedFirstFloor = !floorLock.Step(true, true, room, 0, armAt + 999, () => lowView, 0, 1000, out _) && !floorLock.OnFloor;
        bool afterLock = floorLock.Step(true, true, room, 0, armAt + 1000, () => lowView, 0, 1000, out _) && floorLock.OnFloor;
        // After the floor -> wall switch the floor is armed again only once the head has been above 60 cm.
        Check(notArmed && rises && armedNow && lockedFirstFloor && afterLock,
            "The floor is touch-picked only after the head has been farther than 60 cm from it since the last switch (or the start), and never within a second of a switch");
        // Next wall from the floor goes to the wall the user faces, with the gravity delay; from a wall it still cycles walls only.
        var fromFloor = new SpidermanFlipper();
        long fromAt = 1_100_000;
        OnWall(fromFloor, room, fromAt, highView, 0, 1000);
        fromFloor.Step(true, true, room, 0, fromAt + 1000, () => lowView, 0, 1000, out _);
        bool nextFromFloor = fromFloor.OnFloor && fromFloor.NextWall(4) == SpidermanNext.Started;
        var facingEast = ViewAt(new(0, 1.4f, -.6f), new(1, 0, 0));
        bool wentEast = fromFloor.Step(true, true, room, 0, fromAt + 1100, () => facingEast, 0, 1000, out var facingFlip) && fromFloor.Event == "next" && fromFloor.Wall == 1 && !fromFloor.OnFloor &&
            Near(StandingDirection(facingFlip!.Value, Vector3.UnitY), room[1].Normal) && fromFloor.GravityDelayed(fromAt + 2099) && !fromFloor.GravityDelayed(fromAt + 2100);
        bool cycles = fromFloor.NextWall(4) == SpidermanNext.Started && fromFloor.Step(true, true, room, 0, fromAt + 1200, () => facingEast, 0, 1000, out _) && fromFloor.Wall == 2 && !fromFloor.OnFloor;
        Check(nextFromFloor && wentEast && cycles, "Next wall from the floor turns onto the wall the user faces (with the gravity delay); from a wall it cycles through the walls only (the floor is not in the cycle)");
        // One wall is enough for the floor: wall -> floor -> wall by touch and by Next.
        var single = new SpidermanFlipper();
        DragWall[] one = [room[0]];
        long oneAt = 1_200_000;
        OnWall(single, one, oneAt, highView, 0, 1000);
        bool noNextOnWall = single.NextWall(1) == SpidermanNext.OneWall && !single.Step(true, true, one, 0, oneAt + 500, () => highView, 0, 1000, out _);
        bool oneToFloor = single.Step(true, true, one, 0, oneAt + 1000, () => lowView, 0, 1000, out _) && single.OnFloor;
        bool oneNext = single.NextWall(1) == SpidermanNext.Started && single.Step(true, true, one, 0, oneAt + 1100, () => highView, 0, 1000, out var oneFlip) && !single.OnFloor && single.Wall == 0 &&
            Near(StandingDirection(oneFlip!.Value, Vector3.UnitY), room[0].Normal);
        bool oneFloorAgain = single.Step(true, true, one, 0, oneAt + 2100, () => lowView, 0, 1000, out _) && single.OnFloor;
        bool oneTouch = single.Step(true, true, one, 0, oneAt + 3200, () => ViewAt(new(0, 1.4f, -1.7f), new(0, 0, -1)), 0, 1000, out var touchedOne) && !single.OnFloor && single.Event == "touch" &&
            Near(StandingDirection(touchedOne!.Value, Vector3.UnitY), room[0].Normal);
        Check(noNextOnWall && oneToFloor && oneNext && oneFloorAgain && oneTouch, "With one wall placed the floor still works: wall to floor and back by touch and by Next wall (Next on the wall itself does nothing)");
        // Turning off from the floor ends at once and keeps the world as the user sees it: a yaw turned on the floor is folded into the play space, not undone.
        var offFloor = new SpidermanFlipper();
        long offFloorAt = 1_300_000;
        OnWall(offFloor, room, offFloorAt, highView, 0, 1000);
        offFloor.Step(true, true, room, 0, offFloorAt + 1000, () => lowView, 0, 1000, out _);
        var yawed = offFloor.Compose(Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), .5f), lowView.SeenHead);
        bool offFromFloor = offFloor.OnFloor && yawed is not null && offFloor.Step(false, true, room, 0, offFloorAt + 1100, () => lowView, 800, 300, out var uprightFlip) && uprightFlip is null && !offFloor.Active && !offFloor.OnFloor &&
            !offFloor.Turning && offFloor.Event == "off" && offFloor.EndedFlipFolds && offFloor.EndedFlip is { } floorEnded && MathF.Abs(AngleOf(floorEnded) - .5f) < .001f &&
            offFloor.GravityDelayed(offFloorAt + 1100 + 299) && !offFloor.GravityDelayed(offFloorAt + 1100 + 300);
        Check(offFromFloor, "Turning off from the floor ends at once (no turn over the flip time, the gravity delay only) and hands over the whole flip, yaw included, to be folded into the play space");

        // The folded flip keeps what the user sees: the standing position and forward of the head, and of a point 1 m ahead at foot level, are the same before and after (within 1 mm and 0.1 degree).
        // A seated origin turned against the standing one, so a seat that did not move with the origin would show.
        var seatTurn = Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), .9f);
        var seatedPose = Matrix34.FromBasis(Vector3.Transform(turnedOrigin.Rotate(Vector3.UnitX), seatTurn), turnedOrigin.Rotate(Vector3.UnitY),
            Vector3.Transform(turnedOrigin.Rotate(Vector3.UnitZ), seatTurn), turnedOrigin.Transform(new(.2f, 1.1f, -.3f)));
        var calibration = new CalibrationSnapshot(turnedOrigin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)], seatedPose);
        Vector3 physicalHead = turnedOrigin.Transform(new(.3f, 1.4f, -.5f));
        Vector3 physicalForward = Vector3.Normalize(turnedOrigin.Rotate(new(.6f, -.1f, -.8f)));
        Vector3 physicalFoot = physicalHead + turnedOrigin.Rotate(new(0, -1.4f, -1));
        const float ceilingForFold = 2.5f;
        bool WorldKept(SpaceFlip ended)
        {
            var folded = calibration.Folded(ended);
            bool Same(Vector3 point) => Near(turnedOrigin.Unrotate(ended.Apply(point) - turnedOrigin.Position), folded.Origin.Unrotate(point - folded.Origin.Position), .001f);
            // The boundary stays on the real room (the corners where they were with no flip), and the seated origin moves with the standing one as one piece.
            bool cornersStay = calibration.Corners.Zip(folded.Corners).All(pair => Near(folded.Origin.Transform(pair.Second), turnedOrigin.Transform(pair.First), .001f));
            bool seatRigid = folded.SeatedOrigin is { } seat &&
                Near(folded.Origin.Unrotate(seat.Position - folded.Origin.Position), turnedOrigin.Unrotate(seatedPose.Position - turnedOrigin.Position), .001f) &&
                Near(folded.Origin.Unrotate(seat.Rotate(Vector3.UnitZ)), turnedOrigin.Unrotate(seatedPose.Rotate(Vector3.UnitZ)), .0017f);
            return Same(physicalHead) && Same(physicalFoot) && Near(turnedOrigin.Unrotate(ended.Rotate(physicalForward)), folded.Origin.Unrotate(physicalForward), .0017f) &&
                Near(folded.Origin.Rotate(Vector3.UnitY), turnedOrigin.Rotate(Vector3.UnitY), .0001f) && cornersStay && seatRigid;
        }
        // (a) On the floor, turned about a pivot that is not the origin.
        var foldA = new SpidermanFlipper();
        long foldAt = 1_400_000;
        foldA.Step(true, true, room, 0, foldAt, () => highView, 0, 1000, out _);
        foldA.Compose(Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), .5f), turnedOrigin.Transform(new(.7f, 1.6f, .4f)));
        foldA.Compose(Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), -.2f), turnedOrigin.Transform(new(-.5f, 1.2f, 1.1f)));
        foldA.Step(false, true, room, 0, foldAt + 100, () => highView, 0, 1000, out _);
        bool keptA = foldA.EndedFlip is { } endedA && foldA.EndedFlipFolds && MathF.Abs(AngleOf(endedA) - .3f) < .001f && WorldKept(endedA);
        // (b) Floor, Next to a wall, Next to another (a skewed one), then the floor by touch: wall switches leave a yaw.
        DragWall[] skewed = [room[0], room[1], new(new(0, 4, 2), new(.6f, 0, -.8f))];
        var foldB = new SpidermanFlipper();
        long foldBt = 1_500_000;
        OnWall(foldB, skewed, foldBt, highView, 0, 1000);
        foldB.NextWall(3);
        foldB.Step(true, true, skewed, 0, foldBt + 100, () => highView, 0, 1000, out _);
        foldB.NextWall(3);
        foldB.Step(true, true, skewed, 0, foldBt + 200, () => highView, 0, 1000, out _);
        bool backOnFloor = foldB.Step(true, true, skewed, 0, foldBt + 1500, () => lowView, 0, 1000, out _) && foldB.OnFloor && foldB.Wall == 2;
        foldB.Step(false, true, skewed, 0, foldBt + 1600, () => lowView, 0, 1000, out _);
        bool keptB = backOnFloor && foldB.EndedFlip is { } endedB && foldB.EndedFlipFolds && AngleOf(endedB) > .1f && WorldKept(endedB);
        // (c) Floor, ceiling, floor again with another heading on the way back (two rolls about different axes are a yaw).
        var foldC = new SpidermanFlipper();
        long foldCt = 1_600_000;
        foldC.Step(true, true, room, ceilingForFold, foldCt, () => highView, 0, 1000, out _);
        bool toRoof = foldC.Step(true, true, room, ceilingForFold, foldCt + 1500, Tall(foldC, ViewAt(new(0, 2.2f, -.6f), new(0, 0, -1))), 0, 1000, out _) && foldC.OnCeiling;
        bool downAgain = foldC.Step(true, true, room, ceilingForFold, foldCt + 3000, Tall(foldC, ViewAt(new(0, .3f, -.6f), new(1, 0, -.5f))), 0, 1000, out _) && foldC.OnFloor;
        foldC.Step(false, true, room, ceilingForFold, foldCt + 3100, () => lowView, 0, 1000, out _);
        bool keptC = toRoof && downAgain && foldC.EndedFlip is { } endedC && foldC.EndedFlipFolds && AngleOf(endedC) > .1f && WorldKept(endedC);
        Check(keptA && keptB && keptC,
            "Turning off from the floor keeps the world the user sees: after a floor turn about a pivot, after Next to two walls and back to the floor, and after floor to ceiling to floor, the head and a point 1 m ahead at foot level keep their standing position and forward, the boundary stays on the real room and the seated origin moves with the standing one");
        // The same through the play space: the flip is taken away, then folded, and the calibration shown is the folded one (Reset still restores the start).
        {
            var shownFolds = new List<CalibrationSnapshot>();
            var foldSpace = new PlaySpace(() => calibration, shownFolds.Add, () => { });
            var foldedYaw = new SpaceFlip(new(.4f, .1f, -.3f), Quaternion.CreateFromAxisAngle(turnedOrigin.Rotate(Vector3.UnitY), .7f));
            foldSpace.SetFlip(foldedYaw);
            foldSpace.SetFlip(null);
            foldSpace.FoldFlip(foldedYaw);
            var shownNow = shownFolds[^1];
            foldSpace.Reset();
            Check(shownNow.Matches(calibration.Folded(foldedYaw)) && !shownNow.Matches(calibration) && foldSpace.Flip is null && shownFolds[^1].Matches(calibration),
                "The play space folds a floor flip into its calibration once the flip is gone, and Reset restores the start calibration");
        }

        // Turn off: the whole turn is undone about the head (instant or eased), upright again, the play space shifted so the head stays put; a head that cannot be seen waits.
        var offFlipper = new SpidermanFlipper();
        long offAt = 400_000;
        OnWall(offFlipper, room, offAt, ViewAt(head, new(0, 0, -1)), 0, 1000);
        offFlipper.NextWall(4);
        offFlipper.Step(true, true, room, 0, offAt + 10, () => ViewAt(head, new(0, 0, -1)), 0, 1000, out var offTurned);
        Vector3 realHead = turnedOrigin.Transform(head);
        Vector3 seenNow = offTurned!.Value.Apply(realHead);
        bool blind = !offFlipper.Step(false, true, room, 0, offAt + 20, () => null, 0, 1000, out _) && offFlipper.Active;
        bool offDone = offFlipper.Step(false, true, room, 0, offAt + 30, () => ViewAt(Standing(seenNow), new(0, 0, -1)), 0, 1000, out var offFlip) && offFlip is null && !offFlipper.Active && offFlipper.Event == "off" &&
            offFlipper.EndedFlip is { } ended && MathF.Abs(MathF.Abs(ended.Rotation.W) - 1) < .0001f && offFlipper.GravityDelayed(offAt + 1029) && !offFlipper.GravityDelayed(offAt + 1030);
        var upright = new CalibrationSnapshot(turnedOrigin, [new Vector3(1, 0, -1), new Vector3(-1, 0, -1), new Vector3(-1, 0, 1), new Vector3(1, 0, 1)]);
        var afterOff = upright.Shift(offFlipper.EndedFlip!.Value.HeadShift(turnedOrigin, seenNow), true);
        Check(blind && offDone && Near(afterOff.Origin.Unrotate(realHead - afterOff.Origin.Position), Standing(seenNow)),
            "Turning off undoes the whole turn (even after a wall switch) at once and moves the play space so the head is exactly where it was just before");
        var easedOff = new SpidermanFlipper();
        long easedOffAt = 500_000;
        OnWall(easedOff, room, easedOffAt, ViewAt(head, new(0, 0, -1)), 0, 0);
        bool offStays = true, offRises = true;
        SpaceFlip? offStep = null;
        float lastLeft = 90;
        for (int ms = 0; ms <= 800; ms += 40)
        {
            easedOff.Step(false, true, room, 0, easedOffAt + 100 + ms, () => ViewAt(head, new(0, 0, -1)), 800, 300, out offStep);
            if (ms < 800)
            {
                offStays &= offStep is { } back && Near(Standing(back.Apply(turnedOrigin.Transform(head))), head);
                float left = SpidermanFlipper.AxisAngle(offStep!.Value.Rotation).Angle * 180 / MathF.PI;
                offRises &= left <= lastLeft + .01f;
                lastLeft = left;
            }
        }
        Check(offStays && offRises && offStep is null && !easedOff.Active && easedOff.EndedFlip is not null && easedOff.GravityDelayed(easedOffAt + 100 + 799) && !easedOff.GravityDelayed(easedOffAt + 100 + 800),
            "Turning off with a flip time turns back with the head fixed, ends upright, and waits the gravity delay (never less than the flip time) before the fall to the floor");

        // Australian <-> Spiderman: only one owns the driver's flip. The new one starts after the old one has fully turned back, never in the same tick it wrote its last flip.
        {
            var australianFlipper = new AustralianFlipper();
            var spider = new SpidermanFlipper();
            (Matrix34 Origin, Vector3 Head, float Heading, float Offset)? ausStart = (turnedOrigin, head, .6f, .3f);
            long now = 700_000;
            bool australianWanted = true, spidermanWanted = false, flipWritten, fine = true;
            long australianBackAt = 0, spidermanStartedAt = 0, australianStartedAt = 0, spidermanBackAt = 0;
            bool spidermanAfterAustralian = false;
            void Tick()
            {
                flipWritten = false;
                // The same gates MainWindow uses: UpdateAustralian first, then UpdateSpiderman.
                bool wantA = australianWanted && SpidermanFlipper.MayStart(spider.Active, flipWritten);
                bool wasActive = australianFlipper.Active;
                bool wroteA = australianFlipper.Step(wantA, 250, now, () => ausStart, out var flipA, 300, 600, turnedOrigin.Transform(head));
                flipWritten |= wroteA;
                if (wroteA && wasActive && !australianFlipper.Active) australianBackAt = now;
                if (!wasActive && australianFlipper.Active) australianStartedAt = now;
                bool wasSpider = spider.Active;
                bool wroteS = spider.Step(spidermanWanted, SpidermanFlipper.MayStart(australianFlipper.Active, flipWritten), room, 0, now, () => ViewAt(head, new(0, 0, -1)), 300, 600, out var flipS);
                if (!wasSpider && spider.Active) { spidermanStartedAt = now; spidermanAfterAustralian = !australianFlipper.Active && australianBackAt != 0 && australianBackAt < now; }
                if (wroteS && wasSpider && !spider.Active) spidermanBackAt = now;
                if (wroteA && wroteS) fine = false;
                now += 16;
            }
            for (int i = 0; i < 100; i++) Tick(); // Australian on (nothing else wants the flip)
            bool australianUp = australianFlipper.Active && !australianFlipper.Turning;
            (australianWanted, spidermanWanted) = (false, true);
            for (int i = 0; i < 200; i++) Tick();
            bool toSpiderman = !australianFlipper.Active && spider.Active && spidermanStartedAt > australianBackAt && australianBackAt != 0 && spidermanAfterAustralian && spider.Event is null;
            (australianWanted, spidermanWanted) = (true, false);
            for (int i = 0; i < 200; i++) Tick();
            bool toAustralian = !spider.Active && australianFlipper.Active && australianStartedAt > spidermanBackAt && spidermanBackAt != 0;
            bool atOnce = true; // both asking at the same moment: Spiderman is active first here, so Australian waits for it
            var both = new SpidermanFlipper();
            both.Step(true, true, room, 0, now, () => ViewAt(head, new(0, 0, -1)), 0, 0, out _);
            atOnce &= !SpidermanFlipper.MayStart(both.Active, false) && SpidermanFlipper.MayStart(false, false) && !SpidermanFlipper.MayStart(false, true) && !SpidermanFlipper.MayStart(true, true);
            Check(australianUp && fine && toSpiderman && toAustralian && atOnce,
                "Switching between Australian and Spiderman mode: the new one starts only after the old one has fully turned back (and not in the tick that wrote its last flip), never two flips in one tick");
        }
    }

    /// <summary>Spiderman mode through the window: texts, the wrist items, the page, settings, and the gimmick rules.</summary>
    private static void SpidermanWindowChecks(string savedPath)
    {
        DragWall[] room =
        [
            new(new(0, 4, -2), new(0, 0, 1)), new(new(2, 4, 0), new(-1, 0, 0)), new(new(0, 4, 2), new(0, 0, -1)), new(new(-2, 4, 0), new(1, 0, 0))
        ];
        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.Flight);
        const string noDriver = "Spiderman mode needs the SteamVR driver (install it in Settings, then restart SteamVR).";
        window.Act(DashboardAction.GimmickToggle + 1);
        bool refusedNoDriver = !window.SpidermanSwitchedOn && window.PanelStateNow.Status == noDriver && window.PanelStateNow.Mode == TeleportMode.Flight;
        window.AssumeDriverReady(true);
        window.Act(DashboardAction.GimmickToggle + 1);
        // No walls needed any more: it turns on with the driver ready and says so (the walls are placed while it is on); a second press turns it off.
        bool startsNoWalls = window.SpidermanSwitchedOn && window.SpidermanCannotStart is null && window.IsGimmickOn && window.PanelStateNow.Status == "Spiderman mode on. Place walls, then walk to one or press Next wall.";
        window.Act(DashboardAction.GimmickToggle + 1);
        bool stopsAgain = !window.SpidermanSwitchedOn && !window.IsGimmickOn && window.PanelStateNow.Status == "Spiderman mode off." && window.PanelStateNow.Mode == TeleportMode.Flight;
        Check(refusedNoDriver && startsNoWalls && stopsAgain && Gimmicks.All[1].Name == "Spiderman Mode" && Gimmicks.All[1].WristLabel == "Spiderman" && Gimmicks.All[1].Toggle == WristToggle.Spiderman,
            "Spiderman mode is refused without the driver with a clear message, but turns on with no walls placed (own on text) and off again; it is the second entry of the Gimmicks list");

        // The wrist: Spiderman is on the default menu, Next wall is in the editor list, keep their saved names, and Next wall is greyed unless Spiderman mode is on.
        bool enumKept = (int)WristToggle.Australian == 5 && (int)WristToggle.Spiderman == 6 && (int)WristToggle.NextWall == 7 && Gimmicks.For(WristToggle.NextWall) is null;
        var catalog = WristLayout.Catalog(null);
        bool listed = catalog.Any(entry => entry.Key == "toggle:Spiderman" && entry.Label == "Spiderman") && catalog.Any(entry => entry.Key == "toggle:NextWall" && entry.Label == "Next wall") &&
            WristLayout.Palette(WristLayout.DefaultSlots(), null).Any(entry => entry.Toggle == WristToggle.NextWall) && WristLayout.DefaultSlots().Contains("toggle:Spiderman") && !WristLayout.DefaultSlots().Contains("toggle:NextWall");
        window.SetWristGrid(4, 2, [.. WristMenu.Items.Select(item => item.Mode.ToString()), "toggle:Spiderman", "toggle:NextWall"]);
        window.Act(DashboardAction.Settings);
        window.Act(DashboardAction.WristSettings);
        window.Act(DashboardAction.WristLayoutEdit);
        var inEditor = DashboardPanel.WristPalette(window.PanelStateNow);
        bool alsoOnTheGrid = window.WristLayoutNow.Entries.Any(entry => entry.Toggle == WristToggle.NextWall) && inEditor.All(entry => entry.Toggle is null || entry.Toggle != WristToggle.NextWall);
        window.Act(DashboardAction.WristLayoutCancel);
        window.Act(DashboardAction.Settings); // from the wrist settings page: back to the Settings page
        window.Act(DashboardAction.Settings); // and closes Settings
        var spidermanEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.Spiderman);
        var nextEntry = window.WristLayoutNow.Entries.First(entry => entry.Toggle == WristToggle.NextWall);
        bool greyedOff = window.WristToggles().IsUnavailable(WristToggle.NextWall) && !window.WristToggles().IsOn(WristToggle.NextWall) && !window.WristToggles().IsUnavailable(WristToggle.Spiderman);
        window.ActivateWrist(nextEntry);
        bool offDoesNothing = window.PanelStateNow.Status == "Next wall works while Spiderman mode is on." && !window.SpidermanSwitchedOn;
        Check(enumKept && listed && alsoOnTheGrid && greyedOff && offDoesNothing,
            "Spiderman and Next wall are in the wrist editor list (Next wall off the menu by default) with their saved names; Next wall is greyed and does nothing while Spiderman mode is off");

        // On: only one gimmick, Space Drag stands in, nothing saved changes, Next wall is usable, every other toggle greyed; one wall gives the status.
        window.SetSpidermanWalls(room);
        var before = window.SettingsNow;
        window.ActivateWrist(spidermanEntry);
        var toggles = window.WristToggles();
        bool on = window.SpidermanSwitchedOn && window.IsGimmickOn && window.ActiveGimmick == Gimmicks.All[1] && window.PanelStateNow is { SpidermanMode: true, AustralianMode: false, Mode: TeleportMode.SpaceDrag, GimmicksOpen: true, SettingsOpen: false } &&
            window.PanelStateNow.Status == "Spiderman mode on. Walk to a wall or press Next wall." && window.SettingsNow with { Walls = null } == before with { Walls = null } && toggles.IsOn(WristToggle.Spiderman) && !toggles.IsUnavailable(WristToggle.NextWall) &&
            !toggles.IsUnavailable(WristToggle.Boundaries) && !toggles.IsUnavailable(WristToggle.Walls) && !toggles.IsUnavailable(WristToggle.IdleBobbing) && !toggles.IsUnavailable(WristToggle.Australian) &&
            window.DragNow == DragControls.Default && !window.BobbingNow && !window.SpaceDragLockHeightNow && !window.SpaceDragFloorBounceNow && !window.WallsBlock && !window.PlacingWallsNow && !window.PlacingSpidermanWallsNow;
        window.ActivateWrist(nextEntry);
        bool nextAccepted = window.PanelStateNow.Status == "Spiderman mode is still starting."; // no tick has run: the turn has not begun yet
        window.SetSpidermanWalls(room[..1]);
        window.ActivateWrist(nextEntry);
        bool oneWall = window.PanelStateNow.Status == "Only one wall placed.";
        // Not started yet (no tick has run): both buttons refuse placing; the wrist toggle is usable (placing works once it has started, see the Spiderman placing test).
        window.SetSpidermanWalls([]);
        window.Act(DashboardAction.SpidermanWalls);
        bool wallsLocked = window.PanelStateNow is { PlacingSpidermanWalls: false, SpidermanWallCount: 0 } && window.PanelStateNow.Status == "Spiderman mode is still starting.";
        window.Act(DashboardAction.DragWalls);
        wallsLocked &= window.PanelStateNow is { PlacingWalls: false, WallCount: 0 } && window.PanelStateNow.Status == "Spiderman mode is still starting." && !window.WristToggles().IsUnavailable(WristToggle.Walls);
        window.SetSpidermanWalls(room);
        window.Act(DashboardAction.ShowDragGrids);
        // Show boundaries stays usable: it draws Spiderman's walls (and not Space Drag's boundaries, nor Australian's surface) while it is on.
        bool ignored = window.SettingsNow with { Walls = null } == before with { Walls = null } && window.PanelStateNow is { PlacingWalls: false, ShowDragGrids: true } && window.ShowSpidermanWallsNow && !window.ShowDragGridsNow && !window.ShowAustralianSurfaceNow;
        window.Act(DashboardAction.ShowDragGrids);
        Check(on && nextAccepted && oneWall && wallsLocked && ignored,
            "While Spiderman mode is on it is the only gimmick, plain Space Drag stands in and nothing saved changes; Next wall works (one wall: 'Only one wall placed.'), the other toggles and the walls are greyed or ignored");
        window.ActivateWrist(spidermanEntry);
        bool offAgain = !window.SpidermanSwitchedOn && !window.IsGimmickOn && window.PanelStateNow is { SpidermanMode: false, Mode: TeleportMode.Flight } && window.SettingsNow with { Walls = null } == before with { Walls = null } &&
            window.WristToggles().IsUnavailable(WristToggle.NextWall) && window.PanelStateNow.Status == "Spiderman mode off." && window.PanelStateNow.SpidermanWallCount == 4;
        // One gimmick at a time, either way round.
        window.ActivateWrist(spidermanEntry);
        window.Act(DashboardAction.GimmickToggle);
        bool australianTakesOver = window.PanelStateNow is { AustralianMode: true, SpidermanMode: false } && !window.SpidermanSwitchedOn;
        window.Act(DashboardAction.GimmickToggle + 1);
        bool spidermanTakesOver = window.PanelStateNow is { AustralianMode: false, SpidermanMode: true } && window.SpidermanSwitchedOn;
        window.SelectMode(TeleportMode.Circle);
        Check(offAgain && australianTakesOver && spidermanTakesOver && !window.SpidermanSwitchedOn && window.PanelStateNow.Mode == TeleportMode.Circle,
            "Turning Spiderman mode off brings everything back; only one gimmick is on at a time, and picking a mode ends it");

        // Place walls: its own list, same flow and texts as Space Drag's (pressing again clears and restarts), in any selected mode; Space Drag's walls are separate.
        using var placing = new MainWindow(connectOnShow: false);
        placing.SelectMode(TeleportMode.Circle);
        var placingBefore = placing.SettingsNow;
        placing.Act(DashboardAction.SpidermanWalls);
        var started = placing.PanelStateNow;
        bool startedOk = started is { PlacingSpidermanWalls: true, SpidermanWallCount: 0, Mode: TeleportMode.Circle, PlacingWalls: false, WallCount: 0 } &&
            started.Status == "Aim the laser at the floor and press Action to place a wall." && placing.PlacingSpidermanWallsNow && !placing.PlacingWallsNow;
        placing.Act(DashboardAction.SpidermanWalls);
        bool cleared = placing.PanelStateNow is { PlacingSpidermanWalls: false, SpidermanWallCount: 0 } && placing.PanelStateNow.Status == "Walls cleared.";
        placing.SetSpidermanWalls(room);
        placing.Act(DashboardAction.SpidermanWalls); // walls placed: Edit walls
        placing.Act(DashboardAction.SpidermanWalls); // Remove walls
        bool removed = placing.PanelStateNow is { PlacingSpidermanWalls: false, SpidermanWallCount: 0 };
        placing.Act(DashboardAction.SpidermanWalls);
        placing.Act(DashboardAction.DragWalls); // the other button cancels the placing that is running
        bool separate = placing.PanelStateNow is { PlacingWalls: false, PlacingSpidermanWalls: false, WallCount: 0 };
        placing.Act(DashboardAction.DragWalls);
        separate &= placing.PanelStateNow is { PlacingWalls: true, PlacingSpidermanWalls: false, WallCount: 0 };
        placing.Act(DashboardAction.SpidermanWalls);
        placing.Act(DashboardAction.SpidermanWalls);
        bool otherWayRound = placing.PanelStateNow is { PlacingWalls: false, PlacingSpidermanWalls: true };
        Check(startedOk, "Spiderman's Place walls starts placing with Space Drag's texts, in any selected mode");
        Check(cleared && removed, "Pressing Place walls again while placing cancels and clears, and with four walls Edit walls and then Remove walls removes them");
        Check(separate && otherWayRound && placing.SettingsNow == placingBefore,
            "Spiderman's Place walls uses its own list in any mode: a press starts placing (clearing the old walls), another cancels, and it never touches or mixes with Space Drag's walls; walls are not saved");

        // The page: Place walls with its count, Flip time and Gravity delay steppers, no on/off button; hit tests, value areas and text fit.
        var page = placing.PanelStateNow with { GimmicksOpen = true, Gimmick = 1, PlacingSpidermanWalls = false, SpidermanWallCount = 2, SettingsOpen = false, PlacingWalls = false };
        bool hits = new[] { DashboardAction.SpidermanWalls, DashboardAction.SpidermanFlipDown, DashboardAction.SpidermanFlipUp, DashboardAction.SpidermanDelayDown, DashboardAction.SpidermanDelayUp,
                DashboardAction.SpidermanCeilingDown, DashboardAction.SpidermanCeilingUp, DashboardAction.SpidermanLockSticks, DashboardAction.SpidermanWalkSpeedDown, DashboardAction.SpidermanWalkSpeedUp,
                DashboardAction.SpidermanWallWalk, DashboardAction.GimmickItem + 1 }.All(action => ClickCentreGives(page, action)) &&
            new[] { DashboardAction.SpidermanFlipDown, DashboardAction.SpidermanDelayDown, DashboardAction.SpidermanCeilingDown, DashboardAction.SpidermanWalkSpeedDown }
                .All(down => DashboardPanel.StepperValueAt(GimmickValuePoint(page, down), page) == down) &&
            !HasTarget(page with { GimmicksOpen = false, Mode = TeleportMode.Circle }, DashboardAction.SpidermanWalls) && !HasTarget(page with { Gimmick = 0 }, DashboardAction.SpidermanWalls) &&
            // Near the edges of the walls and wall walk tiles (the clip check) and the empty spots below the lock tile and below the last control.
            new[] { DashboardAction.SpidermanWalls, DashboardAction.SpidermanWallWalk }.All(action =>
            {
                var tile = TargetOf(page, action);
                return DashboardPanel.HitTest(new PointF(tile.X + 3, tile.Y + 3), page) == action && DashboardPanel.HitTest(new PointF(tile.Right - 3, tile.Bottom - 3), page) == action &&
                    DashboardPanel.HitTest(new PointF(tile.X + tile.Width / 2f, tile.Bottom + 1), page) != action && DashboardPanel.HitTest(new PointF(tile.X - 2, tile.Y + tile.Height / 2f), page) != action;
            }) &&
            DashboardPanel.HitTest(new PointF(Centre(TargetOf(page, DashboardAction.SpidermanLockSticks)).X, TargetOf(page, DashboardAction.SpidermanLockSticks).Bottom + 6), page) == DashboardAction.None &&
            DashboardPanel.HitTest(new PointF(512, PanelTargets(page).Max(t => t.Bounds.Bottom) + 6), page) == DashboardAction.None;
        bool noToggleButton = true;
        foreach (var shown in new[] { page, page with { SpidermanMode = true }, page with { PlacingSpidermanWalls = true, SpidermanWallCount = 4 } })
            for (int y = 0; y < 800 && noToggleButton; y += 6)
                for (int x = 0; x < DashboardPanel.Width; x += 6)
                    if (DashboardPanel.HitTest(new PointF(x, y), shown) is >= DashboardAction.GimmickToggle and < DashboardAction.GimmickToggle + DashboardPanel.MaxGimmicks) { noToggleButton = false; break; }
        Check(hits && noToggleButton, "The Spiderman page has the Place walls button and the flip time and gravity delay buttons (with value areas) and no on/off button");
        DashboardPanel.TextOverflows.Clear();
        using (var bitmap = new Bitmap(DashboardPanel.Width, DashboardPanel.Height))
        using (var graphics = Graphics.FromImage(bitmap))
            foreach (var shown in new[] { page, page with { SpidermanFlipMs = 3000, SpidermanGravityDelayMs = 5000, SpidermanWallCount = 4 }, page with { SpidermanFlipMs = 0, PlacingSpidermanWalls = true, SpidermanWallCount = 0 }, page with { SpidermanMode = true, SpidermanWallCount = 3 }, page with { SpidermanCeilingCm = 0 }, page with { SpidermanCeilingCm = 99_000 } })
                DashboardPanel.DrawSpidermanPage(graphics, shown);
        Check(DashboardPanel.TextOverflows.Count == 0, "The Spiderman page's texts all fit: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(6)));

        // Flip time (0 = Instant, steps of 50 ms up to 3000) and gravity delay (steps of 100 ms up to 5000): defaults, limits, repeat, reset, saved and reloaded.
        using var steps = new MainWindow(connectOnShow: false);
        steps.Act(DashboardAction.Gimmicks);
        steps.Act(DashboardAction.GimmickItem + 1);
        bool defaults = steps.PanelStateNow is { SpidermanFlipMs: 500, SpidermanGravityDelayMs: 500 } && AppSettings.FreshDefaults is { SpidermanFlipMs: 500, SpidermanGravityDelayMs: 500 };
        steps.Act(DashboardAction.SpidermanFlipUp);
        steps.Act(DashboardAction.SpidermanDelayUp);
        bool stepped = steps.PanelStateNow is { SpidermanFlipMs: 550, SpidermanGravityDelayMs: 600 };
        for (int i = 0; i < 100; i++) steps.Act(DashboardAction.SpidermanFlipUp);
        for (int i = 0; i < 100; i++) steps.Act(DashboardAction.SpidermanDelayUp);
        bool tops = steps.PanelStateNow is { SpidermanFlipMs: 3000, SpidermanGravityDelayMs: 5000 } && steps.SettingsNow is { SpidermanFlipMs: 3000, SpidermanGravityDelayMs: 5000 };
        for (int i = 0; i < 100; i++) steps.Act(DashboardAction.SpidermanFlipDown);
        for (int i = 0; i < 100; i++) steps.Act(DashboardAction.SpidermanDelayDown);
        bool bottoms = steps.PanelStateNow is { SpidermanFlipMs: 0, SpidermanGravityDelayMs: 0 };
        var flipValue = GimmickValuePoint(steps.PanelStateNow, DashboardAction.SpidermanFlipDown);
        var delayValue = GimmickValuePoint(steps.PanelStateNow, DashboardAction.SpidermanDelayDown);
        steps.PointerAt(flipValue, true);
        steps.PointerAt(flipValue, false);
        steps.PointerAt(flipValue, true);
        steps.PointerAt(flipValue, false);
        steps.PointerAt(flipValue, true);
        steps.PointerAt(flipValue, false);
        steps.PointerAt(delayValue, true);
        steps.PointerAt(delayValue, false);
        steps.PointerAt(delayValue, true);
        steps.PointerAt(delayValue, false);
        steps.PointerAt(delayValue, true);
        steps.PointerAt(delayValue, false);
        bool reset = steps.PanelStateNow is { SpidermanFlipMs: 500, SpidermanGravityDelayMs: 500 };
        bool repeats = steps.RepeatAllowedNow(DashboardAction.SpidermanFlipUp) && steps.RepeatAllowedNow(DashboardAction.SpidermanDelayDown) && MainWindow.IsStepAction(DashboardAction.SpidermanFlipDown) &&
            MainWindow.IsStepAction(DashboardAction.SpidermanDelayUp);
        steps.Act(DashboardAction.GimmickItem);
        bool onlyOnItsPage = !steps.RepeatAllowedNow(DashboardAction.SpidermanFlipUp) && steps.RepeatAllowedNow(DashboardAction.AustralianFlipUp);
        var file = new SettingsFile(savedPath + ".spiderman.json");
        file.Save(new AppSettings { SpidermanFlipMs = 1250, SpidermanGravityDelayMs = 2500 });
        bool roundTrip = file.Load() is { SpidermanFlipMs: 1250, SpidermanGravityDelayMs: 2500 };
        file.Save(new AppSettings());
        bool freshFile = file.Load() is { SpidermanFlipMs: 500, SpidermanGravityDelayMs: 500 };
        File.Delete(savedPath + ".spiderman.json");
        Check(defaults && stepped && tops && bottoms && reset && repeats && onlyOnItsPage && roundTrip && freshFile && typeof(AppSettings).GetProperties().All(property => !property.Name.Contains("SpidermanMode") && !property.Name.Contains("SpidermanWalls")),
            "Flip time (0 = Instant, 50 ms steps to 3000, 500 by default) and gravity delay (100 ms steps to 5000, 500 by default) step, repeat, reset by three presses, and survive a reload; the mode and its walls are not saved");
        Check(DashboardPanel.WallButtonText(false, 4) == "Edit walls" && DashboardPanel.WallButtonText(true, 2) == "Cancel" && DashboardPanel.WallButtonText(false, 1) == "Edit walls" && DashboardPanel.WallButtonText(false, 1, editBlocked: true) == "Remove walls" && Gimmicks.IsUsable(WristToggle.NextWall, true, true) &&
            !Gimmicks.IsUsable(WristToggle.NextWall, false, false) && Gimmicks.IsUsable(WristToggle.Walls, true, true) && !Gimmicks.IsUsable(WristToggle.Walls, true, false) && Gimmicks.IsUsable(WristToggle.Walls, true, false, placing: true) && Gimmicks.IsUsable(WristToggle.Walls, false, false) && Gimmicks.IsUsable(WristToggle.Spiderman, true, true),
            "The walls button reads like Space Drag's (Edit walls with walls placed), and the wrist toggles are usable by the gimmick rules (Next wall only with Spiderman mode on)");

        // Walk speed (0.1 m/s up, 0.1 steps, no cap, 6 by default) and Lock sticks (on by default): step, repeat, reset by three presses, toggle, saved and reloaded.
        steps.Act(DashboardAction.GimmickItem + 1);
        bool speedDefault = steps.PanelStateNow is { SpidermanWalkSpeed: 6f, SpidermanLockSticks: true } && AppSettings.FreshDefaults is { SpidermanWalkSpeed: 6f, SpidermanLockSticks: true };
        steps.Act(DashboardAction.SpidermanWalkSpeedUp);
        bool speedStepped = MathF.Abs(steps.PanelStateNow.SpidermanWalkSpeed - 6.1f) < 1e-5f;
        for (int i = 0; i < 199; i++) steps.Act(DashboardAction.SpidermanWalkSpeedUp); // 200 presses from 6
        bool speedTop = MathF.Abs(steps.PanelStateNow.SpidermanWalkSpeed - 26f) < 1e-3f && MathF.Abs(steps.SettingsNow.SpidermanWalkSpeed - 26f) < 1e-3f;
        for (int i = 0; i < 300; i++) steps.Act(DashboardAction.SpidermanWalkSpeedDown);
        bool speedBottom = MathF.Abs(steps.PanelStateNow.SpidermanWalkSpeed - .1f) < 1e-5f;
        var walkValue = GimmickValuePoint(steps.PanelStateNow, DashboardAction.SpidermanWalkSpeedDown);
        for (int press = 0; press < 3; press++)
        {
            steps.PointerAt(walkValue, true);
            steps.PointerAt(walkValue, false);
        }
        bool speedReset = steps.PanelStateNow.SpidermanWalkSpeed == 6f;
        bool speedRepeats = steps.RepeatAllowedNow(DashboardAction.SpidermanWalkSpeedUp) && MainWindow.IsStepAction(DashboardAction.SpidermanWalkSpeedDown) && MainWindow.IsStepAction(DashboardAction.SpidermanWalkSpeedUp);
        steps.Act(DashboardAction.SpidermanLockSticks);
        bool lockOff = steps.PanelStateNow is { SpidermanLockSticks: false } && !steps.SettingsNow.SpidermanLockSticks;
        var lockFile = new SettingsFile(savedPath + ".lock.json");
        lockFile.Save(new AppSettings { SpidermanLockSticks = false, SpidermanWalkSpeed = 3.2f });
        bool lockSaved = lockFile.Load() is { SpidermanLockSticks: false, SpidermanWalkSpeed: 3.2f };
        lockFile.Save(new AppSettings { SpidermanWalkSpeed = 250.5f });
        lockSaved &= lockFile.Load() is { SpidermanWalkSpeed: 250.5f }; // a big value stays as it is
        lockFile.Save(new AppSettings());
        bool lockFresh = lockFile.Load() is { SpidermanLockSticks: true, SpidermanWalkSpeed: 6f };
        File.Delete(savedPath + ".lock.json");
        steps.Act(DashboardAction.SpidermanLockSticks);
        bool lockBack = steps.PanelStateNow.SpidermanLockSticks;
        // The walk speed is the Walk parameter: twice the speed, twice the step.
        Vector3 slow = SpidermanFlipper.Walk(new Vector2(0, 1), new Vector3(0, 1, 0), Vector3.UnitX, new Vector3(0, 0, 1), 1f, 1f), fast = SpidermanFlipper.Walk(new Vector2(0, 1), new Vector3(0, 1, 0), Vector3.UnitX, new Vector3(0, 0, 1), 1f, 3f);
        bool speedUsed = MathF.Abs(slow.Length() - 1f) < 1e-4f && MathF.Abs(fast.Length() - 3f) < 1e-4f;
        Check(speedDefault && speedStepped && speedTop && speedBottom && speedReset && speedRepeats && speedUsed, "Walk speed steps 0.1 m/s between 0.1 and 5.0 (1.5 by default), repeats, resets by three presses, and is the speed Walk uses");
        Check(lockOff && lockSaved && lockFresh && lockBack, "Lock sticks is on by default, toggles from the page, and is saved and reloaded (with the walk speed)");
    }
}
