// Dashboard panel Render entry point and the text and button list helpers it uses.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    public void Render(PanelState state)
    {
        InterfaceStyle.SetAccent(state.PlaySpaceCenterColor);
        uninstallShown = false;
        destructiveContent.Clear();
        destructiveTargets.Clear();
        destructiveTargets.Add(DeletePattern);
        if (state.Custom.ConfirmDelete) destructiveTargets.Add(ConfirmDelete);
        // Hover turns red on the buttons that throw something away: Reset settings (and its confirmation) and Discard.
        if (state.SettingsOpen && state.WristSettingsOpen && !state.WristLayoutOpen && !state.CenterColorPickerOpen && !state.DebugPageOpen) destructiveTargets.Add(WristReset);
        if (state.DiscardPrompt) { destructiveTargets.Add(CancelColorPicker); destructiveTargets.Add(PointCancel); }
        using var g = Graphics.FromImage(Frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(InterfaceStyle.Background);
        g.DrawImage(logo, Logo);
        if (state.InfoOpen)
        {
            using var path = InterfaceStyle.Rounded(Rectangle.Inflate(Logo, 3, 3), 12);
            using var pen = new Pen(InterfaceStyle.Accent, 2);
            g.DrawPath(pen, path);
        }
        Text(g, "OVR Space Control", new(117, 15, 365, 54), 39, InterfaceStyle.Text, bold: true);
        if (state.AustralianMode || state.SpidermanMode) Text(g, state.AustralianMode ? "Australian mode active" : "Spiderman mode active", new(119, 64, 345, 22), 17, InterfaceStyle.Text, minSize: 17);
        // Coordinates sit beside the title, vertically centred on it; bindings take the right edge.
        string offset = state.HeadRotation.HasValue
            ? $"X {state.Offset.X:0.00}  Y {state.Offset.Y:0.00}  Z {state.Offset.Z:0.00} m"
            : "X —  Y —  Z —";
        if (state.ShowCoordinates)
        {
            Text(g, offset, new(HeaderCoordinatesLeft, state.HeadRotation.HasValue ? 21 : 32, HeaderCoordinatesWidth, 22), 18, InterfaceStyle.Muted);
            if (state.HeadRotation is Vector3 angles)
                Text(g, $"Yaw {angles.Y:0.0}°  Pitch {angles.X:0.0}°  Roll {angles.Z:0.0}°",
                    new(HeaderCoordinatesLeft, 44, HeaderCoordinatesWidth, 21), 17, InterfaceStyle.Muted);
        }
        DrawBindingLabels(g, state);
        Button(g, Bindings, "Controller bindings", available: state.Connected);
        // Connection line plus up to two wrapped lines of status, all at the standard control size so they stay
        // readable in VR (the status used to be one squeezed 15 px line).
        string? detail = state.DesktopBindingsNotice ? "Controller bindings open on the desktop."
            : !state.Connected ? state.ConnectionStatus
            : string.IsNullOrWhiteSpace(state.Status) ? null : state.Status;
        int statusLeft = Bindings.Right + 12, statusWidth = Preferences.Left - Bindings.Right - 24;
        Text(g, state.Connected ? "SteamVR connected" : "SteamVR offline",
            detail is null ? Bindings with { X = statusLeft, Width = statusWidth } : new(statusLeft, 690, statusWidth, 30),
            ControlTextSize, state.Connected ? Color.FromArgb(0x4D, 0xFF, 0x4D) : InterfaceStyle.Text, minSize: ControlTextSize);
        if (detail is not null)
            Text(g, detail, new(statusLeft, 720, statusWidth, 57), ControlTextSize,
                state.DesktopBindingsNotice ? Color.Gold : InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
        Button(g, Preferences, "Settings", state.SettingsOpen);
        bool gimmicks = GimmicksShown(state);
        bool info = state.InfoOpen && !state.SettingsOpen;
        bool teleportCategory = !state.SettingsOpen && !gimmicks && !info && IsTeleportCategory(state.Mode);
        var panelBounds = new Rectangle(32, 140, 960, Height - 231);
        // A gimmick (Australian or Spiderman mode) replaces the selected mode with Space Drag: its settings show, but no tab is lit. The Gimmicks tab is lit while that page is open.
        int activeIndex = state.SettingsOpen || info ? -1 : gimmicks ? GimmicksTabIndex : state.AustralianMode || state.SpidermanMode ? -1 : Array.FindIndex(Modes,
            item => item.Mode == (teleportCategory ? TeleportMode.Normal : state.Mode));
        for (int i = 0; i < Modes.Length; i++)
            if (i != activeIndex) ModeTab(g, Mode(i), Modes[i].Label, false);
        if (activeIndex >= 0)
        {
            var active = Mode(activeIndex);
            DrawActivePanel(g, panelBounds, active);
            ModeTab(g, active, Modes[activeIndex].Label, true);
        }
        else
        {
            InterfaceStyle.FillRounded(g, panelBounds, 14, InterfaceStyle.Card);
            using var surface = new SolidBrush(InterfaceStyle.Card);
            g.FillRectangle(surface, panelBounds.X, panelBounds.Y, panelBounds.Width, 15);
        }
        if (teleportCategory || gimmicks || info)
        {
            if (info)
                for (int i = 0; i < InfoPages.Topics.Count; i++)
                    NavigationItem(g, InfoTab(i), InfoPages.Topics[i].Title, i == state.InfoTopic);
            else if (gimmicks)
                for (int i = 0; i < Gimmicks.Pages.Length; i++)
                    NavigationItem(g, TeleportTab(i), Gimmicks.Pages[i].Name, i == state.Gimmick);
            else
                for (int i = 0; i < TeleportModes.Length; i++)
                    NavigationItem(g, TeleportTab(i), TeleportModes[i].Label, TeleportModes[i].Mode == state.Mode);
            using var rail = new Pen(InterfaceStyle.Button);
            g.DrawLine(rail, 215, 152, 215, panelBounds.Bottom - 12);
        }
        if (teleportCategory)
        {
            Text(g, "Saved patterns", new(43, 394, 165, 36), 22, InterfaceStyle.Text, bold: true);
            if (state.Custom.Names is not { Length: > 0 })
                Text(g, "Your recordings appear here.", new(43, 438, 165, 76), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
            foreach (var (bounds, label, _, selected) in SavedControls(state.Custom))
                NavigationItem(g, bounds, label, selected);
        }
        if (info)
        {
            DrawInfoPage(g, state);
            return;
        }
        if (gimmicks)
        {
            DrawGimmickPage(g, state);
            return;
        }
        if (state.SettingsOpen)
        {
            if (state.CenterColorPickerOpen)
            {
                DrawCenterColorPicker(g, state.PlaySpaceCenterColor, state.PlaySpaceCenterTransparency, state.PlaySpaceCenterSize, state.ScalePlaySpaceCenterWithDistance, state.DiscardPrompt);
                return;
            }
            if (state.DebugPageOpen)
            {
                DrawDebugPage(g, state);
                return;
            }
            if (state.WristSettingsOpen)
            {
                if (state.WristLayoutOpen) DrawWristLayoutEditor(g, state);
                else DrawWristSettings(g, state);
                return;
            }
            Button(g, DebugOpen, "Debug");
            Button(g, DriverInstall, "Repair driver", available: !state.DriverBusy);
            uninstallShown = state.DriverRegistered;
            if (uninstallShown) destructiveTargets.Add(DriverRemove);
            Button(g, DriverRemove, state.DriverRegistered ? "Uninstall driver" : "Install driver", available: !state.DriverBusy);
            Text(g, state.DriverMessage ?? (state.DriverReady ? "3D rotation driver connected" : state.DriverRegistered ? "Driver registered. Restart SteamVR to load it." : "Optional driver adds pitch and roll to 3D Space Drag."), new(54, 205, 906, 24), HintTextSize, InterfaceStyle.Text);
            Text(g, "Settings", new(54, 141, 200, 48), 32, InterfaceStyle.Text, bold: true);
            using (var settingsDivider = new Pen(InterfaceStyle.Button, 2))
                g.DrawLine(settingsDivider, 54, 236, 960, 236);
            Text(g, "Startup and window", SettingsSection(0), 24, InterfaceStyle.Text, bold: true);
            Text(g, "VR display and controls", SettingsSection(1), 24, InterfaceStyle.Text, bold: true);

            foreach (var (label, action, bounds) in StartupSettings)
            {
                bool enabled = action switch
                {
                    DashboardAction.SteamStartup => state.AutoLaunch,
                    DashboardAction.CloseToTray => state.CloseToTray,
                    DashboardAction.StartMinimized => state.StartMinimized,
                    _ => state.MinimizeToTray
                };
                bool available = action != DashboardAction.SteamStartup || state.Connected;
                SettingsLabel(g, label, 0, bounds);
                Button(g, bounds, available ? (enabled ? "On" : "Off") : "Offline", enabled && available, available);
            }

            SettingsLabel(g, "Wrist menu settings", 0, WristCustomize);
            Button(g, WristCustomize, "Customize");

            SettingsLabel(g, "Show offset coordinates", 1, Coordinates);
            Button(g, Coordinates, state.ShowCoordinates ? "On" : "Off", state.ShowCoordinates);
            SettingsLabel(g, "Flight direction line", 1, FlightLineStepper);
            Button(g, FlightLineMinus, MinusGlyph);
            Button(g, FlightLinePlus, "+");
            Text(g, state.FlightDirectionLineCm > 0 ? $"{state.FlightDirectionLineCm} cm" : "Off", Rectangle.FromLTRB(FlightLineMinus.Right, FlightLineMinus.Top, FlightLinePlus.Left, FlightLinePlus.Bottom),
                ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            SettingsLabel(g, "Show play space center", 1, PlaySpaceCenter);
            Button(g, PlaySpaceCenter, state.ShowPlaySpaceCenter ? "On" : "Off", state.ShowPlaySpaceCenter);
            SettingsLabel(g, "Accent color", 1, new(PickCenterColor.X - 40, PickCenterColor.Y, 40, PickCenterColor.Height));
            InterfaceStyle.FillRounded(g, new Rectangle(PickCenterColor.X - 36, PickCenterColor.Y + 12, 24, 24), 6, OpaqueRgb(state.PlaySpaceCenterColor));
            Button(g, PickCenterColor, "Choose color");
            SettingsLabel(g, "Space Drag rotation pivot", 1, RotationPivot);
            Button(g, RotationPivot, state.RotationPivot switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.Headset => "Headset",
                DragPivot.RightController => "Right controller",
                _ => $"Tracker {(int)state.RotationPivot - (int)DragPivot.FirstTracker + 1}"
            });
            Text(g, PivotHint(state), new(SettingsRow(1, 0).X, RotationPivot.Bottom + 8, SettingsColumnWidth, 46), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
            return;
        }
        if (state.Mode == TeleportMode.Custom)
        {
            DrawCustomEditor(g, state);
            return;
        }
        var (heading, instructions) = state.Mode switch
        {
            TeleportMode.Circle => ("Circle Teleport", "Hold Action and aim at the center.\nRelease to start. Press Action to stop."),
            TeleportMode.Sweep => ("Sweep Teleport", "Hold Action and aim at the center.\nRelease to start. Press Action to stop."),
            TeleportMode.ControllerTurn => ("3D Space Drag", "Hold Action to move and turn your play space.\nRelease Action to let go."),
            TeleportMode.Fly => ("Flight Mode", state.Flight3D ? (state.DirectFlight ? "Rotate the Action controller to turn in 3D." : "Tilt the Action controller to keep turning.\nReturn it to its starting angle to fly straight.") : state.DirectFlight ? "Hold Action to fly where you point.\nRelease to let go." : "Hold Action. Tilt left or right to keep turning; return to the\nstarting angle to fly straight. Aim up or down to climb or dive."),
            TeleportMode.SpaceDrag => ("Space Drag", "Hold Action and pull with your controller.\nRelease to let go."),
            _ => ("Teleport", "Hold Action and aim at the floor.\nRelease when the ring lights up.")
        };
        Text(g, heading, new(teleportCategory ? 286 : 54, 141, 430, 44), 32, InterfaceStyle.Text, bold: true);
        Text(g, instructions, new(teleportCategory ? 286 : 54, 191, teleportCategory ? 450 : 674, 62), 21, InterfaceStyle.Text);
        if (state.Mode == TeleportMode.SpaceDrag)
            Button(g, KeepDrag, "Keep active", state.KeepDragActive);
        Button(g, Toggle, heading + (state.Enabled ? " on" : " off"), state.Enabled);
        Button(g, Reset, "Reset play space", available: state.Connected);
        using var divider = new Pen(InterfaceStyle.Button, 2);
        g.DrawLine(divider, teleportCategory ? 286 : 54, 282, 960, 282);
        if (state.Mode is TeleportMode.Circle or TeleportMode.Sweep) DrawPatternSettings(g, state);
        if (state.Mode == TeleportMode.Normal) DrawTurnSettings(g, state.Turn);
        if (state.Mode is TeleportMode.SpaceDrag or TeleportMode.ControllerTurn or TeleportMode.Fly)
        {
            if (state.Mode == TeleportMode.ControllerTurn)
                DrawMotionWarning(g, "Warning: 3D Space Drag can cause motion sickness.");
            else if (state.Mode == TeleportMode.Fly)
                DrawMotionWarning(g, "Warning: Flight Mode can cause motion sickness.");
            else if (state.KeepDragActive)
                Text(g, "In teleport modes, hold Action away from the floor to drag.", new(54, 253, 674, 24), HintTextSize, InterfaceStyle.Text);
            foreach (var control in SpaceDragControls(state))
            {
                if (control.Action == DashboardAction.None)
                    Text(g, control.Label, control.Bounds, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
                else if (control.Action == DashboardAction.ResistanceLock)
                {
                    Button(g, control.Bounds, "", control.Selected && control.Enabled, available: control.Enabled);
                    using var pen = new Pen(control.Enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, 2.4f);
                    int x = control.Bounds.X + 12, y = control.Bounds.Y + 10;
                    g.DrawArc(pen, x + (control.Selected ? 3 : 10), y, 13, 15, 180, 180);
                    g.DrawLine(pen, x + 3 + (control.Selected ? 0 : 7), y + 7, x + 3 + (control.Selected ? 0 : 7), y + 12);
                    if (control.Selected) g.DrawLine(pen, x + 16, y + 7, x + 16, y + 12);
                    g.DrawRectangle(pen, x, y + 12, 19, 13);
                }
                else Button(g, control.Bounds, control.Label, control.Selected && control.Enabled, available: control.Enabled);
            }
        }
    }

    /// <summary>Line under the rotation pivot row: what the chosen tracker is, or that it is missing and the headset is used.</summary>
    internal static string PivotHint(PanelState state)
    {
        int count = state.TrackerNames?.Length ?? 0;
        if (state.RotationPivot < DragPivot.FirstTracker)
            return count == 0 ? "No SteamVR trackers connected." : $"{count} SteamVR tracker{(count == 1 ? "" : "s")} connected. Click to cycle.";
        int ordinal = state.RotationPivot - DragPivot.FirstTracker;
        return ordinal < count ? $"Tracker {ordinal + 1}: {state.TrackerNames![ordinal]}"
            : $"Tracker {ordinal + 1} is not connected. Using the headset instead.";
    }

    private static void DrawMotionWarning(Graphics g, string message)
    {
        var box = new Rectangle(54, 250, 916, 30); // centered on the panel (x 512)
        Text(g, message, Rectangle.Inflate(box, -8, 4), 21, Color.Gold, centered: true, bold: true, minSize: 21);
    }

    /// <summary>A flight speed (m/s, no upper limit) for a stepper's value box: plain up to 99999, then 100k, 2.5M, and so on, so a huge value still fits.</summary>
    internal static string SpeedText(decimal speed) => speed switch
    {
        < 100_000m => $"{speed:0.##}",
        < 1_000_000m => $"{speed / 1000:0.##}k",
        < 1_000_000_000m => $"{speed / 1_000_000:0.##}M",
        < 1_000_000_000_000m => $"{speed / 1_000_000_000:0.##}G",
        _ => $"{speed:0.##E+0}"
    };

    private static string GridButtonText(PanelState state) => state.ShowDragGrids ? "Hide boundaries" : "Show boundaries";

    private static string WallButtonText(PanelState state) => WallButtonText(state.PlacingWalls, state.WallCount);

    /// <summary>Label of the Place walls button, also used by the wrist menu's walls item.</summary>
    internal static string WallButtonText(bool placing, int wallCount) => placing ? "Cancel" : wallCount > 0 ? "Remove walls" : "Place walls";

    /// <summary>The walls button has its active outline while placing and while walls are placed (a press then removes them).</summary>
    internal static bool WallButtonActive(bool placing, int wallCount) => placing || wallCount > 0;

    /// <summary>The Floor offset stepper's value: Auto (below 0 cm) or the centimetres.</summary>
    internal static string FloorOffsetText(PanelState state) => state.FloorOffsetAuto ? "Auto" : $"{state.FloorOffsetCm}";

    internal static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Enabled, bool Selected)> SpaceDragControls(PanelState state)
    {
        bool is3D = state.Mode == TeleportMode.ControllerTurn;
        bool fly = state.Mode == TeleportMode.Fly;
        var settings = new List<(int X, int Y, string Label, string Value, DashboardAction Down, DashboardAction Up, bool Enabled)>
        {
            (54, 298, fly ? "Speed (m/s)" : "Drag multiplier", fly ? SpeedText(state.FlySpeed) : $"{(is3D ? state.TurnDragSteps * .25m : state.Drag.Multiplier):0.##}x",
                fly ? DashboardAction.FlySpeedDown : is3D ? DashboardAction.TurnDragDown : DashboardAction.MultiplierDown,
                fly ? DashboardAction.FlySpeedUp : is3D ? DashboardAction.TurnDragUp : DashboardAction.MultiplierUp, true),
            (286, 298, fly ? "Added accel. (m/s²)" : "Acceleration strength", fly ? $"{state.FlyAcceleration:0.##}" : $"{(is3D ? state.TurnStrength : state.Drag.AccelerationStrength):0.##}x",
                fly ? DashboardAction.FlyAccelerationDown : is3D ? DashboardAction.TurnStrengthDown : DashboardAction.StrengthDown,
                fly ? DashboardAction.FlyAccelerationUp : is3D ? DashboardAction.TurnStrengthUp : DashboardAction.StrengthUp, true),
            (54, 390, "Gravity", $"{state.Gravity}%", DashboardAction.GravityDown, DashboardAction.GravityUp, true),
            (fly ? 754 : 520, 298, "Movement resistance", $"{state.Resistance}%", DashboardAction.ResistanceDown, DashboardAction.ResistanceUp, true)
        };
        if (fly)
        {
            settings.Add((286, 390, "Top speed (m/s)", state.FlyTopSpeed > 0 ? SpeedText(state.FlyTopSpeed) : "Off", DashboardAction.FlyTopSpeedDown, DashboardAction.FlyTopSpeedUp, true));
            bool controllerSteering = state.FlyDirection != DragPivot.Headset;
            settings.Add((286, 482, "Controller pitch offset", controllerSteering ? $"{state.FlyPitchOffset:+0;-0;0}°" : "—", DashboardAction.FlyPitchDown, DashboardAction.FlyPitchUp, controllerSteering));
            settings.Add((520, 482, "Controller yaw offset", controllerSteering ? $"{state.FlyYawOffset:+0;-0;0}°" : "—", DashboardAction.FlyYawDown, DashboardAction.FlyYawUp, controllerSteering));
            settings.Add((520, 390, "Rotation smoothing", $"{state.FlyRotationSmoothing}%", DashboardAction.FlySmoothingDown, DashboardAction.FlySmoothingUp, true));
            settings.Add((520, 298, "Boost speed (m/s)", state.BoostSpeed > 0 ? SpeedText(state.BoostSpeed) : "Off", DashboardAction.BoostSpeedDown, DashboardAction.BoostSpeedUp, true));
        }
        else
        {
            settings.Add((520, 390, "Floor offset (cm)", FloorOffsetText(state), DashboardAction.FloorOffsetDown, DashboardAction.FloorOffsetUp, true));
            settings.Add((520, 482, "Ceiling height (cm)", state.CeilingCm < 100_000_000 ? $"{state.CeilingCm}" : $"{state.CeilingCm / 100000}km", DashboardAction.CeilingDown, DashboardAction.CeilingUp, true));
        }
        if (!fly)
            settings.Add((54, 482, "Air brake strength", $"{state.BrakeStrength}%", DashboardAction.BrakeStrengthDown, DashboardAction.BrakeStrengthUp, true));
        if (is3D)
            settings.Add((754, 298, "Rotation resistance", $"{state.SpinResistance}%", DashboardAction.SpinDown, DashboardAction.SpinUp, true));

        foreach (var (x, y, label, value, down, up, enabled) in settings)
        {
            yield return (new(x, y - 3, 206, 30), label, DashboardAction.None, false, false);
            int minusX = down == DashboardAction.SpinDown ? x + 9 : x;
            int plusX = is3D && up == DashboardAction.ResistanceUp ? x + 150 : x + 158;
            yield return (new(minusX, y + 31, 48, ModeControlHeight), MinusGlyph, down, enabled, false);
            yield return (new(minusX + 48, y + 31, plusX - minusX - 48, ModeControlHeight), value, DashboardAction.None, false, false);
            yield return (new(plusX, y + 31, 48, ModeControlHeight), "+", up, enabled, false);
        }

        if (is3D)
            yield return (new(718, 329, 45, ModeControlHeight), "", DashboardAction.ResistanceLock, true, state.ResistanceLocked);
        else if (!fly)
        {
            yield return (new(54, 605, 206, ModeControlHeight), state.HeightLocked ? "Height locked" : "Lock height", DashboardAction.DragHeightLock, true, state.HeightLocked);
            yield return (new(754, 329, 206, ModeControlHeight), "Use rotation", DashboardAction.DragRotate, true, state.DragRotate);
        }
        if (fly)
        {
            yield return (new(754, 513, 206, ModeControlHeight), "3D Flight",
                DashboardAction.Flight3D, true, state.Flight3D);
            yield return (new(754, 421, 206, ModeControlHeight), "Direct flight",
                DashboardAction.DirectFlight, true, state.DirectFlight);
            yield return (new(54, 479, 206, 30), "Fly direction", DashboardAction.None, false, false);
            yield return (new(54, 513, 206, ModeControlHeight), state.FlyDirection switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.RightController => "Right controller",
                _ => "Headset"
            }, DashboardAction.FlyDirection, true, false);
        }
        if (fly) yield break;
        yield return (new(754, 421, 206, ModeControlHeight), GridButtonText(state), DashboardAction.ShowDragGrids, true, state.ShowDragGrids);
        yield return (new(754, 513, 206, ModeControlHeight), WallButtonText(state), DashboardAction.DragWalls, true, WallButtonActive(state.PlacingWalls, state.WallCount));
        yield return (new(286, 513, 206, ModeControlHeight), "Ceiling bounce", DashboardAction.CeilingToggle, true, state.Ceiling);
        yield return (new(286, 421, 206, ModeControlHeight), "Floor bounce", DashboardAction.Bounce, true, state.Bounce);
    }
    public const int PointColumns = 7, MaxPoints = 256;
    private const int PointRowStep = 44, PointRowHeight = 38;
    /// <summary>The scrolling point table (cells are clipped to it); it ends above the Add point / Done row.</summary>
}
