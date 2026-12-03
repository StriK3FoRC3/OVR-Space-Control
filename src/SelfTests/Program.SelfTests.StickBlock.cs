// Program: self-test checks for the driver's stick lock (shared block at offset 528): detection, SetStickBlock, TryReadStick's seqlock, clearing, and StickLock's driver helpers.
using System.IO.MemoryMappedFiles;
using System.Numerics;

internal static partial class Program
{
    private static void TestStickBlock()
    {
        string Channel() => @"Local\OVRSpaceControl.Poses.test" + Guid.NewGuid().ToString("N");
        // Entry i sits at 540 + 12 * i: device + 1, x, y. The sequence word is at 536, the app's flag at 532, the driver's version at 528.
        static void Entry(MemoryMappedViewAccessor view, int i, int device, float x, float y)
        {
            view.Write(540 + 12 * i, device); view.Write(544 + 12 * i, x); view.Write(548 + 12 * i, y);
        }

        string channel = Channel();
        using var shared = MemoryMappedFile.CreateNew(channel, 636);
        using var view = shared.CreateViewAccessor(0, 636);
        view.Write(0, 1234);
        view.Write(12, Environment.TickCount);
        view.Write(376, 2);
        view.Write(420, 1);
        view.Write(524, Environment.TickCount);
        view.Write(528, 1);
        view.Write(532, 1); // left behind by a crashed app
        using var driver = new RotationDriver(channel);
        driver.Poll();
        Check(driver.ViewSize == 636 && driver.SupportsStickBlock && view.ReadInt32(532) == 0 && !driver.StickBlocked,
            "A driver with the stick lock block is detected and a block left behind by an earlier app is cleared on connecting");
        driver.SetStickBlock(true);
        bool on = view.ReadInt32(532) == 1 && driver.StickBlocked;
        driver.SetStickBlock(false);
        Check(on && view.ReadInt32(532) == 0 && !driver.StickBlocked, "SetStickBlock writes the block flag at offset 532 and takes it back");

        view.Write(536, 2);
        Entry(view, 0, 4 + 1, .25f, -.5f);
        Entry(view, 1, 5 + 1, -1f, 1f);
        Entry(view, 7, 9 + 1, .5f, .5f);
        bool a = driver.TryReadStick(4, out var stickA), b = driver.TryReadStick(5, out var stickB), c = driver.TryReadStick(9, out var stickC);
        Check(a && b && c && stickA == new Vector2(.25f, -.5f) && stickB == new Vector2(-1, 1) && stickC == new Vector2(.5f, .5f),
            "TryReadStick finds the entry of each device among several (device + 1)");
        Check(!driver.TryReadStick(6, out var none) && none == default && !driver.TryReadStick(uint.MaxValue, out _) && !driver.TryReadStick(0, out _),
            "TryReadStick fails for a device without an entry and for no device at all");
        view.Write(536, 3); // the driver is writing
        Check(!driver.TryReadStick(4, out var torn) && torn == default, "TryReadStick returns nothing while the sequence is odd (the driver is writing)");
        view.Write(536, 4);
        Check(driver.TryReadStick(4, out _), "TryReadStick reads again once the sequence is even");

        // The channel drops (the driver stopped answering) with the block still set, then opens again on the same driver: the block is cleared on that open too.
        view.Write(12, Environment.TickCount - 6000);
        view.Write(524, Environment.TickCount - 6000);
        driver.PollNow();
        bool dropped = !driver.Connected;
        view.Write(12, Environment.TickCount);
        view.Write(524, Environment.TickCount);
        view.Write(532, 1);
        driver.PollNow();
        Check(dropped && driver.Connected && driver.SupportsStickBlock && view.ReadInt32(532) == 0, "A stick block left in the channel is cleared when it opens again on the same driver");

        // A failed stick read stands in with the last good value for a moment only.
        Check(StickLock.HoldStick(1000, 1000 + StickLock.StickHoldMs) && !StickLock.HoldStick(1000, 1001 + StickLock.StickHoldMs) && !StickLock.HoldStick(0, 5),
            "A failed driver stick read keeps the last good value for 100 ms, and never before a first good read");

        // Old drivers: a short channel or version 0 never supports the lock and nothing is written.
        string oldChannel = Channel();
        using var oldShared = MemoryMappedFile.CreateNew(oldChannel, 528);
        using var oldView = oldShared.CreateViewAccessor(0, 528);
        oldView.Write(0, 1234);
        oldView.Write(12, Environment.TickCount);
        oldView.Write(376, 2);
        oldView.Write(524, Environment.TickCount);
        using var oldDriver = new RotationDriver(oldChannel);
        oldDriver.Poll();
        oldDriver.SetStickBlock(true);
        string zeroChannel = Channel();
        using var zeroShared = MemoryMappedFile.CreateNew(zeroChannel, 636);
        using var zeroView = zeroShared.CreateViewAccessor(0, 636);
        zeroView.Write(0, 1234);
        zeroView.Write(12, Environment.TickCount);
        zeroView.Write(524, Environment.TickCount);
        Entry(zeroView, 0, 1, 1, 1);
        using var zeroDriver = new RotationDriver(zeroChannel);
        zeroDriver.Poll();
        zeroDriver.SetStickBlock(true);
        Check(oldDriver.Connected && !oldDriver.SupportsStickBlock && !oldDriver.StickBlocked && !oldDriver.TryReadStick(0, out _) &&
            zeroDriver.Connected && !zeroDriver.SupportsStickBlock && zeroView.ReadInt32(532) == 0 && !zeroDriver.TryReadStick(0, out _),
            "A driver without the stick lock (528-byte channel, or version 0) is detected, SetStickBlock does nothing and no stick is read");

        driver.SetStickBlock(true);
        driver.Dispose();
        Check(view.ReadInt32(532) == 0, "Closing the channel with a reset takes the stick block back");

        // The helpers of the Tick decision.
        Check(StickLock.DriverLockUsable(true, true, true) && !StickLock.DriverLockUsable(false, true, true) && !StickLock.DriverLockUsable(true, false, true) &&
            !StickLock.DriverLockUsable(true, true, false) && !StickLock.DriverLockUsable(false, false, false) &&
            StickLock.DriverLockWhy(true, true, true) is null && StickLock.DriverLockWhy(false, true, true)!.Contains("old driver") &&
            StickLock.DriverLockWhy(true, false, true)!.Contains("left") && StickLock.DriverLockWhy(true, true, false)!.Contains("right"),
            "The driver stick lock is used only with driver support and a stick entry for both hands, and the reason is named otherwise");
        var driverSticks = StickLock.DriverSticks(true, new(.5f, -.25f), true, new(-.75f, .9f));
        var offSticks = StickLock.DriverSticks(false, new(.5f, -.25f), false, new(-.75f, .9f));
        Check(driverSticks == (-.75f, new Vector2(.5f, -.25f)) && offSticks == (0f, Vector2.Zero),
            "The walk stick is the left hand's, the turn stick the right hand's left/right, and a hand that is not connected reads centered");
    }
}
