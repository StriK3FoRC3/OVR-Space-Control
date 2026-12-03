// Pixel scrolling for lists: eased glides, scrollbar thumb, list dragging and mouse wheel.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

/// <summary>
/// Pixel scrolling for a list, shared by the wrist item list and the point table: eased glides (cubic ease-out), a draggable
/// scrollbar thumb, dragging the list itself (past a few pixels the press stops being a click) and the mouse wheel.
/// Pointer input comes from the desktop mouse or the VR pointer; each press remembers which, so the other cannot end it.
/// </summary>
internal sealed class SmoothScroll
{
    public const int GlideMs = 150;
    public const float DragThreshold = 6, WheelPixels = 81;
    private float from, target, thumbOffset;
    private long start;
    private bool animating, thumbDrag, thumbInVr;
    private (bool InVr, float StartY, float StartOffset, bool Dragging)? press;

    public float Offset { get; private set; }
    public int Pixels => (int)MathF.Round(Offset);
    /// <summary>Where the list is heading (the offset itself when idle).</summary>
    public float Target => animating ? target : Offset;

    /// <summary>Scrolls to an offset (clamped to 0..max), directly or with the ease-out glide.</summary>
    public void To(float value, float max, bool animate = true)
    {
        target = Math.Clamp(value, 0, Math.Max(0, max));
        from = Offset;
        start = AppClock.Ms;
        animating = animate && target != Offset;
        if (!animating) Offset = target;
    }

    /// <summary>Per-frame step; also pulls the offset back in when the list got shorter.</summary>
    public void Advance(float max)
    {
        if (animating)
        {
            float u = Math.Clamp((AppClock.Ms - start) / (float)GlideMs, 0, 1);
            Offset = from + (target - from) * (1 - MathF.Pow(1 - u, 3));
            if (u >= 1)
            {
                Offset = target;
                animating = false;
            }
        }
        if (Offset > Math.Max(0, max)) To(max, max, false);
    }

    public void Wheel(int delta, float max) => To(Target - Math.Sign(delta) * WheelPixels, max);

    /// <summary>Press on the scrollbar: on the thumb it starts a drag, on the track the thumb glides there, centred on the pointer.</summary>
    public void PressThumb(bool inVr, float y, Rectangle thumb, Rectangle track, float max)
    {
        if (y >= thumb.Top && y < thumb.Bottom)
        {
            thumbOffset = y - thumb.Top;
            thumbDrag = true;
            thumbInVr = inVr;
            To(Offset, max, false);
        }
        else To(Math.Clamp((y - track.Top - thumb.Height / 2f) / Math.Max(1, track.Height - thumb.Height), 0, 1) * max, max);
    }

    /// <summary>Press inside the list: a later move of more than <see cref="DragThreshold"/> pixels drags the list.</summary>
    public void PressList(bool inVr, float y) => press = (inVr, y, Offset, false);

    /// <summary>Pointer moved: follows a thumb drag or a list drag started by the same kind of pointer.</summary>
    public void Move(bool inVr, float y, Rectangle track, int thumbHeight, float max)
    {
        if (thumbDrag && thumbInVr == inVr && max > 0)
            To(Math.Clamp((y - track.Top - thumbOffset) / Math.Max(1, track.Height - thumbHeight), 0, 1) * max, max, false);
        if (press is { } p && p.InVr == inVr)
        {
            if (!p.Dragging && MathF.Abs(y - p.StartY) > DragThreshold) press = p = p with { Dragging = true };
            if (p.Dragging) To(p.StartOffset - (y - p.StartY), max, false);
        }
    }

    /// <summary>Pointer released. True when that release ended a drag and must not count as a click.</summary>
    public bool Release(bool inVr)
    {
        bool swallow = false;
        if (thumbDrag && thumbInVr == inVr) { thumbDrag = false; swallow = true; }
        if (press is { } p && p.InVr == inVr) { press = null; swallow |= p.Dragging; }
        return swallow;
    }

    /// <summary>Drops any press of one pointer kind (mouse capture lost, VR dashboard closed).</summary>
    public void Cancel(bool inVr) => Release(inVr);
}
