// Wrist layout editor: the menu picture's 300 ms glide when a grid size change moves it around the "Menu" title (the law and the glide's state).

/// <summary>Where the editor's menu picture is drawn while it glides; hits and drops keep using the resting geometry.</summary>
internal sealed class WristPictureGlide
{
    public const int GlideMs = 300;
    private RectangleF from, target;
    private long start, duration, shownAt;
    // Resting places that took over during the glide: each one's way is faded in from the frame shown then to the end.
    private readonly List<(RectangleF To, long Since)> aims = [];

    /// <summary>The rectangle the picture is drawn on while it glides; null = at rest.</summary>
    public RectangleF? Shown { get; private set; }

    /// <summary>Whether two resting places lie on different sides of the card's title (one beside it, one under it): only that change glides.</summary>
    public static bool SwitchesPlace(RectangleF oldRest, RectangleF newRest) =>
        oldRest.Top < DashboardPanel.WristPictureTop != newRest.Top < DashboardPanel.WristPictureTop;

    /// <summary>
    /// The shown rectangle <paramref name="elapsedMs"/> into a glide: every edge goes from its old to its new value with a cubic ease-out.
    /// A picture that moves between its two places (beside the title, under it) goes around the title's corner: the edge that leads
    /// away from the title is done at half time, the other one only starts then, softly (ease-in-out), so it does not kick off.
    /// </summary>
    public static RectangleF At(RectangleF from, RectangleF to, float elapsedMs, float durationMs = GlideMs)
    {
        float p = Math.Clamp(elapsedMs / durationMs, 0, 1);
        if (p <= 0) return from;
        if (p >= 1) return to;
        static float Ease(float x) => 1 - (1 - x) * (1 - x) * (1 - x);
        float all = Ease(p), first = Ease(Math.Min(1, 2 * p)), second = Soft(Math.Max(0, 2 * p - 1));
        float left = all, top = all;
        if (from.Top < DashboardPanel.WristPictureTop && to.Left < DashboardPanel.WristPictureBesideLeft) (top, left) = (first, second);
        else if (from.Left < DashboardPanel.WristPictureBesideLeft && to.Top < DashboardPanel.WristPictureTop) (left, top) = (first, second);
        return RectangleF.FromLTRB(Mix(from.Left, to.Left, left), Mix(from.Top, to.Top, top), Mix(from.Right, to.Right, all), Mix(from.Bottom, to.Bottom, all));
    }

    /// <summary>Starts (or restarts) a glide from the rectangle shown right now that ends 300 ms from now; none when the picture already is there.</summary>
    public void Start(RectangleF shownNow, RectangleF to)
    {
        if (shownNow == to) { Stop(); return; }
        // A running glide's rectangle is the one of its last frame: counted from that frame's time, so no frame is shown twice.
        long now = AppClock.Ms, since = Shown is null ? now : shownAt;
        (from, target, start, duration, shownAt, Shown) = (shownNow, to, since, now + GlideMs - since, since, shownNow);
        aims.Clear();
    }

    /// <summary>A running glide goes on to another resting place and still ends when it would have; none running: nothing.</summary>
    public void Retarget(RectangleF to)
    {
        if (Shown is not { } shownNow) return;
        if (AppClock.Ms >= start + duration || shownNow == to) Stop();
        else aims.Add((to, shownAt)); // the way so far stays, so an edge that waits still starts softly
    }

    /// <summary>Per-frame step; at the end the picture is at rest again.</summary>
    public void Advance()
    {
        if (Shown is null) return;
        shownAt = AppClock.Ms;
        long elapsed = shownAt - start;
        if (elapsed >= duration) { Shown = null; return; }
        var shown = At(from, target, elapsed, duration);
        foreach (var (to, since) in aims)
        {
            var next = At(from, to, elapsed, duration);
            float share = Soft((float)(shownAt - since) / (start + duration - since));
            shown = RectangleF.FromLTRB(Mix(shown.Left, next.Left, share), Mix(shown.Top, next.Top, share), Mix(shown.Right, next.Right, share), Mix(shown.Bottom, next.Bottom, share));
        }
        Shown = shown;
    }

    public void Stop() => Shown = null;

    private static float Mix(float a, float b, float t) => a + (b - a) * t;

    private static float Soft(float x) => x * x * (3 - 2 * x);
}
