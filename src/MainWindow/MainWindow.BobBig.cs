// Main window: Idle Bobbing with a big intensity: the amplitude in use that eases to the setting, where a new run starts, and who may carry the bob.
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Above this amplitude (cm) a run remembers where the bob left the user; smaller bobs behave as they always did.</summary>
    internal const float BigBobCm = 20f;
    private const float BobAmplitudeSeconds = .5f, BobAmplitudeCmPerSecond = 200f;

    // The amplitude in use (cm; below 0 = none yet) moves to the setting, so lowering the intensity at the top brings the user down. bobKnown: bobAxis, bobLeftHeight and bobBaseHeight
    // (heights along the rising axis of the user's displacement) tell where the last bob step left the user and where the wave is 0.
    private float bobAmplitude = -1f;
    private bool bobKnown;
    private Vector3 bobAxis;
    private float bobLeftHeight, bobBaseHeight;

    /// <summary>The larger of the amplitude in use and the setting (cm): what a rule about speed or size must be safe for.</summary>
    private float BobWorstCm => MathF.Max(bobAmplitude, bobbingIntensity);

    /// <summary>Whether the driver may carry the bob the settings make (see <see cref="BobServo.DriverMayCarry"/>).</summary>
    private bool BobDriverMayCarry => BobServo.DriverMayCarry(BobWorstCm / 100f, bobbingTimeTenths / 10f);

    /// <summary>The amplitude moves to the setting: exponential (0.5 s) but at most 2 m/s, on the soft-start-eased time of the tick.</summary>
    private void EaseBobAmplitude(float easedSeconds)
    {
        float missing = bobbingIntensity - bobAmplitude;
        float move = missing * (1 - MathF.Exp(-easedSeconds / BobAmplitudeSeconds)), cap = BobAmplitudeCmPerSecond * easedSeconds;
        bobAmplitude += Math.Clamp(move, -cap, cap);
        if (MathF.Abs(bobbingIntensity - bobAmplitude) < .01f) bobAmplitude = bobbingIntensity;
    }

    /// <summary>The user's displacement along <paramref name="axis"/>: the play space's offset plus the driver's part (the head's move, so a turn about the head counts as none; Freeze's share left out).</summary>
    private float BobHeight(Vector3 axis)
    {
        var origin = space!.CurrentCalibration().Origin;
        var (translation, rotation) = DriverOffsetForTest ?? rotationDriver.ReadUnfrozenOffset(); // crouching while Freeze pins the height is no movement of the user
        Vector3 driverPart = HeadSourceAvailable && SeenHeadPose() is { Tracked: true } head
            ? head.Matrix.Position - UnmovedHead(head.Matrix.Position, translation, rotation) : translation;
        return Vector3.Dot(axis, space.Offset + origin.Unrotate(driverPart));
    }

    /// <summary>
    /// A new run of a big bob: if something else moved the user since the bob left them (or nothing is remembered, or the up changed) the wave starts here at phase 0; if not, the base stays
    /// and the phase is the one whose wave height matches the real height above it, so a driver lag at the stop heals itself and stop / start never ratchets.
    /// </summary>
    private void StartBigBobRun()
    {
        Vector3 axis = UpAxis * Up;
        float height = BobHeight(axis);
        if (!bobKnown || Vector3.Dot(axis, bobAxis) < .99f || MathF.Abs(height - bobLeftHeight) > MathF.Max(.2f, bobAmplitude / 800f))
        {
            hoverPhase = 0;
            bobAmplitude = bobbingIntensity;
            bobKnown = false;
            return;
        }
        hoverPhase = FlightSteering.HoverPhaseAt(height - bobBaseHeight, bobAmplitude, hoverPhase >= 2f);
    }

    /// <summary>After a bob step of a big bob: where the step leaves the user (the real height now plus the step, which is not applied yet) and, for a bob not known yet, where the wave is 0.</summary>
    private void RememberBobStep(float previousWave, float wave)
    {
        Vector3 axis = UpAxis * Up;
        float height = BobHeight(axis);
        if (!bobKnown) bobBaseHeight = height - previousWave;
        bobKnown = true;
        bobAxis = axis;
        bobLeftHeight = height + wave;
    }

    /// <summary>A Reset or any other jump of the user forgets the bob's place: the next big run starts at phase 0 where the user is.</summary>
    private void ForgetBobPlace() => bobKnown = false;

    /// <summary>Self-test hooks: the amplitude in use (cm), the remembered place, and a phase set from outside (the amplitude then follows the setting at once).</summary>
    internal float BobAmplitudeForTest => bobAmplitude;
    internal (bool Known, float Base, float Left) BobPlaceForTest => (bobKnown, bobBaseHeight, bobLeftHeight);
    internal void SetBobSettingsForTest(int intensityCm, int timeTenths) => (bobbingIntensity, bobbingTimeTenths) = (intensityCm, timeTenths);
    /// <summary>Self-test hook: one idle bob step as the paths take it: 0 when the driver carries it, else the height change the caller applies.</summary>
    internal float IdleBobStepForTest(BobPath path, long now) => IdleBobDelta(true, now, false, path);
}
