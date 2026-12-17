// Main window: Snap Roll (the wrist Roll buttons turn the driver's offset about a pivot): settings fields, press and refusals, axis and pivot, the per-tick step, cancel, test seams.
using System.Numerics;

internal sealed partial class MainWindow
{
    private DragPivot snapRollPivot = DragPivot.Headset;
    private SnapRollDirection snapRollDirection;
    private bool snapRollInstant;
    /// <summary>Absolute switch: a roll's axis comes from the play space's own directions (the starting calibration: front, back, left, right), not from where the head looks; the pivot is still the Rotation point. Each press keeps the state it was made with.</summary>
    private bool snapRollAbsolute;
    /// <summary>Offset down (cm): how far below the headset the rotation point is (0 = at the headset, -1 = Floor). Read when a roll starts; only used with the Headset as Rotation point.</summary>
    private int snapRollOffsetCm = AppSettings.DefaultSnapRollOffsetCm;
    /// <summary>The raw-frame point of the roll SnapRollBegin just read (the Offset down point, else null = the pivot device); UpdateSnapRoll hands it to the driver.</summary>
    private Vector3? snapRollPoint;
    private int snapRollMs = AppSettings.DefaultSnapRollMs;
    private int snapRollDelayMs = AppSettings.DefaultSnapRollDelayMs;
    /// <summary>What the running roll started with, for a join (same pivot setting and Offset down; the point is the raw point it was written with).</summary>
    private DragPivot snapRollRunPivot;
    private int snapRollRunOffsetCm;
    private Vector3? snapRollRunPoint;
    private readonly SnapRoller snapRoller = new(Environment.TickCount);
    private string? snapRollRefusal;
    private int snapRollGeneration;
    /// <summary>A running roll goes on while the driver is not Ready (a stalled display frame): the driver eases it on its own clock. It is dropped after this long without a Ready driver.</summary>
    internal const int SnapRollNotReadyGraceMs = 1500;
    private long snapRollNotReadySince = -1;

    /// <summary>
    /// Why a Roll press does nothing (null = it may roll). A press is allowed in every mode, during a glide, while Idle Bobbing runs, with the dashboard open and while a Circle / Sweep pattern runs.
    /// Refused: no (updated) driver, a gimmick is still turning back or a gimmick level is folding, Smooth Reset flies, Action is held (drag, flight, hold, aim) or a Custom pattern plays.
    /// (A gimmick that is on greys the buttons: the press does nothing at all, see HandleAction.)
    /// </summary>
    internal static string? SnapRollRefusal(bool driverReady, bool driverSupportsTurn, bool gimmickBusy, bool gimmickLevelling, bool smoothResetFlying, bool actionRunning, bool customPlaying, bool driverHasView = false, bool offsetInUse = false, bool driverSupportsPoint = true) =>
        !driverReady ? (driverHasView ? "Can't roll: the headset's driver is not sending frames." : "Snap Roll needs the SteamVR driver (install it in Settings, then restart SteamVR).") :
        !driverSupportsTurn ? "Snap Roll needs the updated driver. Restart SteamVR." :
        offsetInUse && !driverSupportsPoint ? "The offset needs the updated driver. Restart SteamVR." :
        gimmickBusy || gimmickLevelling ? "Wait until the space is turned back." :
        smoothResetFlying ? "Wait until the flight back has landed." :
        actionRunning ? "Release Action to roll." :
        customPlaying ? "Stop the pattern to roll." : null;

    /// <summary>The Offset down point is in use: the Headset is the Rotation point and the offset is not 0 (a controller or tracker pivot ignores the offset).</summary>
    private bool SnapRollOffsetInUse => snapRollPivot == DragPivot.Headset && snapRollOffsetCm != 0;

    private string? SnapRollRefusalNow() => SnapRollRefusal(rotationDriver.Ready, rotationDriver.SupportsTurn,
        australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null, DriverLevelling && levelFold, SmoothResetRunning,
        drag.HasValue || flyStarted != 0 || rotationDriver.Holding || gesture.InProgress, customPlayback is not null, rotationDriver.SupportsTurn, SnapRollOffsetInUse, rotationDriver.SupportsTurnPoint);

    /// <summary>One step of the Offset down stepper: Floor (-1), 0, 1 ... 300 cm. Down from 0 gives Floor, Down from Floor stays, Up from Floor gives 0, Up stops at 300.</summary>
    internal static int StepSnapRollOffset(int cm, bool up) =>
        cm < 0 ? (up ? 0 : AppSettings.SnapRollOffsetFloor) : up ? Math.Min(cm + 1, AppSettings.MaxSnapRollOffsetCm) : cm == 0 ? AppSettings.SnapRollOffsetFloor : cm - 1;

