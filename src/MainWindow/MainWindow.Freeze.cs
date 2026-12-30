// Main window: Freeze gimmick (the driver takes your real-room walking off its pose offset, so your headset stays at the same spot in the play space): the mode flag, the saved Freeze height switch, CannotStart
// the Freeze trackers switch and the driver glue (start / stop, arming, the freeze block write every tick, the re-send rule, keeping the offset). Action stays plain Space Drag (the gimmick's stand-in mode).
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>Freeze is switched on (not saved, like the other gimmicks).</summary>
    private bool freezeMode;
    /// <summary>The Freeze page's switch (AppSettings.FreezeHeight): the height is pinned too.</summary>
    private bool freezeHeight = AppSettings.DefaultFreezeHeight;

    /// <summary>The Freeze page's Freeze trackers switch: the trackers keep their place (they still turn; their height only with Freeze height). Controllers are never held.</summary>
    private bool freezeTrackers = AppSettings.DefaultFreezeTrackers;

    private void LoadFreeze(AppSettings saved) => (freezeHeight, freezeTrackers) = (saved.FreezeHeight, saved.FreezeTrackers);

    // The trackers' index bits, read at most every 500 ms (null time: read at the next use).
    private ulong freezeTrackerMask;
    private long? freezeTrackerMaskAt;
    /// <summary>Self-tests: a device index's class (there is no OpenVR there).</summary>
    internal Func<uint, int>? DeviceClassForTest;

    /// <summary>The device bits the switch asks the driver to hold; 0 without a driver that can.</summary>
    private ulong FreezeDevices(long now)
    {
        if (!freezeTrackers || !rotationDriver.SupportsFreezeDevices) return 0;
        if (freezeTrackerMaskAt is not { } at || now - at >= 500)
            (freezeTrackerMask, freezeTrackerMaskAt) = (DeviceClassForTest is { } classOf ? OpenVr.TrackerMask(classOf) : vr?.TrackerMask() ?? 0, now);
        return freezeTrackerMask;
    }

    internal bool FreezeSwitchedOn => freezeMode;

    /// <summary>Why Freeze cannot start, or null: it needs the SteamVR driver, and one that has the freeze block (an older driver is refused).</summary>
    internal string? FreezeCannotStart =>
        !(driverReadyForTests ?? rotationDriver.Ready) ? "Freeze needs the SteamVR driver."
        : !(driverReadyForTests ?? rotationDriver.SupportsFreeze) ? "Freeze needs the updated driver. Restart SteamVR."
        : null;

    // The freeze block as the driver has it: the arm (epoch, driver generation), what was last written and when.
    private int freezeEpoch; // never 0 once armed
    private int freezeGeneration;
    private bool freezeNeedsArm = true;
    /// <summary>The freeze block as written (SetFreeze's words): a changed block is written again with the same epoch.</summary>
    private readonly record struct FreezeBlock(int Epoch, bool Height, Vector3 Up, ulong Devices);
    private FreezeBlock? freezeWritten;
    private long freezeWrittenAt;
    /// <summary>The driver forgets a freeze block when this app's heartbeat lapsed (and then accepts only a changed sequence): a block the driver has not acked for this long is written again, with the same epoch.</summary>
    private const int FreezeResendMs = 500;

    /// <summary>Freeze runs: the gimmick is on, no flip gimmick is still turning back, the driver's level is over and the SteamVR dashboard is closed. Until then no block is written (the arm waits).</summary>
    internal bool FreezeNow => freezeMode &&
        !(australian.Active || spiderman.Active || australianReturning || spidermanReturning || space?.Flip is not null) && !DriverLevelling && !DashboardVisibleNow();

    /// <summary>The driver has a block with an epoch from this app (the dashboard takes it back once).</summary>
    private bool freezeInDriver;

    /// <summary>The driver can carry Freeze: ready (or assumed so) and it has the freeze block.</summary>
    private bool FreezeDriverOk => (driverReadyForTests ?? rotationDriver.Ready) && rotationDriver.SupportsFreeze;

    /// <summary>The gimmick's start hook: only the flag. The tick arms it once the level is over and the driver has seen a Reset.</summary>
    internal void StartFreeze()
    {
        freezeMode = true;
        RearmFreeze();
    }

    /// <summary>The next tick that may arm does so with a new epoch: the driver counts the walking from the head's pose then. Used at the start and at the end of a Reset.</summary>
    private void RearmFreeze() => (freezeWritten, freezeNeedsArm) = (null, true);

    /// <summary>
    /// Every tick (also with the dashboard open, where it takes the block back once with epoch 0 and arms with a new epoch when it closes): the freeze block follows the switch. Not running, or no driver that carries it: nothing is written and what was written is forgotten (a later start or a new driver arms again).
    /// The arm (a new epoch) waits until the driver has seen a Reset. The Freeze height switch and the held trackers are written with the SAME epoch. The driver forgets a block when this app's heartbeat lapsed: no ack for 500 ms after the last
    /// write means the same block is written again, never a new epoch. Then, while no hold runs, a left-over glide or a Reset's command 0 becomes "keep the offset" (command 0 would clear it on every pose).
    /// </summary>
    private void UpdateFreeze()
    {
        if (!freezeMode) return;
        if (!FreezeNow)
        {
            if (freezeInDriver && DashboardVisibleNow()) // paused: everything moves again and you stay where you are
            {
                rotationDriver.StopFreeze();
                freezeInDriver = false;
            }
            RearmFreeze();
            return;
        }
        if (space is null || !FreezeDriverOk)
        {
            freezeWritten = null;
            return;
        }
        if (rotationDriver.Generation != freezeGeneration) freezeNeedsArm = true;
        if (freezeNeedsArm)
        {
            if (!rotationDriver.ResetSeen) return;
            freezeEpoch = freezeEpoch is <= 0 or >= int.MaxValue - 1 ? 1 : freezeEpoch + 1;
            freezeGeneration = rotationDriver.Generation;
            (freezeWritten, freezeNeedsArm) = (null, false);
        }
        long now = AppClock.Ms;
        var block = new FreezeBlock(freezeEpoch, freezeHeight, PlaySpaceUp(), FreezeDevices(now));
        bool changed = freezeWritten is not { } written || !written.Equals(block);
        if (changed || now - freezeWrittenAt > FreezeResendMs && rotationDriver.ReadFreeze().AckEpoch != freezeEpoch)
        {
            if (rotationDriver.SetFreeze(block.Epoch, block.Height, block.Up, block.Devices)) (freezeWritten, freezeWrittenAt, freezeInDriver) = (block, now, true);
        }
        rotationDriver.KeepDriverOffset();
    }

    /// <summary>The gimmick's stop hook, also used by a mode choice: self-contained and idempotent. Epoch 0: the driver keeps the offset where it is, so you stay where you are.</summary>
    internal void StopFreeze()
    {
        (freezeMode, freezeInDriver) = (false, false);
        RearmFreeze();
        rotationDriver.StopFreeze();
    }

    /// <summary>Disconnect (and the Debug page's Clear play space): the block is taken back and what was written is forgotten. The flag stays on; it arms again with a new epoch.</summary>
    private void DisconnectFreeze()
    {
        freezeInDriver = false;
        RearmFreeze();
        rotationDriver.StopFreeze();
    }
}
