// Main window: Idle Bobbing through the driver (the flight block): who may take the bob, the per-tick flush, the one owner of the flight block.
using System.Numerics;

/// <summary>Where an idle bob step comes from: the five named paths may be carried by the driver (None and everything else keeps moving the play space itself).</summary>
internal enum BobPath { None, SpaceDrag, Teleport, KeepActive, Flight, Turn3D }

internal sealed partial class MainWindow
{
    // The bob's displacement of this tick (in the play space's own frame, UpAxis * the AdvanceBob step) waits in bobPending until the tick's flush turns it into one velocity.
    // bobWanted: IdleBobDelta took the driver path this tick (also when the step is 0: the very first step of a run is). bobOwns: the driver's flight block holds the bob's velocity.
    private bool bobInDriver = true, bobWanted, bobOwns;
    private Vector3 bobPending;
    private readonly BobServo bobServo = new();
    // The release glide of Flight Mode ended in the driver (GlideInDriverStep saw it stop): a bob may take over. Cleared at a new release and when a glide starts.
    private bool glideEnded;
    private string? bobLogged;

    /// <summary>Why the driver can not carry the bob on <paramref name="path"/> this tick (null = it can). Looked at every tick, never kept for a run.</summary>
    private string? BobBlocker(BobPath path)
    {
        if (!bobInDriver) return "setting off";
        if (path == BobPath.None) return "path is not carried by the driver";
        if (!BobDriverMayCarry) return "bob too fast for the driver";
        if (space is null) return "no play space";
        if (!(driverReadyForTests ?? rotationDriver.Ready)) return "driver not ready";
        if (!rotationDriver.SupportsFlight) return "driver has no flight block";
        if (rotationDriver.FlightOffsetSequence == 0) return "driver has not reported a flight offset";
        if (IsGimmickOn || australian.Active || spiderman.Active || australianReturning || spidermanReturning || AustralianSettling || SpidermanSettling || space.Flip is not null) return "gimmick";
        // From 16 the driver holds a controller. Below 0 it glides: with gravity that pull would move the bob's height back on every pose, so the app keeps the bob; a glide without gravity
        // (3D Flight's release, 3D Space Drag with Gravity 0) leaves flight-block motion alone (read from Driver.cpp process(): floor / ceiling need a vertical glide speed, which is 0 here; no PoseTests.cpp case covers it yet). 0..15 (also 3, which every CancelAction writes, and 4) leave a flight offset alone.
        // 3D Space Drag with gravity: the driver's own fall measures the driver's offset (TryResumeFall), which a bob in the driver would change; the app keeps that bob as before.
        if (path == BobPath.Turn3D && gravity3D != 0) return "3D Space Drag gravity";
        if (rotationDriver.Command >= 16) return "driver holds a controller";
        if (rotationDriver.Command < 0 && rotationDriver.GlideGravity != 0) return "driver glide with gravity";
        if (rotationDriver.Holding) return "driver holding";
        if (DriverLevelling) return "driver levelling";
        if (path == BobPath.Flight && spaceDragFalling && GlideInDriver && !glideEnded) return "release glide running in the driver";
        return null;
    }

    /// <summary>
    /// The one place where IdleBobDelta's step goes: with the driver it is only noted (bobPending, flushed once at the end of the tick) and 0 comes back, so no caller moves the play
    /// space for it; otherwise the step comes back as it always did. A bob that was in the driver and may not be any more is stopped first.
    /// </summary>
    private float BobOnDriver(BobPath path, float delta)
    {
        string? blocker = BobBlocker(path);
        if (blocker is not null && DebugLog.Enabled) LogBob("by the app: " + blocker); // "in the driver" is logged by FlushBob, where the write really happens
        if (blocker is null)
        {
            bobWanted = true;
            bobPending += UpAxis * delta;
            return 0;
        }
        if (bobOwns) ReleaseBob(stop: true);
        return delta;
    }

    /// <summary>
    /// End of every tick (also on the dashboard return, without VR and after an exception): one write of the flight block. A bob that is wanted becomes the servo's velocity; one that
    /// is no longer wanted gets a zero velocity now (the phase stays, the height reached stays in the driver's flight offset). A bob the driver can not take right now is applied by the
    /// app (space.Drag) so no step is ever lost.
    /// </summary>
    private void FlushBob(long now)
    {
        if (!bobWanted)
        {
            if (bobOwns) ReleaseBob(stop: true);
            bobPending = Vector3.Zero;
            return;
        }
        Vector3 pending = bobPending;
        bobWanted = false;
        bobPending = Vector3.Zero;
        if (space is null)
        {
            ReleaseBob(stop: true);
            return;
        }
        var origin = space.CurrentCalibration().Origin;
        if (rotationDriver.TryReadFlightOffset(out Vector3 offset, out int sequence))
        {
            if (!bobOwns || !bobServo.Started) bobServo.Start(offset, now, sequence);
            // The servo's limits were made for a peak of 0.63 m/s; a bigger or faster bob (or an amplitude still easing) stretches them.
            float scale = BobServo.ScaleFor(BobWorstCm / 100f, bobbingTimeTenths / 10f, bobAmplitude != bobbingIntensity);
            Vector3 velocity = bobServo.Step(now, origin.Rotate(pending), true, offset, sequence, scale);
            // A plain motion after a glide starts a new epoch, as when Flight Mode changes its kind of motion.
            if (rotationDriver.SupportsFlightGlide && NewDriverMotion(0)) flightEpoch++;
            rotationDriver.SetBob(velocity, flightEpoch);
            if (!bobOwns && DebugLog.Enabled) DebugLog.Write("Bobbing", "Bob moves the play space through the driver's flight block");
            bobOwns = true;
            if (DebugLog.Enabled) LogBob("in the driver");
            return;
        }
        // The driver's flight offset can not be read now: the step goes the old way and the driver's velocity (if any) is stopped, so nothing is applied twice.
        // StopDriverFlight did nothing while the bob was wanted, so a leftover real-flight or glide velocity is stopped here too (StopFlight writes only once).
        if (pending != Vector3.Zero) space.Drag(space.CurrentCalibration(), pending);
        rotationDriver.StopFlight();
        ReleaseBob(stop: true);
        if (DebugLog.Enabled) LogBob("by the app: flight offset unreadable");
    }

