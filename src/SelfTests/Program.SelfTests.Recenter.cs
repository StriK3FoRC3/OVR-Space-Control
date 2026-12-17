// Program self-tests: SteamVR recenter under a held play space preview (PlaySpace.SyncStart, Reset reading fresh, the window's chaperone event glue and the live Reset).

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
    }
}
