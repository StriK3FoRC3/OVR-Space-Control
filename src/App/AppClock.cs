// The app clock: milliseconds with 1 ms resolution (Environment.TickCount64 only moves every ~15.6 ms).
using System.Diagnostics;

/// <summary>
/// Same epoch as Environment.TickCount64 (captured once at startup) plus the Stopwatch time since then, so old stamps and the new clock compare.
/// Monotonic. Not for the native driver's stamps: the driver uses GetTickCount (15.6 ms), so those stay on <see cref="Environment.TickCount"/>.
/// </summary>
internal static class AppClock
{
    private static readonly long baseMs = Environment.TickCount64;
    private static readonly long startTimestamp = Stopwatch.GetTimestamp();

    /// <summary>Self-test hook: a fixed time that stands in for the clock while it is set (a test steps frames without waiting).</summary>
    internal static long? TestNow;

    /// <summary>Milliseconds on the TickCount64 epoch, 1 ms resolution.</summary>
    public static long Ms => TestNow ?? baseMs + (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds;
}