    /// <summary>
    /// The bob lets go of the flight block. <paramref name="stop"/> writes a zero velocity when the bob owned it (once); without it nothing is written because another motion writes the
    /// block this tick (a real flight, a glide).
    /// </summary>
    private void ReleaseBob(bool stop, string? why = null)
    {
        bool owned = bobOwns;
        bobOwns = false;
        bobServo.Reset();
        if (owned && stop) rotationDriver.StopFlight();
        if (owned && DebugLog.Enabled) LogBob(why is null ? "stopped" : "stopped: " + why);
    }

    /// <summary>Another motion takes the flight block this tick: a bob step of this tick goes the old way (not lost), the bob lets go without a write.</summary>
    private void YieldBob()
    {
        if (bobWanted)
        {
            if (bobPending != Vector3.Zero && space is not null) space.Drag(space.CurrentCalibration(), bobPending);
            (bobWanted, bobPending) = (false, Vector3.Zero);
        }
        ReleaseBob(stop: false);
    }

    /// <summary>The idle ticks' way to end the driver's flight motion: nothing while the bob wants or holds the block (its flush decides), else the plain stop.</summary>
    private void StopDriverFlight()
    {
        if (bobWanted || bobOwns) return;
        rotationDriver.StopFlight();
    }

    /// <summary>Logs the bob's path on a change only (Settings > Debug).</summary>
    private void LogBob(string state)
    {
        if (state == bobLogged) return;
        bobLogged = state;
        DebugLog.Write("Bobbing", $"Idle bob {state}");
    }

    /// <summary>Self-test hooks: the driver on a stand-in channel, the end-of-tick flush, a tick wrapped as Tick wraps it, and the bob's state.</summary>
    internal void UseDriverForTest(RotationDriver driver) => rotationDriver = driver;
    internal void FlushBobForTest(long now) => FlushBob(now);
    internal void BobTickForTest(Action work) => RunTick(work);
    /// <summary>Self-test hooks: the real Tick (no SteamVR: it returns early, the wrapper still runs), and a bob step the driver path has noted this tick.</summary>
    internal void TickForTest() => Tick();
    internal void WantBobForTest(Vector3 step) => (bobWanted, bobPending) = (true, bobPending + step);
    internal (bool Wanted, bool Owns) BobStateForTest => (bobWanted, bobOwns);
    internal BobServo BobServoForTest => bobServo;
    internal void SetBobInDriverForTest(bool on) => bobInDriver = on;
    internal void IdleBobForTest(BobPath path, long now, bool requireStill = false) => IdleBobDelta(true, now, requireStill, path);
    internal void CancelActionForTest() => CancelAction();
    internal void UpdateFlyForTest(ulong origin, bool release, long now) => UpdateFly(origin, release, now);
    internal void TeleportIdleBobForTest(long now) => TeleportIdleBob(now);
    /// <summary>Self-test hook: Flight Mode's release glide as the idle step finds it (a fall running or not, ended in the driver or not, the speed it starts with in the play space's frame).</summary>
    internal void SetGlideForTest(bool falling, bool ended, Vector3 velocity = default) => (spaceDragFalling, glideEnded, dragVelocity, gravityTick) = (falling, ended, velocity, AppClock.Ms);
    internal void ResetPlaySpaceForTest(float? raise = null) => ResetPlaySpace(pose: raise is float meters ? ResetPose.OfHeight(meters) : null);
    /// <summary>Self-test hook: the instant Reset to a Reset Offset pose (slot only for the text).</summary>
    internal void ResetPlaySpaceForTest(ResetPose pose, int slot = -1) => ResetPlaySpace(pose: pose, slot: slot);
    internal void YieldBobForTest() => YieldBob();
    internal void UpdateInputForTest(long now) => UpdateInput(now, 0, false, default, default, 0, false);
    internal float HoverPhaseForTest => hoverPhase;
    internal void SetHoverPhaseForTest(float phase) => (hoverPhase, bobAmplitude, bobKnown) = (phase, bobbingIntensity, false);
    /// <summary>Self-test hooks: who may carry the bob now, 3D Space Drag's step (UpdateControllerTurn), and the release settings of the 3D tab (glide and spin resistance, gravity, ceiling bounce on or off).</summary>
    internal string? BobBlockerForTest(BobPath path) => BobBlocker(path);
    internal void ControllerTurnStepForTest(ulong origin, bool release) => UpdateControllerTurn(origin, release);
    internal void Set3DReleaseForTest(int glideResistance, int spinResistance, int gravity, bool ceilingBounce) => (this.glideResistance, this.spinResistance, gravity3D, this.ceilingBounce) = (glideResistance, spinResistance, gravity, ceilingBounce);
}
