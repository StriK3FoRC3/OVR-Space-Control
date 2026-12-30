// Main window: levelling the driver's 3D Space Drag offset (tilt and lift) into the play space when a gimmick turns on.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>A tilt under this (half a degree) needs no turn, a lift under <see cref="LevelLiftM"/> needs no fold.</summary>
    internal const float LevelTiltRad = .5f * MathF.PI / 180f;
    internal const float LevelLiftM = .002f;
    private const int LevelClearMs = 250;

    /// <summary>How long the wrist's Upright button takes to turn the tilt upright.</summary>
    internal const int UprightTurnMs = 300;
    /// <summary>An Upright turn that is still not done this long after its planned end (the head stayed untracked) is dropped.</summary>
    internal const int UprightGiveUpMs = 1000;

    private bool levelActive, levelClearing;
    /// <summary>True for a gimmick's level (folds into the play space and clears the driver at the end), false for the wrist's Upright turn (the driver keeps its offset).</summary>
    private bool levelFold = true;
    /// <summary>An Upright turn has just ended: the next tick lets a fall that its stop cancelled start again.</summary>
    private bool uprightResume;
    private Quaternion levelFrom = Quaternion.Identity, levelTo = Quaternion.Identity;
    private long levelStart, levelClearStart;
    private int levelMs;
    /// <summary>An Upright turn that stopped a roll waits until the driver's pose counter is this far past the value at the stop (two fresh publishes), or until <see cref="levelWaitUntil"/>.</summary>
    private int? levelWaitSeq;
    private long levelWaitUntil;
    private const int UprightPublishWaitMs = 500;
    /// <summary>A gimmick's level asked for while the driver still homes a swing just taken back: it starts (with this duration) once that offset is published.</summary>
    private int? levelAfterSwingMs;

    /// <summary>True from a gimmick's start until the driver's tilt is turned upright, folded into the play space and cleared; the gimmick's own start waits for it.</summary>
    internal bool DriverLevelling => levelActive || levelClearing || levelAfterSwingMs is not null;

    /// <summary>The rotation's turn about <paramref name="up"/> (its twist, tilt dropped); identity when there is none to keep.</summary>
    internal static Quaternion UprightPart(Vector3 up, Quaternion rotation)
    {
        var around = new Quaternion(up * Vector3.Dot(new Vector3(rotation.X, rotation.Y, rotation.Z), up), rotation.W);
        return around.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(around);
    }

    /// <summary>Above this tilt (150 degrees) the twist of <see cref="UprightPart"/> is ill-conditioned (two forward Snap Rolls with the head yawed a few degrees between them leave a twist of about 170 degrees): <see cref="UprightTarget"/> picks the heading from the user's own axes instead.</summary>
    internal const float LevelHeadingTiltRad = 150f * MathF.PI / 180f;

    /// <summary>
    /// The level rotation Upright and a gimmick's level turn to: <see cref="UprightPart"/> for a tilt up to 150 degrees. Above that it is the turn about <paramref name="up"/> that keeps the horizontal direction of the user's own
    /// right or forward axis (the raw head <c>conj(rotation) * seenHead</c>, made horizontal, then seen through the offset; it must stay mostly horizontal there): the one the tilt leaves in place, i.e. the one that needs the
    /// smaller turn (upside down after two forward rolls the right axis stays put and the forward axis flips, after a sideways half turn it is the other way round), so the user ends facing the way they faced before.
    /// </summary>
    internal static Quaternion UprightTarget(Vector3 up, Quaternion rotation, Quaternion seenHead)
    {
        if (TiltAngle(up, rotation) <= LevelHeadingTiltRad) return UprightPart(up, rotation);
        var rawHead = Quaternion.Normalize(Quaternion.Conjugate(rotation) * seenHead);
        float? best = null;
        foreach (var local in new[] { Vector3.UnitX, -Vector3.UnitZ })
        {
            Vector3 raw = Vector3.Transform(local, rawHead);
            raw -= up * Vector3.Dot(raw, up);
            if (!(raw.Length() > 1e-3f)) continue;
            Vector3 seen = Vector3.Transform(raw, rotation);
            Vector3 flat = seen - up * Vector3.Dot(seen, up);
            if (!(flat.Length() > 1e-3f)) continue;
            if (flat.Length() / seen.Length() < .5f) continue; // an axis that the tilt stands on its end tells nothing about the heading
            float yaw = MathF.Atan2(Vector3.Dot(up, Vector3.Cross(raw, flat)), Vector3.Dot(raw, flat));
            if (best is not { } chosen || MathF.Abs(yaw) < MathF.Abs(chosen)) best = yaw;
        }
        return best is { } pick ? Quaternion.CreateFromAxisAngle(up, pick) : UprightPart(up, rotation);
    }

    /// <summary>How far (radians) the rotation tips <paramref name="up"/> away from itself.</summary>
    internal static float TiltAngle(Vector3 up, Quaternion rotation) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(up, Vector3.Transform(up, rotation)), -1f, 1f));

    /// <summary>
    /// What to hand <see cref="RotationDriver.SetReplayOrientation"/> so the driver's rotation becomes <paramref name="wanted"/> (the driver sets it to target times the inverse of the raw head
    /// orientation, and the head the apps see is the driver's rotation times the raw one).
    /// </summary>
    internal static Quaternion LevelTarget(Quaternion wanted, Quaternion currentOffsetRotation, Quaternion seenHeadOrientation) =>
        Quaternion.Normalize(wanted * Quaternion.Conjugate(currentOffsetRotation) * seenHeadOrientation);

    /// <summary>
    /// The driver's offset with the tilt taken out: only its turn about <paramref name="up"/> is kept. With the head the apps see (<paramref name="seenHead"/>) the translation is corrected
    /// so that head stays where it is; without one the translation is left as it is. <paramref name="uprightRotation"/> is the level rotation to end with (a turn about <paramref name="up"/>, e.g. the level's
    /// target when it ran in 0 ms); null = <see cref="UprightPart"/> of <paramref name="rotation"/>.
    /// </summary>
    internal static (Vector3 Translation, Quaternion Rotation) UprightOffset(Vector3 up, Vector3 translation, Quaternion rotation, Vector3? seenHead, Quaternion? uprightRotation = null)
    {
        var upright = uprightRotation ?? UprightPart(up, rotation);
        if (seenHead is not Vector3 head) return (translation, upright);
        Vector3 unmoved = UnmovedHead(head, translation, rotation);
        return (head - Vector3.Transform(unmoved, upright), upright);
    }

    /// <summary>
    /// The offset has a tilt, or a lift (height along <paramref name="up"/>) beyond what Flight Mode added (<paramref name="flightOffset"/>). Pure flight and a level offset with no lift
    /// stay where they are.
    /// </summary>
    internal static bool NeedsLevel(Vector3 up, Vector3 translation, Quaternion rotation, Vector3 flightOffset) =>
        TiltAngle(up, rotation) > LevelTiltRad || MathF.Abs(Vector3.Dot(up, translation - flightOffset)) > LevelLiftM;

    /// <summary>The eased turn from <paramref name="from"/> to <paramref name="to"/> after <paramref name="elapsedMs"/> of <paramref name="durationMs"/> (smoothstep; done at once for no duration).</summary>
    internal static Quaternion EasedTurn(Quaternion from, Quaternion to, long elapsedMs, int durationMs)
    {
        float progress = durationMs <= 0 ? 1 : Math.Clamp(elapsedMs / (float)durationMs, 0, 1);
        return progress >= 1 ? to : Quaternion.Slerp(from, to, progress * progress * (3 - 2 * progress));
    }

    /// <summary>Why the Upright button does nothing (null = it may turn): an action is running, a pattern or smooth move is running, a gimmick is still turning back, or there is no tilt to take out.</summary>
    internal static string? UprightRefusal(bool actionRunning, bool patternRunning, bool gimmickBusy, float tiltRad) =>
        actionRunning ? "Release Action to turn upright." :
        patternRunning ? "Stop the pattern to turn upright." :
        gimmickBusy ? "Wait until the space is turned back." :
        tiltRad <= LevelTiltRad ? "Already upright." : null;

    /// <summary>The level paths need a head pose source: SteamVR, or the self-test seam (HeadPoseForTest).</summary>
    private bool HeadSourceAvailable => HeadPoseForTest is not null || vr is not null;

    private TrackedPose SeenHeadPose() => HeadPoseForTest is { } fake ? fake() : vr!.RawHeadPose();

    /// <summary><see cref="UprightTarget"/> with the head the apps see now (without a tracked head only the twist rule is possible).</summary>
    private Quaternion UprightTargetNow(Vector3 up, Quaternion rotation) =>
        TiltAngle(up, rotation) > LevelHeadingTiltRad && HeadSourceAvailable && SeenHeadPose() is { Tracked: true } head
            ? UprightTarget(up, rotation, FlightSteering.Orientation(head.Matrix)) : UprightPart(up, rotation);

    /// <summary>The Upright turn began while hovering (Idle Bobbing): its CancelAction forgets the hover, so the fall waits for it (as after the SteamVR dashboard).</summary>
    private bool uprightHovering;

    /// <summary>What the tick the SteamVR dashboard opens remembers as hovering: the hover now, or the one an Upright turn in progress took over.</summary>
    internal bool DashboardHoverCapture => hoverTick != 0 || uprightHovering;

    /// <summary>Every tick the SteamVR dashboard is visible: remembers the hover on the tick it opens, and drops a running Upright turn (the user presses Upright again; the hover memory handles the fall). A gimmick level is left alone.</summary>
    private void DashboardTakesOverUpright()
    {
        if (!dashboardWasVisible) dashboardHovering = DashboardHoverCapture;
        if (levelActive && !levelFold && !rubberBandMode) // Rubber Band's own turn upright goes on (the band waits for it)
        {
            levelActive = false;
            levelFold = true;
        }
        uprightResume = uprightHovering = false;
    }

    /// <summary>The wrist's Upright button: turns the driver's tilt upright about the head over <see cref="UprightTurnMs"/>, keeping the yaw. Nothing is folded and the driver is not cleared.</summary>
    private void BeginUprightTurn()
    {
        if (space is null || !HeadSourceAvailable) return;
        if (!rotationDriver.Ready)
        {
            ready = status = "Upright needs the SteamVR driver.";
            return;
        }
        if (SeenHeadPose() is not { Tracked: true })
        {
            ready = status = "Headset tracking is lost.";
            return;
        }
        var (_, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent)
        {
            ready = status = "Upright stopped. The driver did not answer.";
            return;
        }
        Vector3 up = PlaySpaceUp();
        float tilt = TiltAngle(up, rotation);
        bool rolling = snapRoller.Busy && !snapRoller.Waiting; // a roll that has hardly begun leaves no tilt yet: the press is meant to stop it, so the tilt does not refuse it. A press that only waits for its delay has written nothing: no stale publishes to wait for, the tilt rule stays
        bool gimmickBusy = australian.Active || spiderman.Active || space.Flip is not null || DriverLevelling;
        bool patternRunning = pattern is not null || customPlayback is not null || normalTransition.HasValue;
        if (UprightRefusal(drag.HasValue || flyStarted != 0 || rotationDriver.Holding, patternRunning, gimmickBusy, rolling ? float.MaxValue : tilt) is { } refusal)
        {
            ready = status = refusal;
            return;
        }
        CancelSnapRoll(); // before CancelAction and before the offset is used again: a roll must not turn the offset under the Upright turn
        uprightHovering = uprightHovering || hoverTick != 0;
        CancelAction();
        StartUprightLevel(rotation, up, UprightTurnMs, rolling);
        ready = status = "Turning upright.";
        if (DebugLog.Enabled) DebugLog.Write("Upright", $"Turning the driver offset upright: tilt {tilt * 180 / MathF.PI:0.0} degrees, over {levelMs} ms");
    }

    /// <summary>The start both Upright turns share (the wrist's button and Rubber Band's switching on): the eased turn from <paramref name="rotation"/> to the upright rotation over <paramref name="durationMs"/>; nothing is folded and the driver is not cleared.</summary>
    private void StartUprightLevel(Quaternion rotation, Vector3 up, int durationMs, bool rolling)
    {
        levelFrom = rotation;
        levelTo = UprightTargetNow(up, rotation);
        levelStart = AppClock.Ms;
        levelMs = durationMs;
        levelLastStep = false;
        levelFold = false;
        levelActive = true;
        levelClearing = false;
        // The driver publishes its offset only on headset poses but steps a roll on every device pose: after the stop the first read lags by the steps since the last publish, so the turn
        // starts from the first read after fresh publishes (StepDriverLevel).
        levelWaitSeq = rolling ? rotationDriver.PoseSequence : null;
        levelWaitUntil = levelStart + UprightPublishWaitMs;
    }

    /// <summary>How long Rubber Band's turn upright takes when it is switched on with a tilt (like Direct Walk's level).</summary>
    internal const int BandUprightMs = 1000;

    /// <summary>An Upright turn (the wrist's button, Rubber Band's) is over once the offset reads back with less tilt than this (0.1 degrees) after its last step, or this long (ms) after its planned end.</summary>
    private const float UprightRestRad = .1f * MathF.PI / 180f;
    internal const int UprightRestMs = 500;
    /// <summary>The last step (fully upright) of the Upright turn has been written at least once.</summary>
    private bool levelLastStep;

    /// <summary>Rubber Band's turn upright is running: no band is written yet, the SteamVR dashboard does not drop it and its CancelAction leaves the driver's command alone.</summary>
    private bool BandUprightRunning => rubberBandMode && levelActive && !levelFold;

    /// <summary>
    /// Rubber Band has just been switched on (SetGimmick, after CancelAction): a running Upright turn is replaced from where it is. If the offset is tilted (or a Snap Roll was turning: <paramref name="rolling"/>), the head tracked and the driver
    /// answers, it turns upright about the head over <see cref="BandUprightMs"/>; the band arms when that is over (<see cref="RubberBandNow"/> waits). Otherwise nothing is started and the band arms at once where the offset is.
    /// </summary>
    private void BeginBandUpright(bool rolling)
    {
        rolling |= !levelFold && levelWaitSeq is not null; // a running Upright turn that still waits for fresh publishes after a roll
        CancelDriverLevel();
        if (space is null || !HeadSourceAvailable || !rotationDriver.Ready || SeenHeadPose() is not { Tracked: true }) return;
        var (_, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent) return;
        Vector3 up = PlaySpaceUp();
        float tilt = TiltAngle(up, rotation);
        if (!rolling && tilt <= LevelTiltRad) return;
        StartUprightLevel(rotation, up, BandUprightMs, rolling);
        if (DebugLog.Enabled) DebugLog.Write("Gimmick", $"Rubber Band turns the driver offset upright first: tilt {tilt * 180 / MathF.PI:0.0} degrees, over {levelMs} ms");
    }

    private Vector3 PlaySpaceUp() => Vector3.Normalize(space!.CurrentCalibration().Origin.Rotate(Vector3.UnitY));

    /// <summary>
    /// A gimmick has just turned on: if the driver's offset has tilt or drag lift, turns it upright about the head over <paramref name="durationMs"/> (eased), then folds what is left (turn and
    /// height) into the play space and clears the driver's offset (<see cref="StepDriverLevel"/>). Nothing to do for a level offset without lift, or without a driver.
    /// </summary>
    private void BeginDriverLevel(int durationMs)
    {
        // A gimmick wins over a running Upright turn (the level below starts from wherever it is, or the driver keeps that tilt as it always did).
        if (!levelFold) levelActive = false;
        levelWaitSeq = null;
        levelFold = true;
        uprightHovering = false;
        levelAfterSwingMs = null;
        if (space is null || !HeadSourceAvailable || !rotationDriver.Ready) return;
        if (SwingHoming) // the offset still has the swing's tilt in it
        {
            levelAfterSwingMs = durationMs;
            return;
        }
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent) return;
        Vector3 up = PlaySpaceUp();
        if (!NeedsLevel(up, translation, rotation, rotationDriver.ReadFlightOffset())) return;
        float tilt = TiltAngle(up, rotation);
        levelFrom = rotation;
        levelTo = UprightTargetNow(up, rotation);
        levelStart = AppClock.Ms;
        levelMs = tilt > LevelTiltRad ? Math.Max(0, durationMs) : 0;
        levelActive = true;
        levelClearing = false;
        if (DebugLog.Enabled)
            DebugLog.Write("Gimmick", $"Levelling the driver offset: tilt {tilt * 180 / MathF.PI:0.0} degrees, lift {Vector3.Dot(up, translation - rotationDriver.ReadFlightOffset()):0.00} m, over {levelMs} ms");
    }

    /// <summary>An Upright turn that still cannot step this long after its planned end gives up; the remembered hover / fall is still handled once.</summary>
    private void GiveUpUpright(long now, string message)
    {
        if (levelFold || now - levelStart <= levelMs + UprightGiveUpMs) return;
        levelActive = false;
        levelFold = true;
        uprightResume = true;
        ready = status = message;
    }

    /// <summary>A Snap Roll press ends a running Upright turn the way a give-up does (not <see cref="CancelDriverLevel"/>: the remembered hover / fall still comes back); a gimmick's level is never touched (the roll is refused then).</summary>
    private void EndUprightForRoll()
    {
        if (!levelActive || levelFold) return;
        levelActive = false;
        levelFold = true;
        uprightResume = true;
    }

    /// <summary>The level in progress is dropped; the driver keeps the offset it has.</summary>
    private void CancelDriverLevel()
    {
        levelActive = levelClearing = uprightResume = uprightHovering = false;
        levelFold = true;
        levelAfterSwingMs = null;
    }

    /// <summary>
    /// Every tick. Turns the driver's rotation toward upright by absolute time (a lost step does no harm), waiting while the head is untracked (the turn is pivoted on it). At the end the
    /// upright rest is folded into the play space and the driver cleared; the gimmick may start once the driver's offset and flight offset read as cleared (or after a short wait).
    /// </summary>
    private void StepDriverLevel(long now)
    {
        if (uprightResume && !levelActive)
        {
            // The Upright turn is over and its write has gone out: a fall that the stop cancelled (above the floor with gravity) starts again, as after the SteamVR dashboard.
            uprightResume = false;
            // The hover from before the turn counts, as the dashboard keeps it (CancelAction cleared hoverTick when the turn began).
            bool hovering = uprightHovering || hoverTick != 0;
            uprightHovering = false;
            // An action the user started since then is in charge: no resume.
            bool actionStarted = drag.HasValue || flyStarted != 0 || rotationDriver.Holding;
            if (!actionStarted && space is not null && rotationDriver.Ready) TryResumeFall(now, hovering, ResumeFallHeight(space));
        }
        if (levelAfterSwingMs is int afterSwing)
        {
            if (SwingHoming) return;
            BeginDriverLevel(afterSwing);
        }
        if (!levelActive && !levelClearing) return;
        if (space is null || !HeadSourceAvailable || !rotationDriver.Ready)
        {
            CancelDriverLevel();
            return;
        }
        if (!levelFold && (rotationDriver.Holding || drag.HasValue || flyStarted != 0))
        {
            // The user started a drag or flight: their input wins, the turn is dropped (no resume: that action is in charge).
            levelActive = uprightResume = uprightHovering = false;
            levelFold = true;
            return;
        }
        if (levelClearing)
        {
            // The driver applies the reset on its next pose update: until the shared copy reads as cleared, a gimmick would start on the old height.
            var (left, kept) = rotationDriver.ReadOffset(out bool read);
            bool cleared = read && left.LengthSquared() < 1e-6f && MathF.Abs(Quaternion.Dot(kept, Quaternion.Identity)) > .999999f && rotationDriver.ReadFlightOffset().LengthSquared() < 1e-6f;
            if (cleared || now - levelClearStart >= LevelClearMs) levelClearing = false;
            return;
        }
        // An older gimmick may still be turning back: the head the apps see has its flip in it, so the turn starts once that is gone.
        if (space.Flip is not null)
        {
            levelStart = now;
            return;
        }
        if (SeenHeadPose() is not { Tracked: true } head)
        {
            // The head was lost for too long: the Upright turn gives up (the gimmick level keeps waiting).
            GiveUpUpright(now, "Upright stopped. Headset tracking was lost.");
            return;
        }
        if (levelWaitSeq is int waitSeq)
        {
            // After a stopped roll the offset the driver published may still lack its last steps: wait for two publishes (the counter moves by 2 per publish) before the turn starts from it.
            if (rotationDriver.PoseSequence - waitSeq < 4 && now < levelWaitUntil)
            {
                levelStart = now;
                return;
            }
            var (_, fresh) = rotationDriver.ReadOffset(out bool freshRead);
            if (!freshRead)
            {
                GiveUpUpright(now, "Upright stopped. The driver did not answer.");
                return;
            }
            levelWaitSeq = null;
            Vector3 freshUp = PlaySpaceUp();
            if (TiltAngle(freshUp, fresh) <= LevelTiltRad)
            {
                levelActive = false;
                levelFold = true;
                uprightResume = true;
                if (!rubberBandMode) ready = status = "Roll stopped.";
                return;
            }
            levelFrom = fresh;
            levelTo = UprightTargetNow(freshUp, fresh);
            levelStart = now;
        }
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent)
        {
            GiveUpUpright(now, "Upright stopped. The driver did not answer.");
            return;
        }
        Vector3 up = PlaySpaceUp();
        bool running = levelMs > 0 && now - levelStart < levelMs;
        if (running)
        {
            rotationDriver.SetReplayOrientation(LevelTarget(EasedTurn(levelFrom, levelTo, now - levelStart, levelMs), rotation, FlightSteering.Orientation(head.Matrix)));
            return;
        }
        if (!levelFold)
        {
            // Upright: the exact upright rotation, the driver keeps its translation and yaw; nothing is folded or cleared.
            // The driver takes this step on its next headset pose and keeps the head looking the way it was seen here, so a head that turns meanwhile leaves a small tilt (and the band can be read on another device's pose before it).
            // That tilt would stay (Rubber Band would anchor on it): the turn goes on until the offset reads back upright, at most UprightRestMs longer.
            if (now - levelStart < levelMs + UprightRestMs)
            {
                if (!levelLastStep || TiltAngle(up, rotation) > UprightRestRad)
                {
                    levelLastStep = true;
                    rotationDriver.SetReplayOrientation(LevelTarget(levelTo, rotation, FlightSteering.Orientation(head.Matrix)));
                    return;
                }
            }
            else rotationDriver.SetReplayOrientation(LevelTarget(levelTo, rotation, FlightSteering.Orientation(head.Matrix)));
            levelActive = false;
            levelFold = true;
            uprightResume = true;
            return;
        }
        var (foldTranslation, foldRotation) = UprightOffset(up, translation, rotation, head.Matrix.Position, levelMs == 0 ? levelTo : null); // a level that ran in 0 ms never eased to its target (above 150 degrees that is the heading rule)
        levelActive = false;
        levelClearing = true;
        levelClearStart = now;
        ReleaseBob(stop: true);
        rotationDriver.Reset();
        space.FoldFlip(new SpaceFlip(foldTranslation, foldRotation));
        if (DebugLog.Enabled)
            DebugLog.Write("Gimmick", $"Driver offset folded into the play space (height {Vector3.Dot(up, foldTranslation):0.00} m)");
    }
}
