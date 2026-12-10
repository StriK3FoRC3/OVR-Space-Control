// Program: self-test checks for Flight Mode's motion in the driver (the flight block of the shared channel).
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal static partial class Program
{
    private static void FlightChecks()
    {
        static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < .001f;
        string Channel() => @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");

        // The flight block (offset 420, 480 bytes): the app writes it between an odd and the next even sequence number, the driver's offset reads back.
        string flightChannel = Channel();
        using var flightShared = MemoryMappedFile.CreateNew(flightChannel, 480);
        using var flightView = flightShared.CreateViewAccessor(0, 480);
        flightView.Write(0, 1234);
        flightView.Write(12, Environment.TickCount);
        flightView.Write(376, 2);
        flightView.Write(420, 1);
        using var flightDriver = new RotationDriver(flightChannel);
        flightDriver.Poll();
        Check(flightDriver.SupportsFlight && flightView.ReadInt32(4) == 0 && flightView.ReadInt32(424) == 2 && flightView.ReadSingle(452) == 0 && flightDriver.ReadFlightOffset() == Vector3.Zero,
            "A driver with the flight block is detected and the block is cleared on connecting");
        using var absentDriver = new RotationDriver(flightChannel + ".absent");
        Check(flightDriver.Ready && flightDriver.Outdated && flightDriver.StateNote is { } oldNote && oldNote.Contains("older") && !absentDriver.Outdated && absentDriver.StateNote is null,
            "A connected driver without the stick lock block is reported as older than the app; no driver is not");
        string hooksChannel = Channel();
        using var hooksShared = MemoryMappedFile.CreateNew(hooksChannel, 636);
        using var hooksView = hooksShared.CreateViewAccessor(0, 636);
        hooksView.Write(0, 1234);
        hooksView.Write(12, Environment.TickCount);
        hooksView.Write(376, 1);
        hooksView.Write(420, 2);
        hooksView.Write(524, Environment.TickCount);
        using var hooksDriver = new RotationDriver(hooksChannel);
        hooksDriver.Poll();
        Check(hooksDriver.Ready && !hooksDriver.SupportsStickBlock && !hooksDriver.Outdated && hooksDriver.StateNote is null,
            "A current driver whose optional stick hooks failed (flip version 1, no stick lock, liveness stamp written) is not reported as older than the app");
        flightDriver.SetFlight(new Vector3(1.5f, -2, 25), -.75f, new Vector3(0, 2, 0), 2);
        Check(flightView.ReadInt32(4) == 2 && flightView.ReadInt32(424) == 4 && (flightView.ReadInt32(424) & 1) == 0 &&
            unchecked((uint)(Environment.TickCount - flightView.ReadInt32(428))) < 1000 && flightView.ReadInt32(432) == 3 &&
            flightView.ReadSingle(436) == 1.5f && flightView.ReadSingle(440) == -2 && flightView.ReadSingle(444) == 25 &&
            flightView.ReadSingle(448) == 0 && flightView.ReadSingle(452) == 1 && flightView.ReadSingle(456) == 0 && flightView.ReadSingle(460) == -.75f,
            "Flight asks the driver for a velocity, a turn rate about a unit axis and a pivot device (+1) between even sequence numbers, and a command that keeps the offset");
        flightView.Write(4, 16 + 1);
        flightDriver.SetFlight(new Vector3(float.NaN, 0, 0), float.PositiveInfinity, new Vector3(0, 1, 0), 0);
        Check(flightView.ReadInt32(4) == 17 && flightView.ReadSingle(436) == 0 && flightView.ReadSingle(460) == 0 && flightView.ReadSingle(452) == 0 && flightView.ReadInt32(432) == 1,
            "A 3D Flight hold command is left alone and a NaN velocity or turn rate is never written");
        flightDriver.SetFlight(new Vector3(0, 0, 3), 5000, new Vector3(0, 1, 0), 99);
        Check(flightView.ReadSingle(444) == 3 && flightView.ReadSingle(460) == 50 && flightView.ReadInt32(432) == 0, "The turn rate is limited and a device that does not exist means the headset");
        // The driver writes its offset between an odd and the next even sequence number; a half-written one is ignored.
        flightView.Write(464, 6); flightView.Write(468, 1f); flightView.Write(472, 20f); flightView.Write(476, -3f);
        bool read = flightDriver.ReadFlightOffset() == new Vector3(1, 20, -3);
        flightView.Write(464, 7);
        bool tornKept = flightDriver.ReadFlightOffset() == new Vector3(1, 20, -3);
        flightView.Write(464, 0);
        Check(read && tornKept && flightDriver.ReadFlightOffset() == Vector3.Zero,
            "The driver's flight offset reads back, a half-written one gives the last good offset (no false zero) and a driver that never wrote one gives zero");
        flightDriver.StopFlight();
        Check(flightView.ReadSingle(444) == 0 && flightView.ReadSingle(436) == 0 && flightView.ReadSingle(460) == 0, "Stopping flight writes a zero velocity and turn");
        int written = flightView.ReadInt32(424);
        flightDriver.StopFlight();
        Check(flightView.ReadInt32(424) == written, "Stopping again writes nothing");
        flightDriver.SetFlight(new Vector3(0, 0, 3), 0, Vector3.UnitY, 0);
        flightDriver.Reset();
        Check(flightView.ReadSingle(444) == 0 && flightView.ReadInt32(4) == 0, "Reset stops flight and clears the command");

        // The pose offset (the rotation 3D Flight rotates its flight direction with) is never answered with identity because a read met the driver mid-write:
        // it is read again, and when no consistent copy turns up the last good one stands.
        flightView.Write(60, 2);
        flightView.Write(64, 1f); flightView.Write(68, 2f); flightView.Write(72, 3f);
        flightView.Write(76, .5f); flightView.Write(80, .5f); flightView.Write(84, .5f); flightView.Write(88, .5f);
        var good = flightDriver.ReadOffset(out bool goodRead);
        flightView.Write(60, 3); // the driver is writing
        var torn = flightDriver.ReadOffset(out bool tornRead);
        flightView.Write(60, 4);
        flightView.Write(76, float.NaN);
        var broken = flightDriver.ReadOffset(out bool brokenRead);
        flightView.Write(76, .5f);
        var recovered = flightDriver.ReadOffset(out bool recoveredRead);
        Check(goodRead && good.Translation == new Vector3(1, 2, 3) && good.Rotation == new Quaternion(.5f, .5f, .5f, .5f) &&
            !tornRead && torn == good && !brokenRead && broken == good && recoveredRead && recovered == good &&
            flightDriver.OffsetReadFailures == 2 && flightDriver.OffsetReads == 4,
            "A pose offset read that meets the driver mid-write (or a non-finite rotation) returns the last good offset, not identity, and is counted as failed");
        flightView.Write(60, 0);

        // The flight parameters (offset 480 and up, driver version 2, 524 bytes): the floor, the epoch and what the driver decays, falls and lands by itself. A driver with only the
        // plain block (480 bytes, version 1) never gets them, and the numbers that are written are limited.
        string glideChannel = Channel();
        using var glideShared = MemoryMappedFile.CreateNew(glideChannel, 524);
        using var glideView = glideShared.CreateViewAccessor(0, 524);
        glideView.Write(0, 1234);
        glideView.Write(12, Environment.TickCount);
        glideView.Write(376, 2);
        glideView.Write(420, 2);
        using var glideDriver = new RotationDriver(glideChannel);
        glideDriver.Poll();
        glideDriver.SetFlight(new RotationDriver.FlightMotion(new Vector3(0, 5, 30), 0, Vector3.UnitY, 0, Epoch: 7, TargetSpeed: 3.5f, Decay: 1.6f, TurnDecay: .5f, Fall: -2,
            Gravity: -9.80665f, Floor: true, FloorAxis: new Vector3(0, 2, 0), FloorLimit: -.25f));
        Check(glideDriver.SupportsFlightGlide && glideView.ReadSingle(480) == 0 && glideView.ReadSingle(484) == 1 && glideView.ReadSingle(488) == 0 && glideView.ReadSingle(492) == -.25f &&
            glideView.ReadInt32(496) == 1 && glideView.ReadInt32(500) == 7 && glideView.ReadSingle(504) == 3.5f && glideView.ReadSingle(508) == 1.6f && glideView.ReadSingle(512) == .5f &&
            glideView.ReadSingle(516) == -2 && glideView.ReadSingle(520) == -9.80665f && glideView.ReadSingle(444) == 30 && (glideView.ReadInt32(424) & 1) == 0,
            "Flight asks the driver to decay, fall and land by itself: epoch, target speed, decay rates, fall, gravity and a unit floor axis with its limit");
        glideDriver.SetFlight(new RotationDriver.FlightMotion(Vector3.UnitZ, 0, Vector3.UnitY, 0, Decay: float.NaN, TurnDecay: 900, Gravity: 5, Floor: false, FloorAxis: Vector3.UnitY));
        Check(glideView.ReadSingle(508) == 0 && glideView.ReadSingle(512) == 50 && glideView.ReadSingle(520) == 0 && glideView.ReadInt32(496) == 0 && glideView.ReadSingle(484) == 0,
            "A NaN decay is never written, a huge one is limited, and gravity and a floor axis count only together with the floor");
        glideDriver.StopFlight();
        Check(glideView.ReadSingle(444) == 0 && glideView.ReadInt32(496) == 0 && glideView.ReadSingle(504) == 0 && glideView.ReadSingle(520) == 0, "Stopping flight also clears the floor and the decay");
        flightDriver.SetFlight(new RotationDriver.FlightMotion(new Vector3(0, 0, 9), 0, Vector3.UnitY, 0, Epoch: 3, Decay: 2, Floor: true, FloorAxis: Vector3.UnitY));
        Check(!flightDriver.SupportsFlightGlide && flightView.ReadSingle(444) == 9 && flightView.ReadSingle(460) == 0,
            "A driver with only the plain flight block gets the velocity and none of the glide parameters (the app steps the decay itself)");

        // Old drivers: no version word (or a shorter channel) means the app keeps moving the play space itself and never writes the block.
        string versionlessChannel = Channel();
        using var versionlessShared = MemoryMappedFile.CreateNew(versionlessChannel, 480);
        using var versionlessView = versionlessShared.CreateViewAccessor(0, 480);
        versionlessView.Write(0, 1234);
        versionlessView.Write(12, Environment.TickCount);
        using var versionless = new RotationDriver(versionlessChannel);
        versionless.Poll();
        versionless.SetFlight(new Vector3(0, 0, 25), 1, Vector3.UnitY, 0);
        string oldChannel = Channel();
        using var oldShared = MemoryMappedFile.CreateNew(oldChannel, 420);
        using var oldView = oldShared.CreateViewAccessor(0, 420);
        oldView.Write(0, 1234);
        oldView.Write(12, Environment.TickCount);
        oldView.Write(376, 2);
        using var oldDriver = new RotationDriver(oldChannel);
        oldDriver.Poll();
        oldDriver.SetFlight(new Vector3(0, 0, 25), 1, Vector3.UnitY, 0);
        oldDriver.StopFlight(force: true);
        Check(!versionless.SupportsFlight && versionlessView.ReadInt32(424) == 0 && versionlessView.ReadInt32(4) == 0 && versionlessView.ReadSingle(444) == 0 &&
            oldDriver.Connected && oldDriver.SupportsStickInvert && !oldDriver.SupportsFlight && oldView.ReadInt32(4) == 0 && oldDriver.ReadFlightOffset() == Vector3.Zero,
            "A driver without the flight block (no version word, or a 420-byte channel) is detected and never written to");

        // What the driver does with the velocity and turn the app writes is what space.Drag did with the same movement: the user ends up at the same
        // standing coordinates (O^-1 of the point moved in the tracked frame = O'^-1 of the point), for the translation and for the turn about the pivot.
        var origin = Matrix34.FromBasis(Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), Vector3.UnitY,
            Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .4f)), new Vector3(.3f, 0, -.2f));
        var start = new CalibrationSnapshot(origin, [new(-1, 0, -1), new(1, 0, -1), new(1, 0, 1), new(-1, 0, 1)]);
        CalibrationSnapshot after = start;
        var playSpace = new PlaySpace(() => after, shown => after = shown, () => { });
        Vector3 pivot = new(1.2f, 1.7f, -.7f);
        Vector3[] devices = [pivot, new(2.5f, 1.1f, .3f), new(-1, 0, 4)];
        // The app's movement for one step of 20 ms at 25 m/s along (0.6, 0.2, -0.8) in the tracked frame, turning at 1.2 rad/s.
        const float seconds = .02f, turnRate = 1.2f;
        Vector3 flying = Vector3.Normalize(new Vector3(.6f, .2f, -.8f)) * 25;
        Vector3 dragVelocity = start.Origin.Unrotate(flying);
        float yaw = turnRate * seconds;
        playSpace.Drag(start, dragVelocity * seconds, yaw, pivot);
        // The driver's side: moved by the velocity, then turned about the pivot (which moved with it) about the calibration's up axis.
        Vector3 velocity = start.Origin.Rotate(dragVelocity), axis = start.Origin.Rotate(Vector3.UnitY);
        var turn = Quaternion.CreateFromAxisAngle(axis, turnRate * seconds);
        bool same = true, moved = true;
        foreach (var device in devices)
        {
            Vector3 stepped = device + velocity * seconds;
            Vector3 driven = pivot + velocity * seconds + Vector3.Transform(device - pivot, turn);
            same &= Near(start.Origin.Unrotate(driven - start.Origin.Position), after.Origin.Unrotate(device - after.Origin.Position));
            moved &= Near(start.Origin.Unrotate(stepped - start.Origin.Position) - start.Origin.Unrotate(device - start.Origin.Position), dragVelocity * seconds);
        }
        Check(same && moved && Near(velocity, flying), "The driver's flight motion lands the user where space.Drag put them: the same movement, turn sense and pivot");
        // The custom guide's point subset: everything when it fits, otherwise evenly spaced with the first and the last, and never more than 64 overlays for dots and lines together.
        int[] few = OpenVr.CustomGuideIndices(10, OpenVr.MaxCustomGuidePoints), exact = OpenVr.CustomGuideIndices(OpenVr.MaxCustomGuidePoints, OpenVr.MaxCustomGuidePoints);
        int[] longGuide = OpenVr.CustomGuideIndices(256, OpenVr.MaxCustomGuidePoints), justOver = OpenVr.CustomGuideIndices(OpenVr.MaxCustomGuidePoints + 1, OpenVr.MaxCustomGuidePoints);
        bool rising = true;
        for (int i = 1; i < longGuide.Length; i++) rising &= longGuide[i] > longGuide[i - 1];
        for (int i = 1; i < justOver.Length; i++) rising &= justOver[i] > justOver[i - 1];
        Check(few.SequenceEqual(Enumerable.Range(0, 10)) && exact.Length == OpenVr.MaxCustomGuidePoints && OpenVr.CustomGuideIndices(0, 24).Length == 0 && OpenVr.CustomGuideIndices(1, 24).SequenceEqual([0]),
            "A custom guide that fits shows every point");
        Check(longGuide.Length == OpenVr.MaxCustomGuidePoints && longGuide[0] == 0 && longGuide[^1] == 255 && justOver.Length == OpenVr.MaxCustomGuidePoints && justOver[0] == 0 && justOver[^1] == OpenVr.MaxCustomGuidePoints && rising &&
            OpenVr.CustomGuideIndices(256, 2).SequenceEqual([0, 255]) && OpenVr.CustomGuideIndices(256, 1).SequenceEqual([0]) && 2 * OpenVr.MaxCustomGuidePoints - 1 <= 64,
            "A longer custom guide shows evenly spaced points including the first and the last, and at most 64 overlays");

        // Every grid starts from one plain image, built once (the overlays show edge-faded copies of it): a line pixel is lit, a cell pixel is clear.
        var gridPixels = OpenVr.GridPixels.Value;
        Check(ReferenceEquals(gridPixels, OpenVr.GridPixels.Value) && gridPixels.Length == 1024 * 1024 * 4 && gridPixels[(5 * 1024) * 4 + 3] == 210 && gridPixels[(5 * 1024) * 4] == 255 && gridPixels[(5 * 1024) * 4 + 1] == 255 && gridPixels[(5 * 1024) * 4 + 2] == 255 &&
            gridPixels[(5 * 1024 + 1) * 4 + 3] == 0 && gridPixels[(5 * 1024 + 5) * 4 + 3] == 0 && gridPixels[(5 * 1024 + 1023) * 4 + 3] == 210,
            "The plain grid image that every faded grid is copied from is built once, with 1 px white lines");
        Check(OpenVr.WallGridColor.ToArgb() != OpenVr.FloorGridColor.ToArgb() && OpenVr.WallGridColor.ToArgb() != OpenVr.CeilingGridColor.ToArgb() && OpenVr.FloorGridColor.ToArgb() != OpenVr.CeilingGridColor.ToArgb(),
            "The wall, floor and ceiling grids each have their own color");

        // After the SteamVR dashboard closes, a fall it cancelled starts again in the regular drag modes only with gravity, no drag, no hovering and the space above its rest height.
        Check(MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, false, 50, false, 1.2f) && MainWindow.FallShouldResume(TeleportMode.Fly, false, false, false, 10, false, .5f) &&
            MainWindow.FallShouldResume(TeleportMode.ControllerTurn, false, false, false, 10, false, .5f) &&
            !MainWindow.FallShouldResume(TeleportMode.Normal, false, false, false, 50, false, 1.2f) && !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, true, false, false, 50, false, 1.2f) &&
            !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, true, false, 50, false, 1.2f) && !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, true, 50, false, 1.2f) &&
            !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, false, 0, false, 1.2f) && !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, false, 50, true, 1.2f) &&
            !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, false, 50, false, 0),
            "A fall cancelled by the dashboard resumes only in a drag mode with gravity, no drag, no hovering and the play space above its rest height");
        using (var fallWindow = new MainWindow(connectOnShow: false))
        {
            fallWindow.SelectMode(TeleportMode.SpaceDrag);
            bool noGravity = !fallWindow.ResumeFallForTest(1.2f) && !fallWindow.FallingNow;
            fallWindow.Act(DashboardAction.GravityUp);
            bool blocked = !fallWindow.ResumeFallForTest(1.2f, hovering: true) && !fallWindow.ResumeFallForTest(0) && !fallWindow.FallingNow;
            bool resumed = fallWindow.ResumeFallForTest(1.2f) && fallWindow.FallingNow;
            fallWindow.SelectMode(TeleportMode.Fly);
            Check(noGravity && blocked && resumed, "The window re-arms the fall after the dashboard closed only above the rest height with gravity above 0");
        }
    }
    private static void DriverAliveChecks()
    {
        string Channel() => @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
        // The app tells that the driver is running from the driver's own stamp (offset 524, written every server frame), not from the headset's: a headset that is off or untracked
        // for a long time must not make it let go of the channel (that wrote command 0 and wiped the 3D drag and flight offset).
        string channel = Channel();
        using var shared = MemoryMappedFile.CreateNew(channel, 528);
        using var view = shared.CreateViewAccessor(0, 528);
        view.Write(0, 4321);
        view.Write(12, Environment.TickCount - 60000); // the headset has not had a valid pose for a minute
        view.Write(524, Environment.TickCount);
        view.Write(376, 2);
        view.Write(420, 2);
        using var driver = new RotationDriver(channel);
        driver.Poll();
        Check(driver.Connected && driver.ViewSize >= 528 && !driver.SupportsStickBlock && driver.ServerPid == 4321, "A driver with the liveness stamp (a mapping is rounded up to a page, so the view may be larger) has no stick lock and stays connected while the headset is untracked");
        view.Write(4, 18); // a 3D drag hold, and a flip and a flight request the app wrote earlier
        view.Write(380, 8);
        view.Write(424, 6);
        view.Write(524, Environment.TickCount);
        driver.PollNow();
        Check(driver.Connected && view.ReadInt32(4) == 18, "A fresh liveness stamp keeps the channel, whatever the headset stamp says");
        view.Write(524, Environment.TickCount - 10000); // the driver stopped running frames
        driver.PollNow();
        Check(!driver.Connected && view.ReadInt32(4) == 18 && view.ReadInt32(380) == 8 && view.ReadInt32(424) == 6,
            "A driver that stops stamping is let go of without writing anything (no command 0, no flip None, no flight stop)");
        view.Write(524, Environment.TickCount);
        driver.PollNow();
        Check(driver.Connected && view.ReadInt32(4) == 2 && view.ReadInt32(380) == 8 && view.ReadInt32(424) == 6,
            "Opening the same driver instance again lets go of a stale hold (command 2, the offset stays) and keeps the flip and the flight block");
        // The heartbeat is written on every Poll while the channel is open, also between the throttled polls.
        view.Write(8, 0);
        driver.Poll();
        Check(driver.Connected && view.ReadInt32(8) != 0, "The heartbeat is written on a throttled Poll too");
        view.Write(524, Environment.TickCount - 10000);
        driver.PollNow();
        view.Write(4, -101); // a glide the app started before the gap: it keeps going
        view.Write(524, Environment.TickCount);
        driver.PollNow();
        Check(driver.Connected && view.ReadInt32(4) == -101, "Opening the same driver instance again keeps a glide");
        view.Write(524, Environment.TickCount - 10000);
        driver.PollNow();
        view.Write(0, 4322); // SteamVR was restarted: a new driver instance
        view.Write(524, Environment.TickCount);
        driver.PollNow();
        Check(driver.Connected && view.ReadInt32(4) == 0 && view.ReadInt32(380) != 8, "A different driver instance starts clean: command 0 and no flip");
        // A fall that was stopped (command 3) starts again from rest only when asked to; a plain release while nothing is held writes nothing.
        view.Write(4, 3);
        var floor = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, Vector3.Zero);
        driver.Finish(false, 100, 100, floor, 0, 50);
        bool untouched = view.ReadInt32(4) == 3;
        driver.Finish(false, 100, 100, floor, 0, 50, force: true);
        Check(untouched && view.ReadInt32(4) == -101 && view.ReadInt32(48) == 50, "Finish with force starts the driver's fall from rest (glide command with gravity), a plain one does nothing when not holding");
        view.Write(4, 18);
        driver.Dispose();
        Check(!driver.Connected && view.ReadInt32(4) == 0, "Closing the app still clears the command (and with it the driver's offset)");

        // An older driver never writes the stamp (0): the headset stamp is used as before.
        string oldStampChannel = Channel();
        using var oldStampShared = MemoryMappedFile.CreateNew(oldStampChannel, 528);
        using var oldStampView = oldStampShared.CreateViewAccessor(0, 528);
        oldStampView.Write(0, 1234);
        oldStampView.Write(12, Environment.TickCount);
        using var oldStamp = new RotationDriver(oldStampChannel);
        oldStamp.Poll();
        bool freshHeadset = oldStamp.Connected;
        oldStampView.Write(12, Environment.TickCount - 10000);
        oldStamp.PollNow();
        Check(freshHeadset && !oldStamp.Connected, "With no liveness stamp (0, an older driver) the headset stamp decides, as before");
        string shortChannel = Channel();
        using var shortShared = MemoryMappedFile.CreateNew(shortChannel, 524);
        using var shortView = shortShared.CreateViewAccessor(0, 524);
        shortView.Write(0, 1234);
        shortView.Write(12, Environment.TickCount - 10000);
        using var shortDriver = new RotationDriver(shortChannel);
        shortDriver.Poll();
        Check(!shortDriver.Connected, "A 524-byte channel (older driver) with a stale headset stamp is not used");
    }
}
