// Main window: levelling the driver's 3D Space Drag offset (tilt and lift) into the play space when a gimmick turns on.
using System.Numerics;

internal sealed partial class MainWindow : Form
{
    /// <summary>A tilt under this (half a degree) needs no turn, a lift under <see cref="LevelLiftM"/> needs no fold.</summary>
    internal const float LevelTiltRad = .5f * MathF.PI / 180f;
    internal const float LevelLiftM = .002f;
    private const int LevelClearMs = 250;

    private bool levelActive, levelClearing;
    private Quaternion levelFrom = Quaternion.Identity, levelTo = Quaternion.Identity;
    private long levelStart, levelClearStart;
    private int levelMs;

    /// <summary>True from a gimmick's start until the driver's tilt is turned upright, folded into the play space and cleared; the gimmick's own start waits for it.</summary>
    internal bool DriverLevelling => levelActive || levelClearing;

    /// <summary>The rotation's turn about <paramref name="up"/> (its twist, tilt dropped); identity when there is none to keep.</summary>
    internal static Quaternion UprightPart(Vector3 up, Quaternion rotation)
    {
        var around = new Quaternion(up * Vector3.Dot(new Vector3(rotation.X, rotation.Y, rotation.Z), up), rotation.W);
        return around.LengthSquared() < 1e-12f ? Quaternion.Identity : Quaternion.Normalize(around);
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
    /// so that head stays where it is; without one the translation is left as it is.
    /// </summary>
    internal static (Vector3 Translation, Quaternion Rotation) UprightOffset(Vector3 up, Vector3 translation, Quaternion rotation, Vector3? seenHead)
    {
        var upright = UprightPart(up, rotation);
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

    private Vector3 PlaySpaceUp() => Vector3.Normalize(space!.CurrentCalibration().Origin.Rotate(Vector3.UnitY));

    /// <summary>
    /// A gimmick has just turned on: if the driver's offset has tilt or drag lift, turns it upright about the head over <paramref name="durationMs"/> (eased), then folds what is left (turn and
    /// height) into the play space and clears the driver's offset (<see cref="StepDriverLevel"/>). Nothing to do for a level offset without lift, or without a driver.
    /// </summary>
    private void BeginDriverLevel(int durationMs)
    {
        if (space is null || vr is null || !rotationDriver.Ready) return;
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent) return;
        Vector3 up = PlaySpaceUp();
        if (!NeedsLevel(up, translation, rotation, rotationDriver.ReadFlightOffset())) return;
        float tilt = TiltAngle(up, rotation);
        levelFrom = rotation;
        levelTo = UprightPart(up, rotation);
        levelStart = AppClock.Ms;
        levelMs = tilt > LevelTiltRad ? Math.Max(0, durationMs) : 0;
        levelActive = true;
        levelClearing = false;
        if (DebugLog.Enabled)
            DebugLog.Write("Gimmick", $"Levelling the driver offset: tilt {tilt * 180 / MathF.PI:0.0} degrees, lift {Vector3.Dot(up, translation - rotationDriver.ReadFlightOffset()):0.00} m, over {levelMs} ms");
    }

    /// <summary>The level in progress is dropped; the driver keeps the offset it has.</summary>
    private void CancelDriverLevel() => levelActive = levelClearing = false;

    /// <summary>
    /// Every tick. Turns the driver's rotation toward upright by absolute time (a lost step does no harm), waiting while the head is untracked (the turn is pivoted on it). At the end the
    /// upright rest is folded into the play space and the driver cleared; the gimmick may start once the driver's offset and flight offset read as cleared (or after a short wait).
    /// </summary>
    private void StepDriverLevel(long now)
    {
        if (!levelActive && !levelClearing) return;
        if (space is null || vr is null || !rotationDriver.Ready)
        {
            CancelDriverLevel();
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
        if (vr.RawHeadPose() is not { Tracked: true } head) return;
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        if (!consistent) return;
        Vector3 up = PlaySpaceUp();
        float progress = levelMs <= 0 ? 1 : Math.Clamp((now - levelStart) / (float)levelMs, 0, 1);
        if (progress < 1)
        {
            float eased = progress * progress * (3 - 2 * progress);
            rotationDriver.SetReplayOrientation(LevelTarget(Quaternion.Slerp(levelFrom, levelTo, eased), rotation, FlightSteering.Orientation(head.Matrix)));
            return;
        }
        var (foldTranslation, foldRotation) = UprightOffset(up, translation, rotation, head.Matrix.Position);
        levelActive = false;
        levelClearing = true;
        levelClearStart = now;
        rotationDriver.Reset();
        space.FoldFlip(new SpaceFlip(foldTranslation, foldRotation));
        if (DebugLog.Enabled)
            DebugLog.Write("Gimmick", $"Driver offset folded into the play space (height {Vector3.Dot(up, foldTranslation):0.00} m)");
    }
}
