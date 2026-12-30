// Main window: the debug height trace of Reset and Smooth Reset (LogHeights, TraceSpace) and the Debug page's Clear play space (ClearPlaySpace).
using System.Globalization;
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>The play space's own trace lines (start check, Reset landing) go to the debug log; nothing is built while logging is off.</summary>
    private static void TraceSpace(Func<string> message)
    {
        if (DebugLog.Enabled) DebugLog.Write("PlaySpace", message());
    }

    /// <summary>
    /// Debug log, only while logging is on: the heights a Reset or a Smooth Reset flight works from. The start's and the shown preview's origin Y, the Y the pose would put the play space at, the picked Reset Offset slot and pose,
    /// and the driver's offset (the reads the app already makes). A wrong start shows here as a Y that is not the true floor.
    /// </summary>
    private void LogHeights(string what, ResetPose pose, int slot)
    {
        if (!DebugLog.Enabled || space is null) return;
        var (translation, _) = DriverOffsetNow();
        var target = space.StartingCalibration is null ? null : space.ResetTarget(pose); // never reads SteamVR: with no start there is no target to tell
        DebugLog.Write("PlaySpace", string.Create(CultureInfo.InvariantCulture,
            $"{what}: start Y {PlaySpace.HeightText(space.StartingCalibration)}, shown Y {PlaySpace.HeightText(space.ShownPreview)}, target Y {PlaySpace.HeightText(target)}, Reset Offset slot {slot}, pose {pose}, driver offset ({translation.X:0.000}, {translation.Y:0.000}, {translation.Z:0.000}) m"));
    }

    /// <summary>
    /// The Debug page's Clear play space: what closing the app does to the play space and the driver, without closing it (the same steps as <see cref="Disconnect"/> minus the SteamVR connection).
    /// Every motion in the driver is stopped (Smooth Reset, flight, hold, glide, Snap Roll, level, band, bob, flip), the driver's offset is cleared, the preview is taken off the screen and the remembered start is forgotten,
    /// so the next action starts from SteamVR's own play space as it is now.
    /// </summary>
    private void ClearPlaySpace()
    {
        resetRaiseApplied = 0; // the preview ends: the raised floor goes with it
        CancelSnapRoll();
        CancelDriverLevel();
        ReleaseBob(stop: true);
        ForgetBobPlace();
        (bobWanted, bobPending) = (false, Vector3.Zero);
        EndSpaceTurn();
        CancelAction(); // also lands a running Smooth Reset: it is dropped, not finished
        rotationDriver.Reset();
        if (DriverOffsetForTest is not null) DriverOffsetForTest = (Vector3.Zero, Quaternion.Identity);
        DisconnectRubberBand(); // the band is taken back; the flag stays on and arms again with a new epoch
        DisconnectFreeze(); // Freeze likewise
        DisconnectSwing();
        rotationDriver.SetFlip(SpaceFlip.None);
        rotationDriver.SetStickInvert(false);
        australian.Stop();
        australianReturning = false;
        spiderman.Stop();
        spidermanReturning = false;
        space?.EndPreview();
        displayedOffset = Vector3.Zero;
        ready = status = "Play space cleared. SteamVR's own play space is back.";
        DebugLog.Write("PlaySpace", "Clear play space: motion stopped in the driver, preview ended, start forgotten. The next action starts from SteamVR's live calibration.");
    }
}
