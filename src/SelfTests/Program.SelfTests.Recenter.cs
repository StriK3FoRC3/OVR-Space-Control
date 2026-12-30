// Program self-tests: SteamVR recenter under a held play space preview (PlaySpace.SyncStart, Reset reading fresh, the window's chaperone event glue and the live Reset, the real floor under a dragged height).

using System.Numerics;

internal static partial class Program
{
    private sealed class RecenterRig
    {
        public CalibrationSnapshot Source;
        public readonly List<CalibrationSnapshot> Shown = [];
        public int Reads;
        public bool Throws;
        public long Clock = 1000;
        public readonly PlaySpace Space;

        public RecenterRig(CalibrationSnapshot source)
        {
            Source = source;
            Space = new PlaySpace(() =>
            {
                Reads++;
                if (Throws) throw new InvalidOperationException("recenter test: read failed");
                return Source;
            }, Shown.Add, () => { });
            Space.CacheClock = () => Clock;
        }
    }

    private static CalibrationSnapshot RecenterCalibration(float x, float z, float yawDegrees, float cornerSize)
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yawDegrees * MathF.PI / 180f);
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, turn), Vector3.Transform(Vector3.UnitY, turn), Vector3.Transform(Vector3.UnitZ, turn), new Vector3(x, 0, z));
        return new CalibrationSnapshot(origin, [new(-cornerSize, 0, -cornerSize), new(cornerSize, 0, -cornerSize), new(cornerSize, 0, cornerSize), new(-cornerSize, 0, cornerSize)]);
    }

    private static bool RecenterSame(CalibrationSnapshot a, CalibrationSnapshot b) =>
        a.Origin.Position == b.Origin.Position && a.Corners.Length == b.Corners.Length && a.Corners.Zip(b.Corners).All(pair => pair.First == pair.Second);

    private static void TestRecenter()
    {
        var start = RecenterCalibration(0, 0, 0, 1.5f);
        var recentered = RecenterCalibration(0.5f, 0, 20, 1.2f);
        var flipTurn = new SpaceFlip(new Vector3(0, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI));

        // 1. Nothing previewed: no read at all.
        var rig = new RecenterRig(start);
        Check(rig.Space.Reset() is null && rig.Reads == 0, "Recenter: Reset with nothing previewed returns null and reads nothing");
        Check(!rig.Space.SyncStart(force: true) && rig.Reads == 0, "Recenter: SyncStart with nothing previewed reads nothing");

        // 2. The reported bug: a recenter under the held preview, then Reset.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Space.Reset();
        rig.Source = recentered;
        string? text = rig.Space.Reset();
        Check(RecenterSame(rig.Shown[^1], recentered) && RecenterSame(rig.Space.StartingCalibration!, recentered) && rig.Space.Offset == Vector3.Zero && text == "Play space restored.",
            "Recenter: after SteamVR recentered, Reset shows the new calibration, it is the new start, the offset is zero");

        // 3. No outside change: the old start exactly.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        var firstStart = rig.Space.StartingCalibration;
        text = rig.Space.Reset();
        Check(RecenterSame(rig.Shown[^1], start) && ReferenceEquals(rig.Space.StartingCalibration, firstStart) && text == "Play space restored.",
            "Recenter: without an outside change Reset shows the old start exactly and keeps it");

        // 4. Guard: a read that returns what was shown last never changes the start (also with a flip).
        foreach (bool flipped in new[] { false, true })
        {
            rig = new RecenterRig(start);
            if (flipped) rig.Space.SetFlip(flipTurn);
            rig.Space.Jump(new Vector3(1, 0, 0));
            rig.Source = rig.Shown[^1];
            rig.Space.Jump(new Vector3(0, 0, 1));
            rig.Source = rig.Shown[^1];
            rig.Space.Reset();
            Check(RecenterSame(rig.Space.StartingCalibration!, start) && rig.Shown[^1].Origin.Matches(start.Origin),
                $"Recenter: a read that returns what was shown never becomes the start (flip {flipped})");
            Check(RecenterSame(rig.Shown[^1], flipped ? start.Flipped(flipTurn) : start), $"Recenter: the Reset shows the start (with the flip) corner by corner (flip {flipped})");
        }

        // 5. A failing read: no throw, old start restored, a later check reads again.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Throws = true;
        rig.Space.NoteChaperoneChanged();
        bool threw = false;
        try { text = rig.Space.Reset(); } catch (Exception) { threw = true; }
        Check(!threw && text == "Play space restored." && RecenterSame(rig.Shown[^1], start) && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter: a failed read in Reset does not throw and restores the old start");
        rig.Throws = false;
        rig.Source = recentered;
        rig.Clock += 600;
        rig.Space.NoteChaperoneChanged(); // the event of the first try was the app's own echo (R3): a new one, after a quiet time, asks again
        int readsBefore = rig.Reads;
        Check(rig.Space.SyncStart() && rig.Reads == readsBefore + 1 && RecenterSame(rig.Space.StartingCalibration!, recentered), "Recenter: after a failed read the next check (500 ms later) reads again and adopts");

        // 6. Event path, with a flip.
        rig = new RecenterRig(start);
        rig.Space.SetFlip(flipTurn);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Source = recentered;
        rig.Clock += 600; // quiet: the event is SteamVR's own
        rig.Space.NoteChaperoneChanged();
        readsBefore = rig.Reads;
        int changingRuns = 0, showsAtChanging = -1;
        bool changed = rig.Space.SyncStart(changing: () => { changingRuns++; showsAtChanging = rig.Shown.Count; });
        var expected = recentered.Flipped(flipTurn);
        Check(changed && rig.Reads == readsBefore + 1 && changingRuns == 1 && showsAtChanging == rig.Shown.Count - 1 && RecenterSame(rig.Shown[^1], expected) && RecenterSame(rig.Space.StartingCalibration!, recentered),
            "Recenter: an event makes one read, runs 'changing' once before the show, shows the new calibration with the flip");
        readsBefore = rig.Reads;
        Check(!rig.Space.SyncStart() && rig.Reads == readsBefore, "Recenter: a second check without a new event reads nothing");

        // 7. No event, throttle, own-show rule.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Source = recentered;
        rig.Clock += 5000;
        readsBefore = rig.Reads;
        Check(!rig.Space.SyncStart() && rig.Reads == readsBefore, "Recenter: no event, no read");
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Clock += 1000;
        rig.Space.NoteChaperoneChanged();
        readsBefore = rig.Reads;
        rig.Space.SyncStart();
        rig.Clock += 200;
        rig.Space.NoteChaperoneChanged();
        rig.Space.SyncStart();
        Check(rig.Reads == readsBefore + 1, "Recenter: two events within 500 ms of a check give one read");
        rig.Clock += 400;
        rig.Space.NoteChaperoneChanged();
        rig.Space.SyncStart();
        Check(rig.Reads == readsBefore + 2, "Recenter: a new event 600 ms after the check reads again (the one 200 ms after it was dropped)");
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        rig.Source = recentered;
        rig.Space.NoteChaperoneChanged();
        rig.Clock += 300;
        readsBefore = rig.Reads;
        rig.Space.SyncStart();
        rig.Clock += 300;
        rig.Space.SyncStart();
        Check(rig.Reads == readsBefore && RecenterSame(rig.Space.StartingCalibration!, start), "Recenter: an event right after the app's own show is its echo: dropped, never read (R3)");
        rig.Space.NoteChaperoneChanged();
        Check(rig.Space.SyncStart() && rig.Reads == readsBefore + 1, "Recenter: a new event once the app is quiet is checked");

        // 8. A calibration-layer movement is dropped.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        Check(rig.Space.Offset != Vector3.Zero, "Recenter: the held movement has an offset before the recenter");
        rig.Source = recentered;
        rig.Clock += 600; // the app's own preview is not on screen any more
        rig.Space.SyncStart(force: true);
        Check(rig.Space.Offset == Vector3.Zero && RecenterSame(rig.Space.CurrentCalibration(), recentered), "Recenter: the held movement is dropped, the current calibration is the new one");

        // 9. A change under 2 mm is not adopted.
        rig = new RecenterRig(start);
        rig.Space.Jump(new Vector3(1, 0, 0));
        firstStart = rig.Space.StartingCalibration;
        rig.Source = RecenterCalibration(0.001f, 0, 0, 1.5f);
        Check(!rig.Space.SyncStart(force: true) && ReferenceEquals(rig.Space.StartingCalibration, firstStart), "Recenter: a change under 2 mm is not adopted");

        // 10. Live path through the window.
        foreach (bool withEvent in new[] { true, false })
        {
            rig = new RecenterRig(start);
            using var window = new MainWindow(connectOnShow: false);
            window.UseSpaceForTest(rig.Space);
            rig.Space.Jump(new Vector3(1, 0, 0));
            rig.Source = recentered;
            rig.Clock += 600;
            if (withEvent)
            {
                window.ChaperoneEventForTest(true);
                Check(RecenterSame(rig.Space.StartingCalibration!, recentered), "Recenter: a chaperone event through the window adopts the new calibration");
            }
            window.ResetPlaySpaceForTest();
            Check(RecenterSame(rig.Shown[^1], recentered) && window.DisplayedPoseForTest().Offset == Vector3.Zero,
                $"Recenter: the window's Reset lands on the new calibration, displayed offset zero (event {withEvent})");
            window.UseSpaceForTest(null!);
        }
        TestRecenterRules(start, recentered, flipTurn);
        RecenterHeightChecks();
        RecenterSeatedChecks();
    }

    /// <summary>A calibration at a standing height, its walls at <paramref name="wallsY"/> (corners are relative to the origin).</summary>
    private static CalibrationSnapshot RecenterAt(float x, float y, float z, float yawDegrees, float wallsY = 0)
    {
        var level = RecenterCalibration(x, z, yawDegrees, 1.5f);
        return level with { Origin = level.Origin with { TY = y }, Corners = [.. level.Corners.Select(corner => corner + new Vector3(0, wallsY, 0))] };
    }

    private static bool RecenterNear(float a, float b) => MathF.Abs(a - b) < .0005f;

    private static float RecenterWallsY(CalibrationSnapshot calibration) => calibration.Corners.Min(corner => corner.Y);

    private static bool RecenterAtPlace(CalibrationSnapshot calibration, float x, float y, float z) =>
        Vector3.Distance(calibration.Origin.Position, new Vector3(x, y, z)) < .0005f;

    /// <summary>A Space Drag in height only as far as these checks care: the shown origin goes up by <paramref name="up"/>, the walls down in standing space.</summary>
    private static void RecenterDragUp(PlaySpace space, float up) => space.Drag(space.CurrentCalibration(), new Vector3(0.2f, -up, 0.1f));

    /// <summary>SteamVR's recenter keeps the height on screen, which is the app's dragged one: the start must keep the real floor (the numbers are from the log).</summary>
    private static void RecenterHeightChecks()
    {
        var start = RecenterCalibration(-1.013f, 0.436f, 0, 1.5f);

        // T1..T4: all four read behaviours, SteamVR's walls either kept from the preview or brought from its own file.
        foreach (bool returnsVisible in new[] { false, true })
        foreach (bool dropsPreview in new[] { false, true })
        foreach (bool wallsKept in new[] { true, false })
        {
            string label = $"(read returns visible {returnsVisible}, read drops preview {dropsPreview}, walls kept {wallsKept})";
            var sv = new RecenterStandIn(start, returnsVisible, dropsPreview);
            var space = sv.Space;
            RecenterDragUp(space, 0.092f);
            sv.Ticks(1000);
            int reads = sv.Reads;
            var first = RecenterAt(-1.249f, 0.092f, 0.538f, 20, wallsKept ? -0.092f : 0);
            sv.Recenter(first);
            sv.Ticks(1000);
            var taken = space.StartingCalibration!;
            Check(RecenterAtPlace(taken, -1.249f, 0, 0.538f) && taken.Origin.Rotate(Vector3.UnitX) == first.Origin.Rotate(Vector3.UnitX) && RecenterNear(sv.Visible.Origin.TY, 0.092f) &&
                RecenterNear(space.Offset.Y, -0.092f) && sv.Reads == reads + 1,
                $"Recenter height T1: a recenter that kept the dragged height gives the new place and heading with the real floor, nothing moves on screen, one read {label}");
            Check(RecenterNear(RecenterWallsY(taken), 0) && (wallsKept || taken.Corners.SequenceEqual(first.Corners)),
                $"Recenter height T1: the start's walls stand on the real floor: kept preview walls are moved with the floor, SteamVR's own are taken as read {label}");

            RecenterDragUp(space, 0.205f - 0.092f);
            sv.Ticks(1000);
            sv.Recenter(RecenterAt(-1.270f, 0.205f, 0.529f, 20, wallsKept ? -0.205f : 0));
            sv.Ticks(1000);
            Check(RecenterAtPlace(space.StartingCalibration!, -1.270f, 0, 0.529f) && RecenterNear(sv.Visible.Origin.TY, 0.205f) && RecenterNear(RecenterWallsY(space.StartingCalibration!), 0),
                $"Recenter height T2: a second drag and recenter still keep the real floor {label}");

            sv.Recenter(RecenterAt(0.023f, 0.205f, -0.106f, 20, wallsKept ? -0.205f : 0));
            sv.Ticks(1000);
            Check(RecenterAtPlace(space.StartingCalibration!, 0.023f, 0, -0.106f) && RecenterNear(RecenterWallsY(space.StartingCalibration!), 0),
                $"Recenter height T3: a third recenter with no drag between keeps the real floor {label}");

            space.Reset();
            bool firstReset = RecenterAtPlace(sv.Visible, 0.023f, 0, -0.106f);
            sv.Ticks(1000);
            space.Reset();
            Check(firstReset && RecenterAtPlace(sv.Visible, 0.023f, 0, -0.106f) && RecenterAtPlace(space.StartingCalibration!, 0.023f, 0, -0.106f) && RecenterNear(RecenterWallsY(sv.Visible), 0),
                $"Recenter height T4: Reset and a second Reset go to the real floor, the read taken before is not taken again {label}");
        }

        // Walls after SteamVR's own were taken once: a sideways drag keeps them its own, a height drag that SteamVR then keeps is taken back.
        foreach (bool heightToo in new[] { false, true })
        {
            var later = new RecenterRig(start);
            RecenterDragUp(later.Space, 0.092f);
            later.Clock += 600;
            later.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20);
            later.Space.SyncStart(force: true);
            float up = heightToo ? 0.113f : 0;
            later.Space.Drag(later.Space.CurrentCalibration(), new Vector3(1, -up, 0.5f));
            later.Clock += 600;
            later.Source = RecenterAt(0.023f, 0.092f + up, -0.106f, 20, -up);
            later.Space.SyncStart(force: true);
            Check(RecenterAtPlace(later.Space.StartingCalibration!, 0.023f, 0, -0.106f) && RecenterNear(RecenterWallsY(later.Space.StartingCalibration!), 0),
                $"Recenter height: after SteamVR's own walls were taken once, the next recenter's walls stay on the floor (height drag {heightToo})");
        }

        // T5: the app's own move is what is on screen: only the start is corrected, the drag stays.
        var rig = new RecenterRig(start);
        RecenterDragUp(rig.Space, 0.092f);
        var dragged = rig.Space.ShownPreview!;
        rig.Clock += 100;
        rig.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20);
        int changing = 0;
        rig.Space.SyncStart(force: true, changing: () => changing++);
        Check(RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && ReferenceEquals(rig.Space.ShownPreview, dragged) && changing == 0,
            "Recenter height T5: a read right after the app's own move corrects the start's height, the drag stays shown, 'changing' does not run");
        RecenterDragUp(rig.Space, 0.205f - 0.092f);
        rig.Clock += 600;
        rig.Space.Reset(); // the same read again: no longer at the shown height, only "taken before" keeps it from becoming the start
        Check(RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && RecenterAtPlace(rig.Shown[^1], -1.249f, 0, 0.538f),
            "Recenter height T5: after a further drag the same read is not taken again, Reset lands on the real floor");

        // T6: a read with its own height is not a kept height.
        foreach (float height in new[] { -0.030f, 0.095f })
        {
            rig = new RecenterRig(start);
            RecenterDragUp(rig.Space, 0.092f);
            rig.Clock += 600;
            rig.Source = RecenterAt(-1.249f, height, 0.538f, 20);
            rig.Space.SyncStart(force: true);
            Check(ReferenceEquals(rig.Space.StartingCalibration, rig.Source) && ReferenceEquals(rig.Space.ShownPreview, rig.Source),
                $"Recenter height T6 (guard): a floor fix to Y {height} is not the shown height: start and shown take the read as it is");
        }

        // A4: 1.5 mm off the shown height still counts as kept.
        rig = new RecenterRig(start);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Clock += 600;
        rig.Source = RecenterAt(-1.249f, 0.0935f, 0.538f, 20);
        rig.Space.SyncStart(force: true);
        Check(RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && rig.Space.StartingCalibration!.Origin.TY == start.Origin.TY,
            "Recenter height: a read 1.5 mm off the shown height counts as kept, the start gets the read's place and the old start's height");

        // T7: a Reset Offset slot raises the shown height with no drag (log 26 Dec).
        rig = new RecenterRig(start);
        rig.Space.Reset(0.05f);
        bool shownLow = RecenterNear(rig.Shown[^1].Origin.TY, -0.050f);
        rig.Clock += 600;
        rig.Source = RecenterAt(-1.249f, -0.050f, 0.538f, 20);
        rig.Space.NoteChaperoneChanged();
        rig.Space.SyncStart();
        bool floorKept = RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && RecenterNear(rig.Space.Offset.Y, 0.05f);
        rig.Space.Reset(0.05f);
        Check(shownLow && floorKept && RecenterNear(rig.Shown[^1].Origin.TY, -0.050f),
            "Recenter height T7: a recenter under a Reset Offset slot keeps the floor, the next Reset raises once, not twice");

        // T8: with a flip the height is corrected, the walls are taken as read.
        var flipTurn = new SpaceFlip(new Vector3(0, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI));
        rig = new RecenterRig(start);
        rig.Space.SetFlip(flipTurn);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Clock += 600;
        rig.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20, -0.092f);
        rig.Space.NoteChaperoneChanged();
        rig.Space.SyncStart();
        Check(RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && rig.Space.StartingCalibration!.Corners.SequenceEqual(rig.Source.Corners) &&
            RecenterSame(rig.Shown[^1], rig.Source.Flipped(flipTurn)),
            "Recenter height T8: with a flip the start gets the real floor and the read's walls, the read is shown with the flip");

        // T9: a tilted read mixes height, X and Z: taken as it is (and says so in the trace). The seated origin is always the read's.
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 10 * MathF.PI / 180f);
        var tilted = start with
        {
            Origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, tilt), Vector3.Transform(Vector3.UnitY, tilt), Vector3.Transform(Vector3.UnitZ, tilt), new Vector3(-1.249f, 0, 0.538f))
        };
        rig = new RecenterRig(start);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Clock += 600;
        rig.Source = tilted with { Origin = tilted.Origin with { TY = rig.Space.ShownPreview!.Origin.TY } };
        var lines = new List<string>();
        rig.Space.Trace = message => lines.Add(message());
        rig.Space.SyncStart(force: true);
        Check(ReferenceEquals(rig.Space.StartingCalibration, rig.Source), "Recenter height T9 (guard): a tilted read at the shown height is taken as the start as it is");
        Check(lines.Count == 1 && lines[0].EndsWith(", start height not corrected: the read is tilted"), $"Recenter height T9: the trace says why a tilted read was not corrected ({string.Join(" | ", lines)})");

        var seated = start with { SeatedOrigin = RecenterAt(0.1f, 1.2f, 0.2f, 0).Origin };
        rig = new RecenterRig(seated);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Clock += 600;
        rig.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20) with { SeatedOrigin = RecenterAt(0.3f, 1.3f, 0.4f, 20).Origin };
        rig.Space.SyncStart(force: true);
        Check(rig.Space.StartingCalibration!.SeatedOrigin == rig.Source.SeatedOrigin, "Recenter height T9 (guard): the start's seated origin is the read's, untouched");

        // A4: the recenter's event comes right after the app's own show and is dropped as an echo; the Reset's own read still corrects the height.
        rig = new RecenterRig(start);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Clock += 100;
        rig.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20);
        rig.Space.NoteChaperoneChanged();
        rig.Clock += 600;
        int readsBefore = rig.Reads;
        bool dropped = !rig.Space.SyncStart() && rig.Reads == readsBefore;
        rig.Space.Reset();
        Check(dropped && RecenterAtPlace(rig.Space.StartingCalibration!, -1.249f, 0, 0.538f) && RecenterAtPlace(rig.Shown[^1], -1.249f, 0, 0.538f),
            "Recenter height: after a recenter whose event was dropped as an echo, Reset takes the real floor as the start and lands on it");

        // T10: the window's event glue and live Reset.
        rig = new RecenterRig(start);
        using var window = new MainWindow(connectOnShow: false);
        window.UseSpaceForTest(rig.Space);
        RecenterDragUp(rig.Space, 0.092f);
        rig.Source = RecenterAt(-1.249f, 0.092f, 0.538f, 20);
        rig.Clock += 600;
        window.ChaperoneEventForTest(true);
        window.ResetPlaySpaceForTest();
        Check(RecenterNear(rig.Shown[^1].Origin.TY, 0) && window.DisplayedPoseForTest().Offset == Vector3.Zero,
            "Recenter height T10: through the window a recenter under a drag, then Reset, lands on the real floor with offset zero");
        window.UseSpaceForTest(null!);
    }
}
