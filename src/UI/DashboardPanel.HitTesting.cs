// Dashboard panel hit testing: which action or control lies under a point.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    public static DashboardAction HitTest(PointF point, PanelState state) => HitTarget(point, state).Action;

    public static (DashboardAction Action, Rectangle Bounds) HitTarget(PointF point, PanelState state)
    {
        var p = Point.Truncate(point);
        for (int i = 0; i < Modes.Length; i++)
            if (Mode(i).Contains(p))
            {
                // The tab that is open does nothing (Teleport covers all four teleport modes; Gimmicks is a view of its own).
                bool open = i == TeleportTabIndex ? !state.SettingsOpen && !state.GimmicksOpen && !state.InfoOpen && IsTeleportCategory(state.Mode) : i == GimmicksTabIndex && GimmicksShown(state);
                return (open ? DashboardAction.None : Modes[i].Action, Mode(i));
            }
        if (Logo.Contains(p)) return (DashboardAction.Info, Logo);
        if (Preferences.Contains(p)) return (DashboardAction.Settings, Preferences);
        if (Bindings.Contains(p) && state.Connected) return (DashboardAction.Bindings, Bindings);
        if (state.InfoOpen) return HitInfo(p, state);
        if (GimmicksShown(state))
        {
            for (int i = 0; i < Gimmicks.Pages.Length; i++)
                if (GimmickTab(i).Contains(p)) return (DashboardAction.GimmickItem + i, GimmickTab(i));
            return HitGimmick(p, state);
        }
        if (ModePageShown(state)) return HitRows(ModeRows(state), p);
        if (state.SettingsOpen || !IsTeleportCategory(state.Mode)) return HitContent(p, state);
        for (int i = 0; i < TeleportModes.Length; i++)
            if (TeleportTab(i).Contains(p)) return (TeleportModes[i].Action, TeleportTab(i));
        foreach (var (bounds, _, action, _) in SavedControls(state.Custom))
            if ((action != DashboardAction.None || hitDrawn) && bounds.Contains(p)) return (action, bounds);
        return state.Mode == TeleportMode.Custom ? HitContent(p, state) : HitRows(ModeRows(state), p);
    }

    private static (DashboardAction Action, Rectangle Bounds) HitContent(Point p, PanelState state)
    {
        if (state.SettingsOpen)
        {
            if (state.CenterColorPickerOpen) return HitColorPicker(p, state);
            if (state.DebugPageOpen) return HitRows(DebugRows(state), p);
            if (state.WristSettingsOpen) return state.WristLayoutOpen ? HitWristEditor(p, state) : HitRows(WristSettingsRows(state), p);
            return HitRows(SettingsRows(state), p);
        }
        if (state.Mode == TeleportMode.Custom)
        {
            if (!CustomTablePage(state.Custom)) return HitRows(CustomRows(state.Custom), p);
            if (!state.DiscardPrompt && state.Custom is { EditScroll: >= 0, Pattern: { } scrolledPattern } && PointScrollMax(scrolledPattern.Points.Length) > 0 && PointScrollTrack.Contains(p))
                return (DashboardAction.PointScroll, PointScrollTrack);
            foreach (var (bounds, _, action, _) in CustomControls(state.Custom, state.DiscardPrompt))
            {
                if (!bounds.Contains(p)) continue;
                // The point table is inactive while "Discard changes?" is asked.
                if (state.DiscardPrompt && action >= DashboardAction.PointCell) continue;
                // Table cells only answer inside the table; a cell cut off at its edge answers on its visible part.
                if (action < DashboardAction.PointCell) return (action, bounds);
                if (PointListArea.Contains(p)) return (action, Rectangle.Intersect(bounds, PointListArea));
            }
            return default;
        }
        return default;
    }

    /// <summary>What a point of the wrist layout editor hits: its buttons and steppers, the list scroll bar, a list card (clipped to the list) or a placed button of the grid.</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitWristEditor(Point p, PanelState state)
    {
        var row = HitRows(WristEditorRows(state), p);
        if (row.Action != DashboardAction.None) return row;
        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        var slots = WristSlots(state);
        var places = WristEditorGeometryFor(columns, rows);
        int total = Math.Min(WristLayout.Palette(slots, state.WristPatterns).Count, WristMaxItems), scroll = places.ScrollFor(state, total);
        if (places.ScrollMax(total) > 0 && places.ScrollTrack.Contains(p)) return (DashboardAction.WristScroll, places.ScrollTrack);
        // Only the part of a row inside the list can be hit; its bounds are clipped the same way.
        if (places.ListArea.Contains(p))
            for (int at = 0; at < total; at++)
            {
                var card = places.Card(at, scroll);
                if (card.Bottom < places.ListArea.Top) continue;
                if (card.Top > places.ListArea.Bottom) break;
                if (card.Contains(p)) return (DashboardAction.WristPaletteItem + at, Rectangle.Intersect(card, places.ListArea));
            }
        for (int cell = 0; cell < slots.Length; cell++)
        {
            if (slots[cell] is not { } key || WristLayout.IsSpanMarker(key)) continue;
            var button = WristPictureCell(cell, columns, rows, WristSpanAt(slots, cell, columns));
            if (button.Contains(p)) return (DashboardAction.WristGridCell + cell, button);
        }
        return default;
    }

    /// <summary>What a point of the Info page hits: an entry of the topic list (the text itself has no buttons).</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitInfo(Point p, PanelState state)
    {
        if (InfoScrollTrack.Contains(p) && InfoScrollMax(state.InfoTopic) > 0) return (DashboardAction.InfoScroll, InfoScrollTrack);
        for (int i = 0; i < InfoPages.Topics.Count; i++)
            if (InfoTab(i).Contains(p)) return (DashboardAction.InfoItem + i, InfoTab(i));
        return default;
    }

    /// <summary>What a point of the Gimmicks page hits: the controls of the gimmick picked in the list.</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitGimmick(Point p, PanelState state) =>
        (uint)state.Gimmick < (uint)Gimmicks.Pages.Length ? Gimmicks.Pages[state.Gimmick].Hit(p, state) : default;

    /// <summary>
    /// The stepper whose value (the space between its "-" and "+") holds this point, as its "-" action; None when the point is not on one or that
    /// stepper is not active. Found with <see cref="HitTarget"/> itself: the nearest buttons left and right of the point on the same row must be a
    /// "-" and the "+" of the same stepper, so every stepper (on any page) is covered without a list of its own.
    /// </summary>
    internal static DashboardAction StepperValueAt(PointF point, PanelState state)
    {
        var p = Point.Truncate(point);
        if (HitTarget(p, state).Action != DashboardAction.None) return DashboardAction.None;
        const int reach = 130; // a value area is at most about 110 px wide
        (DashboardAction Action, Rectangle Bounds) left = default, right = default;
        for (int dx = 1; dx <= reach && left.Action == DashboardAction.None; dx++) left = HitTarget(new Point(p.X - dx, p.Y), state);
        if (left.Action == DashboardAction.None || !MainWindow.IsStepAction(left.Action) || !left.Action.ToString().EndsWith("Down", StringComparison.Ordinal) ||
            !Enum.TryParse(left.Action.ToString()[..^4] + "Up", out DashboardAction up) || !MainWindow.IsStepAction(up))
            return DashboardAction.None;
        for (int dx = 1; dx <= reach && right.Action == DashboardAction.None; dx++) right = HitTarget(new Point(p.X + dx, p.Y), state);
        return right.Action == up && right.Bounds.Top == left.Bounds.Top && right.Bounds.Left > left.Bounds.Right ? left.Action : DashboardAction.None;
    }

}
