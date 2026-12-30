// Dashboard panel Gimmicks tab: the Freeze and Swing pages (soft glass): their cells (read by GimmickCells) and the pages' Hit / Draw hooks.
internal sealed partial class DashboardPanel
{
    /// <summary>The two cells of the Freeze page.</summary>
    private static List<GimmickCell> FreezeCells(PanelState state) =>
    [
        new(RowKind.Switch, "Freeze height", "", DashboardAction.FreezeHeight, On: state.FreezeHeight,
            Hint: "Pins your height too. You can sit down and stay standing in VR."),
        new(RowKind.Switch, "Freeze trackers", "", DashboardAction.FreezeTrackers, On: state.FreezeTrackers,
            Hint: "Trackers stay in place. They still turn. Height is held only with Freeze height.")
    ];

    /// <summary>The five cells of the Swing page.</summary>
    private static List<GimmickCell> SwingCells(PanelState state) =>
    [
        new(RowKind.Stepper, "Pivot height (cm)", $"{state.SwingPivotCm}", DashboardAction.SwingPivotDown, DashboardAction.SwingPivotUp,
            Hint: "Above your real floor."),
        new(RowKind.Stepper, "Boost strength (%)", $"{state.SwingBoostPercent}", DashboardAction.SwingBoostDown, DashboardAction.SwingBoostUp,
            Hint: state.SwingKick ? "How hard one kick push is." : "How hard one Boost push is."),
        new(RowKind.Stepper, "Brake strength (%)", $"{state.SwingBrakePercent}", DashboardAction.SwingBrakeDown, DashboardAction.SwingBrakeUp,
            Hint: "Holding Reset slows you until you rest at the start. 0 = off."),
        new(RowKind.Segment, "Direction from", "Center|Headset", DashboardAction.SwingFromCenter, On: !state.SwingFromCenter,
            Hint: state.SwingFromCenter ? "Swings along the play space, not where you look." : "Swings toward where you look when you turn it on."),
        new(RowKind.Switch, "Kick to push", "", DashboardAction.SwingKick, On: state.SwingKick,
            Hint: !state.SwingKick ? "Kick forward to push the swing. Needs foot trackers."
                : state.SwingKickNoFeet ? "No foot trackers found." : "Kick forward as you swing forward: one push. Boost does not push.")
    ];

    internal static (DashboardAction Action, Rectangle Bounds) HitFreezePage(Point p, PanelState state) => HitGimmickRows(Gimmicks.FreezePage, p, state);
    internal static void DrawFreezePage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.FreezePage, state);
    internal static (DashboardAction Action, Rectangle Bounds) HitSwingPage(Point p, PanelState state) => HitGimmickRows(Gimmicks.SwingPage, p, state);
    internal static void DrawSwingPage(Graphics g, PanelState state) => DrawGimmickBody(g, Gimmicks.SwingPage, state);
}
