// Main window: Swing gimmick (the driver swings the tracked space under a fixed point above your headset): the mode flag, the four saved settings, load, CannotStart, the driver glue (start / stop, arming, the swing
// block write every tick, the re-send rule, the settle before off), the Boost / Reset input and the stepper helpers. Action does nothing while it is on. The numbers and the law are in Swing.cs.
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Swing is switched on (not saved, like the other gimmicks). It stays on while the wrist button's off still settles.</summary>
    private bool swingMode;
    // The four settings of the Swing page (see AppSettings.Swing*).
    private int swingPivotCm = AppSettings.DefaultSwingPivotCm, swingBoostPercent = AppSettings.DefaultSwingBoostPercent, swingBrakePercent = AppSettings.DefaultSwingBrakePercent;
    private bool swingFromCenter; // read at every arm: a running swing keeps its line

    private void LoadSwing(AppSettings saved)
    {
        swingPivotCm = Math.Clamp(saved.SwingPivotCm, AppSettings.MinSwingPivotCm, AppSettings.MaxSwingPivotCm);
        swingBoostPercent = Math.Clamp(saved.SwingBoostPercent, AppSettings.MinSwingBoostPercent, AppSettings.MaxSwingBoostPercent);
        swingBrakePercent = Math.Clamp(saved.SwingBrakePercent, 0, AppSettings.MaxSwingBrakePercent);
        swingFromCenter = saved.SwingFromCenter;
        swingKick = saved.SwingKick;
    }

    internal const string SwingOnKickText = "Swing on. Kick to push.";
    internal bool SwingSwitchedOn => swingMode;

    /// <summary>Why Swing cannot start, or null: it needs the SteamVR driver, and one that has the swing block (an older driver is refused).</summary>
    internal string? SwingCannotStart =>
        !(driverReadyForTests ?? rotationDriver.Ready) ? "Swing needs the SteamVR driver."
        : !(driverReadyForTests ?? rotationDriver.SupportsSwing) ? "Swing needs the updated driver. Restart SteamVR."
        : null;

    // The swing block as the driver has it: the arm (epoch, driver generation, pivot, axis and rope in the raw frame, the Pivot height they were made for), what was last written and when.
    private int swingEpoch; // never 0 once armed
    private int swingGeneration;
    private bool swingNeedsArm = true;
    private (Vector3 Pivot, Vector3 Axis, float Rope, int PivotCm) swingArm;
    private Vector3 swingUp = Vector3.UnitY; // the play space's up at the arm, as the axis was made with it
    private RotationDriver.SwingBlock? swingWritten;
    private long swingWrittenAt;
    /// <summary>A swing block the driver has not acked for this long is written again, with the same epoch (as the freeze block).</summary>
    private const int SwingResendMs = 500;
    // The controllers: the two counts in the block, the foot brake (Reset held) and the last Reset press (double press), and the Boost press edge.
    private int swingPushCount, swingHomeCount;
    private bool swingBraking, swingResetSwallowed, swingBoostPrimed;
    private long? swingResetPressedAt;
    /// <summary>The wrist's Swing button was pressed in mid-swing: the driver eases back to the low point, then the gimmick goes off.</summary>
    private bool swingSettling;
    private long swingSettleStartedAt;
    internal const int SwingSettleTimeoutMs = 6000;
    /// <summary>Under this angle (rad) and speed (rad/s) the swing hangs at rest: off needs no settle.</summary>
    private const float SwingRestRad = .005f;
    /// <summary>After a swing is taken back the driver puts the offset to the low point on its next pose: whoever reads the offset next waits for two publishes (or this long); the arm, which reads the head too, for four.</summary>
    private int? swingHomingSeq;
    private long swingHomingUntil;

    /// <summary>Swing runs: the gimmick is on, no flip gimmick is still turning back and the driver's level is over. Until then no block is written (the arm waits).</summary>
    internal bool SwingNow => swingMode &&
        !(australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null) && !DriverLevelling;

    /// <summary>The driver can carry Swing: ready (or assumed so) and it has the swing block.</summary>
    private bool SwingDriverOk => (driverReadyForTests ?? rotationDriver.Ready) && rotationDriver.SupportsSwing;

    private bool SwingArmed => swingMode && !swingNeedsArm && swingWritten is not null && SwingDriverOk;

    private bool SwingHoming => SwingHomingFor(publishes: 2);
    /// <summary>The head the apps see may trail the offset in the channel by a publish or two, so the arm waits longer (the pose counter moves by 2 per publish).</summary>
    private bool SwingHeadHoming => SwingHomingFor(publishes: 4);
    private bool SwingHomingFor(int publishes) => swingHomingSeq is int sequence && unchecked(rotationDriver.PoseSequence - sequence) < 2 * publishes && AppClock.Ms < swingHomingUntil;

    /// <summary>What the 3D rope is to show (raw frame: the pivot, the swing's axis, the rope length); null = hidden.</summary>
    internal (Vector3 Pivot, Vector3 Axis, float Rope)? SwingRopeNow => SwingArmed ? (swingArm.Pivot, swingArm.Axis, swingArm.Rope) : null;

    /// <summary>The gimmick's start hook: a running idle bob and the band let go; the tick arms once the level is over, the driver has seen a Reset and the head is tracked.</summary>
    internal void StartSwing()
    {
        ReleaseBob(stop: true);
        rotationDriver.StopBand();
        swingMode = true;
        swingSettling = false;
        (swingWritten, swingNeedsArm) = (null, true);
        ClearSwingInput();
    }

    private void ClearSwingInput() => (swingBraking, swingResetSwallowed, swingResetPressedAt, swingBoostPrimed) = (false, false, null, false);

    /// <summary>The block goes (epoch 0: the driver puts the offset back to the swing's low point) and the next tick that may arm does so with a new epoch. Also used before a Reset.</summary>
    private void TakeBackSwing()
    {
        if (swingWritten is not null) WaitForSwingHome();
        (swingWritten, swingNeedsArm) = (null, true);
        ResetSwingKick();
        rotationDriver.StopSwing();
    }

    private void WaitForSwingHome() => (swingHomingSeq, swingHomingUntil) = (rotationDriver.PoseSequence, AppClock.Ms + UprightPublishWaitMs);

    /// <summary>Every tick (also with the dashboard open): the block, then the rope.</summary>
    private void UpdateSwing()
    {
        UpdateSwingBlock();
        UpdateSwingRope();
    }

    /// <summary>
    /// The swing block follows the switch and the settings. Not running, or no driver that carries it: what was written is forgotten (it arms again later), and a settle ends at once. The arm writes command 2 first, then the
    /// block with a new epoch; a changed Pivot height takes the swing back first; the driver acking the epoch with state 0 (a hold or hand-over took it) means arm again. The dashboard pauses the swing and drops
    /// the brake and the half-done double press. Off by the wrist button ends here: the driver rests (state 3), or nothing came for <see cref="SwingSettleTimeoutMs"/>.
    /// </summary>
    private void UpdateSwingBlock()
    {
        if (!swingMode) return;
        bool dashboard = DashboardVisibleNow();
        if (dashboard) ClearSwingInput();
        if (!SwingNow || space is null || !SwingDriverOk)
        {
            if (swingSettling) EndSwingSettle();
            else (swingWritten, swingNeedsArm) = (null, true);
            return;
        }
        long now = AppClock.Ms;
        bool reopened = swingWritten is not null && rotationDriver.Generation != swingGeneration;
        if (swingSettling)
        {
            var settled = rotationDriver.ReadSwing();
            if (swingNeedsArm || reopened || settled.AckEpoch == swingEpoch && settled.State is 0 or 3 || now - swingSettleStartedAt >= SwingSettleTimeoutMs)
            {
                EndSwingSettle();
                return;
            }
        }
        if (reopened) // the open cleared the block: the driver homes, then the arm
        {
            WaitForSwingHome();
            (swingWritten, swingNeedsArm) = (null, true);
        }
        if (!swingNeedsArm && swingArm.PivotCm != swingPivotCm) TakeBackSwing();
        if (!swingNeedsArm && rotationDriver.ReadSwing() is { State: 0 } read && read.AckEpoch == swingEpoch) swingNeedsArm = true;
        bool arming = swingNeedsArm;
        if (arming && !ArmSwing()) return;
        rotationDriver.KeepDriverOffset(overCancel: arming); // command 2 before the block: a new epoch over command 0 or a hold does not swing
        UpdateSwingKick(now, dashboard);
        float rope = swingArm.Rope;
        bool brake = swingBraking && !swingSettling;
        var block = new RotationDriver.SwingBlock(swingEpoch, swingSettling, dashboard, swingArm.Pivot, swingArm.Axis, Swing.Omega2(rope), Swing.Drag,
            brake ? Swing.BrakeRate(rope, swingBrakePercent) : 0, 0, Swing.Zone(rope), // no constant friction: it would hold the swing tilted
            swingPushCount, Swing.PushRate(rope, swingBoostPercent), swingHomeCount);
        bool changed = swingWritten is not { } written || !written.Equals(block);
        if (changed || now - swingWrittenAt > SwingResendMs && rotationDriver.ReadSwing().AckEpoch != swingEpoch)
        {
            if (rotationDriver.SetSwing(block)) (swingWritten, swingWrittenAt) = (block, now);
            else swingNeedsArm = true; // refused (a garbage head or offset put the pivot too far out): the next tick arms again from fresh data
        }
    }

    /// <summary>
    /// A new swing from where the head is now: the pivot straight above the unmoved head, over the real floor, and the axis across the look (Direction from Center: across the play space's front-back line, as the
    /// starting calibration has it). Waits (false) for the driver to have seen a Reset or SET, for the homing of a swing just taken back, for a tracked head, for a consistent offset and for a direction.
    /// </summary>
    private bool ArmSwing()
    {
        if (!rotationDriver.ResetSeen || rotationDriver.TurnSetPending || rotationDriver.Holding || SwingHeadHoming) return false;
        if (!HeadSourceAvailable || SeenHeadPose() is not { Tracked: true } head) return false;
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent) return false;
        var up = PlaySpaceUp();
        var undo = Quaternion.Conjugate(rotation);
        var look = Vector3.Transform(head.Matrix.Forward, undo);
        var origin = (space!.StartingCalibration ?? space.CurrentCalibration()).Origin;
        var found = swingFromCenter ? Swing.CenterAxis(up, origin.Forward, look) : Swing.Axis(up, look, Vector3.Transform(head.Matrix.Rotate(Vector3.UnitY), undo));
        if (found is not { } axis) return false;
        var (pivot, length) = Swing.Pivot(UnmovedHead(head.Matrix.Position, translation, rotation), up, origin.Position, swingPivotCm / 100f);
        swingArm = (pivot, axis, length, swingPivotCm);
        swingUp = up;
        swingEpoch = swingEpoch is <= 0 or >= int.MaxValue - 1 ? 1 : swingEpoch + 1;
        swingGeneration = rotationDriver.Generation;
        (swingWritten, swingNeedsArm) = (null, false);
        rotationDriver.StopBand(); // band and swing must never run together
        return true;
    }

    /// <summary>The 3D rope (docs/Freeze-Swing-Design.md 3.4). Reached every tick, also with Swing off: that hides it.</summary>
    private void UpdateSwingRope()
    {
        if (vr is not { } headset) return;
        Visual("Swing rope", () => headset.ShowSwingRope(SwingRopeShown(headset.FrameSeconds), InterfaceStyle.Accent));
    }

    /// <summary>
    /// The rope's lines and the eye in standing coordinates: <see cref="SwingRopeNow"/> put through the driver's offset (which holds the swing's angle), led by <paramref name="frameSeconds"/> of the swing's speed so it
    /// does not trail. Null = hidden.
    /// </summary>
    internal ((Vector3 From, Vector3 To)[] Lines, Vector3 Eye)? SwingRopeShown(float frameSeconds)
    {
        if (SwingRopeNow is not { } swing || space is null || !HeadSourceAvailable) return null;
        var read = rotationDriver.ReadSwing();
        var lines = Swing.Rope(swing.Pivot, swing.Axis, PlaySpaceUp(), swing.Rope, read.AckEpoch == swingEpoch ? read.Rate * frameSeconds : 0);
        var (translation, rotation) = rotationDriver.ReadOffset();
        var origin = space.CurrentCalibration().Origin;
        Vector3 Standing(Vector3 seen) => origin.Unrotate(seen - origin.Position);
        Vector3 Offset(Vector3 raw) => Standing(Vector3.Transform(raw, rotation) + translation);
        for (int i = 0; i < lines.Length; i++) lines[i] = (Offset(lines[i].From), Offset(lines[i].To));
        return (lines, Standing(SeenHeadPose().Matrix.Position));
    }

    /// <summary>
    /// The controllers while Swing is on (UpdateInput, in place of everything Action and Reset do): Reset held is the foot brake, two presses within <see cref="Swing.DoublePressMs"/> go back to the low point (the second one,
    /// still held, does not brake), and a Boost press is one push, unless Kick to push is on (a Boost held from before the start or across the dashboard is no press, nor is one right after the wrist's select was held: they share a button). Nothing while settling.
    /// </summary>
    private void SwingInput(DigitalAction reset, bool boost, bool wristSelect, long now)
    {
        if (swingSettling)
        {
            ClearSwingInput();
            return;
        }
        if (!reset.Held) (swingBraking, swingResetSwallowed) = (false, false);
        else
        {
            if (reset.JustPressed)
            {
                if (swingResetPressedAt is long first && now - first <= Swing.DoublePressMs)
                {
                    swingHomeCount++;
                    (swingResetSwallowed, swingResetPressedAt) = (true, null);
                    ready = status = "Back at the swing's low point.";
                }
                else swingResetPressedAt = now;
            }
            swingBraking = !swingResetSwallowed;
        }
        // Primed by a tick with neither held: a trigger that clicked the wrist menu reads as Boost once the laser leaves it.
        if (boost && swingBoostPrimed && !swingKick) swingPushCount++; // with Kick to push on only a kick pushes
        swingBoostPrimed = !boost && !wristSelect;
    }

    /// <summary>
    /// The wrist's Swing button while it swings: true = the gimmick stays on until the driver has eased back to the low point. False = switch off now: it is not armed yet, it already hangs at rest, or this is the second press.
    /// </summary>
    private bool BeginSwingSettle()
    {
        if (swingSettling || !SwingArmed) return false;
        var swing = rotationDriver.ReadSwing();
        if (swing.AckEpoch != swingEpoch || swing.State is 0 or 3) return false;
        if (MathF.Abs(swing.Rate) < SwingRestRad && MathF.Abs(MathF.IEEERemainder(swing.Angle, MathF.Tau)) < SwingRestRad) return false;
        (swingSettling, swingSettleStartedAt) = (true, AppClock.Ms);
        ClearSwingInput();
        ready = status = "Swing is coming to rest.";
        return true;
    }

    private void EndSwingSettle()
    {
        SetGimmick(Gimmicks.All[Gimmicks.SwingPage], false);
        RefreshPanel();
    }

    /// <summary>The gimmick's stop hook, also used by a mode choice: idempotent. Epoch 0: the driver puts the offset back to the swing's low point.</summary>
    internal void StopSwing()
    {
        swingMode = swingSettling = false;
        ClearSwingInput();
        TakeBackSwing();
    }

    /// <summary>Disconnect (and the Debug page's Clear play space): the block is taken back; the flag stays on and arms again, except while settling (that ends at once).</summary>
    private void DisconnectSwing()
    {
        if (swingSettling && !closing) EndSwingSettle();
        ClearSwingInput();
        TakeBackSwing();
    }

    /// <summary>Every "-" and "+" action of the Swing page (hold repeat and the triple-press reset treat them as steppers).</summary>
    internal static bool IsSwingStep(DashboardAction action) => action is
        DashboardAction.SwingPivotDown or DashboardAction.SwingPivotUp or DashboardAction.SwingBoostDown or DashboardAction.SwingBoostUp or
        DashboardAction.SwingBrakeDown or DashboardAction.SwingBrakeUp;

    /// <summary>One press of a Swing stepper: the pivot height by 10 cm, the Boost strength by 10 %, the brake strength by 5 %.</summary>
    private void StepSwingSetting(DashboardAction action)
    {
        switch (action)
        {
            case DashboardAction.SwingPivotDown: swingPivotCm = Math.Max(AppSettings.MinSwingPivotCm, swingPivotCm - AppSettings.SwingPivotStepCm); break;
            case DashboardAction.SwingPivotUp: swingPivotCm = Math.Min(AppSettings.MaxSwingPivotCm, swingPivotCm + AppSettings.SwingPivotStepCm); break;
            case DashboardAction.SwingBoostDown: swingBoostPercent = Math.Max(AppSettings.MinSwingBoostPercent, swingBoostPercent - AppSettings.SwingBoostStepPercent); break;
            case DashboardAction.SwingBoostUp: swingBoostPercent = Math.Min(AppSettings.MaxSwingBoostPercent, swingBoostPercent + AppSettings.SwingBoostStepPercent); break;
            case DashboardAction.SwingBrakeDown: swingBrakePercent = Math.Max(0, swingBrakePercent - AppSettings.SwingBrakeStepPercent); break;
            case DashboardAction.SwingBrakeUp: swingBrakePercent = Math.Min(AppSettings.MaxSwingBrakePercent, swingBrakePercent + AppSettings.SwingBrakeStepPercent); break;
        }
    }
}
