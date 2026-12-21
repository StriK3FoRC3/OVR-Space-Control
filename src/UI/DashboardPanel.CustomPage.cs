// Dashboard panel custom pattern pages (soft glass): the Record page, the saved pattern page, the rename page and the delete question as one row list each (drawn and hit-tested alike), and their drawing.
internal sealed partial class DashboardPanel
{
    /// <summary>The two cards (Recording / Playback and Options / Pattern) are equal, as on the Teleport pages; all four are four rows high.</summary>

    private static Rectangle CustomCard(int index) =>
        new(ContentCardLeft + index * (EqualCardWidth + TeleportCardGap), CardTop, EqualCardWidth, CardHeightFor(4));

    private static Rectangle CustomRow(Rectangle card, int row) => CardRow(card, row);

    /// <summary>The Delete tile of a saved pattern's page (the last row of the Pattern card); it turns red on hover.</summary>
    private static readonly Rectangle DeletePattern = CustomRow(CustomCard(1), 3);

    /// <summary>True for the point table page (its controls are in DashboardPanel.CustomEditor.cs); every other custom page is a row list from <see cref="CustomRows"/>.</summary>
    private static bool CustomTablePage(CustomEditorState editor) => editor.EditScroll >= 0;

    /// <summary>The rename page and the delete question of a saved pattern: one card, the question or name field in its first row, two half-width tiles under it.</summary>
    private static bool CustomEditPage(CustomEditorState editor) => editor.Selected >= 0 && (editor.Naming || editor.ConfirmDelete);
    private static readonly Rectangle RenameCard = new(ContentCardLeft, CardTop, ContentCardWidth, CardHeightFor(2)), DeleteCard = new(ContentCardLeft, CardTop, ContentCardWidth, CardHeightFor(1));

    private static Rectangle HalfTile(Rectangle card, int row, bool right) => CardHalf(card, row, right);

    /// <summary>The Delete tile of the delete question (it turns red on hover).</summary>
    private static readonly Rectangle ConfirmDelete = HalfTile(DeleteCard, 0, false);

    private static string CustomDragText(CustomEditorState editor) => editor.Drag ? editor.Drag3D ? "3D Space Drag" : "Space Drag" : "No drag";

    /// <summary>The headset position and angles (degrees) as ONE line for the Record page's third description line (no line break: a box holds one line).</summary>
    internal static string HeadsetPoseLine(System.Numerics.Vector3 position, System.Numerics.Vector3 anglesDegrees) =>
        $"Headset   X {position.X:0.###}   Y {position.Y:0.###}   Z {position.Z:0.###} m   Yaw {anglesDegrees.Y:0.###}°   Pitch {anglesDegrees.X:0.###}°   Roll {anglesDegrees.Z:0.###}°";

    /// <summary>The controls of the Record page (no pattern selected) or of a saved pattern's page, in drawing order.</summary>
    internal static List<PanelRow> CustomRows(CustomEditorState editor)
    {
        if (CustomEditPage(editor))
        {
            if (editor.ConfirmDelete)
                return
                [
                    new(RowKind.Button, ConfirmDelete, "Delete", "", DashboardAction.ConfirmDelete, On: true, Icon: GlassIcon.Trash),
                    new(RowKind.Button, HalfTile(DeleteCard, 0, true), "Cancel", "", DashboardAction.CancelCustom)
                ];
            return
            [
                new(RowKind.Field, CustomRow(RenameCard, 0), "Pattern name", editor.Name ?? "", DashboardAction.EditName, On: true, Placeholder: "Type a name"),
                new(RowKind.Button, HalfTile(RenameCard, 1, false), "Save", "", DashboardAction.FinishName),
                new(RowKind.Button, HalfTile(RenameCard, 1, true), "Cancel", "", DashboardAction.CancelCustom)
            ];
        }
        if (editor.Selected < 0)
        {
            var recording = CustomCard(0);
            var options = CustomCard(1);
            var rows = new List<PanelRow>
            {
                new(RowKind.Field, CustomRow(recording, 0), "Pattern name", editor.Name ?? "", DashboardAction.EditName, On: editor.Naming,
                    Placeholder: editor.Naming ? "Type a name" : "Enter name (optional)"),
                new(RowKind.Button, CustomRow(recording, 1), editor.Recording ? "Finish recording" : "Record", "", DashboardAction.CustomRecord, On: editor.Recording)
            };
            if (editor.PointCount > 0)
            {
                rows.Add(new(RowKind.Button, CardHalf(recording, 2, true), "Undo last point", "", DashboardAction.UndoPoint));
            }
            rows.Add(new(RowKind.Choice, CustomRow(options, 0), "Use Space Drag", CustomDragText(editor), DashboardAction.CustomDrag));
            rows.Add(new(RowKind.Switch, CustomRow(options, 1), "Lock drag height", "", DashboardAction.LockHeight, On: editor.LockHeight));
            rows.Add(new(RowKind.Switch, CustomRow(options, 2), "Save rotation", "", DashboardAction.SaveRotation, On: editor.SaveRotation));
            rows.Add(new(RowKind.Switch, CustomRow(options, 3), "Save height", "", DashboardAction.SaveHeight, On: editor.SaveHeight));
            return rows;
        }
        var playback = CustomCard(0);
        var pattern = CustomCard(1);
        return
        [
            new(RowKind.Stepper, CustomRow(playback, 0), "Interval (ms)", $"{editor.IntervalMs}", DashboardAction.CustomIntervalDown, DashboardAction.CustomIntervalUp),
            new(RowKind.Switch, CustomRow(playback, 1), "Repeat pattern", "", DashboardAction.CustomRepeat, On: editor.Repeat),
            new(RowKind.Choice, CustomRow(playback, 2), "Point order", editor.RandomOrder ? "Random" : "Sequential", DashboardAction.CustomOrder),
            new(RowKind.Choice, CustomRow(playback, 3), "Movement", editor.Pattern?.SmoothTransition == true ? "Smooth" : "Teleport", DashboardAction.CustomSmooth),
            new(RowKind.Button, CustomRow(pattern, 1), "Edit points", "", DashboardAction.EditPoints, Icon: GlassIcon.Pencil),
            new(RowKind.Button, CustomRow(pattern, 2), "Rename", "", DashboardAction.EditName),
            new(RowKind.Button, DeletePattern, "Delete", "", DashboardAction.DeletePattern, Icon: GlassIcon.Trash)
        ];
    }

