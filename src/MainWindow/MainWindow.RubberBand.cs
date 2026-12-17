// Main window: Rubber Band gimmick (anchors you where you are; a drag with Action is let go and a spring in the driver pulls you back): the mode flag, the ten saved settings, load, the stepper helpers, CannotStart,
// the driver glue (start / stop, arming, the band block writes every tick, the re-send rule) and the Action routing (the driver's hold, the release into the band, the idle bob while the band rests).
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Rubber Band is switched on (not saved, like the other gimmicks).</summary>
    private bool rubberBandMode;
    // The ten settings of the Rubber Band page (see AppSettings.RubberBand*).
    private int rubberBandSpringiness = AppSettings.DefaultRubberBandSpringiness, rubberBandStrength = AppSettings.DefaultRubberBandStrength;
    private int rubberBandResistance = AppSettings.DefaultRubberBandResistance, rubberBandTurnResistance = AppSettings.DefaultRubberBandTurnResistance, rubberBandGravity = AppSettings.DefaultRubberBandGravity;
    private bool rubberBandFloor = AppSettings.DefaultRubberBandFloor, rubberBand3D = AppSettings.DefaultRubberBand3D, rubberBandReturnRotation = AppSettings.DefaultRubberBandReturnRotation;
    private int rubberBandDragSteps = AppSettings.DefaultRubberBandDragSteps;
    private decimal rubberBandAcceleration = AppSettings.DefaultRubberBandAcceleration;

    private void LoadRubberBand(AppSettings saved)
    {
        rubberBandSpringiness = AppSettings.ClampRubberBandSpringiness(saved.RubberBandSpringiness);
        rubberBandStrength = AppSettings.ClampRubberBandStrength(saved.RubberBandStrength);
        rubberBandResistance = Math.Clamp(saved.RubberBandResistance, 0, AppSettings.MaxRubberBandPercent);
        rubberBandTurnResistance = Math.Clamp(saved.RubberBandTurnResistance, 0, AppSettings.MaxRubberBandPercent);
        rubberBandGravity = Math.Clamp(saved.RubberBandGravity, 0, AppSettings.MaxRubberBandPercent);
        rubberBandFloor = saved.RubberBandFloor;
        rubberBandDragSteps = Math.Clamp(saved.RubberBandDragSteps, AppSettings.MinRubberBandDragSteps, AppSettings.MaxRubberBandDragSteps);
        rubberBandAcceleration = Math.Clamp(saved.RubberBandAcceleration, 0m, AppSettings.MaxRubberBandAcceleration);
        rubberBand3D = saved.RubberBand3D;
        rubberBandReturnRotation = saved.RubberBandReturnRotation;
    }

    internal bool RubberBandSwitchedOn => rubberBandMode;

    /// <summary>Why Rubber Band cannot start, or null: it needs the SteamVR driver, and one that has the band block (an older driver is refused).</summary>
    internal string? RubberBandCannotStart =>
        !(driverReadyForTests ?? rotationDriver.Ready) ? NoDriverText
        : !(driverReadyForTests ?? rotationDriver.SupportsBand) ? OldDriverText
        : null;
    private const string NoDriverText = "Rubber Band needs the SteamVR driver.";
    private const string OldDriverText = "Rubber Band needs the updated driver. Restart SteamVR.";
    /// <summary>The "needs the driver" text is on screen (shown by RubberBandInput): when the driver is fine again the gimmick's on text comes back.</summary>
    private bool rubberBandDriverTextShown;

    // The band block as the driver has it: the arm (epoch, floor limit, driver generation), what was last written and when.
    private int rubberBandEpoch; // never 0
    private float rubberBandFloorLimit;
    private int rubberBandGeneration;
    private bool rubberBandNeedsArm = true;
    /// <summary>The band block as written (SetBand's words): a changed block is written again with the same epoch. Paused = the SteamVR dashboard is open (the band stands still).</summary>
    private readonly record struct BandBlock(int Epoch, bool Rotate, bool Floor, float Omega, float Damping, float Gravity, Vector3 Axis, float Limit, float TurnDamping, bool KeepTurn, bool FreeTurn, bool Paused);
    private BandBlock? rubberBandWritten;
    private long rubberBandWrittenAt;
    /// <summary>The driver forgets a band block when this app's heartbeat lapsed (and then accepts only a changed sequence): a block the driver has not acked for this long is written again, with the same epoch.</summary>
    private const int RubberBandResendMs = 500;

    /// <summary>
    /// Smooth Reset flies while Rubber Band is on: the band is suspended (UpdateRubberBand writes no block, no re-send and no KeepOffsetForBand). The block stays in the channel until the driver has acked the hand-over (its capture takes the
    /// band's motion and the band yields to it); then the app takes it back once (<see cref="rubberBandBlockTaken"/>). A landing arms the band at the start (ResetPlaySpace); a flight that is stopped or dropped leaves it to arm where the user is.
    /// </summary>
    private bool rubberBandSuspended, rubberBandBlockTaken;

    private void SuspendRubberBand() => (rubberBandSuspended, rubberBandBlockTaken) = (true, false);

    /// <summary>The band block goes (epoch 0), once per suspension: after the hand-over ack, or at the start when nothing is handed over.</summary>
    private void TakeBackRubberBand()
    {
        if (!rubberBandSuspended || rubberBandBlockTaken) return;
        rubberBandBlockTaken = true;
        rotationDriver.StopBand();
    }

    /// <summary>The suspension ends (the flight landed, was stopped or dropped): the next tick arms the band with a new epoch, where the user is, with a newly captured floor limit.</summary>
    private void ResumeRubberBand()
    {
        if (!rubberBandSuspended) return;
        (rubberBandSuspended, rubberBandBlockTaken) = (false, false);
        (rubberBandWritten, rubberBandNeedsArm) = (null, true);
    }

    /// <summary>
    /// The band runs: the gimmick is on, no flip gimmick is still turning back and the driver's level is over. Until then Action does nothing and no block is written (the arm waits).
    /// </summary>
    internal bool RubberBandNow => rubberBandMode &&
        !(australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null) && !DriverLevelling;

    /// <summary>The driver can carry the band: ready (or assumed so) and it has the band block.</summary>
    private bool RubberBandDriverOk => (driverReadyForTests ?? rotationDriver.Ready) && rotationDriver.SupportsBand;

    /// <summary>
    /// The gimmick's start hook (SetGimmick runs the rest: a tilted offset is turned upright first, see BeginBandUpright, and the band arms again when that is over). SetGimmick's CancelAction has already stopped a glide
    /// (command below 0 is 3 by now); the epoch and the floor limit are captured now (the tick writes the block and keeps the offset).
    /// </summary>
    internal void StartRubberBand()
    {
        rubberBandMode = true;
        (rubberBandSuspended, rubberBandBlockTaken) = (false, false);
        rubberBandDriverTextShown = false;
        rubberBandWritten = null;
        rubberBandNeedsArm = true;
        if (space is not null) ArmRubberBand();
    }

    /// <summary>
    /// Anchors here, now: a new epoch (the driver takes the offset it has as the anchor when it sees it) and the floor limit, captured ONCE per arm so the idle bob on the calibration layer never moves the floor.
    /// The limit is the lowest the head may sink, as a displacement of the driver's offset along up: the raised floor's height less what the calibration layer already lifted.
    /// </summary>
    private void ArmRubberBand()
    {
        rubberBandEpoch = rubberBandEpoch is <= 0 or >= int.MaxValue - 1 ? 1 : rubberBandEpoch + 1;
        rubberBandFloorLimit = FloorRaiseNow - (space?.Offset.Y ?? 0);
        rubberBandGeneration = rotationDriver.Generation;
        rubberBandWritten = null;
        rubberBandNeedsArm = false;
    }

    /// <summary>
    /// Every tick (also with the dashboard open): the band block follows the settings. Not running, or no driver that carries it: nothing is written and what was written is forgotten (a later start or a new driver arms again).
    /// A changed setting is written with the SAME epoch (no new anchor). The driver forgets a block when this app's heartbeat lapsed: no ack for 500 ms after the last write means the same block is written again, never a new epoch.
    /// Then, while no hold runs, a left-over glide or a Reset's command 0 becomes "keep the offset" (a Reset first has to be seen by the driver).
    /// </summary>
    private void UpdateRubberBand()
    {
        if (!rubberBandMode || rubberBandSuspended) return; // suspended: a Smooth Reset flies (nothing is written, nothing is sent again)
        if (!RubberBandNow)
        {
            (rubberBandWritten, rubberBandNeedsArm) = (null, true);
            return;
        }
        if (space is null || !RubberBandDriverOk)
        {
            rubberBandWritten = null;
            return;
        }
        if (rubberBandNeedsArm || rotationDriver.Generation != rubberBandGeneration) ArmRubberBand();
        long now = AppClock.Ms;
        var turn = RubberBand.Turn(rubberBand3D, rubberBandReturnRotation, rubberBandSpringiness, rubberBandStrength, rubberBandTurnResistance);
        var block = new BandBlock(rubberBandEpoch, rubberBand3D, rubberBandFloor, (float)RubberBand.Omega(rubberBandStrength),
            (float)RubberBand.Damping(rubberBandSpringiness, rubberBandStrength, rubberBandResistance), (float)RubberBand.GravityMs2(rubberBandGravity), PlaySpaceUp(), rubberBandFloorLimit,
            (float)turn.TurnDamping, turn.KeepTurn, turn.FreeTurn, DashboardVisibleNow());
        bool changed = rubberBandWritten is not { } written || !written.Equals(block);
        if (changed || now - rubberBandWrittenAt > RubberBandResendMs && rotationDriver.ReadBand().AckEpoch != rubberBandEpoch)
        {
            if (rotationDriver.SetBand(block.Epoch, block.Rotate, block.Floor, block.Omega, block.Damping, block.Gravity, block.Axis, block.Limit, block.TurnDamping, block.KeepTurn, block.FreeTurn, block.Paused))
                (rubberBandWritten, rubberBandWrittenAt) = (block, now);
        }
        rotationDriver.KeepOffsetForBand();
    }

    /// <summary>
    /// The SteamVR dashboard opened (TickCore's dashboard branch, before CancelAction): a drag that is still held is let go where it is. The block's pause flag is already written, so the band stands still;
    /// without this CancelAction's StopMotion would write command 3 and the driver would put the offset back where the hold began.
    /// </summary>
    private void ReleaseRubberBandForDashboard()
    {
        if (rubberBandMode && !rubberBandSuspended && rotationDriver.Holding) rotationDriver.ReleaseToBand();
    }

    /// <summary>The gimmick's stop hook, also used by a mode choice: self-contained and idempotent. The flag goes off, a hold lets go into the band, then the band is taken back (the offset stays where it is: a dead stop).</summary>
    internal void StopRubberBand()
    {
        rubberBandMode = false;
        (rubberBandSuspended, rubberBandBlockTaken) = (false, false);
        rubberBandDriverTextShown = false;
        (rubberBandWritten, rubberBandNeedsArm) = (null, true);
        if (rotationDriver.Holding) rotationDriver.ReleaseToBand();
        rotationDriver.StopBand();
    }

    /// <summary>Disconnect: the band is taken back and what was written is forgotten. The flag stays on (like Direct Walk's); it arms again with a new epoch after a reconnect.</summary>
    private void DisconnectRubberBand()
    {
        (rubberBandWritten, rubberBandNeedsArm) = (null, true);
        rotationDriver.StopBand();
    }

    /// <summary>The driver holds the controller of <paramref name="origin"/> with the gimmick's own drag multiplier and acceleration strength (brake 100: nothing glides, the band takes the motion). The self-tests stand in for the headset's controller lookup.</summary>
    private void HoldRubberBand(ulong origin)
    {
        var (device, pivot) = HoldDevicesForTest?.Invoke(origin) ?? (vr!.ControllerIndex(origin), vr.RotationPivotIndex(rotationPivot));
        rotationDriver.Hold(device, rubberBandDragSteps, (int)(4 * rubberBandAcceleration), pivot, 100);
    }
    internal Func<ulong, (uint Device, uint Pivot)>? HoldDevicesForTest;

    /// <summary>
    /// Action while Rubber Band is on (UpdateInput, right after the gesture): never the app's own drag. Still arming: nothing. No driver that carries the band: a hold is dropped and the text says why.
    /// Held: the driver holds the controller (a new press while the band pulls grabs at once). Let go: the driver takes the motion into the band. Idle: the bob waits until the band rests
    /// (requireStill reads the driver's offset) and then moves only the calibration layer.
    /// </summary>
    private void RubberBandInput(ulong origin, bool release, long now)
    {
        if (!RubberBandNow)
        {
            IdleBobDelta(false, now);
            return;
        }
        if (!RubberBandDriverOk)
        {
            if (rotationDriver.Holding) CancelAction();
            ready = status = RubberBandCannotStart ?? NoDriverText; // (null only when a test assumes the driver ready)
            rubberBandDriverTextShown = true;
            IdleBobDelta(false, now);
            return;
        }
        if (rubberBandDriverTextShown)
        {
            rubberBandDriverTextShown = false;
            ready = status = Gimmicks.All[Gimmicks.RubberBandPage].OnText; // the driver is back: the text of switching it on
        }
        if (origin != 0 && !release)
        {
            if (!rotationDriver.Holding)
            {
                // A press right after a Reset waits until the driver has seen the Reset's command 0: a hold written over it would lose the Reset (the press is taken on a later tick, like Smooth Reset's).
                if (rotationDriver.Command == 0 && !rotationDriver.ResetSeen)
                {
                    IdleBobDelta(false, now);
                    return;
                }
                HoldRubberBand(origin);
            }
            status = "Rubber Band drag active.";
            IdleBobDelta(false, now);
            return;
        }
        if (release || rotationDriver.Holding)
        {
            bool wasHolding = rotationDriver.Holding;
            rotationDriver.ReleaseToBand();
            if (wasHolding) status = "Released. The band pulls you back.";
            IdleBobDelta(false, now);
            return;
        }
        // requireStill is only tested when a bob run starts: a setting changed on the desktop makes the band move while the bob runs, so the driver's own state is asked every tick too (3 = at rest).
        float bob = IdleBobDelta(BobbingNow && rotationDriver.ReadBand().State == 3, now, requireStill: true, path: BobPath.None);
        if (bob != 0) space!.Drag(space.CurrentCalibration(), UpAxis * bob);
    }

    /// <summary>Every "-" and "+" action of the Rubber Band page (hold repeat and the triple-press reset treat them as steppers).</summary>
    internal static bool IsRubberBandStep(DashboardAction action) => action is
        DashboardAction.RubberBandSpringinessDown or DashboardAction.RubberBandSpringinessUp or DashboardAction.RubberBandStrengthDown or DashboardAction.RubberBandStrengthUp or
        DashboardAction.RubberBandResistanceDown or DashboardAction.RubberBandResistanceUp or DashboardAction.RubberBandTurnResistanceDown or DashboardAction.RubberBandTurnResistanceUp or
        DashboardAction.RubberBandGravityDown or DashboardAction.RubberBandGravityUp or
        DashboardAction.RubberBandDragDown or DashboardAction.RubberBandDragUp or DashboardAction.RubberBandAccelerationDown or DashboardAction.RubberBandAccelerationUp;

    /// <summary>One press of a Rubber Band stepper: Springiness and Band strength on their ladder (by 1 up to 10 and from 90, by 5 between), Movement resistance, Rotation resistance and Gravity like Space Drag's rows, the multiplier by a quarter, the acceleration by .25.</summary>
    private void StepRubberBand(DashboardAction action)
    {
        switch (action)
        {
            case DashboardAction.RubberBandSpringinessDown: rubberBandSpringiness = AppSettings.StepRubberBandSpringiness(rubberBandSpringiness, false); break;
            case DashboardAction.RubberBandSpringinessUp: rubberBandSpringiness = AppSettings.StepRubberBandSpringiness(rubberBandSpringiness, true); break;
            case DashboardAction.RubberBandStrengthDown: rubberBandStrength = AppSettings.StepRubberBandStrength(rubberBandStrength, false); break;
            case DashboardAction.RubberBandStrengthUp: rubberBandStrength = AppSettings.StepRubberBandStrength(rubberBandStrength, true); break;
            case DashboardAction.RubberBandResistanceDown: rubberBandResistance = ResistanceStep(rubberBandResistance, false); break;
            case DashboardAction.RubberBandResistanceUp: rubberBandResistance = ResistanceStep(rubberBandResistance, true); break;
            case DashboardAction.RubberBandTurnResistanceDown: rubberBandTurnResistance = ResistanceStep(rubberBandTurnResistance, false); break;
            case DashboardAction.RubberBandTurnResistanceUp: rubberBandTurnResistance = ResistanceStep(rubberBandTurnResistance, true); break;
            case DashboardAction.RubberBandGravityDown: rubberBandGravity = PercentStep(rubberBandGravity, false, 5, 0, AppSettings.MaxRubberBandPercent); break;
            case DashboardAction.RubberBandGravityUp: rubberBandGravity = PercentStep(rubberBandGravity, true, 5, 0, AppSettings.MaxRubberBandPercent); break;
            case DashboardAction.RubberBandDragDown: rubberBandDragSteps = Math.Max(AppSettings.MinRubberBandDragSteps, rubberBandDragSteps - 1); break;
            case DashboardAction.RubberBandDragUp: rubberBandDragSteps = Math.Min(AppSettings.MaxRubberBandDragSteps, rubberBandDragSteps + 1); break;
            case DashboardAction.RubberBandAccelerationDown: rubberBandAcceleration = Math.Max(0m, rubberBandAcceleration - .25m); break;
            case DashboardAction.RubberBandAccelerationUp: rubberBandAcceleration = Math.Min(AppSettings.MaxRubberBandAcceleration, rubberBandAcceleration + .25m); break;
        }
    }

    /// <summary>The triple press on a Rubber Band stepper's value: that setting goes back to a fresh install's value (<paramref name="stepper"/> is its "-" action).</summary>
    private void ResetRubberBandStepper(DashboardAction stepper)
    {
        switch (stepper)
        {
            case DashboardAction.RubberBandSpringinessDown: rubberBandSpringiness = AppSettings.DefaultRubberBandSpringiness; break;
            case DashboardAction.RubberBandStrengthDown: rubberBandStrength = AppSettings.DefaultRubberBandStrength; break;
            case DashboardAction.RubberBandResistanceDown: rubberBandResistance = AppSettings.DefaultRubberBandResistance; break;
            case DashboardAction.RubberBandTurnResistanceDown: rubberBandTurnResistance = AppSettings.DefaultRubberBandTurnResistance; break;
            case DashboardAction.RubberBandGravityDown: rubberBandGravity = AppSettings.DefaultRubberBandGravity; break;
            case DashboardAction.RubberBandDragDown: rubberBandDragSteps = AppSettings.DefaultRubberBandDragSteps; break;
            case DashboardAction.RubberBandAccelerationDown: rubberBandAcceleration = AppSettings.DefaultRubberBandAcceleration; break;
        }
    }
}