    /// <summary>A saved Offset down value as the window takes it: below 0 is Floor, above 300 is 300.</summary>
    internal static int ClampSnapRollOffset(int cm) => cm < 0 ? AppSettings.SnapRollOffsetFloor : Math.Min(cm, AppSettings.MaxSnapRollOffsetCm);

    /// <summary>A wrist Roll button ("+" = RollForward, "-" = RollBack): queues that roll in the direction and with the delay set now (a full queue ignores the press; a queued press keeps its direction and delay). Presses add up; each roll reads its axis and pivot when it starts (see <see cref="SnapRoller"/>).</summary>
    private void SnapRollPress(DashboardAction action)
    {
        if (space is null || !HeadSourceAvailable) return;
        bool absolute = snapRollAbsolute; // the press keeps the Absolute state it was made with, like its direction and delay
        if (SnapRollRefusalNow() is { } refusal)
        {
            ready = status = refusal;
            return;
        }
        // Can the first roll start now (head, driver offset and pivot readable)? Else say why and queue nothing. A running roll's queue is read again when each roll starts.
        if (!snapRoller.Busy && SnapRollBegin(snapRollDirection, absolute) is null)
        {
            ready = status = snapRollRefusal ?? "Can't roll now.";
            return;
        }
        if (!snapRoller.Roll(action switch
        {
            DashboardAction.WristRollForward45 => SnapRoller.Radians(45, true),
            DashboardAction.WristRollBack45 => SnapRoller.Radians(45, false),
            DashboardAction.WristRollForward90 => SnapRoller.Radians(90, true),
            _ => SnapRoller.Radians(90, false)
        }, snapRollDirection, AppClock.Ms, snapRollDelayMs, absolute)) return; // the delay set now is the one this press keeps
        EndUprightForRoll(); // the roll takes a running Upright turn over (its replay writes would undo the roll)
    }

    /// <summary>
    /// Every tick (before the dashboard branch, so a roll goes on with the dashboard open): starts the next queued roll and follows the running one. The DRIVER eases the roll on its own clock; this only writes
    /// the block once per roll, reads the ack with the offset (one seqlock copy) and waits for three fresh headset publishes before the next roll reads its axis. Nothing here stops a glide, a bob or a flight.
    /// </summary>
    private void UpdateSnapRoll()
    {
        int generation = rotationDriver.Generation;
        if (generation != snapRollGeneration)
        {
            // The channel was opened again (a SteamVR restart): the driver knows nothing of a roll the app thinks is running.
            snapRollGeneration = generation;
            CancelSnapRoll();
            return;
        }
        if (!snapRoller.Busy) return;
        if (space is null || !HeadSourceAvailable || !rotationDriver.SupportsTurn)
        {
            CancelSnapRoll();
            ready = status = "Roll stopped. The driver is gone.";
            return;
        }
        if (!rotationDriver.Ready)
        {
            // A stalled display frame (a streamed headset): the driver keeps easing the roll, so only a driver that stays silent ends it.
            long now = AppClock.Ms;
            // A press that still waits for its delay has written nothing: the grace is for a roll the driver eases, or a due press that cannot start.
            if (!snapRoller.Running && !snapRoller.Settling && !snapRoller.Due(now))
            {
                snapRollNotReadySince = -1;
                return;
            }
            if (snapRollNotReadySince < 0) snapRollNotReadySince = now;
            else if (now - snapRollNotReadySince > SnapRollNotReadyGraceMs)
            {
                CancelSnapRoll();
                ready = status = "Roll stopped. The driver stopped answering.";
            }
            return;
        }
        snapRollNotReadySince = -1;
        var motion = rotationDriver.ReadMotion(out bool consistent);
        int publishes = (rotationDriver.PoseSequence & ~1) / 2;
        switch (snapRoller.Step(AppClock.Ms, publishes, consistent, motion.TurnAckEpoch, motion.TurnAckAngle, snapRollInstant ? 0 : snapRollMs, () => SnapRollBegin(snapRoller.BeginDirection, snapRoller.BeginAbsolute), out var start, SnapRollCanJoin()))
        {
            case SnapRollEvent.Started:
                (snapRollRunPivot, snapRollRunOffsetCm, snapRollRunPoint) = (snapRollPivot, snapRollOffsetCm, snapRollPoint);
                if (!rotationDriver.SetTurn(start.Epoch, start.Pivot, start.Axis, start.Angle, start.Seconds, snapRollPoint))
                {
                    CancelSnapRoll();
                    ready = status = "Can't roll: the driver did not take the roll.";
                }
                else if (DebugLog.Enabled)
                    DebugLog.Write("Snap Roll", $"Roll {start.Angle * 180 / MathF.PI:0} degrees ({start.Direction}) about {SnapRollAboutName()}, over {start.Seconds * 1000:0} ms, epoch {start.Epoch}");
                break;
            case SnapRollEvent.Joined:
                if (!rotationDriver.SetTurn(start.Epoch, start.Pivot, start.Axis, start.Angle, start.Seconds, snapRollRunPoint))
                {
                    CancelSnapRoll();
                    ready = status = "Can't roll: the driver did not take the roll.";
                }
                else if (DebugLog.Enabled)
                    DebugLog.Write("Snap Roll", $"Roll joined: now {start.Angle * 180 / MathF.PI:0} degrees ({start.Direction}) in total over {start.Seconds * 1000:0} ms, epoch {start.Epoch}");
                break;
            case SnapRollEvent.Refused:
                rotationDriver.StopTurn();
                ready = status = snapRollRefusal ?? "Can't roll now.";
                break;
            case SnapRollEvent.GaveUp:
                rotationDriver.StopTurn();
                ready = status = $"Roll stopped. The driver did not finish the roll about {SnapRollAboutName()}.";
                break;
        }
    }

