// Swing "Kick to push": which way a push would go, which way is forward, which trackers are the feet, and the kick detector. Pure: no OpenVR, no window.
using System.Numerics;

/// <summary>One tracked device as the foot choice sees it. <see cref="Class"/> 3 = tracker; <see cref="Type"/> = Prop_ControllerType.</summary>
internal readonly record struct KickDevice(uint Index, int Class, string Type, bool Tracked, Vector3 Position);

internal static class SwingKick
{
    /// <summary>The forward foot speed (m/s) that is a kick, and the one (also any backward speed) under which the next kick is possible again.</summary>
    public const float KickSpeed = 1.0f, RearmSpeed = .3f;
    /// <summary>The speed is taken over at least this long; a sample older than the max is no good (a gap).</summary>
    public const int WindowMs = 100, MaxWindowMs = 250;
    /// <summary>A kick this much before the swing turns forward still counts.</summary>
    public const int GraceMs = 300;
    /// <summary>Without foot roles: a tracker counts as a foot when it is at least this far below the head (m).</summary>
    private const float FootBelowHead = .9f;

    /// <summary>The way the driver's law would push now (+1 = a growing angle). Mirrors <c>SwingMotion.Law</c>: the way it moves; at rest forward at the low point, else toward it.</summary>
    // It ignores a direction the law has already latched: that only matters at rest while a push still pays out.
    public static int PushWay(double angle, double rate)
    {
        if (Math.Abs(rate) >= SwingMotion.Moving) return rate > 0 ? 1 : -1;
        double a = Math.IEEERemainder(angle, 2 * Math.PI);
        return Math.Abs(a) < SwingMotion.Low || a < 0 ? 1 : -1;
    }

    /// <summary>The horizontal unit direction a positive swing angle moves the seat at the low point (<paramref name="axis"/> as <c>Swing.Axis</c> makes it).</summary>
    public static Vector3 Forward(Vector3 axis, Vector3 up) => Vector3.Normalize(Vector3.Cross(up, axis));

    /// <summary>
    /// The feet among <paramref name="devices"/> (at most two, tracked trackers only): those whose controller type says "foot" (SteamVR's tracker roles), lowest index first. With none, the two lowest trackers well below
    /// the head. <c>ByRole</c> says which of the two rules found them.
    /// </summary>
    public static (uint[] Feet, bool ByRole) ChooseFeet(IReadOnlyList<KickDevice> devices, Vector3 head, Vector3 up)
    {
        var trackers = devices.Where(device => device.Class == 3 && device.Tracked).ToArray();
        var roles = trackers.Where(device => device.Type.Contains("foot", StringComparison.OrdinalIgnoreCase)).OrderBy(device => device.Index).Take(2).Select(device => device.Index).ToArray();
        if (roles.Length > 0) return (roles, true);
        return (trackers.Where(device => Vector3.Dot(head - device.Position, up) >= FootBelowHead).OrderBy(device => Vector3.Dot(device.Position, up)).Take(2).Select(device => device.Index).ToArray(), false);
    }
}

/// <summary>Turns the feet's place along the swing into pushes: one forward kick on the forward swing is one push; the feet coming back never pushes.</summary>
internal sealed class KickDetector
{
    private readonly List<(long At, float Forward)> history = [];
    private bool armed; // only a measured slow foot arms it: a kick that runs across a Reset never pushes
    private long? pendingUntil;

    /// <summary>The last speed along the swing (m/s), for the debug report and log.</summary>
    public float Speed { get; private set; }

    public void Reset()
    {
        history.Clear();
        (armed, pendingUntil, Speed) = (false, null, 0);
    }

    /// <summary><paramref name="forward"/>: the feet's mean place along the swing from the head (m). <paramref name="pushWay"/>: see <see cref="SwingKick.PushWay"/>. True = one push now.</summary>
    public bool Step(long nowMs, float forward, int pushWay)
    {
        if (!float.IsFinite(forward))
        {
            Reset();
            return false;
        }
        history.Add((nowMs, forward));
        while (history.Count > 1 && nowMs - history[1].At >= SwingKick.WindowMs) history.RemoveAt(0); // the first is the newest one at least a window old
        long span = nowMs - history[0].At;
        bool measured = span >= SwingKick.WindowMs && span <= SwingKick.MaxWindowMs;
        Speed = measured ? (forward - history[0].Forward) * 1000 / span : 0;
        if (!armed && measured && Speed <= SwingKick.RearmSpeed) armed = true;
        if (armed && Speed >= SwingKick.KickSpeed) (armed, pendingUntil) = (false, nowMs + SwingKick.GraceMs); // forward only
        if (pendingUntil is not long until || nowMs > until || pushWay != 1) return false;
        pendingUntil = null;
        return true;
    }
}
