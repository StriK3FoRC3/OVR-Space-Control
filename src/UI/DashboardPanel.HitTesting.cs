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
                if (TeleportTab(i).Contains(p)) return (DashboardAction.GimmickItem + i, TeleportTab(i));
            return HitGimmick(p, state);
        }
        if (state.SettingsOpen || !IsTeleportCategory(state.Mode)) return HitContent(p, state);
        for (int i = 0; i < TeleportModes.Length; i++)
            if (TeleportTab(i).Contains(p)) return (TeleportModes[i].Action, TeleportTab(i));
        return HitContent(p, state);
    }

    private static (DashboardAction Action, Rectangle Bounds) HitContent(Point p, PanelState state)
    {
        if (!state.SettingsOpen && IsTeleportCategory(state.Mode))
            foreach (var (bounds, _, action, _) in SavedControls(state.Custom))
                if (bounds.Contains(p)) return (action, bounds);
        if (state.SettingsOpen)
        {
            if (state.CenterColorPickerOpen)
            {
                // While "Discard changes?" is asked, only its two buttons answer.
                if (state.DiscardPrompt)
                {
                    if (CancelColorPicker.Contains(p)) return (DashboardAction.DiscardChanges, CancelColorPicker);
                    if (CloseColorPicker.Contains(p)) return (DashboardAction.KeepEditing, CloseColorPicker);
                    return default;
                }
                if (ScaleCenterWithDistance.Contains(p)) return (DashboardAction.ScaleCenterWithDistance, ScaleCenterWithDistance);
                if (CloseColorPicker.Contains(p)) return (DashboardAction.PickCenterColor, CloseColorPicker);
                if (CancelColorPicker.Contains(p)) return (DashboardAction.CancelColorPicker, CancelColorPicker);
                for (int channel = 0; channel < ColorChannelCount; channel++)
                {
                    var bounds = ColorChannel(channel);
                    if (!bounds.Contains(p)) continue;
                    return (CenterChannelAction(channel, p.X), bounds);
                }
                return default;
            }
            if (state.DebugPageOpen)
            {
                if (DebugDone.Contains(p)) return (DashboardAction.DebugPage, DebugDone);
                if (DebugToggle.Contains(p)) return (DashboardAction.DebugLogging, DebugToggle);
                if (!state.DebugExporting && DebugExport.Contains(p)) return (DashboardAction.DebugExport, DebugExport);
                return default;
            }
            if (state.WristSettingsOpen && state.WristLayoutOpen)
            {
                if (WristLayoutSave.Contains(p)) return (DashboardAction.WristLayoutEdit, WristLayoutSave);
                if (WristLayoutCancel.Contains(p)) return (DashboardAction.WristLayoutCancel, WristLayoutCancel);
                int columns = WristColumnsOf(state), rows = WristRowsOf(state);
                if (columns > WristLayout.MinColumns && WristColumnsMinus.Contains(p)) return (DashboardAction.WristColumnsDown, WristColumnsMinus);
                if (columns < WristLayout.MaxColumns && WristColumnsPlus.Contains(p)) return (DashboardAction.WristColumnsUp, WristColumnsPlus);
                if (rows > WristLayout.MinRows && WristRowsMinus.Contains(p)) return (DashboardAction.WristRowsDown, WristRowsMinus);
                if (rows < WristLayout.MaxRows && WristRowsPlus.Contains(p)) return (DashboardAction.WristRowsUp, WristRowsPlus);
                var slots = WristSlots(state);
                int total = Math.Min(WristLayout.Palette(slots, state.WristPatterns).Count, WristMaxItems), scroll = WristScrollFor(state, total);
                if (WristScrollMax(total) > 0 && WristScrollTrack.Contains(p)) return (DashboardAction.WristScroll, WristScrollTrack);
                // Only the part of a row inside the list can be hit; its bounds are clipped the same way.
                if (WristListArea.Contains(p))
                    for (int at = 0; at < total; at++)
                    {
                        var card = WristCard(at, scroll);
                        if (card.Bottom < WristListArea.Top) continue;
                        if (card.Top > WristListArea.Bottom) break;
                        if (card.Contains(p)) return (DashboardAction.WristPaletteItem + at, Rectangle.Intersect(card, WristListArea));
                    }
                for (int cell = 0; cell < slots.Length; cell++)
                {
                    if (slots[cell] is not { } key || WristLayout.IsSpanMarker(key)) continue;
                    var button = WristPictureCell(cell, columns, rows, WristSpanAt(slots, cell, columns));
                    if (button.Contains(p)) return (DashboardAction.WristGridCell + cell, button);
                }
                return default;
            }
            if (state.WristSettingsOpen)
            {
                // While the reset is confirmed, only Confirm reset and Cancel answer.
                if (state.WristResetConfirm)
                {
                    if (WristReset.Contains(p)) return (DashboardAction.WristResetConfirm, WristReset);
                    if (WristDone.Contains(p)) return (DashboardAction.WristResetCancel, WristDone);
                    return default;
                }
                if (WristDone.Contains(p)) return (DashboardAction.WristSettings, WristDone);
                if (WristEditLayout.Contains(p)) return (DashboardAction.WristLayoutEdit, WristEditLayout);
                if (WristMenuToggle.Contains(p)) return (DashboardAction.WristMenu, WristMenuToggle);
                if (state.WristMenu != WristMenuHand.Off && WristSizeMinus.Contains(p)) return (DashboardAction.WristSizeDown, WristSizeMinus);
                if (state.WristMenu != WristMenuHand.Off && WristSizePlus.Contains(p)) return (DashboardAction.WristSizeUp, WristSizePlus);
                if (WristReset.Contains(p)) return (DashboardAction.WristResetSettings, WristReset);
                if (state.WristMenu != WristMenuHand.Off)
                {
                    if (WristStepperMinus(WristTransparencyX).Contains(p)) return (DashboardAction.WristTransparencyDown, WristStepperMinus(WristTransparencyX));
                    if (WristStepperPlus(WristTransparencyX).Contains(p)) return (DashboardAction.WristTransparencyUp, WristStepperPlus(WristTransparencyX));
                    if (WristStepperMinus(WristHideAngleX).Contains(p)) return (DashboardAction.WristHideAngleDown, WristStepperMinus(WristHideAngleX));
                    if (WristStepperPlus(WristHideAngleX).Contains(p)) return (DashboardAction.WristHideAngleUp, WristStepperPlus(WristHideAngleX));
                    if (WristStepperMinus(WristPointedX, WristSecondRowTop).Contains(p)) return (DashboardAction.WristPointedDown, WristStepperMinus(WristPointedX, WristSecondRowTop));
                    if (WristStepperPlus(WristPointedX, WristSecondRowTop).Contains(p)) return (DashboardAction.WristPointedUp, WristStepperPlus(WristPointedX, WristSecondRowTop));
                    if (WristOutlineToggle.Contains(p)) return (DashboardAction.WristOutlineAlways, WristOutlineToggle);
                    if (WristBackgroundToggle.Contains(p)) return (DashboardAction.WristBackground, WristBackgroundToggle);
                }
                return default;
            }
            if (DebugOpen.Contains(p)) return (DashboardAction.DebugPage, DebugOpen);
            if (!state.DriverBusy && DriverInstall.Contains(p)) return (DashboardAction.DriverInstall, DriverInstall);
            // Unregistered (e.g. after the one-time first-launch setup): this slot installs instead of uninstalling.
            if (!state.DriverBusy && DriverRemove.Contains(p))
                return (state.DriverRegistered ? DashboardAction.DriverRemove : DashboardAction.DriverInstall, DriverRemove);
            if (WristCustomize.Contains(p)) return (DashboardAction.WristSettings, WristCustomize);
            foreach (var (_, action, bounds) in StartupSettings)
                if (bounds.Contains(p) && (action != DashboardAction.SteamStartup || state.Connected))
                    return (action, bounds);
            if (RotationPivot.Contains(p)) return (DashboardAction.RotationPivot, RotationPivot);
            if (PickCenterColor.Contains(p)) return (DashboardAction.PickCenterColor, PickCenterColor);
            if (PlaySpaceCenter.Contains(p)) return (DashboardAction.PlaySpaceCenter, PlaySpaceCenter);
            if (FlightLineMinus.Contains(p)) return (DashboardAction.FlightLineDown, FlightLineMinus);
            if (FlightLinePlus.Contains(p)) return (DashboardAction.FlightLineUp, FlightLinePlus);
            if (Coordinates.Contains(p)) return (DashboardAction.Coordinates, Coordinates);
            return default;
        }
        var toggle = Toggle;
        if (state.Mode != TeleportMode.Custom && toggle.Contains(p)) return (DashboardAction.Toggle, toggle);
        if (state.Mode != TeleportMode.Custom && state.Connected && Reset.Contains(p)) return (DashboardAction.Reset, Reset);
        if (state.Mode == TeleportMode.Custom)
        {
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
        if (state.Mode == TeleportMode.Normal)
        {
            if (Transition.Contains(p)) return (DashboardAction.PatternTransition, Transition);
            if (state.Turn.SmoothTransition)
            {
                if (TransitionTimeMinus.Contains(p)) return (DashboardAction.IntervalDown, TransitionTimeMinus);
                if (TransitionTimePlus.Contains(p)) return (DashboardAction.IntervalUp, TransitionTimePlus);
            }
            if (TurnToggle.Contains(p)) return (DashboardAction.ToggleTurn, TurnToggle);
            if (!state.Turn.Enabled) return default;
            if (TurnMinus.Contains(p)) return (DashboardAction.TurnDown, TurnMinus);
            if (TurnPlus.Contains(p)) return (DashboardAction.TurnUp, TurnPlus);
            return default;
        }
        if (state.Mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn or TeleportMode.Fly)
        {
            if (state.Mode == TeleportMode.SpaceDrag && KeepDrag.Contains(p))
                return (DashboardAction.KeepDragActive, KeepDrag);
            foreach (var control in SpaceDragControls(state))
                if (control.Action != DashboardAction.None && control.Enabled && control.Bounds.Contains(p))
                    return (control.Action, control.Bounds);
            return default;
        }
        if (state.Mode is not (TeleportMode.Circle or TeleportMode.Sweep)) return default;
        bool sweep = state.Mode == TeleportMode.Sweep;
        if (Transition.Contains(p)) return (DashboardAction.PatternTransition, Transition);
        var order = Order;
        if (order.Contains(p)) return (DashboardAction.Order, order);
        if (sweep && SweepDirection.Contains(p)) return (DashboardAction.SweepDirection, SweepDirection);
        var steppers = sweep ? SweepSteppers : Steppers;
        for (int i = 0; i < steppers.Length; i++)
        {
            var (x, _, down, up) = steppers[i];
            var minus = PatternMinus(x, i);
            var plus = PatternPlus(x, i);
            if (minus.Contains(p)) return (down, minus);
            if (plus.Contains(p)) return (up, plus);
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

    /// <summary>Idle Bobbing's controls: the on/off button and, while it is on, the two steppers.</summary>
    internal static (DashboardAction Action, Rectangle Bounds) HitBobbingPage(Point p, PanelState state)
    {
        if (BobbingToggle.Contains(p)) return (DashboardAction.IdleHoverBobbing, BobbingToggle);
        if (!state.IdleHoverBobbing) return default;
        foreach (var (x, y, _, _, down, up) in BobbingSteppers)
        {
            if (GimmickMinus(x, y).Contains(p)) return (down, GimmickMinus(x, y));
            if (GimmickPlus(x, y).Contains(p)) return (up, GimmickPlus(x, y));
        }
        return default;
    }

    /// <summary>Australian Mode's controls: its steppers and the invert toggle (there is no on/off button, see <see cref="Gimmicks"/>).</summary>
    internal static (DashboardAction Action, Rectangle Bounds) HitAustralianPage(Point p, PanelState state)
    {
        if (AustralianInvertToggle.Contains(p)) return (DashboardAction.AustralianInvertLeftRight, AustralianInvertToggle);
        foreach (var (x, y, _, _, down, up) in AustralianSteppers)
        {
            if (GimmickMinus(x, y).Contains(p)) return (down, GimmickMinus(x, y));
            if (GimmickPlus(x, y).Contains(p)) return (up, GimmickPlus(x, y));
        }
        return default;
    }

    /// <summary>Spiderman Mode's controls: the Place walls button and its two steppers (no on/off button, see <see cref="Gimmicks"/>).</summary>
    internal static (DashboardAction Action, Rectangle Bounds) HitSpidermanPage(Point p, PanelState state)
    {
        if (SpidermanWallsButton.Contains(p)) return (DashboardAction.SpidermanWalls, SpidermanWallsButton);
        if (SpidermanWalkToggle.Contains(p)) return (DashboardAction.SpidermanWallWalk, SpidermanWalkToggle);
        if (SpidermanLockToggle.Contains(p)) return (DashboardAction.SpidermanLockSticks, SpidermanLockToggle);
        foreach (var (x, y, _, _, down, up) in SpidermanSteppers)
        {
            if (GimmickMinus(x, y).Contains(p)) return (down, GimmickMinus(x, y));
            if (GimmickPlus(x, y).Contains(p)) return (up, GimmickPlus(x, y));
        }
        return default;
    }

    /// <summary>Direct Walk's controls: its two steppers and the lock sticks toggle (no on/off button, see <see cref="Gimmicks"/>).</summary>
    internal static (DashboardAction Action, Rectangle Bounds) HitDirectWalkPage(Point p, PanelState state)
    {
        if (DirectWalkLockToggle.Contains(p)) return (DashboardAction.DirectWalkLockSticks, DirectWalkLockToggle);
        foreach (var (x, y, _, _, down, up) in DirectWalkSteppers)
        {
            if (GimmickMinus(x, y).Contains(p)) return (down, GimmickMinus(x, y));
            if (GimmickPlus(x, y).Contains(p)) return (up, GimmickPlus(x, y));
        }
        return default;
    }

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