    /// <summary>Waiting presses may join the running roll (they carry on without a stop): the driver does joins, the Rotation point and Offset down are the same as when the roll started, it is not Instant and a roll is allowed now. The roller checks the rest.</summary>
    private bool SnapRollCanJoin() =>
        snapRoller.Running && snapRoller.Queued > 0 && rotationDriver.SupportsTurnJoin && !snapRollInstant && snapRollPivot == snapRollRunPivot && snapRollOffsetCm == snapRollRunOffsetCm && SnapRollRefusalNow() is null;

    /// <summary>
    /// Drops the running roll and the queue and takes the block back from the driver (epoch 0: it applies nothing more and keeps what it has applied). Called explicitly and FIRST (before any other driver write or
    /// offset read) by Reset, Smooth Reset's start, the Upright turn's start, a gimmick's start, Disconnect, a real Action press (a drag, a hold, a flight, a Custom pattern) and a reopened channel;
    /// never from CancelAction / ClearActionState (they run on every mode change and every dashboard tick: a mode change does not cancel a roll). Idempotent.
    /// </summary>
    private void CancelSnapRoll()
    {
        snapRoller.Stop();
        rotationDriver.StopTurn();
        snapRollNotReadySince = -1;
    }

    /// <summary>The pivot (device index + 1, 0 = headset) and the raw-frame axis of the next roll as they are now, or null (with <see cref="snapRollRefusal"/> naming why) when the roll is refused now (<see cref="SnapRollRefusalNow"/>, checked again at every start) or the head, the offset or the pivot cannot be read.</summary>
    private (int Pivot, Vector3 Axis)? SnapRollBegin(SnapRollDirection direction, bool absolute = false)
    {
        // Time passes between the press and the start (the delay, a roll before it): what refused the press then refuses the start now.
        snapRollPoint = null;
        snapRollRefusal = SnapRollRefusalNow();
        if (snapRollRefusal is not null) return null;
        var head = SeenHeadPose();
        if (!head.Tracked)
        {
            snapRollRefusal = "Can't roll: the headset is not tracked.";
            return null;
        }
        // The driver's offset, from ONE consistent read, for the head's axes and the Offset down point (an Absolute roll without an offset needs neither).
        bool offsetInUse = SnapRollOffsetInUse;
        (Vector3 Translation, Quaternion Rotation) offset = (Vector3.Zero, Quaternion.Identity);
        if (!absolute || offsetInUse)
        {
            if (DriverOffsetForTest is { } fake) offset = fake;
            else
            {
                offset = rotationDriver.ReadOffset(out bool consistent);
                if (!consistent)
                {
                    snapRollRefusal = "Can't roll: the driver did not answer.";
                    return null;
                }
            }
        }
        Vector3 axis;
        if (absolute)
        {
            // The play space's own directions from the starting calibration (the one Reset and Smooth Reset go back to; the live one while nothing was moved): its Origin maps the play space's own coordinates
            // (standing space) to the tracking frame the driver turns in (the same frame PlaySpaceUp is used in), so right = Origin +X and forward = Origin's forward. The driver's offset and the calibration layer's moves since do not change that Origin.
            // Same SnapRoller.Axis as the head path, so "+" has the same meaning; where the roll turns about is still the Rotation point.
            var origin = (space!.StartingCalibration ?? space.CurrentCalibration()).Origin;
            if (SnapRoller.Axis(direction, origin.Rotate(Vector3.UnitX), origin.Forward, PlaySpaceUp()) is not { } playAxis)
            {
                snapRollRefusal = "Can't roll: the play space's direction can't be read.";
                return null;
            }
            axis = playAxis;
        }
        else
        {
            // The user's own axes: the seen head with the driver's offset taken off again (a roll about the body, whatever tilt the 3D drag or an earlier roll left), up from the calibration (the same up Upright uses).
            var undo = Quaternion.Conjugate(offset.Rotation);
            if (SnapRoller.Axis(direction, Vector3.Transform(head.Matrix.Rotate(Vector3.UnitX), undo), Vector3.Transform(head.Matrix.Forward, undo), PlaySpaceUp()) is not { } headAxis)
            {
                snapRollRefusal = "Can't roll: the headset's direction can't be read.";
                return null;
            }
            axis = headAxis;
        }
        var (pose, device) = SnapRollPivotPose(snapRollPivot, head);
        if (!pose.Tracked || !float.IsFinite(pose.Matrix.TX + pose.Matrix.TY + pose.Matrix.TZ) || snapRollPivot != DragPivot.Headset && device is 0 or >= 64)
        {
            snapRollRefusal = $"Can't roll: {SnapRollPivotName(snapRollPivot)} is not {(snapRollPivot >= DragPivot.FirstTracker ? "connected" : "tracked")}.";
            return null;
        }
        if (offsetInUse)
        {
            var point = SnapRollOffsetPoint(head, offset.Translation, offset.Rotation);
            if (!float.IsFinite(point.X + point.Y + point.Z))
            {
                snapRollRefusal = "Can't roll: the rotation point can't be read.";
                return null;
            }
            snapRollPoint = point;
        }
        return (snapRollPivot == DragPivot.Headset ? 0 : (int)device + 1, axis);
    }

