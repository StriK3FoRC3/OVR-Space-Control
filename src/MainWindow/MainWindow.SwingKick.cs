// Main window: Swing's "Kick to push" (needs foot trackers): the saved switch, which trackers are the feet, and the kick that counts as one Boost push. The rules and the detector are in SwingKick.cs.
using System.Numerics;

internal sealed partial class MainWindow
{
    /// <summary>The Swing page's Kick to push switch (AppSettings.SwingKick).</summary>
    private bool swingKick;
    /// <summary>How often the trackers are looked through (which are connected, which are the feet).</summary>
    private const int SwingKickLookMs = 500;
    /// <summary>After a "home" the swing jumps, and the poses can trail the offset: no kick is read for this long.</summary>
    private const int SwingKickHomeHoldMs = 250;

    private readonly KickDetector kickDetector = new();
    private uint[] kickFeet = [];
    private bool kickFeetByRole, kickLooked;
    private int kickFeetTracked; // which of the feet were tracked at the last step (bit n = kickFeet[n])
    private int kickEpoch, kickHomeCount;
    private long kickHomeUntil;
    // The last look through the trackers (null: at the next tick).
    private long? kickChosenAt;
    /// <summary>Self-tests: the head and the connected trackers as SteamVR would give them (there is no OpenVR there).</summary>
    internal Func<(bool HeadTracked, Vector3 Head, KickDevice[] Devices)>? KickPosesForTest;

    /// <summary>The page's "No foot trackers found.": switch on, Swing running, looked and found none.</summary>
    private bool SwingKickNoFeet => swingKick && SwingArmed && kickLooked && kickFeet.Length == 0;

    /// <summary>The feet are forgotten and the detector starts anew.</summary>
    private void ResetSwingKick()
    {
        (kickFeet, kickFeetByRole, kickLooked, kickFeetTracked) = ([], false, false, 0);
        kickDetector.Reset();
    }

    /// <summary>Every tick of an armed swing, before the block is built (a push goes out in this tick's block). Switch off: nothing happens.</summary>
    private void UpdateSwingKick(long now, bool dashboard)
    {
        if (!swingKick) return;
        if (kickEpoch != swingEpoch) // a new arm
        {
            kickEpoch = swingEpoch;
            ResetSwingKick();
        }
        if (kickHomeCount != swingHomeCount) (kickHomeCount, kickHomeUntil) = (swingHomeCount, now + SwingKickHomeHoldMs);
        bool look = kickChosenAt is not long at || now - at >= SwingKickLookMs;
        if (!look && kickFeet.Length == 0)
        {
            kickDetector.Reset();
            return;
        }
        if (look) kickChosenAt = now; // every try counts, also one that ends below
        int length = look ? 64 : 1; // a look needs every device, else the head and the feet do
        if (!look)
            foreach (uint foot in kickFeet) length = Math.Max(length, (int)foot + 1);
        Span<TrackedPose> poses = stackalloc TrackedPose[length];
        KickDevice[]? fed = null;
        if (KickPosesForTest is { } fake) fed = FeedKickPoses(fake(), poses);
        else if (vr is not null) vr.RawPoses(poses);
        var (translation, rotation) = rotationDriver.ReadOffset(out bool consistent);
        var head = UnmovedHead(poses[0].Matrix.Position, translation, rotation);
        if (!poses[0].Tracked || !consistent || !Finite(head))
        {
            kickDetector.Reset();
            return;
        }
        if (look) LookForKickFeet(fed ?? vr?.ConnectedKickTrackers(poses) ?? [], head, translation, rotation);

        var forward = SwingKick.Forward(swingArm.Axis, swingUp);
        float sum = 0;
        int tracked = 0, count = 0;
        for (int i = 0; i < kickFeet.Length; i++)
        {
            int foot = (int)kickFeet[i];
            if (foot >= poses.Length || !poses[foot].Tracked) continue;
            var position = UnmovedHead(poses[foot].Matrix.Position, translation, rotation);
            if (!Finite(position)) continue;
            tracked |= 1 << i;
            count++;
            sum += Vector3.Dot(position - head, forward);
        }
        if (tracked != kickFeetTracked) kickDetector.Reset(); // one foot more or less moves the mean without any kick
        kickFeetTracked = tracked;
        var read = rotationDriver.ReadSwing();
        if (count == 0 || dashboard || swingSettling || now < kickHomeUntil || read.AckEpoch != swingEpoch || read.State != 1)
        {
            kickDetector.Reset();
            return;
        }
        if (!kickDetector.Step(now, sum / count, SwingKick.PushWay(read.Angle, read.Rate))) return;
        swingPushCount++;
        DebugLog.Write("Swing", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Kick push, feet speed {MathF.Abs(kickDetector.Speed):0.0} m/s"));
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    /// <summary>Every <see cref="SwingKickLookMs"/>: a chosen foot that is no longer a connected tracker is dropped, and with fewer than two feet they are chosen again (one may have woken up).</summary>
    private void LookForKickFeet(KickDevice[] trackers, Vector3 head, Vector3 translation, Quaternion rotation)
    {
        bool lost = false;
        foreach (uint foot in kickFeet) lost |= !Array.Exists(trackers, device => device.Index == foot && device.Class == 3);
        if (kickFeet.Length == 2 && !lost) return;
        var seen = new KickDevice[trackers.Length];
        for (int i = 0; i < seen.Length; i++)
        {
            var device = trackers[i];
            var position = UnmovedHead(device.Position, translation, rotation);
            seen[i] = device with { Position = position, Tracked = device.Tracked && Finite(position), Type = KickPosesForTest is null ? vr!.ControllerType(device.Index) : device.Type };
        }
        var (feet, byRole) = SwingKick.ChooseFeet(seen, head, swingUp);
        // Without a loss only a better choice counts: a role before a height, then more feet (a foot that just lost tracking stays).
        bool better = kickFeet.Length == 0 || lost || (byRole == kickFeetByRole ? feet.Length > kickFeet.Length : byRole);
        bool changed = better && !feet.SequenceEqual(kickFeet), first = !kickLooked;
        kickLooked = true;
        if (better) (kickFeet, kickFeetByRole) = (feet, byRole);
        if (changed)
        {
            kickDetector.Reset();
            DebugLog.Write("Swing", feet.Length == 0 ? "Kick feet: none" : $"Kick feet: devices {string.Join(", ", feet)} {(byRole ? "by role" : "by height")}");
        }
        if (changed || first) RefreshPanel();
    }

    /// <summary>The test's poses put where SteamVR's would be; returns its trackers.</summary>
    private static KickDevice[] FeedKickPoses((bool HeadTracked, Vector3 Head, KickDevice[] Devices) fed, Span<TrackedPose> poses)
    {
        static TrackedPose At(Vector3 position, bool tracked) => new()
        {
            Matrix = Matrix34.FromBasis(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, position), Valid = (byte)(tracked ? 1 : 0), Connected = 1, TrackingResult = 200,
        };
        poses[0] = At(fed.Head, fed.HeadTracked);
        foreach (var device in fed.Devices)
            if (device.Index < poses.Length) poses[(int)device.Index] = At(device.Position, device.Tracked);
        return fed.Devices;
    }
}
