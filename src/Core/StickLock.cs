// Core: StickLock, the decision whether the turn set's stick block ("capture") is applied, re-applied after the SteamVR dashboard, or held back while a stick is deflected; and whether the driver's own stick lock replaces it.
using System.Numerics;

/// <summary>What <see cref="StickLock.Decide"/> says for one tick.</summary>
/// <param name="Capture">Run the turn set at overlay-global priority (the game gets neither stick). False = normal priority (the game also gets the sticks).</param>
/// <param name="Reassert">Re-apply an already running capture now (SteamVR may have dropped it).</param>
/// <param name="Pending">A capture is wanted but a stick is deflected (or not read yet): the app's own stick features must ignore the sticks until it is applied.</param>
internal readonly record struct StickLockStep(bool Capture, bool Reassert, bool Pending);

/// <summary>
/// The stick block of the turn set (Spiderman wall walk, Direct Walk, Normal-mode Space Turn). SteamVR drops it when the game regains focus after the dashboard closes, so it is
/// re-applied often for a while. A capture applied while a captured stick is deflected would freeze the game's stick at that value (it keeps spinning), so a capture is only
/// ever applied or re-applied with both sticks centered; until then the set runs at normal priority and the app's features ignore the sticks.
/// A driver with the stick lock block does it itself (see <see cref="DriverLockUsable"/>); all of the above is then the fallback for old drivers.
/// </summary>
internal static class StickLock
{
    /// <summary>A stick counts as centered below this deflection on each axis.</summary>
    public const float DeadZone = .15f;
    /// <summary>After the dashboard closed (or the game regained focus) the block is re-applied every this many ms, for this long.</summary>
    public const int ReassertIntervalMs = 150, ReassertWindowMs = 3000;
    /// <summary>How many re-applies one window holds (at 0, 150, ... 3000 ms).</summary>
    public const int ReassertCount = ReassertWindowMs / ReassertIntervalMs + 1;

    public static bool Centered(float turnStick, Vector2 walkStick) =>
        MathF.Abs(turnStick) < DeadZone && MathF.Abs(walkStick.X) < DeadZone && MathF.Abs(walkStick.Y) < DeadZone;

    /// <summary>True when re-apply number <paramref name="done"/> so far is due, <paramref name="closedAt"/> being when the dashboard closed.</summary>
    public static bool ReassertDue(long closedAt, long now, int done) =>
        done >= 0 && done < ReassertCount && now - closedAt >= (long)done * ReassertIntervalMs && now - closedAt <= ReassertWindowMs;

    /// <summary>The re-apply count after one was done at <paramref name="now"/>: overdue slots (a late start, a stalled frame) are skipped, never replayed.</summary>
    public static int ReassertsAfter(long closedAt, long now, int done) =>
        Math.Max(done + 1, (int)Math.Min(ReassertCount, Math.Max(0, now - closedAt) / ReassertIntervalMs + 1));

    /// <summary>
    /// The driver's own lock is used only when the driver offers it and has a stick entry for both hands. Everything above stays as the fallback
    /// (old drivers, controllers without thumbsticks): the driver lock works at once, with no centered-stick gate and no re-apply window.
    /// </summary>
    public static bool DriverLockUsable(bool driverSupports, bool leftEntry, bool rightEntry) => driverSupports && leftEntry && rightEntry;

    /// <summary>Why <see cref="DriverLockUsable"/> is false (for the log), or null when it is true.</summary>
    public static string? DriverLockWhy(bool driverSupports, bool leftEntry, bool rightEntry) =>
        !driverSupports ? "old driver without the stick lock" : !leftEntry ? "no driver stick entry for the left hand" : !rightEntry ? "no driver stick entry for the right hand" : null;

    /// <summary>A stick read that fails for a moment (the driver is mid-write) keeps the last good value for this long, so the lock does not drop to the old path and back.</summary>
    public const int StickHoldMs = 100;

    /// <summary>True when the last good read (at <paramref name="lastGoodAt"/>, 0 = none) is recent enough to stand in for a failed one.</summary>
    public static bool HoldStick(long lastGoodAt, long now) => lastGoodAt != 0 && now - lastGoodAt <= StickHoldMs;

    /// <summary>The walk stick (left hand) and turn stick (right hand's left/right) from the driver's values; a hand that is not connected reads centered.</summary>
    public static (float Turn, Vector2 Walk) DriverSticks(bool leftConnected, Vector2 left, bool rightConnected, Vector2 right) =>
        (rightConnected ? right.X : 0, leftConnected ? left : default);

    /// <summary>A stick action that was not delivered this tick reads 0 without being centered; if the sticks stay undelivered this long while pending, the capture happens anyway.</summary>
    public const int UndeliveredFallbackMs = 1000;

    /// <summary>The gate: both sticks delivered and inside the dead zone, or undelivered for more than <see cref="UndeliveredFallbackMs"/>.</summary>
    public static bool GateOpen(float turnStick, Vector2 walkStick, bool delivered, long undeliveredMs) =>
        delivered ? Centered(turnStick, walkStick) : undeliveredMs > UndeliveredFallbackMs;

    /// <summary>
    /// One tick. <paramref name="setActive"/>: the turn set is wanted. <paramref name="lockWanted"/>: its "Lock sticks" is on (off = never captured, nothing changes).
    /// <paramref name="captured"/>: it ran as a capture last tick. <paramref name="sticksKnown"/>: it ran last tick, so <paramref name="centered"/> (the sticks it read) is valid.
    /// </summary>
    public static StickLockStep Decide(bool setActive, bool lockWanted, bool captured, bool sticksKnown, bool centered, bool reassertDue)
    {
        if (!setActive || !lockWanted) return new(false, false, false);
        if (captured && !reassertDue) return new(true, false, false);
        if (!sticksKnown || !centered) return new(false, false, true);
        return new(true, captured, false);
    }
}