    /// <summary>
    /// The Offset down point in the RAW tracking frame (the frame the driver's turn block wants): the seen head with the driver's offset taken off again (<see cref="UnmovedHead"/>: raw = Inverse(R) * (seen - T), the same
    /// convention DriverBounceFloor uses), then down along the real up (<see cref="PlaySpaceUp"/>, the up the roll axes use): N cm below it, or for Floor straight down onto the floor (the play space origin lies on the real floor;
    /// a head below it keeps the point at the head). Read when the roll starts and fixed in the raw frame for that roll.
    /// </summary>
    private Vector3 SnapRollOffsetPoint(TrackedPose head, Vector3 translation, Quaternion rotation)
    {
        var rawHead = UnmovedHead(head.Matrix.Position, translation, rotation);
        var up = PlaySpaceUp();
        if (snapRollOffsetCm >= 0) return rawHead - up * (snapRollOffsetCm / 100f);
        var origin = (space!.StartingCalibration ?? space.CurrentCalibration()).Origin;
        float floorHeight = Vector3.Dot(origin.Position, up);
        return rawHead - up * MathF.Max(0, Vector3.Dot(rawHead, up) - floorHeight);
    }

    /// <summary>How a stop text names what the roll turned about: the Rotation point.</summary>
    private string SnapRollAboutName() => SnapRollPivotName(snapRollPivot);

    /// <summary>The pose of the roll's pivot as the apps see it, and its device index (a tracker that is not connected, or a hand with no controller, gives an untracked pose).</summary>
    private (TrackedPose Pose, uint Device) SnapRollPivotPose(DragPivot pivot, TrackedPose head)
    {
        if (pivot == DragPivot.Headset) return (head, 0);
        if (SnapRollPivotForTest is { } fake) return fake(pivot);
        if (vr is null) return default;
        if (pivot >= DragPivot.FirstTracker && (int)(pivot - DragPivot.FirstTracker) >= vr.ConnectedTrackers().Length) return default;
        uint index = vr.RotationPivotIndex(pivot);
        return (vr.RawDevicePose(index), index);
    }

    /// <summary>How a refusal names the pivot.</summary>
    internal static string SnapRollPivotName(DragPivot pivot) => pivot switch
    {
        DragPivot.Headset => "the headset",
        DragPivot.LeftController => "the left controller",
        DragPivot.RightController => "the right controller",
        _ => $"tracker {pivot - DragPivot.FirstTracker + 1}"
    };

    /// <summary>Self-test hook: the pose and device index of a controller / tracker pivot without SteamVR (the headset comes from <see cref="HeadPoseForTest"/>).</summary>
    internal Func<DragPivot, (TrackedPose Pose, uint Device)>? SnapRollPivotForTest;
    internal void SetSnapRollDirectionForTest(SnapRollDirection direction) => snapRollDirection = direction;
    internal SnapRollDirection SnapRollDirectionNow => snapRollDirection;
    internal SnapRoller SnapRollerForTest => snapRoller;
    internal void UpdateSnapRollForTest() => UpdateSnapRoll();
    internal string? SnapRollRefusalTextForTest => snapRollRefusal;
}
