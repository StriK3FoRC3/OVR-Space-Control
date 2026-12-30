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
        using var hooksShared = MemoryMappedFile.CreateNew(hooksChannel, 984);
        using var hooksView = hooksShared.CreateViewAccessor(0, 984);
        hooksView.Write(0, 1234);
        hooksView.Write(12, Environment.TickCount);
        hooksView.Write(376, 1);
        hooksView.Write(420, 3);
        hooksView.Write(704, 4);
        hooksView.Write(760, 3);
        hooksView.Write(840, 3);
        hooksView.Write(888, 1);
        hooksView.Write(524, Environment.TickCount);
        using var hooksDriver = new RotationDriver(hooksChannel);
        hooksDriver.Poll();
        Check(hooksDriver.Ready && hooksDriver.SupportsHandover && !hooksDriver.SupportsStickBlock && !hooksDriver.Outdated && hooksDriver.StateNote is null,
            "A current driver whose optional stick hooks failed (984 bytes, flight version 3, turn version 2, band version 3, freeze version 3, swing version 1, flip version 1, no stick lock, liveness stamp written) is not reported as older than the app");
        // The earlier turn version 1 driver (748 bytes, no turn point): older than the app, but every roll that does not use a point works.
        string turnV1Channel = Channel();
        using var turnV1Shared = MemoryMappedFile.CreateNew(turnV1Channel, 748);
        using var turnV1View = turnV1Shared.CreateViewAccessor(0, 748);
        turnV1View.Write(0, 1234);
        turnV1View.Write(12, Environment.TickCount);
        turnV1View.Write(376, 1);
        turnV1View.Write(420, 3);
        turnV1View.Write(704, 1);
        turnV1View.Write(524, Environment.TickCount);
        using var turnV1Driver = new RotationDriver(turnV1Channel);
        turnV1Driver.Poll();
        Check(turnV1Driver.Ready && turnV1Driver.SupportsTurn && !turnV1Driver.SupportsTurnPoint && turnV1Driver.Outdated && turnV1Driver.StateNote is { } turnV1Note && turnV1Note.Contains("older"),
            "A turn version 1 driver (748 bytes) supports the turn block but not the turn point, and is reported as older than the app");
        int v1Sequence = turnV1View.ReadInt32(708);
        turnV1View.Write(4, 0);
        Check(!turnV1Driver.SetTurn(5, 0, Vector3.UnitY, 1, 0, new Vector3(1, 2, 3)) && turnV1View.ReadInt32(708) == v1Sequence && turnV1View.ReadInt32(712) == 0 && turnV1View.ReadInt32(4) == 0,
            "SetTurn with a point writes nothing to a turn version 1 driver (not even command 2)");
        Check(turnV1Driver.SetTurn(6, 3, Vector3.UnitY, -1, .5f) && turnV1View.ReadInt32(4) == 2 && turnV1View.ReadInt32(708) == v1Sequence + 2 && turnV1View.ReadInt32(712) == 6 && turnV1View.ReadInt32(716) == 3 && turnV1View.ReadSingle(732) == -1 && turnV1View.ReadSingle(736) == .5f,
            "SetTurn without a point still rolls on a turn version 1 driver");
        turnV1Driver.StopTurn();
        Check(turnV1View.ReadInt32(712) == 0 && turnV1View.ReadInt32(708) == v1Sequence + 4, "StopTurn works on a turn version 1 driver");
        // A driver from before the turn block (704 bytes, flight version 3, everything else current) is older than the app: no Snap Roll from it.
        string noTurnChannel = Channel();
        using var noTurnShared = MemoryMappedFile.CreateNew(noTurnChannel, 704);
        using var noTurnView = noTurnShared.CreateViewAccessor(0, 704);
        noTurnView.Write(0, 1234);
        noTurnView.Write(12, Environment.TickCount);
        noTurnView.Write(376, 1);
        noTurnView.Write(420, 3);
        noTurnView.Write(524, Environment.TickCount);
        using var noTurnDriver = new RotationDriver(noTurnChannel);
        noTurnDriver.Poll();
        Check(noTurnDriver.Ready && noTurnDriver.SupportsHandover && !noTurnDriver.SupportsTurn && noTurnDriver.Outdated && noTurnDriver.StateNote is { } noTurnNote && noTurnNote.Contains("older") &&
            !noTurnDriver.SetTurn(1, 0, Vector3.UnitY, 1, 0.5f) && noTurnView.ReadInt32(4) == 0,
            "A driver with the hand-over but no turn block (704 bytes, flight version 3) is reported as older than the app, and SetTurn writes nothing to it");
        noTurnDriver.StopTurn();
        // The turn block: SetTurn writes the roll inside its sequence pair (command 0 -> 2 first), StopTurn takes it back, the ack comes with the offset, the channel opening and closing writes epoch 0.
        Check(hooksDriver.SupportsTurn && hooksDriver.SupportsTurnPoint && hooksDriver.ViewSize == 984 && hooksDriver.Generation == 1 && hooksView.ReadInt32(712) == 0, "A driver with the turn block (984 bytes, turn version 2) supports it and the turn point; the first open counts as generation 1 and leaves epoch 0");
        hooksView.Write(4, 0);
        hooksView.Write(712, 99); hooksView.Write(708, 4); // a roll an earlier app left behind
        Check(hooksDriver.SetTurn(7, 4, new Vector3(0, 3, 0), -1.25f, 0.5f) && hooksView.ReadInt32(4) == 2 && hooksView.ReadInt32(708) == 6 &&
            hooksView.ReadInt32(712) == 7 && hooksView.ReadInt32(716) == 4 && hooksView.ReadSingle(720) == 0 && hooksView.ReadSingle(724) == 1 && hooksView.ReadSingle(728) == 0 &&
            hooksView.ReadSingle(732) == -1.25f && hooksView.ReadSingle(736) == .5f,
            "SetTurn writes the epoch, pivot (+1), unit axis, total angle and seconds between even sequence numbers, and command 2 when the command was 0");
        hooksView.Write(4, 16 + 3);
        Check(hooksDriver.SetTurn(8, 0, Vector3.UnitX, 9, 1000) && hooksView.ReadInt32(4) == 19 && hooksView.ReadInt32(712) == 8 && hooksView.ReadSingle(736) == 600 && hooksView.ReadInt32(708) == 8,
            "SetTurn leaves a hold command alone and limits the seconds to 600");
        hooksView.Write(4, 2);
        int turnSequenceBefore = hooksView.ReadInt32(708);
        Check(!hooksDriver.SetTurn(0, 0, Vector3.UnitX, 1, 0) && !hooksDriver.SetTurn(9, 65, Vector3.UnitX, 1, 0) && !hooksDriver.SetTurn(9, 0, Vector3.Zero, 1, 0) && !hooksDriver.SetTurn(9, 0, new Vector3(float.NaN, 0, 0), 1, 0) &&
            !hooksDriver.SetTurn(9, 0, Vector3.UnitX, float.PositiveInfinity, 0) && !hooksDriver.SetTurn(9, 0, Vector3.UnitX, 1, float.NaN) && hooksView.ReadInt32(708) == turnSequenceBefore && hooksView.ReadInt32(712) == 8,
            "SetTurn refuses epoch 0, a pivot beyond 64, a zero or NaN axis and a non-finite angle or time: nothing is written");
        hooksDriver.StopTurn();
        Check(hooksView.ReadInt32(712) == 0 && hooksView.ReadSingle(732) == 0 && (hooksView.ReadInt32(708) & 1) == 0 && hooksView.ReadInt32(708) == turnSequenceBefore + 2, "StopTurn writes epoch 0 inside the sequence pair");
        // The turn point (offset 748, version 2): pivot 65 and the point go in the same sequence pair as the rest; no point = zeros there; a bad point writes nothing.
        hooksView.Write(4, 0);
        int pointSequence = hooksView.ReadInt32(708);
        Check(hooksDriver.SetTurn(12, 7, new Vector3(0, 2, 0), .75f, 1.5f, new Vector3(1.5f, .25f, -2.5f)) && hooksView.ReadInt32(4) == 2 && hooksView.ReadInt32(708) == pointSequence + 2 && hooksView.ReadInt32(712) == 12 && hooksView.ReadInt32(716) == 65 &&
            hooksView.ReadSingle(724) == 1 && hooksView.ReadSingle(732) == .75f && hooksView.ReadSingle(736) == 1.5f && hooksView.ReadSingle(748) == 1.5f && hooksView.ReadSingle(752) == .25f && hooksView.ReadSingle(756) == -2.5f,
            "SetTurn with a point writes pivot 65 (the device argument is ignored) and the point at offset 748 inside one sequence pair");
        Check(hooksDriver.SetTurn(13, 4, Vector3.UnitX, 1, 0) && hooksView.ReadInt32(716) == 4 && hooksView.ReadSingle(748) == 0 && hooksView.ReadSingle(752) == 0 && hooksView.ReadSingle(756) == 0 && hooksView.ReadInt32(708) == pointSequence + 4,
            "SetTurn without a point writes the point field as zeros on a version 2 channel");
        Check(hooksDriver.SetTurn(14, 0, Vector3.UnitX, 1, 0, new Vector3(100000, -100000, 0)) && hooksView.ReadSingle(748) == 100000 && hooksView.ReadSingle(752) == -100000 && hooksView.ReadInt32(708) == pointSequence + 6, "A point on the limit (+-100000 m) is accepted");
        Vector3[] badPoints = [new(float.NaN, 0, 0), new(0, float.PositiveInfinity, 0), new(0, 0, float.NegativeInfinity), new(100001, 0, 0), new(0, -100001, 0), new(0, 0, 1e30f)];
        bool badRefused = true;
        foreach (var bad in badPoints) badRefused &= !hooksDriver.SetTurn(15, 0, Vector3.UnitX, 1, 0, bad);
        Check(badRefused && hooksView.ReadInt32(708) == pointSequence + 6 && hooksView.ReadInt32(712) == 14 && hooksView.ReadSingle(748) == 100000,
            "SetTurn refuses a point that is not finite or beyond 100000 m: nothing is written");
        hooksDriver.StopTurn();
        Check(hooksView.ReadInt32(712) == 0 && hooksView.ReadSingle(748) == 0 && hooksView.ReadSingle(752) == 0 && hooksView.ReadSingle(756) == 0 && hooksView.ReadInt32(708) == pointSequence + 8, "StopTurn clears the point too");
        // The ack (turn ack epoch 740, angle 744) is read with the offset from the same poseSequence copy.
        hooksView.Write(60, 10); hooksView.Write(64, 1f); hooksView.Write(76, 0f); hooksView.Write(80, 0f); hooksView.Write(84, 0f); hooksView.Write(88, 1f); hooksView.Write(740, 7); hooksView.Write(744, -1.25f);
        var ack = hooksDriver.ReadMotion(out bool ackConsistent);
        Check(ackConsistent && ack.TurnAckEpoch == 7 && ack.TurnAckAngle == -1.25f && ack.Translation.X == 1, "ReadMotion returns the turn ack with the offset");
        hooksView.Write(60, 11); hooksView.Write(740, 8);
        var tornAck = hooksDriver.ReadMotion(out bool tornConsistent);
        Check(!tornConsistent && tornAck.TurnAckEpoch == 7, "A half-written pose pair (odd sequence) gives the last consistent ack, not the new one");
        hooksView.Write(60, 12);
        // Opening the channel (also again for the same driver) takes a roll left behind back and counts a generation; closing with a reset does the same.
        string reopenChannel = Channel();
        using var reopenShared = MemoryMappedFile.CreateNew(reopenChannel, 748);
        using var reopenView = reopenShared.CreateViewAccessor(0, 748);
        reopenView.Write(0, 1234);
        reopenView.Write(12, Environment.TickCount);
        reopenView.Write(376, 1);
        reopenView.Write(420, 3);
        reopenView.Write(524, Environment.TickCount);
        reopenView.Write(704, 1);
        reopenView.Write(712, 55); // a roll an app left behind
        var closing = new RotationDriver(reopenChannel);
        closing.Poll();
        Check(closing.SupportsTurn && closing.Generation == 1 && reopenView.ReadInt32(712) == 0, "Opening the channel clears a roll left in it (epoch 0) and counts generation 1");
        reopenView.Write(712, 56);
        closing.PollNow();
        Check(reopenView.ReadInt32(712) == 56 && closing.Generation == 1, "A normal poll does not touch the block and does not count a generation");
        closing.Dispose();
        Check(reopenView.ReadInt32(712) == 0 && reopenView.ReadInt32(4) == 0, "Closing the channel with a reset writes epoch 0 (and command 0)");
        reopenView.Write(712, 57);
        using var reopened = new RotationDriver(reopenChannel);
        reopened.Poll();
        Check(reopened.SupportsTurn && reopenView.ReadInt32(712) == 0, "Opening the channel again (same driver) clears a roll left in it");
        reopened.Dispose();
        // An earlier driver (636 bytes, flight version 2) lacks the hand-over: it is older than the app, and no hand-over is asked of it.
        string earlierChannel = Channel();
        using var earlierShared = MemoryMappedFile.CreateNew(earlierChannel, 636);
        using var earlierView = earlierShared.CreateViewAccessor(0, 636);
        earlierView.Write(0, 1234);
        earlierView.Write(12, Environment.TickCount);
        earlierView.Write(376, 1);
        earlierView.Write(420, 2);
        earlierView.Write(524, Environment.TickCount);
        using var earlierDriver = new RotationDriver(earlierChannel);
        earlierDriver.Poll();
        earlierDriver.SetFlight(new RotationDriver.FlightMotion(new Vector3(1, 0, 0), 0, Vector3.UnitY, 0, Epoch: 5, HandoverAcceleration: 8, HandoverTurnAcceleration: 3, HandoverMaxSeconds: 30));
        Check(earlierDriver.Ready && !earlierDriver.SupportsHandover && earlierDriver.SupportsFlightGlide && earlierDriver.Outdated && earlierDriver.StateNote is { } earlierNote && earlierNote.Contains("older"),
            "A driver with flight version 2 (636 bytes) is reported as older than the app and has no hand-over");
        Check(earlierView.ReadSingle(436) == 1 && earlierView.ReadInt32(500) == 5, "An earlier driver still takes the flight update (the hand-over fields are not asked of it)");
        hooksDriver.SetFlight(new RotationDriver.FlightMotion(Vector3.Zero, 0, Vector3.UnitY, 0, Epoch: 6, HandoverAcceleration: 8, HandoverTurnAcceleration: 3.5f, HandoverMaxSeconds: 700));
        Check(hooksView.ReadSingle(636) == 8 && hooksView.ReadSingle(640) == 3.5f && hooksView.ReadSingle(644) == 600 && hooksView.ReadInt32(500) == 6, "The hand-over fields are written with the flight update (the max seconds are limited to 600)");
        hooksDriver.SetFlight(new RotationDriver.FlightMotion(Vector3.Zero, 0, Vector3.UnitY, 0, Epoch: 6, HandoverAcceleration: float.NaN, HandoverTurnAcceleration: -4, HandoverMaxSeconds: float.PositiveInfinity));
        Check(hooksView.ReadSingle(636) == 0 && hooksView.ReadSingle(640) == 0 && hooksView.ReadSingle(644) == 0, "A hand-over value that is not finite, or negative, is written as 0 (no hand-over)");
        hooksDriver.StopFlight();
        Check(hooksView.ReadSingle(636) == 0 && hooksView.ReadInt32(500) == 0, "Stopping the flight clears the hand-over fields");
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
        Check(MainWindow.FallShouldResume(TeleportMode.SpaceDrag, false, false, false, 50, false, 1.2f) && MainWindow.FallShouldResume(TeleportMode.Flight, false, false, false, 10, false, .5f) &&
            MainWindow.FallShouldResume(TeleportMode.SpaceDrag3D, false, false, false, 10, false, .5f) &&
            !MainWindow.FallShouldResume(TeleportMode.Teleport, false, false, false, 50, false, 1.2f) && !MainWindow.FallShouldResume(TeleportMode.SpaceDrag, true, false, false, 50, false, 1.2f) &&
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
            fallWindow.SelectMode(TeleportMode.Flight);
            Check(noGravity && blocked && resumed, "The window re-arms the fall after the dashboard closed only above the rest height with gravity above 0");
        }
        BandChannelChecks();
    }

    // The band block (offset 760, Rubber Band): the 984-byte channel of the current driver, the 760-byte one before it (older than the app, no band), the writes of SetBand / StopBand,
    // the command helpers (ReleaseToBand, KeepDriverOffset with the Reset bookkeeping) and the ack read with the offset.
    private static void BandChannelChecks()
    {
        string Channel() => @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
        string current = Channel();
        using var shared = MemoryMappedFile.CreateNew(current, 984);
        using var view = shared.CreateViewAccessor(0, 984);
        view.Write(0, 1234);
        view.Write(12, Environment.TickCount);
        view.Write(376, 1);
        view.Write(420, 3);
        view.Write(704, 4);
        view.Write(760, 3);
        view.Write(840, 3);
        view.Write(888, 1);
        view.Write(524, Environment.TickCount);
        using var driver = new RotationDriver(current);
        driver.Poll();
        Check(driver.Ready && driver.SupportsBand && driver.ViewSize == 984 && !driver.Outdated && driver.StateNote is null && view.ReadInt32(768) == 0 && view.ReadInt32(764) == 2,
            "The current driver's channel (984 bytes, band version 3) supports the band and is not older than the app; the first open writes epoch 0 inside a sequence pair");

        // The earlier driver (760 bytes, before the band block): older than the app, no band; nothing is written to the band area (its mapping is rounded up to a page, so the 840-byte view opens: the version at 760 decides).
        string earlier = Channel();
        using var earlierShared = MemoryMappedFile.CreateNew(earlier, 760);
        using var earlierView = earlierShared.CreateViewAccessor(0, 760);
        using var earlierBeyond = earlierShared.CreateViewAccessor(0, 840);
        earlierView.Write(0, 1234);
        earlierView.Write(12, Environment.TickCount);
        earlierView.Write(376, 1);
        earlierView.Write(420, 3);
        earlierView.Write(704, 2);
        earlierView.Write(524, Environment.TickCount);
        using var earlierDriver = new RotationDriver(earlier);
        earlierDriver.Poll();
        Check(earlierDriver.Ready && earlierDriver.SupportsTurnPoint && !earlierDriver.SupportsBand && earlierDriver.Outdated && earlierDriver.StateNote is { } earlierNote && earlierNote.Contains("older"),
            "A driver from before the band block (760 bytes) is reported as older than the app and has no band");
        Check(!earlierDriver.SetBand(1, true, true, 5, 3, 9.8f, Vector3.UnitY, 0, 3) && earlierDriver.ReadBand() == (0, 0), "SetBand refuses on a 760-byte driver and ReadBand says (0, 0)");
        earlierDriver.StopBand();
        bool beyondClean = true;
        for (int at = 760; at < 840; at += 4) beyondClean &= earlierBeyond.ReadInt32(at) == 0;
        earlierDriver.Dispose();
        Check(beyondClean && earlierBeyond.ReadInt32(4) == 0, "SetBand, StopBand and the open / close of a 760-byte driver write nothing at 760..839");

        // A band version 1 driver (840 bytes, before the "turn stays" flag): older than the app, no band, nothing written in the band block.
        string version1 = Channel();
        using var version1Shared = MemoryMappedFile.CreateNew(version1, 840);
        using var version1View = version1Shared.CreateViewAccessor(0, 840);
        version1View.Write(0, 1234);
        version1View.Write(12, Environment.TickCount);
        version1View.Write(376, 1);
        version1View.Write(420, 3);
        version1View.Write(704, 2);
        version1View.Write(760, 1);
        version1View.Write(524, Environment.TickCount);
        using var version1Driver = new RotationDriver(version1);
        version1Driver.Poll();
        bool version1Refused = version1Driver.Ready && !version1Driver.SupportsBand && version1Driver.Outdated && !version1Driver.SetBand(1, true, true, 5, 3, 9.8f, Vector3.UnitY, 0, 3, true) && version1Driver.ReadBand() == (0, 0);
        version1Driver.StopBand();
        bool version1Clean = true;
        for (int at = 764; at < 840; at += 4) version1Clean &= version1View.ReadInt32(at) == 0;
        Check(version1Refused && version1Clean && version1View.ReadInt32(760) == 1, "A band version 1 driver (840 bytes) is older than the app: no band, SetBand and StopBand write nothing at 764..839");

        // A band version 2 driver (840 bytes, before the turn damping, the free turn and the pause): older than the app, no band, nothing written in the band block.
        string version2 = Channel();
        using var version2Shared = MemoryMappedFile.CreateNew(version2, 840);
        using var version2View = version2Shared.CreateViewAccessor(0, 840);
        version2View.Write(0, 1234);
        version2View.Write(12, Environment.TickCount);
        version2View.Write(376, 1);
        version2View.Write(420, 3);
        version2View.Write(704, 2);
        version2View.Write(760, 2);
        version2View.Write(524, Environment.TickCount);
        using var version2Driver = new RotationDriver(version2);
        version2Driver.Poll();
        bool version2Refused = version2Driver.Ready && !version2Driver.SupportsBand && version2Driver.Outdated && version2Driver.StateNote is { } version2Note && version2Note.Contains("older") &&
            !version2Driver.SetBand(1, true, true, 5, 3, 9.8f, Vector3.UnitY, 0, 3, true, false, true) && version2Driver.ReadBand() == (0, 0);
        version2Driver.StopBand();
        bool version2Clean = true;
        for (int at = 764; at < 840; at += 4) version2Clean &= version2View.ReadInt32(at) == 0;
        Check(version2Refused && version2Clean && version2View.ReadInt32(760) == 2, "A band version 2 driver (840 bytes) is older than the app: no band, SetBand and StopBand write nothing at 764..839");

        // SetBand: 768..803 inside one sequence pair, the axis made a unit vector, the command and the driver's own fields untouched.
        view.Write(4, 2);
        view.Write(804, 77); view.Write(808, 3); // the driver's ack and state
        for (int at = 812; at < 840; at += 4) view.Write(at, 0x5A5A5A5A);
        int sequence = view.ReadInt32(764);
        Check(driver.SetBand(5, true, true, 5f, 3.5f, 9.80665f, new Vector3(0, 3, 0), -.25f, 2.5f) && view.ReadInt32(764) == sequence + 2 && view.ReadInt32(768) == 5 && view.ReadInt32(772) == 3 &&
            view.ReadSingle(776) == 5f && view.ReadSingle(780) == 3.5f && view.ReadSingle(784) == 9.80665f && view.ReadSingle(788) == 0 && view.ReadSingle(792) == 1 && view.ReadSingle(796) == 0 && view.ReadSingle(800) == -.25f && view.ReadSingle(812) == 2.5f,
            "SetBand writes the epoch, the flags (bit 0 rotate, bit 1 floor), omega, damping, gravity, the unit axis, the floor limit and the turn damping (812) between even sequence numbers");
        bool untouched = view.ReadInt32(4) == 2 && view.ReadInt32(804) == 77 && view.ReadInt32(808) == 3;
        for (int at = 816; at < 840; at += 4) untouched &= view.ReadInt32(at) == 0x5A5A5A5A;
        Check(untouched, "SetBand leaves the command word, the driver's ack and state (804, 808) and the reserved bytes (816..839) alone");
        view.Write(4, 0);
        Check(driver.SetBand(6, false, false, 5f, 0, 0, Vector3.Zero, 0, 0) && view.ReadInt32(4) == 0 && view.ReadInt32(772) == 0 && view.ReadSingle(792) == 0,
            "SetBand writes no command even when it is 0, and takes no axis where none is needed (no gravity, no floor)");
        Check(driver.SetBand(6, true, true, 5f, 1f, 0, Vector3.UnitY, 0, 1f, keepTurn: true) && view.ReadInt32(772) == 7 && driver.SetBand(6, false, false, 5f, 1f, 0, Vector3.Zero, 0, 1f, true) && view.ReadInt32(772) == 4 &&
            driver.SetBand(6, true, true, 5f, 1f, 0, Vector3.UnitY, 0, 1f) && view.ReadInt32(772) == 3 && view.ReadInt32(768) == 6,
            "SetBand's keepTurn is flag bit 2 (rotate 1 + floor 2 + keep 4 = 7, keep alone = 4), and without it the flags are as before (3)");
        Check(driver.SetBand(6, true, false, 5f, 1f, 0, Vector3.Zero, 0, 1f, freeTurn: true) && view.ReadInt32(772) == 9 && driver.SetBand(6, true, false, 5f, 1f, 0, Vector3.Zero, 0, 1f, paused: true) && view.ReadInt32(772) == 17 &&
            driver.SetBand(6, true, true, 5f, 1f, 0, Vector3.UnitY, 0, 1f, keepTurn: true, freeTurn: true, paused: true) && view.ReadInt32(772) == 31 && driver.SetBand(6, true, true, 5f, 1f, 0, Vector3.UnitY, 0, 1f) && view.ReadInt32(772) == 3,
            "SetBand's freeTurn is flag bit 3 and paused is flag bit 4 (rotate 1 + free 8 = 9, rotate 1 + paused 16 = 17, every flag = 31), none set = as before (3)");
        // clamped to the driver's ranges
        Check(driver.SetBand(7, false, true, 1000f, 1000f, 1000f, Vector3.UnitY, 1e9f, 1000f) && view.ReadSingle(776) == 50f && view.ReadSingle(780) == 200f && view.ReadSingle(784) == 200f && view.ReadSingle(800) == 100000f && view.ReadSingle(812) == 200f &&
            driver.SetBand(8, false, true, -3f, -1f, -2f, Vector3.UnitY, -1e9f, -1f) && view.ReadSingle(776) == .01f && view.ReadSingle(780) == 0 && view.ReadSingle(784) == 0 && view.ReadSingle(800) == -100000f && view.ReadSingle(812) == 0 &&
            driver.SetBand(8, false, true, .036f, 1f, 0, Vector3.UnitY, 0, 1f) && view.ReadSingle(776) == .036f,
            "SetBand clamps omega to .01..50, damping and turn damping to 0..200, gravity to 0..200 and the floor limit to +-100000 (omega .036, the new 1 % strength, goes through)");
        // refused: nothing is written
        int before = view.ReadInt32(764);
        float nan = float.NaN, inf = float.PositiveInfinity;
        bool refused = !driver.SetBand(0, false, false, 5, 1, 0, Vector3.UnitY, 0, 1) && !driver.SetBand(9, false, false, nan, 1, 0, Vector3.UnitY, 0, 1) && !driver.SetBand(9, false, false, 5, inf, 0, Vector3.UnitY, 0, 1) &&
            !driver.SetBand(9, false, false, 5, 1, nan, Vector3.UnitY, 0, 1) && !driver.SetBand(9, false, false, 5, 1, 0, Vector3.UnitY, nan, 1) && !driver.SetBand(9, false, false, 5, 1, 0, new Vector3(0, nan, 0), 0, 1) &&
            !driver.SetBand(9, false, true, 5, 1, 0, Vector3.Zero, 0, 1) && !driver.SetBand(9, false, false, 5, 1, 4, new Vector3(0, .1f, 0), 0, 1) && !driver.SetBand(9, false, false, 5, 1, 0, Vector3.UnitY, 0, nan) && !driver.SetBand(9, false, false, 5, 1, 0, Vector3.UnitY, 0, inf);
        Check(refused && view.ReadInt32(764) == before && view.ReadInt32(768) == 8, "SetBand refuses epoch 0, values that are not finite (the turn damping too) and a missing axis (with gravity or the floor): nothing is written");
        // StopBand: epoch 0 and zeros in 772..803 and 812 inside one pair
        driver.SetBand(10, true, true, 5f, 3.5f, 9.80665f, Vector3.UnitY, -.25f, 2.5f);
        before = view.ReadInt32(764);
        driver.StopBand();
        bool cleared = view.ReadInt32(764) == before + 2 && view.ReadInt32(768) == 0 && view.ReadInt32(812) == 0;
        for (int at = 772; at < 804; at += 4) cleared &= view.ReadInt32(at) == 0;
        Check(cleared && view.ReadInt32(804) == 77 && view.ReadInt32(808) == 3, "StopBand writes epoch 0 and zeros in 772..803 and 812 inside one pair and leaves the driver's fields");
        // every open and the close with a reset take a band left in the block back (also the same driver)
        view.Write(768, 55);
        driver.PollNow();
        Check(view.ReadInt32(768) == 55, "A normal poll does not touch the band block");
        view.Write(0, 1234);
        using var closing = new RotationDriver(current);
        closing.Poll();
        Check(closing.SupportsBand && view.ReadInt32(768) == 0 && closing.Generation == 1, "Opening the channel clears a band left in the block (epoch 0)");
        view.Write(768, 56);
        closing.Dispose();
        Check(view.ReadInt32(768) == 0, "Closing the channel with a reset writes band epoch 0");
        view.Write(768, 57);
        using var reopened = new RotationDriver(current);
        reopened.Poll();
        Check(view.ReadInt32(768) == 0 && reopened.Generation == 1, "Opening the same driver again also clears a band left in the block");
        reopened.Dispose();

        // The ack comes with the offset from the same pose pair; an odd sequence gives the last consistent one.
        using var reading = new RotationDriver(current);
        reading.Poll();
        view.Write(60, 10); view.Write(804, 9); view.Write(808, 2);
        Check(reading.ReadBand() == (9, 2), "ReadBand returns the ack epoch and the state");
        view.Write(60, 11); view.Write(804, 10); view.Write(808, 3);
        Check(reading.ReadBand() == (9, 2), "A half-written pose pair (odd sequence) gives the last consistent band ack");
        view.Write(60, 12);
        Check(reading.ReadBand() == (10, 3), "The next consistent pair gives the new ack");

        // ReleaseToBand: command 2 only while holding.
        view.Write(4, 0);
        reading.ReleaseToBand();
        bool notHolding = view.ReadInt32(4) == 0;
        reading.Hold(3, 4, 0, 0, 100);
        bool holdWritten = view.ReadInt32(4) == 16 + 3 + 64 * 3 && reading.Holding;
        reading.ReleaseToBand();
        Check(notHolding && holdWritten && view.ReadInt32(4) == 2 && !reading.Holding, "ReleaseToBand writes command 2 and ends the hold, and does nothing while not holding");

        // StopMotion right after a release into the band leaves command 2 until the driver has published twice (a publish already running at the release also moves the counter); after that it writes 3.
        view.Write(60, 20);
        reading.Hold(3, 4, 0, 0, 100);
        reading.ReleaseToBand();
        reading.StopMotion();
        bool at0 = view.ReadInt32(4) == 2;
        view.Write(60, 22); // one publish
        reading.StopMotion();
        bool at2 = view.ReadInt32(4) == 2;
        view.Write(60, 24); // two publishes
        reading.StopMotion();
        Check(at0 && at2 && view.ReadInt32(4) == 3, "StopMotion keeps command 2 right after a release into the band and for one publish, and writes 3 after two");
        // a new Hold ends the guard: a command 2 written by anyone later is stopped at once
        reading.Hold(3, 4, 0, 0, 100);
        reading.ReleaseToBand();
        reading.Hold(3, 4, 0, 0, 100);
        view.Write(4, 2);
        reading.StopMotion();
        Check(view.ReadInt32(4) == 3, "A new Hold clears the release guard of StopMotion");
        // the guard counts across the wrap of the pose counter
        view.Write(60, int.MaxValue - 1);
        reading.Hold(3, 4, 0, 0, 100);
        reading.ReleaseToBand();
        view.Write(60, int.MinValue + 1); // +3
        reading.StopMotion();
        bool wrap3 = view.ReadInt32(4) == 2;
        view.Write(60, int.MinValue + 2); // +4
        reading.StopMotion();
        Check(wrap3 && view.ReadInt32(4) == 3, "The release guard of StopMotion is safe across the wrap of the pose counter");

        // KeepDriverOffset: a glide becomes 2; command 0 (a Reset) only once the driver has seen it (two headset publishes); never while holding; nothing for the other commands.
        view.Write(4, -101);
        reading.KeepDriverOffset();
        bool glide = view.ReadInt32(4) == 2;
        foreach (int command in new[] { 2, 3, 4 })
        {
            view.Write(4, command);
            reading.KeepDriverOffset();
            glide &= view.ReadInt32(4) == command;
        }
        reading.Hold(3, 4, 0, 0, 100);
        reading.KeepDriverOffset();
        bool held = view.ReadInt32(4) == 16 + 3 + 64 * 3;
        reading.ReleaseToBand();
        Check(glide && held, "KeepDriverOffset turns a glide (below 0) into command 2 and leaves 2, 3, 4 and a hold alone");
        view.Write(60, 100);
        reading.Reset();
        bool resetWritten = view.ReadInt32(4) == 0 && !reading.ResetSeen;
        reading.KeepDriverOffset();
        bool waits = view.ReadInt32(4) == 0;
        view.Write(60, 102); // one publish
        reading.KeepDriverOffset();
        bool oneIsNotEnough = view.ReadInt32(4) == 0 && !reading.ResetSeen;
        view.Write(60, 104); // two publishes
        bool seen = reading.ResetSeen;
        reading.KeepDriverOffset();
        Check(resetWritten && waits && oneIsNotEnough && seen && view.ReadInt32(4) == 2, "KeepDriverOffset keeps command 0 (a Reset) until the driver has published twice after it, then writes 2");
        view.Write(4, 0); // a command 0 with no Reset waiting (the driver was just started) is replaced at once
        reading.KeepDriverOffset();
        Check(reading.ResetSeen && view.ReadInt32(4) == 2, "With no Reset waiting, command 0 becomes 2 at once");
        // a Reset waiting across the wrap of the pose counter is still seen after four more
        view.Write(60, int.MaxValue - 1);
        reading.Reset();
        bool wrapWaits = !reading.ResetSeen;
        view.Write(60, int.MinValue + 2); // +4 across the wrap
        Check(wrapWaits && reading.ResetSeen, "The wait for the driver to see a Reset is safe across the wrap of the pose counter");
        // a reopen forgets a Reset that was waiting
        view.Write(60, 200);
        reading.Reset();
        view.Write(4, 0);
        view.Write(524, Environment.TickCount - 10000);
        reading.PollNow();
        view.Write(524, Environment.TickCount);
        reading.PollNow();
        // the same driver still holds the Reset's command 0 after a reopen: the wait for two publishes starts again (the Reset is not lost); other commands and a new driver wait for nothing
        bool reopenWaits = reading.Connected && !reading.ResetSeen && view.ReadInt32(4) == 0;
        reading.KeepDriverOffset();
        bool reopenKeeps = view.ReadInt32(4) == 0;
        view.Write(60, 204);
        bool reopenSeen = reading.ResetSeen;
        reading.KeepDriverOffset();
        Check(reopenWaits && reopenKeeps && reopenSeen && view.ReadInt32(4) == 2, "Reopening the same driver with command 0 still in it waits for two publishes again, then writes 2");
        view.Write(4, 2);
        view.Write(524, Environment.TickCount - 10000);
        reading.PollNow();
        view.Write(524, Environment.TickCount);
        reading.PollNow();
        Check(reading.Connected && reading.ResetSeen, "Reopening the channel with any other command waits for no Reset");
        reading.Dispose();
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
