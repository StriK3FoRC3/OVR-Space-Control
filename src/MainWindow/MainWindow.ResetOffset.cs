// Main window: Reset Offset (a saved pose Reset and Smooth Reset end at instead of the start): the four slots (heights, and with Advanced X, Z, yaw, pitch, roll) and the picked slot, the flip rule, the raised floor, the wrist Offset button (cycle, label), the page's stepper helpers.
using System.Numerics;

internal sealed partial class MainWindow
{
    // Four saved slots and the picked one (0 = none, 1..4). Picking moves nothing: only a Reset or a Smooth Reset goes there. Heights in cm (0 = that slot has no height); with Advanced on a slot also has X and Z in cm and yaw, pitch and roll in whole degrees.
    private readonly int[] resetOffsetCm = new int[AppSettings.ResetOffsetSlots];
    private readonly int[] resetOffsetXCm = new int[AppSettings.ResetOffsetSlots], resetOffsetZCm = new int[AppSettings.ResetOffsetSlots];
    private readonly int[] resetOffsetYawDeg = new int[AppSettings.ResetOffsetSlots], resetOffsetPitchDeg = new int[AppSettings.ResetOffsetSlots], resetOffsetRollDeg = new int[AppSettings.ResetOffsetSlots];
    private int resetOffsetSlot;
    /// <summary>Advanced is on: every slot counts with all six values. Off: only the height counts (the other values stay saved, unused).</summary>
    private bool resetOffsetAdvanced;
    /// <summary>Offset from: Headset (true) counts a Reset Offset from the head and where it looks at the Reset, Center (false) from the play space centre. One choice for all slots; it only counts while Advanced is on.</summary>
    private bool resetOffsetFromHeadset = AppSettings.DefaultResetOffsetFromHeadset;
    /// <summary>The slot (1..4) the Advanced page's rows edit. Page state, never saved; picking it does not pick the offset a Reset goes to.</summary>
    private int resetOffsetEdit = 1;
    /// <summary>The height (m) the last Reset really used (negative = below the start): the rest height of the app-side floors until the next Reset (0 at start, after a flip gimmick starts, on Disconnect).</summary>
    private float resetRaiseApplied;

    private void LoadResetOffset(AppSettings saved)
    {
        resetOffsetCm[0] = AppSettings.ClampResetOffsetCm(saved.ResetOffset1Cm);
        resetOffsetCm[1] = AppSettings.ClampResetOffsetCm(saved.ResetOffset2Cm);
        resetOffsetCm[2] = AppSettings.ClampResetOffsetCm(saved.ResetOffset3Cm);
        resetOffsetCm[3] = AppSettings.ClampResetOffsetCm(saved.ResetOffset4Cm);
        AppSettings.FixResetOffsetValues(saved.ResetOffsetXCm, AppSettings.MaxResetOffsetCm).CopyTo(resetOffsetXCm, 0);
        AppSettings.FixResetOffsetValues(saved.ResetOffsetZCm, AppSettings.MaxResetOffsetCm).CopyTo(resetOffsetZCm, 0);
        AppSettings.FixResetOffsetValues(saved.ResetOffsetYawDeg, AppSettings.MaxResetOffsetDegrees).CopyTo(resetOffsetYawDeg, 0);
        AppSettings.FixResetOffsetValues(saved.ResetOffsetPitchDeg, AppSettings.MaxResetOffsetDegrees).CopyTo(resetOffsetPitchDeg, 0);
        AppSettings.FixResetOffsetValues(saved.ResetOffsetRollDeg, AppSettings.MaxResetOffsetDegrees).CopyTo(resetOffsetRollDeg, 0);
        resetOffsetAdvanced = saved.ResetOffsetAdvanced;
        resetOffsetFromHeadset = saved.ResetOffsetFromHeadset;
        resetOffsetSlot = AppSettings.FixResetOffsetSlot(saved.ResetOffsetSlot, ResetOffsetIsSet);
    }

    /// <summary>The flip rule: Australian or Spiderman mode is switched on, active or settling (or the driver's flip is still set). The raise is 0 then and the wrist Offset button is greyed.</summary>
    internal bool ResetOffsetFlipOn => australianMode || spidermanMode || australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null;

    /// <summary>A slot counts as set when a value that counts is not 0: its height, and with Advanced on also X, Z, yaw, pitch and roll. <paramref name="index"/> is 0..3.</summary>
    private bool ResetOffsetIsSet(int index) => resetOffsetCm[index] != 0 ||
        resetOffsetAdvanced && (resetOffsetXCm[index] != 0 || resetOffsetZCm[index] != 0 || resetOffsetYawDeg[index] != 0 || resetOffsetPitchDeg[index] != 0 || resetOffsetRollDeg[index] != 0);

    /// <summary>The slot as a Reset pose (slot 1..4): with Advanced off only its height, else all six values.</summary>
    internal ResetPose ResetPoseOf(int slot) => !resetOffsetAdvanced
        ? ResetPose.OfHeight(resetOffsetCm[slot - 1] / 100f)
        : ResetPose.FromSlot(resetOffsetXCm[slot - 1], resetOffsetCm[slot - 1], resetOffsetZCm[slot - 1], resetOffsetYawDeg[slot - 1], resetOffsetPitchDeg[slot - 1], resetOffsetRollDeg[slot - 1]);

