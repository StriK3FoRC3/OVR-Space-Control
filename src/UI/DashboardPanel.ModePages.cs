// Dashboard panel 3D Space Drag and Flight Mode pages (soft glass): their row lists (drawn and hit-tested alike), the mode page dispatch and drawing.
internal sealed partial class DashboardPanel
{
    /// <summary>The two cards of the pages without a sidebar (<see cref="WideCardWidth"/> = 544 wide, <see cref="CardGap"/> 12 apart): they end 14 px under the sixth row.</summary>
    internal static readonly Rectangle LeftModeCard = new(ContentLeft, CardTop, WideCardWidth, CardHeightFor(6)), RightModeCard = new(RightCardLeft, CardTop, WideCardWidth, CardHeightFor(6));

    /// <summary>The controls of the shown mode page (also the Teleport, Circle and Sweep pages) in drawing order (the main switch first, so its glow lies under the rest).</summary>
    internal static List<PanelRow> ModeRows(PanelState state) => state.Mode switch
    {
        TeleportMode.SpaceDrag3D => Drag3DRows(state),
        TeleportMode.Flight => FlightRows(state),
        TeleportMode.Teleport or TeleportMode.Circle or TeleportMode.Sweep => TeleportRows(state),
        _ => SpaceDragRows(state)
    };

    /// <summary>The motion badge's text size, and its width: 40 (pad 12 + icon 20 + gap 8) + the one-line text width (bold, measured) + 12 pad.</summary>
    internal const int MotionBadgeTextSize = 18, MotionBadgeWidth = 269;
    /// <summary>The motion badge: 34 high, centred on the title's centre y, 12 px left of the Reset tile (the same rectangle on both pages).</summary>
    internal static Rectangle MotionBadgeTile => new(ResetTile.X - 12 - MotionBadgeWidth, TitleCenterY - 17, MotionBadgeWidth, 34);

    /// <summary>The top row of the 3D Space Drag and Flight pages: the main switch, Reset centred on the main card and the motion warning badge beside the title on one line (slot B stays empty).</summary>
    private static IEnumerable<PanelRow> MotionPageTopRows(PanelState state, string page) =>
    [
        new(RowKind.Main, MainTile, page, "", DashboardAction.Toggle, On: state.Enabled),
        new(RowKind.Button, ResetCenteredTile, "Reset play space", "", DashboardAction.Reset, Enabled: state.Connected, Icon: GlassIcon.Reset),
        new(RowKind.Badge, MotionBadgeTile, "Can cause motion sickness", "", DashboardAction.None)
    ];

    private static List<PanelRow> Drag3DRows(PanelState state)
    {
        Rectangle Move(int row) => CardRow(LeftModeCard, row);
        Rectangle Room(int row) => CardRow(RightModeCard, row);
        var rotation = new PanelRow(RowKind.Stepper, Move(3), "Rotation resistance", $"{state.SpinResistance}%", DashboardAction.SpinDown, DashboardAction.SpinUp, LabelReserve: 40);
        var rows = new List<PanelRow>(MotionPageTopRows(state, "3D Space Drag"))
        {
            new(RowKind.Stepper, Move(0), "Drag multiplier", QuarterStepsText(state.TurnDragSteps), DashboardAction.TurnDragDown, DashboardAction.TurnDragUp),
            new(RowKind.Stepper, Move(1), "Acceleration strength", MultiplierText(state.TurnStrength), DashboardAction.TurnStrengthDown, DashboardAction.TurnStrengthUp),
            new(RowKind.Stepper, Move(2), "Movement resistance", PercentText(state.Resistance), DashboardAction.ResistanceDown, DashboardAction.ResistanceUp, LabelReserve: 40),
            rotation,
            // The lock: 44 px circle 8 px left of the pills, centred on the gap between the Movement and Rotation resistance rows (it links the two), hit area 50 x 50.
            new(RowKind.IconButton, new(rotation.Pill.X - 55, rotation.Tile.Y - (RowStep - RowHeight) / 2 - 25, 50, 50), "", "", DashboardAction.ResistanceLock, On: state.ResistanceLocked,
                Icon: state.ResistanceLocked ? GlassIcon.Lock : GlassIcon.LockOpen),
            new(RowKind.Stepper, Move(4), "Gravity", PercentText(state.Gravity), DashboardAction.GravityDown, DashboardAction.GravityUp),
            new(RowKind.Stepper, Move(5), "Air brake strength", $"{state.BrakeStrength}%", DashboardAction.BrakeStrengthDown, DashboardAction.BrakeStrengthUp),
            new(RowKind.Stepper, Room(0), "Floor offset (cm)", FloorOffsetText(state), DashboardAction.FloorOffsetDown, DashboardAction.FloorOffsetUp),
            new(RowKind.Stepper, Room(1), "Ceiling height (cm)", CeilingText(state), DashboardAction.CeilingDown, DashboardAction.CeilingUp),
            new(RowKind.Switch, Room(2), "Floor bounce", "", DashboardAction.Bounce, On: state.Bounce),
            new(RowKind.Switch, Room(3), "Ceiling bounce", "", DashboardAction.CeilingToggle, On: state.Ceiling),
            new(RowKind.Switch, Room(4), "Show boundaries", "", DashboardAction.ShowDragGrids, On: state.ShowDragGrids),
            new(RowKind.Switch, Room(5), SpaceDragWallsLabel(state), "", DashboardAction.DragWalls, On: WallButtonActive(WallsPlacingShared(state), WallsCountShared(state)), Pending: WallsPlacingShared(state), PendingWord: WallRowPendingWord(state), PatternKey: WallsPatternKey)
        };
        return rows;
    }