    private static void DrawCustomPage(Graphics g, PanelState state)
    {
        var editor = state.Custom;
        if (CustomEditPage(editor))
        {
            DrawCustomEditPage(g, editor);
            return;
        }
        bool record = editor.Selected < 0;
        string[] lines = record
            ? ["Center your play space before recording.", "Hold Action to drag with Space Drag on. Press Reset to record a point.", editor.HeadsetPose ?? "Headset tracking unavailable"]
            : ["Hold Action to aim. Release to start at the pointer.", "Press Action to stop. Use Reset to restore your play space."];
        DrawTopBlock(g, record ? "Custom pattern" : editor.Name ?? "", ContentCardLeft, ContentCardWidth, ContentCardWidth, TopBlockKind.Beside, SecondaryLines(lines));
        var left = CustomCard(0);
        var right = CustomCard(1);
        GlassCard(g, left, record ? "Recording" : "Playback", record ? GlassIcon.Wave : GlassIcon.Play);
        GlassCard(g, right, record ? "Options" : "Pattern", record ? GlassIcon.List : GlassIcon.Pencil);
        var rows = CustomRows(editor);
        foreach (var row in rows) DrawRow(g, row);
        if (record)
        {
            var line = CustomRow(left, 2);
            int width = (editor.PointCount > 0 ? CardHalf(left, 2, false).Width : line.Width) - 16;
            string count = editor.PointCount == 1 ? "1 point recorded" : $"{editor.PointCount} points recorded";
            Text(g, count, new(line.X, line.Y, width + 16, line.Height), ControlTextSize, InterfaceStyle.Text, middle: true, minSize: ControlTextSize);
        }
        else
        {
            var line = CustomRow(right, 0);
            Text(g, editor.PointCount == 1 ? "1 saved point" : $"{editor.PointCount} saved points", new(line.X + 16, line.Y, line.Width - 16, line.Height), ControlTextSize, InterfaceStyle.Text, middle: true, minSize: ControlTextSize);
        }
    }

    internal const string RenameInstruction = "Enter the new name, then choose Done or Save.";

    private static void DrawCustomEditPage(Graphics g, CustomEditorState editor)
    {
        bool delete = editor.ConfirmDelete;
        DrawTopBlock(g, delete ? editor.Name ?? "" : "Rename pattern", ContentCardLeft, ContentCardWidth, ContentCardWidth, TopBlockKind.Beside,
            [delete ? new("Delete this pattern permanently?", InterfaceStyle.Text, 20) : new(RenameInstruction, InterfaceStyle.Secondary)]);
        GlassCard(g, delete ? DeleteCard : RenameCard, delete ? "Delete pattern" : "Name", delete ? GlassIcon.Trash : GlassIcon.Pencil);
        foreach (var row in CustomRows(editor)) DrawRow(g, row);
    }
}
