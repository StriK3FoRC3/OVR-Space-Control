// Dashboard panel Space Drag page (soft glass): its row list (drawn and hit-tested alike) and its drawing.
internal sealed partial class DashboardPanel
{
    /// <summary>The main switch card sits at the right edge, 66 high, centred in the 100 px top block slot (y 126..226); slots A / B are left of it.</summary>
    internal const int MainTileWidth = 352;
    internal static readonly Rectangle MainTile = new(ContentRight - MainTileWidth, 143, MainTileWidth, 66);
    /// <summary>Width of the Reset play space button and the Keep active tile beside the main card (wide enough for the control text size).</summary>
    internal const int TopButtonWidth = 240;
    internal static readonly Rectangle ResetTile = new(MainTile.X - 12 - TopButtonWidth, 126, TopButtonWidth, 46), KeepTile = new(MainTile.X - 12 - TopButtonWidth, 180, TopButtonWidth, 46);
    /// <summary>Reset play space centred on the main card (the pages other than Space Drag): same x, width and height as <see cref="ResetTile"/>.</summary>
    internal static readonly Rectangle ResetCenteredTile = new(ResetTile.X, MainTile.Y + (MainTile.Height - 46) / 2, ResetTile.Width, 46);
    /// <summary>The page's two cards are the shared ones of the pages without a sidebar (same frame as the 3D Space Drag page).</summary>
    private static Rectangle MovementCard => LeftModeCard;
    private static Rectangle RoomCard => RightModeCard;

    /// <summary>The Space Drag page's controls in drawing order (the main switch first, so its glow lies under the rest).</summary>
    internal static List<PanelRow> SpaceDragRows(PanelState state)
    {
        Rectangle Move(int row) => CardRow(MovementCard, row);
        Rectangle Room(int row) => CardRow(RoomCard, row);
        return
        [
            new(RowKind.Main, MainTile, "Space Drag", "", DashboardAction.Toggle, On: state.Enabled),
            new(RowKind.Switch, KeepTile, "Keep active", "", DashboardAction.KeepDragActive, On: state.KeepDragActive),
            new(RowKind.Button, ResetTile, "Reset play space", "", DashboardAction.Reset, Enabled: state.Connected, Icon: GlassIcon.Reset),
            new(RowKind.Stepper, Move(0), "Drag multiplier", MultiplierText(state.Drag.Multiplier), DashboardAction.MultiplierDown, DashboardAction.MultiplierUp),
            new(RowKind.Stepper, Move(1), "Acceleration strength", MultiplierText(state.Drag.AccelerationStrength), DashboardAction.StrengthDown, DashboardAction.StrengthUp),
            new(RowKind.Stepper, Move(2), "Movement resistance", PercentText(state.Resistance), DashboardAction.ResistanceDown, DashboardAction.ResistanceUp),
            new(RowKind.Switch, CardHalf(MovementCard, 3, false), "Lock height", "", DashboardAction.DragHeightLock, On: state.HeightLocked),
            new(RowKind.Switch, CardHalf(MovementCard, 3, true), "Use rotation", "", DashboardAction.DragRotate, On: state.DragRotate),
            new(RowKind.Stepper, Move(4), "Gravity", PercentText(state.Gravity), DashboardAction.GravityDown, DashboardAction.GravityUp),
            new(RowKind.Stepper, Move(5), "Air brake strength", $"{state.BrakeStrength}%", DashboardAction.BrakeStrengthDown, DashboardAction.BrakeStrengthUp),
            new(RowKind.Stepper, Room(0), "Floor offset (cm)", FloorOffsetText(state), DashboardAction.FloorOffsetDown, DashboardAction.FloorOffsetUp),
            new(RowKind.Stepper, Room(1), "Ceiling height (cm)", CeilingText(state), DashboardAction.CeilingDown, DashboardAction.CeilingUp),
            new(RowKind.Switch, Room(2), "Floor bounce", "", DashboardAction.Bounce, On: state.Bounce),
            new(RowKind.Switch, Room(3), "Ceiling bounce", "", DashboardAction.CeilingToggle, On: state.Ceiling),
            new(RowKind.Switch, Room(4), "Show boundaries", "", DashboardAction.ShowDragGrids, On: state.ShowDragGrids),
            new(RowKind.Switch, Room(5), SpaceDragWallsLabel(state), "", DashboardAction.DragWalls, On: WallButtonActive(WallsPlacingShared(state), WallsCountShared(state)), Pending: WallsPlacingShared(state), PendingWord: WallRowPendingWord(state), PatternKey: WallsPatternKey)
        ];
    }

    private static string SpaceDragWallsLabel(PanelState state) => WallRowText(state);

    /// <summary>The Ceiling height stepper's value: the centimetres, or kilometres from 100 000 m up.</summary>
    internal static string CeilingText(PanelState state) => state.CeilingCm < 100_000_000 ? $"{state.CeilingCm}" : $"{state.CeilingCm / 100000}km";

    private static void DrawSpaceDragPage(Graphics g, PanelState state)
    {
        var rows = SpaceDragRows(state);
        DrawRow(g, rows[0]);
        var instructions = new List<string> { "Hold Action and pull with your controller.", "Release to let go." };
        if (state.KeepDragActive) instructions.Add("In teleport modes, hold Action off the floor to drag.");
        DrawTopBlock(g, "Space Drag", 16, ResetTile.X - 16 - 10, ResetTile.X - 16 - 10, TopBlockKind.Beside, SecondaryLines(instructions));
        GlassCard(g, MovementCard, "Movement", GlassIcon.ArrowRight);
        GlassCard(g, RoomCard, "Room", GlassIcon.Cube);
        for (int i = 1; i < rows.Count; i++) DrawRow(g, rows[i]);
    }
}