    /// <summary>The pose a Reset ends at now: the picked slot's, or none (no slot, a slot with nothing set, or a flip gimmick).</summary>
    internal ResetPose ResetOffsetPoseNow => resetOffsetSlot is >= 1 and <= AppSettings.ResetOffsetSlots && ResetOffsetIsSet(resetOffsetSlot - 1) && !ResetOffsetFlipOn
        ? ResetPoseOf(resetOffsetSlot) : ResetPose.None;

    /// <summary>The Reset Offset counts from the head (Offset from: Headset, with Advanced on).</summary>
    internal bool ResetFromHeadsetNow => resetOffsetAdvanced && resetOffsetFromHeadset;

    /// <summary>The headset in tracking space before the driver's offset, the way the driver's flight sees it: the seen pose with <paramref name="translation"/> and <paramref name="rotation"/> taken off (<see cref="UnmovedHead"/> for the position).</summary>
    internal static Matrix34 UnmovedHeadPose(Matrix34 seen, Vector3 translation, Quaternion rotation)
    {
        var inverse = Quaternion.Inverse(rotation);
        return Matrix34.FromBasis(Vector3.Transform(seen.Rotate(Vector3.UnitX), inverse), Vector3.Transform(seen.Rotate(Vector3.UnitY), inverse),
            Vector3.Transform(seen.Rotate(Vector3.UnitZ), inverse), UnmovedHead(seen.Position, translation, rotation));
    }

    /// <summary>
    /// <paramref name="pose"/> counted from the head as it is now (Offset from: Headset): the physical head, with the driver's offset taken off, becomes the pose's anchor. A pose with nothing but a height,
    /// no tracked head or no head source stays as it is (Center). Read before anything of the Reset cancels or writes: the driver's offset is still the one the head pose has in it.
    /// </summary>
    private ResetPose AnchoredNow(ResetPose pose)
    {
        if (pose.IsHeightOnly || !HeadSourceAvailable || SeenHeadPose() is not { Tracked: true } head) return pose;
        var (translation, rotation) = DriverOffsetNow();
        return pose.AnchoredAt(new ResetAnchor(UnmovedHeadPose(head.Matrix, translation, rotation)));
    }

    /// <summary>The height (m) a Reset ends at now: the picked pose's (negative = below the start), or 0.</summary>
    internal float ResetOffsetMetersNow => ResetOffsetPoseNow.Height;

    /// <summary>How far the app-side floors (the fall's rest height, Auto feet, the flight block's floor limit) are above the real floor (below it when negative): the last Reset's height, or 0 under a flip gimmick.</summary>
    private float FloorRaiseNow => ResetOffsetFlipOn ? 0 : resetRaiseApplied;

    /// <summary>The height above the rest height that TryResumeFall measures (after the dashboard closes or an Upright turn ends): the play space's height with the flight height, less the raised floor.</summary>
    private float ResumeFallHeight(PlaySpace play) => play.Offset.Y + FlightHeight - FloorRaiseNow;

    /// <summary>How many slots are set (by the rule of <see cref="ResetOffsetIsSet"/>).</summary>
    private int ResetOffsetSetCount => Enumerable.Range(0, AppSettings.ResetOffsetSlots).Count(ResetOffsetIsSet);

    /// <summary>The Offset button's text: "Offset", or "Offset N" (N = the slot, as on the page) while one is picked and more than one slot is set.</summary>
    internal string ResetOffsetLabel => resetOffsetSlot != 0 && ResetOffsetSetCount > 1 ? $"Offset {resetOffsetSlot}" : "Offset";

    /// <summary>The next picked slot after <paramref name="slot"/>: the next one with a height (not 0), or 0 (none) after the last. From none: the first one with a height, or 0 when no slot has one.</summary>
    internal static int NextResetOffsetSlot(int slot, IReadOnlyList<int> cm) => NextResetOffsetSlot(slot, index => cm[index] != 0);

    /// <summary>The next picked slot after <paramref name="slot"/> among the ones <paramref name="isSet"/> (a slot index 0..3) says are set, or 0 (none) after the last.</summary>
    internal static int NextResetOffsetSlot(int slot, Func<int, bool> isSet)
    {
        for (int next = Math.Max(slot, 0) + 1; next <= AppSettings.ResetOffsetSlots; next++)
            if (isSet(next - 1)) return next;
        return 0;
    }

