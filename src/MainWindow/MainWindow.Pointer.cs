// Main window: PausedStatus, pointer press, triple-tap counting and HandlePointer.

internal sealed partial class MainWindow
{
    private string PausedStatus() => mode switch
    {
        TeleportMode.Circle => "Circle Teleport paused.",
        TeleportMode.Sweep => "Sweep Teleport paused.",
        TeleportMode.SpaceDrag3D => "3D Space Drag paused.",
        TeleportMode.SpaceDrag => "Space Drag paused.",
        TeleportMode.Flight => "Flight Mode paused.",
        _ => "Teleport paused."
    };

    /// <summary>A press or release of the desktop mouse or the VR pointer at a panel position (a press on a stepper's value counts toward its reset).</summary>
    private void PointerPress(PointF panelPoint, bool down, bool inVr)
    {
        // A press in the wrist editor's Menu card ends a gliding picture at once: what is pressed is the picture at rest.
        if (down && WristEditorOpen && WristEditorPlaces.MenuCard.Contains(Point.Truncate(panelPoint))) wristGlide.Stop();
        var state = State;
        var target = DashboardPanel.HitTarget(panelPoint, state);
        var action = target.Action;
        if (down) StartPressBob(target, panelPoint, state);
        HandlePointer(action, down, inVr, down && action == DashboardAction.None ? DashboardPanel.StepperValueAt(panelPoint, state) : DashboardAction.None);
    }

    /// <summary>Three presses on the same stepper's value, each within <see cref="TripleTapMs"/> of the one before, are a reset; any other press starts over.</summary>
    internal const int TripleTapMs = 600;

    private bool CountValueTap(DashboardAction stepper, long now)
    {
        if (stepper == DashboardAction.None)
        {
            lastValueTap = DashboardAction.None;
            valueTaps = 0;
            return false;
        }
        valueTaps = stepper == lastValueTap && now - lastValueTapAt <= TripleTapMs ? valueTaps + 1 : 1;
        lastValueTap = stepper;
        lastValueTapAt = now;
        if (valueTaps < 3) return false;
        lastValueTap = DashboardAction.None;
        valueTaps = 0;
        return true;
    }

    /// <summary>The desktop mouse lost its capture: no press is held any more, so every desktop drag ends (a colour slider too).</summary>
    private void CancelDesktopDrags()
    {
        wristScroll.Cancel(false);
        pointScroll.Cancel(false);
        infoScroll.Cancel(false);
        CancelWristDrag(false);
        if (!colorDragInVr) colorDragChannel = -1;
    }

    /// <summary>The VR pointer is gone (dashboard hidden or not active): a colour slider drag from VR ends, its release may never come.</summary>
    private void CancelVrColorDrag()
    {
        if (colorDragInVr) colorDragChannel = -1;
    }

    /// <summary><paramref name="valueOf"/>: the stepper whose value area was pressed (its "-" action), when <paramref name="action"/> is None.</summary>
    private void HandlePointer(DashboardAction action, bool down, bool inVr, DashboardAction valueOf = DashboardAction.None)
    {
        // The list only scrolls by its scrollbar or the wheel: pressing and dragging an item in it picks that item up instead.
        if (HandleScrollPointer(wristScroll, WristEditorOpen, DashboardAction.WristScroll, Rectangle.Empty, WristEditorPlaces.ScrollTrack, WristScrollMax,
                () => WristEditorPlaces.ScrollThumb(wristScroll.Pixels, WristItemCount), action, down, inVr) ||
            HandleScrollPointer(pointScroll, PointEditorOpen, DashboardAction.PointScroll, DashboardPanel.PointListBounds, DashboardPanel.PointScrollTrack, PointScrollMax,
                () => DashboardPanel.PointScrollThumb(pointScroll.Pixels, activePattern!.Points.Length), action, down, inVr) ||
            HandleScrollPointer(infoScroll, InfoScrollOpen, DashboardAction.InfoScroll, DashboardPanel.InfoBody, DashboardPanel.InfoScrollTrack, InfoScrollMax,
                () => DashboardPanel.InfoScrollThumb(infoScroll.Pixels, infoTopic), action, down, inVr))
            return;
        if (HandleWristDrag(action, down, inVr)) return;
        if (!down && colorDragChannel >= 0 && colorDragInVr == inVr)
        {
            colorDragChannel = -1;
            return;
        }
        int colorValue = action - DashboardAction.CenterColorChannel;
        if ((uint)colorValue < DashboardPanel.ColorChannelCount * DashboardPanel.ColorChannelValues)
        {
            if (down)
            {
                colorDragChannel = colorValue / DashboardPanel.ColorChannelValues;
                colorDragInVr = inVr;
            }
            HandleAction(action);
            return;
        }
        bool step = IsStepAction(action);
        if (down)
        {
            long pressedAt = AppClock.Ms;
            if (CountValueTap(valueOf, pressedAt))
            {
                ResetStepper(valueOf);
                return;
            }
            if (!step) return;
            repeatedStep = action;
            repeatingInVr = inVr;
            repeatPressedAt = pressedAt;
            repeatAt = pressedAt + 300;
            HandleAction(action);
            return;
        }
        if (repeatedStep != DashboardAction.None && repeatingInVr == inVr)
        {
            repeatedStep = DashboardAction.None;
            return;
        }
        if (step) return;
        int cell = action - DashboardAction.PointCell;
        if (cell >= 0 && cell < DashboardPanel.MaxPoints * DashboardPanel.PointColumns)
        {
            BeginPointInput(cell, inVr);
            return;
        }
        if (inVr && action == DashboardAction.Bindings) desktopBindingsNoticeUntil = AppClock.Ms + 8000;
        HandleAction(action);
        if (inVr && action == DashboardAction.EditName && vr is not null && vr.ShowNameKeyboard(EditingName) != 0)
        {
            naming = false;
            ready = status = "SteamVR keyboard could not open. Select the name to retry.";
            RefreshPanel();
        }
        if (inVr && action is DashboardAction.HexField1 or DashboardAction.HexField2) OpenHexKeyboard();
    }
}
