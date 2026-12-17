// Dashboard panel Render entry point and the text and button list helpers it uses.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    public void Render(PanelState state)
    {
        hoverShapes.Clear();
        pressShapes.Clear();
        BeginLitRecord();
        try { RenderPage(state); }
        finally
        {
            litCanvas = null; // only a Render in progress records lit tiles
            LitDrawnTime = LitPattern.Time;
        }
    }

    private void RenderPage(PanelState state)
    {
        InterfaceStyle.SetAccent(state.PlaySpaceCenterColor, state.AccentColor2);
        destructiveContent.Clear();
        destructiveTargets.Clear();
        // Hover turns red on the buttons that throw something away; each one registers its tile when it is drawn (DrawRow, CustomControls), so no other control at that rectangle turns red.
        using var g = Graphics.FromImage(Frame);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        DrawBackdrop(g);
        DrawHeader(g, state, logo);
        DrawFooter(g, state);
        bool gimmicks = GimmicksShown(state);
        bool info = state.InfoOpen && !state.SettingsOpen;
        bool teleportCategory = !state.SettingsOpen && !gimmicks && !info && IsTeleportCategory(state.Mode);
        // A gimmick (Australian or Spiderman mode) replaces the selected mode with Space Drag: its settings show, but no tab is lit. The Gimmicks tab is lit while that page is open.
        int activeIndex = state.SettingsOpen || info ? -1 : gimmicks ? GimmicksTabIndex : state.AustralianMode || state.SpidermanMode ? -1 : Array.FindIndex(Modes,
            item => item.Mode == (teleportCategory ? TeleportMode.Teleport : state.Mode));
        DrawTabs(g, activeIndex);
        if (ModePageShown(state))
        {
            DrawModePage(g, state);
            return;
        }
        if (teleportCategory)
        {
            DrawTeleportSidebar(g, state);
            if (state.Mode == TeleportMode.Custom)
            {
                DrawCustomEditor(g, state);
            }
            else DrawTeleportPage(g, state);
            return;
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
        if (state.SettingsOpen && state.CenterColorPickerOpen) { DrawColorPickerPage(g, state); return; }
        if (state.SettingsOpen && state.DebugPageOpen) { DrawDebugPage(g, state); return; }
        if (state.SettingsOpen && !state.WristSettingsOpen) { DrawSettingsPage(g, state); return; }
        if (state.SettingsOpen && state.WristSettingsOpen)
        {
            if (state.WristLayoutOpen) DrawWristLayoutEditor(g, state);
            else DrawWristSettings(g, state);
        }
    }

    /// <summary>Line under the rotation pivot row: what the chosen tracker is, or that it is missing and the headset is used.</summary>
    internal static string PivotHint(PanelState state) => PivotHint(state, state.RotationPivot, "Using the headset instead.");

    /// <summary>The same line for any pivot choice (Snap Roll has its own): <paramref name="missing"/> is what happens when the chosen tracker is not connected.</summary>
    internal static string PivotHint(PanelState state, DragPivot pivot, string missing)
    {
        int count = state.TrackerNames?.Length ?? 0;
        if (pivot < DragPivot.FirstTracker)
            return count == 0 ? "No SteamVR trackers connected." : $"{count} SteamVR tracker{(count == 1 ? "" : "s")} connected. Click to cycle.";
        int ordinal = pivot - DragPivot.FirstTracker;
        return ordinal < count ? $"Tracker {ordinal + 1}: {state.TrackerNames![ordinal]}"
            : $"Tracker {ordinal + 1} is not connected. {missing}";
    }

    /// <summary>The chip text of a pivot chooser.</summary>
    internal static string PivotText(DragPivot pivot) => pivot switch
    {
        DragPivot.LeftController => "Left controller",
        DragPivot.Headset => "Headset",
        DragPivot.RightController => "Right controller",
        _ => $"Tracker {(int)pivot - (int)DragPivot.FirstTracker + 1}"
    };

    /// <summary>A flight speed (m/s, no upper limit) for a stepper's value box: plain up to 99999, then 100k, 2.5M, and so on, so a huge value still fits.</summary>
    internal static string SpeedText(decimal speed) => speed switch
    {
        < 100_000m => $"{speed:0.##}",
        < 1_000_000m => $"{speed / 1000:0.##}k",
        < 1_000_000_000m => $"{speed / 1_000_000:0.##}M",
        < 1_000_000_000_000m => $"{speed / 1_000_000_000:0.##}G",
        _ => $"{speed:0.##E+0}"
    };

    /// <summary>
    /// Label of the walls button on the wrist menu (the pages use <see cref="WallRowText"/>): Place walls (none), Cancel (fresh placing), Edit walls (walls placed),
    /// Remove walls (walls placed but editing is not possible now, or edit mode: a press removes all).
    /// </summary>
    internal static string WallButtonText(bool placing, int wallCount, bool editing = false, bool editBlocked = false) =>
        editing ? "Remove walls" : placing ? "Cancel" : wallCount > 0 ? (editBlocked ? "Remove walls" : "Edit walls") : "Place walls";

    /// <summary>The walls button has its active outline while placing and while walls are placed (a press then edits or removes them).</summary>
    internal static bool WallButtonActive(bool placing, int wallCount) => placing || wallCount > 0;

    /// <summary>Either walls button started placing: the list is shared, so every walls row and the wrist item show the same state.</summary>
    internal static bool WallsPlacingShared(PanelState state) => state.PlacingWalls || state.PlacingSpidermanWalls;

    /// <summary>The shared wall count (the two counts are the same list; a state may set only one of them).</summary>
    internal static int WallsCountShared(PanelState state) => Math.Max(state.WallCount, state.SpidermanWallCount);

    /// <summary>The pattern key of every walls row: the label changes with the state (Place / Placing / Edit / Remove walls), the lit pattern must not.</summary>
    internal const string WallsPatternKey = "Walls";

    /// <summary>Label of the walls row on the Space Drag, 3D Space Drag and Spiderman pages (the shared state of the walls button).</summary>
    internal static string WallRowText(PanelState state) =>
        WallsPlacingShared(state) && !state.EditingWalls ? "Placing walls" : WallButtonText(false, WallsCountShared(state), state.EditingWalls && WallsPlacingShared(state), state.WallEditBlocked);

    /// <summary>
    /// The word beside the walls row's orange (pending) switch: "Cancel" while placing fresh (a press cancels), "Editing" in Edit walls mode
    /// (the label reads Remove walls there and a press removes all, so "Cancel" would promise the wrong thing).
    /// </summary>
    internal static string WallRowPendingWord(PanelState state) => state.EditingWalls && WallsPlacingShared(state) ? "Editing" : "Cancel";

    /// <summary>The Floor offset stepper's value: Auto (below 0 cm) or the centimetres.</summary>
    internal static string FloorOffsetText(PanelState state) => state.FloorOffsetAuto ? "Auto" : $"{state.FloorOffsetCm}";

    public const int PointColumns = 7, MaxPoints = 256;
    private const int PointRowStep = 44, PointRowHeight = 38;
    /// <summary>The scrolling point table (cells are clipped to it); it ends above the Add point / Done row.</summary>
}