    /// <summary>The wrist Offset button: none -> first set slot -> next such slot -> ... -> none. Nothing moves; the next Reset goes there.</summary>
    private void CycleResetOffset()
    {
        if (ResetOffsetFlipOn) return;
        int next = NextResetOffsetSlot(resetOffsetSlot, ResetOffsetIsSet);
        if (next == 0 && resetOffsetSlot == 0)
        {
            ready = status = "Set an offset on the Gimmicks page first.";
            return;
        }
        resetOffsetSlot = next;
        bool heightOnly = next != 0 && ResetPoseOf(next).IsHeightOnly;
        ready = status = next == 0 ? "Reset offset off."
            : !heightOnly ? $"Reset offset {next} on. Reset to go there."
            : ResetOffsetSetCount == 1 ? $"Reset offset on: {resetOffsetCm[next - 1]} cm. Reset to go there."
            : $"Reset offset {next}: {resetOffsetCm[next - 1]} cm. Reset to go there.";
    }

    /// <summary>The slot (1..4) of a page stepper action (either its "-" or its "+").</summary>
    internal static int ResetOffsetSlotOf(DashboardAction action) => (action - DashboardAction.ResetOffset1Down) / 2 + 1;

    /// <summary>A picked slot that has nothing set any more (the rule of <see cref="ResetOffsetIsSet"/>) is unpicked.</summary>
    private void UnpickEmptyResetOffset()
    {
        if (resetOffsetSlot != 0 && !ResetOffsetIsSet(resetOffsetSlot - 1)) resetOffsetSlot = 0;
    }

    /// <summary>Sets a slot's height (clamped -1000..1000); a picked slot that then has nothing set is unpicked.</summary>
    private void SetResetOffsetCm(int slot, int cm)
    {
        resetOffsetCm[slot - 1] = AppSettings.ClampResetOffsetCm(cm);
        UnpickEmptyResetOffset();
    }

    private void StepResetOffset(DashboardAction action)
    {
        int slot = ResetOffsetSlotOf(action);
        bool up = (action - DashboardAction.ResetOffset1Down) % 2 == 1;
        SetResetOffsetCm(slot, resetOffsetCm[slot - 1] + (up ? 1 : -1));
    }

    /// <summary>The Advanced switch: with it off only the heights count again, and a picked slot with nothing set then is unpicked.</summary>
    private void ToggleResetOffsetAdvanced()
    {
        resetOffsetAdvanced = !resetOffsetAdvanced;
        UnpickEmptyResetOffset();
    }

    private static bool IsResetOffsetCoordinate(DashboardAction action) => action >= DashboardAction.ResetOffsetXDown && action <= DashboardAction.ResetOffsetRollUp;

    /// <summary>The saved values and limit of an Advanced coordinate stepper (X, Z, Yaw, Pitch, Roll: its index in the actions' order, 0..4).</summary>
    private (int[] Values, int Limit) ResetOffsetCoordinate(int index) => index switch
    {
        0 => (resetOffsetXCm, AppSettings.MaxResetOffsetCm),
        1 => (resetOffsetZCm, AppSettings.MaxResetOffsetCm),
        2 => (resetOffsetYawDeg, AppSettings.MaxResetOffsetDegrees),
        3 => (resetOffsetPitchDeg, AppSettings.MaxResetOffsetDegrees),
        _ => (resetOffsetRollDeg, AppSettings.MaxResetOffsetDegrees),
    };

    private void StepResetOffsetCoordinate(DashboardAction action)
    {
        int index = (action - DashboardAction.ResetOffsetXDown) / 2;
        bool up = (action - DashboardAction.ResetOffsetXDown) % 2 == 1;
        var (values, limit) = ResetOffsetCoordinate(index);
        values[resetOffsetEdit - 1] = Math.Clamp(values[resetOffsetEdit - 1] + (up ? 1 : -1), -limit, limit);
        UnpickEmptyResetOffset();
    }

    /// <summary>Triple press on an Advanced stepper: that coordinate of the edited slot back to 0.</summary>
    private void ResetResetOffsetCoordinate(DashboardAction down)
    {
        ResetOffsetCoordinate((down - DashboardAction.ResetOffsetXDown) / 2).Values[resetOffsetEdit - 1] = 0;
        UnpickEmptyResetOffset();
    }

    /// <summary>The six numbers of the slot the Advanced page edits (for the panel).</summary>
    private ResetOffsetValues ResetOffsetEditValues
    {
        get
        {
            int i = resetOffsetEdit - 1;
            return new(resetOffsetXCm[i], resetOffsetCm[i], resetOffsetZCm[i], resetOffsetYawDeg[i], resetOffsetPitchDeg[i], resetOffsetRollDeg[i]);
        }
    }

    /// <summary>The driver can hold a tilt now (it is ready and has the SET, turn version 4); a Smooth Reset that flies the tilt also needs its flight.</summary>
    private bool ResetTiltDriverOk => (driverReadyForTests ?? rotationDriver.Ready) && rotationDriver.SupportsTurnSet;

    /// <summary>The text after a Reset that left a tilt out: no driver, a driver older than the app, or the driver is there but got no headset frame for a second (a paused stream).</summary>
    private string ResetTiltDropText => !rotationDriver.Connected || driverReadyForTests == false ? " Pitch and Roll need the SteamVR driver."
        : !rotationDriver.SupportsTurnSet ? " Pitch and Roll need the updated driver. Restart SteamVR."
        : " Pitch and Roll were left out, the headset was paused. Reset again.";
}
