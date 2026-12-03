// Dashboard panel custom pattern editor: point table geometry and drawing, pattern and turn settings.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    private static readonly Rectangle PointListArea = new(286, 287, 656, 313);
    public static Rectangle PointListBounds => PointListArea;

    /// <summary>Cell of a point (list index) and field, at a pixel scroll offset.</summary>
    public static Rectangle PointCellBounds(int index, int field, int scroll) => new(335 + field * 87, PointListArea.Y + index * PointRowStep - scroll, 84, PointRowHeight);

    public static readonly Rectangle PointScrollTrack = new(948, 287, 14, 313);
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

    private static void DrawCustomEditor(Graphics g, PanelState state)
    {
        fixedPurple = true;
        try { DrawCustomEditorCore(g, state); }
        finally { fixedPurple = false; }
    }

    private static void DrawCustomEditorCore(Graphics g, PanelState state)
    {
        var editor = state.Custom;
        string heading = editor.Selected < 0 ? "Custom pattern" : editor.Naming ? "Rename pattern" : editor.Name ?? "";
        string instructions =
            editor.EditScroll >= 0 ? "X moves left/right, Y sets height, Z moves forward/back.\nYaw looks left/right, Pitch looks up/down, Roll tilts your head sideways." :
            editor.ConfirmDelete ? "Delete this pattern permanently?" :
            editor.Selected >= 0 && editor.Naming ? "Enter the new name, then choose Done or Save." :
            editor.Selected >= 0 ? "Hold Action to aim. Release to start at the pointer.\nPress Action to stop. Use Reset to restore your play space." :
            "Center your play space before recording.\nHold Action to drag with Space Drag on. Press Reset to record a point.";
        Text(g, heading, new(286, 144, editor.EditScroll >= 0 ? 514 : 614, 41), 32, InterfaceStyle.Text, bold: true);
        Text(g, instructions, new(286, 186, editor.Selected >= 0 && editor.EditScroll < 0 ? 463 : 674, 62),
            editor.EditScroll >= 0 ? 19 : editor.Selected < 0 ? 18 : 22, InterfaceStyle.Text);
        if (editor.Selected < 0)
            Text(g, editor.HeadsetPose ?? "Headset tracking unavailable", new(286, 248, 674, 46), HintTextSize, InterfaceStyle.Text);
        if (editor.Selected < 0) Text(g, "Pattern name", new(286, 295, 152, 48), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        if (editor.EditScroll >= 0 && editor.Pattern is { } rows)
        {
            if (PointScrollMax(rows.Points.Length) > 0)
            {
                InterfaceStyle.FillRounded(g, PointScrollTrack, 6, Color.FromArgb(42, 42, 42));
                InterfaceStyle.FillRounded(g, PointScrollThumb(Math.Clamp(editor.EditScroll, 0, PointScrollMax(rows.Points.Length)), rows.Points.Length), 5, Color.FromArgb(110, 110, 110));
            }
        }
        foreach (var (bounds, label, action, selected) in CustomControls(editor, state.DiscardPrompt))
        {
            if (action != DashboardAction.DeletePattern)
            {
                bool tableCell = action >= DashboardAction.PointCell && action < DashboardAction.PointCell + MaxPoints * PointColumns;
                if (tableCell)
                {
                    using var outerClip = g.Clip;
                    g.SetClip(PointListArea);
                    Button(g, bounds, label, selected, textSize: TableTextSize);
                    g.Clip = outerClip;
                }
                else Button(g, bounds, label, selected);
                continue;
            }
            Button(g, bounds, "");
            void DrawDelete(Graphics target)
            {
                using var pen = new Pen(InterfaceStyle.Text, 2);
                int x = bounds.Left + 15, y = bounds.Top + 15;
                target.DrawRectangle(pen, x + 2, y + 3, 13, 15);
                target.DrawLine(pen, x, y + 2, x + 17, y + 2);
                target.DrawLine(pen, x + 6, y - 1, x + 11, y - 1);
                Text(target, label, new(bounds.Left + 34, bounds.Top, bounds.Width - 40, bounds.Height), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            }
            DrawDelete(g);
            if (destructiveTargets.Contains(bounds)) destructiveContent[bounds] = DrawDelete;
        }
        if (editor.EditScroll >= 0 && editor.Pattern is { } pattern)
        {
            string[] labels = ["X (m)", "Y (m)", "Z (m)", "Yaw (°)", "Pitch (°)", "Roll (°)", "Time (ms)"];
            if (state.DiscardPrompt) Text(g, "Discard your changes?", PointHint, ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            else Text(g, "Select a cell to edit. A dash skips its value.\nTime is the travel duration in Smooth Transition.",
                PointHint, HintTextSize, InterfaceStyle.Text);
            for (int field = 0; field < labels.Length; field++)
            {
                var cell = PointCellBounds(0, field, 0);
                Text(g, labels[field], new(cell.Left, 252, cell.Width, 31), TableTextSize, InterfaceStyle.Text, centered: true, minSize: TableTextSize);
            }
            int scroll = Math.Clamp(editor.EditScroll, 0, PointScrollMax(pattern.Points.Length));
            using var tableClip = g.Clip;
            g.SetClip(PointListArea);
            for (int index = 0; index < pattern.Points.Length; index++)
            {
                var cell = PointCellBounds(index, 0, scroll);
                if (cell.Bottom <= PointListArea.Top) continue;
                if (cell.Top >= PointListArea.Bottom) break;
                Text(g, $"{index + 1}", new(286, cell.Top, 43, cell.Height), TableTextSize, InterfaceStyle.Muted, centered: true, minSize: TableTextSize);
            }
            g.Clip = tableClip;
        }
        else if (editor.Selected >= 0 && !editor.ConfirmDelete && !editor.Naming)
        {
            Text(g, editor.PointCount == 1 ? "1 saved point" : $"{editor.PointCount} saved points", new(286, 281, 340, 32), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
            Text(g, "Repeat pattern", new(520, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, "Point order", new(754, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, "Interval (ms)", new(286, 362, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Text(g, $"{editor.IntervalMs}", new(334, 395, 110, ModeControlHeight), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        else if (editor.Selected < 0)
            Text(g, editor.PointCount == 1 ? "1 point recorded" : $"{editor.PointCount} points recorded", new(286, 535, 368, 33), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
    }

    private static void DrawTurnSettings(Graphics g, TurnControls settings)
    {
        Text(g, "Turn multiplier", new(286, 295, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, TurnMinus, MinusGlyph, available: settings.Enabled);
        Button(g, TurnPlus, "+", available: settings.Enabled);
        Text(g, $"{settings.Multiplier:0.##}×", new(334, 330, 110, ModeControlHeight), ControlTextSize,
            settings.Enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
        Text(g, "Movement", new(754, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Transition, settings.SmoothTransition ? "Smooth Transition" : "Teleport", settings.SmoothTransition);
        if (settings.SmoothTransition)
        {
            Text(g, "Travel time (ms)", new(520, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, TransitionTimeMinus, MinusGlyph);
            Button(g, TransitionTimePlus, "+");
            Text(g, $"{settings.TransitionMs}", new(TransitionTimeMinus.Right, TransitionTimeMinus.Top,
                TransitionTimePlus.Left - TransitionTimeMinus.Right, ModeControlHeight),
                ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        Button(g, TurnToggle, "Space Turn", settings.Enabled);
        Text(g, "After a teleport, use the turn control to rotate in place.\nUse Action to teleport again or Reset to return control to the game.",
            new(286, 387, 674, 59), HintTextSize, InterfaceStyle.Text);
    }

    private static void DrawBindingLabels(Graphics g, PanelState state)
    {
        var labels = state.BindingLabels;
        const string unavailable = "Binding unavailable";
        var lines = new List<string> { $"Action: {labels.Action ?? unavailable}", $"Reset: {labels.Reset ?? unavailable}" };
        if (!state.SettingsOpen && !state.GimmicksOpen && state.Mode == TeleportMode.Fly) lines.Add($"Boost: {labels.Boost ?? unavailable}");
        // Right-aligned against the panel edge, above the mode tabs (which start at y 89). Large for VR; long names
        // shrink to the column, which also takes the coordinates' space when those are hidden.
        // Two and three lines use the same size; two lines sit centred on the title.
        int top = lines.Count > 2 ? 4 : 17, step = 27, size = 20;
        int left = state.ShowCoordinates ? HeaderBindingsLeft : HeaderCoordinatesLeft;
        Rectangle Row(int i) => new(left, top + i * step, HeaderRight - left, step);
        // One size for all lines: the largest at which the longest one still fits.
        size = lines.Min(line => Text(g, line, Row(0), size, InterfaceStyle.Text, minSize: 15, right: true, measureOnly: true));
        for (int i = 0; i < lines.Count; i++)
            Text(g, lines[i], Row(i), size, InterfaceStyle.Text, minSize: 15, right: true);
    }

    private static void DrawPatternSettings(Graphics g, PanelState state)
    {
        bool sweep = state.Mode == TeleportMode.Sweep;
        var settings = state.Settings;
        string[] values = sweep
            ? [$"{state.Sweep.Width:0.##}", $"{state.Sweep.Rows}", $"{state.Sweep.PointsPerRow}", $"{state.Sweep.EffectiveRowDistance:0.##}", $"{state.Sweep.IntervalMs}"]
            : [$"{settings.Radius:0.##}", $"{settings.Points}", $"{settings.IntervalMs}"];
        var steppers = sweep ? SweepSteppers : Steppers;
        for (int i = 0; i < steppers.Length; i++)
        {
            var (x, label, _, _) = steppers[i];
            var minus = PatternMinus(x, i);
            var plus = PatternPlus(x, i);
            Text(g, label, new(x, minus.Top - 32, 206, 32), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, minus, MinusGlyph);
            Button(g, plus, "+");
            Text(g, values[i], new(minus.Right, minus.Top, plus.Left - minus.Right, minus.Height), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        }
        bool smooth = sweep ? state.Sweep.SmoothTransition : settings.SmoothTransition;
        Text(g, "Movement", new(754, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Transition, smooth ? "Smooth Transition" : "Teleport", smooth);
        Text(g, "Point order", new(286, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, Order, (sweep ? state.Sweep.Random : settings.Random) ? "Random" : "Sequential");
        if (sweep)
        {
            Text(g, "Row direction", new(520, 497, 206, 30), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
            Button(g, SweepDirection, state.Sweep.Stacked ? "Vertical + Horizontal" : state.Sweep.Vertical ? "Vertical" : "Horizontal");
        }
    }

}