    private static List<PanelRow> FlightRows(PanelState state)
    {
        Rectangle Speed(int row) => CardRow(LeftModeCard, row);
        Rectangle Steer(int row) => CardRow(RightModeCard, row);
        bool controllerSteering = state.FlyDirection != DragPivot.Headset;
        return new List<PanelRow>(MotionPageTopRows(state, "Flight Mode"))
        {
            new(RowKind.Stepper, Speed(0), "Speed (m/s)", SpeedText(state.FlySpeed), DashboardAction.FlySpeedDown, DashboardAction.FlySpeedUp),
            new(RowKind.Stepper, Speed(1), "Added accel. (m/s²)", $"{state.FlyAcceleration:0.##}", DashboardAction.FlyAccelerationDown, DashboardAction.FlyAccelerationUp),
            new(RowKind.Stepper, Speed(2), "Top speed (m/s)", state.FlyTopSpeed > 0 ? SpeedText(state.FlyTopSpeed) : "Off", DashboardAction.FlyTopSpeedDown, DashboardAction.FlyTopSpeedUp),
            new(RowKind.Stepper, Speed(3), "Boost speed (m/s)", state.BoostSpeed > 0 ? SpeedText(state.BoostSpeed) : "Off", DashboardAction.BoostSpeedDown, DashboardAction.BoostSpeedUp),
            new(RowKind.Stepper, Speed(4), "Movement resistance", $"{state.Resistance}%", DashboardAction.ResistanceDown, DashboardAction.ResistanceUp),
            new(RowKind.Stepper, Speed(5), "Gravity", $"{state.Gravity}%", DashboardAction.GravityDown, DashboardAction.GravityUp),
            ControllerChoice(Steer(0), "Fly direction", state.FlyDirection switch
            {
                DragPivot.LeftController => "Left controller",
                DragPivot.RightController => "Right controller",
                _ => "Headset"
            }, DashboardAction.FlyDirection),
            new(RowKind.Switch, Steer(1), "Direct flight", "", DashboardAction.DirectFlight, On: state.DirectFlight),
            new(RowKind.Switch, Steer(2), "3D Flight", "", DashboardAction.Flight3D, On: state.Flight3D),
            new(RowKind.Stepper, Steer(3), "Rotation smoothing", $"{state.FlyRotationSmoothing}%", DashboardAction.FlySmoothingDown, DashboardAction.FlySmoothingUp),
            new(RowKind.Stepper, Steer(4), "Controller pitch offset", controllerSteering ? $"{state.FlyPitchOffset:+0;-0;0}°" : "—", DashboardAction.FlyPitchDown, DashboardAction.FlyPitchUp,
                Enabled: controllerSteering),
            new(RowKind.Stepper, Steer(5), "Controller yaw offset", controllerSteering ? $"{state.FlyYawOffset:+0;-0;0}°" : "—", DashboardAction.FlyYawDown, DashboardAction.FlyYawUp,
                Enabled: controllerSteering)
        };
    }

    /// <summary>The instruction sentence of a mode page (the words of the old two-line texts; they are wrapped to the width left of slots A and B).</summary>
    private static string ModeInstructions(PanelState state) => state.Mode switch
    {
        TeleportMode.SpaceDrag3D => "Hold Action to move and turn your play space. Release Action to let go.",
        TeleportMode.Flight => state.Flight3D
            ? state.DirectFlight ? "Rotate the Action controller to turn in 3D." : "Tilt the Action controller to keep turning. Return it to its starting angle to fly straight."
            : state.DirectFlight ? "Hold Action to fly where you point. Release to let go."
            : "Hold Action. Tilt left or right to keep turning; return to the starting angle to fly straight. Aim up or down to climb or dive.",
        _ => ""
    };

    /// <summary>Breaks <paramref name="text"/> into lines at spaces so that each line is at most <paramref name="width"/> px wide.</summary>
    private static List<string> WrapLines(Graphics g, string text, int width, int size)
    {
        var lines = new List<string>();
        string line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && TextWidth(g, next, size) > width) { lines.Add(line); line = word; }
            else line = next;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>Draws a page: main switch, title, instructions, the two cards, then every other row.</summary>
    private static void DrawModePage(Graphics g, PanelState state)
    {
        if (state.Mode == TeleportMode.SpaceDrag) { DrawSpaceDragPage(g, state); return; }
        bool fly = state.Mode == TeleportMode.Flight;
        var rows = ModeRows(state);
        DrawRow(g, rows[0]);
        // The lines stay left of slots A and B (x up to 548).
        DrawTopBlock(g, rows[0].Label, 16, ResetTile.X - 16 - 10, ResetTile.X - 16 - 10, TopBlockKind.Beside, SecondaryLines(WrapLines(g, ModeInstructions(state), ResetTile.X - 16 - 34, 18)));
        GlassCard(g, LeftModeCard, fly ? "Speed" : "Movement", fly ? GlassIcon.Gauge : GlassIcon.ArrowRight);
        GlassCard(g, RightModeCard, fly ? "Steering" : "Room", fly ? GlassIcon.Compass : GlassIcon.Cube);
        for (int i = 1; i < rows.Count; i++) DrawRow(g, rows[i]);
    }
}
