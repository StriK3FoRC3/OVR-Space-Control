// Main window: the dashboard press bob glue (start on a press, step per tick, desktop repaint of the bob's area, end when the control is gone).

internal sealed partial class MainWindow
{
    private readonly DashboardPressBob pressBob = new();
    private long pressBobStamp;
    private (bool Reset, bool Discard, bool Rename, bool Delete) pressBobQuestion;
    private PanelBob shownPressBob;
    private int pressBobInvalidates;
    private readonly List<Rectangle> pressBobInvalidated = [];

    /// <summary>The rule "buttons bob, things that are dragged and table cells do not": false for no action, the colour sliders, the three scroll bars, the wrist editor's list cards and placed buttons, and the point table cells.</summary>
    internal static bool PressBobs(DashboardAction action)
    {
        if (action == DashboardAction.None || action is DashboardAction.WristScroll or DashboardAction.PointScroll or DashboardAction.InfoScroll) return false;
        if ((uint)(action - DashboardAction.CenterColorChannel) < DashboardPanel.ColorChannelCount * DashboardPanel.ColorChannelValues) return false;
        if (action >= DashboardAction.WristPaletteItem && action < DashboardAction.WristPaletteItem + DashboardPanel.WristMaxItems) return false;
        if (action >= DashboardAction.WristGridCell && action < DashboardAction.WristGridCell + WristLayout.MaxItems) return false;
        return !(action >= DashboardAction.PointCell && action < DashboardAction.PointCell + DashboardPanel.MaxPoints * DashboardPanel.PointColumns);
    }

    /// <summary>A press (never a release) on a control that bobs starts or kicks its bob. The spring is first brought up to now, so a kick on a running bob lands at the right time.</summary>
    private void StartPressBob((DashboardAction Action, Rectangle Bounds) target, PointF panelPoint, PanelState state)
    {
        if (!PressBobs(target.Action)) return;
        long now = AppClock.Ms;
        if (pressBob.Active) StepPressBob(now);
        pressBob.Press(target.Bounds, panelPoint);
        pressBobQuestion = QuestionKey(state);
        pressBobStamp = now;
    }

    /// <summary>Which question page is shown (reset settings, discard changes, rename, delete): its buttons sit on the rectangles of the buttons that open or close it.</summary>
    internal static (bool Reset, bool Discard, bool Rename, bool Delete) QuestionKey(PanelState state) =>
        (state.WristResetConfirm, state.DiscardPrompt, state.Custom.Naming, state.Custom.ConfirmDelete);

    private void StepPressBob(long now)
    {
        pressBob.Step(Math.Clamp((now - pressBobStamp) / 1000f, 0, .1f));
        pressBobStamp = now;
    }

    /// <summary>One tick of the bob: steps the spring, and when the picture changed repaints the desktop only where the old and the new bob can draw.</summary>
    private void UpdatePressBob(long now)
    {
        if (pressBob.Active) StepPressBob(now);
        var bob = pressBob.Now;
        if (bob == shownPressBob) return;
        pressBobInvalidated.Clear();
        InvalidatePressBob(shownPressBob.Target);
        InvalidatePressBob(bob.Target);
        pressBobInvalidates++;
        shownPressBob = bob;
    }

    /// <summary>What the desktop paints over the panel picture (screen.Paint): the press bob first, then the hover.</summary>
    private void PaintScreenOverlay(Graphics g)
    {
        var bob = pressBob.Now;
        if (desktopHoverBounds.IsEmpty && !bob.Moves) return;
        g.ScaleTransform(screen.Width / (float)DashboardPanel.Width, screen.Height / (float)DashboardPanel.Height);
        DashboardPanel.DrawPressBob(g, panel.Frame, bob);
        DashboardPanel.DrawHover(g, desktopHoverBounds, desktopHoverOpacity, bob);
    }

    /// <summary>Invalidates the desktop picture over the bob area of a control (panel pixels scaled to control pixels, 2 px more on each side).</summary>
    private void InvalidatePressBob(Rectangle target)
    {
        if (target.IsEmpty) return;
        var tile = DashboardPanel.PressBobArea(target);
        if (tile.Width <= 0 || tile.Height <= 0) return;
        float sx = screen.Width / (float)DashboardPanel.Width, sy = screen.Height / (float)DashboardPanel.Height;
        int left = (int)MathF.Floor(tile.Left * sx) - 2, top = (int)MathF.Floor(tile.Top * sy) - 2;
        int right = (int)MathF.Ceiling(tile.Right * sx) + 2, bottom = (int)MathF.Ceiling(tile.Bottom * sy) + 2;
        var area = Rectangle.FromLTRB(left, top, right, bottom);
        pressBobInvalidated.Add(area);
        screen.Invalidate(area);
    }

    /// <summary>After a new picture was drawn: the bob goes on while a control with the same rectangle is still drawn under the press point, and ends at once when the page change removed it or a question page opened or closed (its buttons are other controls on the same rectangles).</summary>
    private void DropGonePressBob(PanelState drawn)
    {
        if (!pressBob.Active || (QuestionKey(drawn) == pressBobQuestion && DashboardPanel.DrawnTargetAt(pressBob.Point, drawn) == pressBob.Target)) return;
        pressBob.Reset();
        shownPressBob = PanelBob.None;
    }

    /// <summary>Whether the dashboard picture goes up now: nothing changed = no; the picture changed or a bob moves or ended = yes; only the laser ring or the hover fade changed = at most one upload per <see cref="PointerUploadMs"/>.</summary>
    internal static bool PanelUploadDue(bool dirty, DashboardPointerFrame next, DashboardPointerFrame uploaded, long sinceLastUploadMs)
    {
        if (dirty) return true;
        if (next == uploaded) return false;
        return next.Bob != uploaded.Bob || sinceLastUploadMs >= PointerUploadMs;
    }
}
