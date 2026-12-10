// Dashboard panel custom pattern point table (soft glass): geometry, scroll maths, controls (drawn and hit-tested alike) and drawing; the other custom pages are in DashboardPanel.CustomPage.cs.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    /// <summary>The one card of the table; the list area (row numbers and cells, 8 whole rows) sits inside it, the scroll bar at its right.</summary>
    private static readonly Rectangle PointCard = new(ContentCardLeft, CardTop, ContentCardWidth, 406);
    private static readonly Rectangle PointListArea = new(PointCard.X + 12, 282, PointCard.Width - 60, 350);
    public static Rectangle PointListBounds => PointListArea;
    private const int PointNumberWidth = 43, PointCellLeft = 298, PointCellWidth = 107, PointCellStep = 110;
    // Add point sits at the title line's right; Cancel and Save (or Discard and Keep editing) under the card, the help line left of them.
    private static readonly Rectangle PointAdd = new(ContentRight - 140, 126, 140, 46), PointDone = new(ContentRight - 150, 658, 150, 46), PointCancel = new(ContentRight - 150 - 10 - 150, 658, 150, 46);
    private static readonly Rectangle PointHint = new(ContentCardLeft, 654, 562, 52);

    /// <summary>Cell of a point (list index) and field, at a pixel scroll offset.</summary>
    public static Rectangle PointCellBounds(int index, int field, int scroll) => new(PointCellLeft + field * PointCellStep, PointListArea.Y + index * PointRowStep - scroll, PointCellWidth, PointRowHeight);

    public static readonly Rectangle PointScrollTrack = new(PointCard.Right - 34, 282, 14, 350);
    internal static int PointScrollMax(int count) => Math.Max(0, Math.Max(0, count * PointRowStep - 6) - PointListArea.Height);

    /// <summary>The scroll offset that brings a point's row fully into view (unchanged when it already is).</summary>
    internal static int PointScrollToShow(int index, int scroll, int count)
    {
        int top = index * PointRowStep, bottom = top + PointRowHeight;
        if (top < scroll) scroll = top;
        else if (bottom > scroll + PointListArea.Height) scroll = bottom - PointListArea.Height;
        return Math.Clamp(scroll, 0, PointScrollMax(count));
    }

    public static Rectangle PointScrollThumb(int scroll, int count)
    {
        var track = PointScrollTrack;
        int max = PointScrollMax(count);
        int height = Math.Clamp(track.Height * PointListArea.Height / Math.Max(1, count * PointRowStep - 6), 30, track.Height);
        int offset = max == 0 ? 0 : (int)Math.Round(scroll * (track.Height - height) / (double)max);
        return new(track.X + 2, track.Y + offset, track.Width - 4, height);
    }

    /// <summary>Draws the custom pattern editor in the original purple instead of the user's accent colour.</summary>
    private static void DrawCustomEditor(Graphics g, PanelState state)
    {
        fixedPurple = true;
        InterfaceStyle.ApplyAccentQuietly(InterfaceStyle.Purple.ToArgb() & 0xffffff);
        try
        {
            if (CustomTablePage(state.Custom)) DrawCustomEditorCore(g, state);
            else DrawCustomPage(g, state);
        }
        finally
        {
            fixedPurple = false;
            InterfaceStyle.ApplyAccentQuietly(state.PlaySpaceCenterColor, state.AccentColor2);
        }
    }

    /// <summary>The controls of the point table page in drawing order: Save / Cancel (or Keep editing / Discard), Add point, then the cells that show inside the table.</summary>
    private static IEnumerable<(Rectangle Bounds, string Label, DashboardAction Action, bool Selected)> CustomControls(CustomEditorState editor, bool discardPrompt = false)
    {
        if (editor.EditScroll < 0 || editor.Pattern is not { } pattern) yield break;
        if (discardPrompt) yield return (PointCancel, "Discard", DashboardAction.DiscardChanges, false);
        yield return discardPrompt ? (PointDone, "Keep editing", DashboardAction.KeepEditing, false) : (PointDone, "Save", DashboardAction.DonePoints, false);
        if (!discardPrompt) yield return (PointCancel, "Cancel", DashboardAction.CancelPointEdit, false);
        if (pattern.Points.Length < MaxPoints && !discardPrompt)
            yield return (PointAdd, "Add point", DashboardAction.AddPoint, false);
        int scroll = Math.Clamp(editor.EditScroll, 0, PointScrollMax(pattern.Points.Length));
        for (int index = 0; index < pattern.Points.Length; index++)
        {
            // Only rows that show inside the table; the rest are neither drawn nor clickable.
            var row = PointCellBounds(index, 0, scroll);
            if (row.Bottom <= PointListArea.Top) continue;
            if (row.Top >= PointListArea.Bottom) break;
            for (int field = 0; field < PointColumns; field++)
                yield return (PointCellBounds(index, field, scroll), pattern.CellText(index, field),
                    DashboardAction.PointCell + index * PointColumns + field, false);
        }
    }

    private static void DrawCustomEditorCore(Graphics g, PanelState state)
    {
        var editor = state.Custom;
        string[] instructions = ["X moves left/right, Y sets height, Z moves forward/back.", "Yaw looks left/right, Pitch looks up/down, Roll tilts your head sideways."];
        DrawTopBlock(g, editor.Name ?? (editor.Selected >= 0 && editor.Names is { } names && editor.Selected < names.Length ? names[editor.Selected] : ""), ContentCardLeft, PointAdd.X - ContentCardLeft - 20, PointAdd.X - ContentCardLeft - 12, TopBlockKind.Beside, SecondaryLines(instructions));
        FillSurface(g, PointCard, CardRadius, InterfaceStyle.Card, .08f);
        if (editor.EditScroll >= 0 && editor.Pattern is { } rows && PointScrollMax(rows.Points.Length) > 0)
        {
            InterfaceStyle.FillRounded(g, PointScrollTrack, 7, InterfaceStyle.Background);
            InterfaceStyle.FillRounded(g, PointScrollThumb(Math.Clamp(editor.EditScroll, 0, PointScrollMax(rows.Points.Length)), rows.Points.Length), 5, InterfaceStyle.Knob);
        }
        foreach (var (bounds, label, action, selected) in CustomControls(editor, state.DiscardPrompt))
        {
            bool tableCell = action >= DashboardAction.PointCell && action < DashboardAction.PointCell + MaxPoints * PointColumns;
            if (tableCell)
            {
                using var outerClip = g.Clip;
                g.SetClip(PointListArea);
                ButtonTile(g, bounds, label, null, selected, true, 8, TableTextSize);
                g.Clip = outerClip;
            }
            else
            {
                if (IsDestructive(action)) destructiveTargets.Add(bounds);
                ButtonTile(g, bounds, label, null, selected, true, 14);
            }
        }
        if (editor.EditScroll >= 0 && editor.Pattern is { } pattern)
        {
            string[] labels = ["X (m)", "Y (m)", "Z (m)", "Yaw (°)", "Pitch (°)", "Roll (°)", "Time (ms)"];
            if (state.DiscardPrompt) Text(g, "Discard changes?", PointHint, ControlTextSize, InterfaceStyle.Text, middle: true, minSize: ControlTextSize);
            else Text(g, "Select a cell to edit. A dash skips its value.\nTime is the travel duration with Smooth movement.",
                PointHint, 18, InterfaceStyle.Muted, middle: true, minSize: 18);
            for (int field = 0; field < labels.Length; field++)
            {
                var cell = PointCellBounds(0, field, 0);
                Text(g, labels[field], new(cell.Left, 244, cell.Width, 32), TableTextSize, InterfaceStyle.Text, centered: true, minSize: TableTextSize);
            }
            int scroll = Math.Clamp(editor.EditScroll, 0, PointScrollMax(pattern.Points.Length));
            using var tableClip = g.Clip;
            g.SetClip(PointListArea);
            for (int index = 0; index < pattern.Points.Length; index++)
            {
                var cell = PointCellBounds(index, 0, scroll);
                if (cell.Bottom <= PointListArea.Top) continue;
                if (cell.Top >= PointListArea.Bottom) break;
                Text(g, $"{index + 1}", new(PointListArea.X, cell.Top, PointNumberWidth, cell.Height), TableTextSize, InterfaceStyle.Muted, centered: true, minSize: TableTextSize);
            }
            g.Clip = tableClip;
        }
    }
}
