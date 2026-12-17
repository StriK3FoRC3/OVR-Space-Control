// Dashboard panel Gimmicks tab: the Rubber Band page (soft glass): its ten cells (read by GimmickCells), the value texts and the page's Hit / Draw hooks.
internal sealed partial class DashboardPanel
{
    /// <summary>The ten cells of the Rubber Band page, two per grid row (left then right), five rows.</summary>
    private static List<GimmickCell> RubberBandCells(PanelState state) =>
    [
        new(RowKind.Stepper, "Springiness", PercentText(state.RubberBandSpringiness), DashboardAction.RubberBandSpringinessDown, DashboardAction.RubberBandSpringinessUp,
            Hint: "How far it swings past the anchor."),
        new(RowKind.Stepper, "Band strength", PercentText(state.RubberBandStrength), DashboardAction.RubberBandStrengthDown, DashboardAction.RubberBandStrengthUp,
            Hint: "How hard the band pulls you back."),
        new(RowKind.Stepper, "Movement resistance", PercentText(state.RubberBandResistance), DashboardAction.RubberBandResistanceDown, DashboardAction.RubberBandResistanceUp,
            Hint: "Slows you down while the band pulls."),
        new(RowKind.Stepper, "Rotation resistance", PercentText(state.RubberBandTurnResistance), DashboardAction.RubberBandTurnResistanceDown, DashboardAction.RubberBandTurnResistanceUp,
            Hint: "3D mode: slows your turn. 100% stops it."),
        new(RowKind.Stepper, "Gravity", PercentText(state.RubberBandGravity), DashboardAction.RubberBandGravityDown, DashboardAction.RubberBandGravityUp,
            Hint: "Pulls the band's rest point down."),
        new(RowKind.Switch, "Floor collision", "", DashboardAction.RubberBandFloor, On: state.RubberBandFloor,
            Hint: "You can't go through the floor."),
        new(RowKind.Stepper, "Drag multiplier", QuarterStepsText(state.RubberBandDragSteps), DashboardAction.RubberBandDragDown, DashboardAction.RubberBandDragUp,
            Hint: "How far one pull moves you."),
        new(RowKind.Stepper, "Acceleration strength", MultiplierText(state.RubberBandAcceleration), DashboardAction.RubberBandAccelerationDown, DashboardAction.RubberBandAccelerationUp,
            Hint: "Moves you extra far when you pull fast."),
        new(RowKind.Switch, "3D mode", "", DashboardAction.RubberBand3D, On: state.RubberBand3D,
            Hint: "Dragging also turns you, like 3D Space Drag."),
        new(RowKind.Switch, "Return rotation", "", DashboardAction.RubberBandReturnRotation, On: state.RubberBandReturnRotation,
            Hint: "Off: the band doesn't turn you back.")
    ];

    internal static (DashboardAction Action, Rectangle Bounds) HitRubberBandPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.RubberBandPage, p, state);

    internal static void DrawRubberBandPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.RubberBandPage, state);
}
