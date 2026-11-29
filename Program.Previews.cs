// Program: --preview-ui rendering of the dashboard panel states to PNG files.
using System.Numerics;
using System.Runtime.InteropServices;

internal static partial class Program
{
    private static int PreviewUi(string folder)
    {
        ApplicationConfiguration.Initialize();
        Directory.CreateDirectory(folder);
        using var window = new MainWindow(connectOnShow: false);
        window.SelectMode(TeleportMode.Circle);
        window.Show();
        Application.DoEvents();
        using var desktop = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(desktop, new Rectangle(Point.Empty, desktop.Size));
        desktop.Save(Path.Combine(folder, "desktop.png"));
        window.SavePanelPreview(Path.Combine(folder, "dashboard.png"));
        window.SelectMode(TeleportMode.Sweep);
        window.SavePanelPreview(Path.Combine(folder, "sweep.png"));
        window.SelectMode(TeleportMode.SpaceDrag);
        window.SavePanelPreview(Path.Combine(folder, "space-drag.png"));
        window.SelectMode(TeleportMode.ControllerTurn);
        window.SavePanelPreview(Path.Combine(folder, "space-drag-3d.png"));
        window.SelectMode(TeleportMode.Fly);
        window.SavePanelPreview(Path.Combine(folder, "flight.png"));
        window.SelectMode(TeleportMode.Normal);
        window.SavePanelPreview(Path.Combine(folder, "normal.png"));
        window.SelectMode(TeleportMode.Custom);
        window.SavePanelPreview(Path.Combine(folder, "custom.png"));
        using var settingsPreview = new DashboardPanel();
        settingsPreview.Render(new PanelState(true, TeleportMode.Normal, CircleControls.Default, "", false, SettingsOpen: true));
        settingsPreview.SavePreview(Path.Combine(folder, "settings.png"));
        // The hidden Experimental page (app icon): Australian mode off and on.
        var experimentalPage = new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Australian mode on. You are standing on the ceiling.", true, SettingsOpen: true, ExperimentalOpen: true);
        settingsPreview.Render(experimentalPage);
        settingsPreview.SavePreview(Path.Combine(folder, "experimental.png"));
        settingsPreview.Render(experimentalPage with { AustralianMode = true, AustralianCeilingCm = 275, AustralianInWrist = true });
        settingsPreview.SavePreview(Path.Combine(folder, "experimental-australian.png"));
        // Invert left/right on, Australian mode off: the driver's stick-axes status line must still show (none found yet, then four).
        settingsPreview.Render(experimentalPage with { AustralianInvertLeftRight = true });
        settingsPreview.SavePreview(Path.Combine(folder, "experimental-invert-none.png"));
        settingsPreview.Render(experimentalPage with { AustralianInvertLeftRight = true, StickAxes = 4 });
        settingsPreview.SavePreview(Path.Combine(folder, "experimental-invert-axes.png"));
        // Australian mode on: no mode tab lit, Space Drag settings below, the header says so.
        settingsPreview.Render(new PanelState(true, TeleportMode.SpaceDrag, CircleControls.Default, "Australian mode on. You are standing on the ceiling.", true, AustralianMode: true));
        settingsPreview.SavePreview(Path.Combine(folder, "space-drag-australian.png"));
        var pickerBase = new PanelState(true, TeleportMode.Normal, CircleControls.Default, "", true, SettingsOpen: true, PlaySpaceCenterColor: 0x00C0A0);
        settingsPreview.Render(pickerBase with { RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)", "Vive Tracker Pro MV (LHR-12345678)"] });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-accent.png"));
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker.png"));
        settingsPreview.Render(pickerBase with { CenterColorPickerOpen = true, DiscardPrompt = true });
        settingsPreview.SavePreview(Path.Combine(folder, "color-picker-discard.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristResetConfirm = true, WristMenu = WristMenuHand.Right });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-reset-confirm.png"));
        settingsPreview.Render(pickerBase with { DebugPageOpen = true, DebugLogging = true, DebugStatus = "Logs saved to Desktop: " + LogExport.DestinationFileName(new DateTime(2026, 11, 28, 14, 5, 9)) });
        settingsPreview.SavePreview(Path.Combine(folder, "settings-debug.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings.png"));
        // Wrist menu editor: the default grid, a 5 x 3 grid with empty cells and toggles, and items in the middle of a drag.
        var editorPatterns = new[] { ("Pattern 1.json", "Pattern 1"), ("Pattern 2.json", "Corkscrew dive") };
        var editorBase = pickerBase with { WristSettingsOpen = true, WristLayoutOpen = true, WristPatterns = editorPatterns };
        settingsPreview.Render(editorBase);
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout.png"));
        // With the Experimental toggle on, the Australian item is in the list; placed, it sits on the grid and on the wrist (outlined while on).
        settingsPreview.Render(editorBase with { AustralianInWrist = true });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-australian.png"));
        var australianSlots = WristLayout.DefaultSlots();
        australianSlots[^1] = "toggle:Australian";
        settingsPreview.Render(editorBase with { AustralianInWrist = true, AustralianMode = true, WristSlots = australianSlots });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-australian-placed.png"));
        var australianWrist = WristLayout.Create(australianSlots, WristLayout.DefaultColumns, WristLayout.DefaultRows, null, true);
        SaveWrist(WristMenu.Render(null, australianWrist, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Australian), null)), australianWrist, "wrist-menu-australian-on.png");
        var editorWide = editorBase with { WristColumns = 5, WristRows = 3, WristSlots =
            ["Fly", "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls",
             null, "SpaceDrag", "toggle:Boundaries", null, null,
             "ControllerTurn", null, "toggle:CeilingBounce", null, "Normal"] };
        settingsPreview.Render(editorWide);
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-5x3.png"));
        static Point CellCenter(int cell, int columns, int rows) { var b = DashboardPanel.WristPictureCell(cell, columns, rows); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); }
        // The line between a cell and the one to its right.
        static Point EdgePoint(int cell, int columns, int rows) { var a = DashboardPanel.WristPictureCell(cell, columns, rows); var b = DashboardPanel.WristPictureCell(cell + 1, columns, rows); return new Point((a.Right + b.Left) / 2, a.Y + a.Height / 2); }
        settingsPreview.Render(editorWide with { WristDrag = new WristDragState("toggle:FloorBounce", -1, CellCenter(2, 5, 3) + new Size(14, 8), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-new.png"));
        settingsPreview.Render(editorWide with { WristDrag = new WristDragState("Fly", 0, CellCenter(8, 5, 3) + new Size(-10, 6), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-move.png"));
        string?[] slots6x4 =
            ["Fly", "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls", null,
             null, "SpaceDrag", "toggle:Boundaries", null, null, null,
             "ControllerTurn", null, "toggle:CeilingBounce", null, "Normal", "Circle",
             null, null, null, "Sweep", null, "pattern:Pattern 1.json"];
        settingsPreview.Render(editorWide with { WristColumns = 6, WristRows = 4, WristSlots = slots6x4,
            WristDrag = new WristDragState("pattern:Pattern 2.json", 3, new Point(820, 420), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-drag-off.png"));
        settingsPreview.Render(editorBase with { WristColumns = 1, WristRows = 1, WristSlots = [null] });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-1x1-empty.png"));
        settingsPreview.Render(editorBase with { WristColumns = 2, WristRows = 1, WristSlots = ["SpaceDrag", "Fly"] });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-2x1.png"));
        // Wide buttons: a full 6 x 4 grid with two of them, and a drag held over the line between two cells (both cells light up).
        string? span = WristLayout.SpanMarker;
        string?[] wideSlots6x4 =
            ["Fly", span, "toggle:IdleBobbing", null, "pattern:Pattern 2.json", "toggle:Walls",
             null, "SpaceDrag", "toggle:Boundaries", null, null, span,
             "ControllerTurn", null, "toggle:CeilingBounce", null, "Normal", "Circle",
             null, null, null, "Sweep", null, "pattern:Pattern 1.json"];
        settingsPreview.Render(editorBase with { WristColumns = 6, WristRows = 4, WristSlots = wideSlots6x4 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-wide.png"));
        settingsPreview.Render(editorBase with { WristColumns = 6, WristRows = 4, WristSlots = wideSlots6x4,
            WristDrag = new WristDragState("toggle:FloorBounce", -1, EdgePoint(12, 6, 4) + new Size(6, 4), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-6x4-drag-wide.png"));
        settingsPreview.Render(editorBase with { WristDrag = new WristDragState("toggle:FloorBounce", -1, EdgePoint(6, 4, 2) - new Size(8, 0), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-wide.png"));
        settingsPreview.Render(editorBase with { WristColumns = 4, WristRows = 2, WristSlots = ["SpaceDrag", span, "Fly", "Normal", "Circle", "Sweep", null, null],
            WristDrag = new WristDragState("SpaceDrag", 0, CellCenter(7, 4, 2), true) });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-drag-wide-single.png"));
        settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false, Custom = new CustomEditorState(true, true, false, 3, 1000, Selected: -1) });
        settingsPreview.SavePreview(Path.Combine(folder, "custom-editor-purple.png"));
        var tablePattern = new SavedPattern(Enumerable.Range(0, 24).Select(i => new Vector3(-1.5f + i * .25f, 1.2f, 2f - i * .1f)).ToArray(), 500, "Preview pattern", Enumerable.Range(0, 24).Select(i => i * .1f).ToArray());
        foreach (var (tableScroll, tableFile) in new[] { (0, "point-table-top.png"), (260, "point-table-scrolled.png") })
        {
            settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false,
                Custom = new CustomEditorState(false, true, false, 24, 500, Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern, EditScroll: tableScroll) });
            settingsPreview.SavePreview(Path.Combine(folder, tableFile));
        }
        settingsPreview.Render(pickerBase with { Mode = TeleportMode.Custom, SettingsOpen = false, DiscardPrompt = true,
            Custom = new CustomEditorState(false, true, false, 24, 500, Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern, EditScroll: 0) });
        settingsPreview.SavePreview(Path.Combine(folder, "point-table-discard.png"));
        // Hover on Reset settings (red) and on its Confirm reset button.
        var resetState = pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right };
        foreach (var (resetPage, resetFile) in new[] { (resetState, "wrist-reset-hover.png"), (resetState with { WristResetConfirm = true }, "wrist-reset-confirm-hover.png") })
        {
            settingsPreview.Render(resetPage);
            var resetBounds = DashboardPanel.HitTarget(new PointF(600, 177), resetPage).Bounds;
            byte[] resetPixels = settingsPreview.CopyBgra(new DashboardPointerFrame(new Point(600, 177), resetBounds, 220));
            using var resetImage = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var resetData = resetImage.LockBits(new Rectangle(Point.Empty, resetImage.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, resetImage.PixelFormat);
            try { Marshal.Copy(resetPixels, 0, resetData.Scan0, resetPixels.Length); }
            finally { resetImage.UnlockBits(resetData); }
            resetImage.Save(Path.Combine(folder, resetFile));
        }
        // Header worst case: long live coordinates and binding names.
        var longLabels = new ControllerBindingLabels("Right Trigger / Left Trigger", "Right B Button / Left B Button");
        var headerState = new PanelState(true, TeleportMode.Circle, CircleControls.Default, "", true,
            Offset: new Vector3(-12.34f, -1.23f, -12.34f), HeadRotation: new Vector3(-89.9f, -179.9f, -179.9f), BindingLabels: longLabels);
        settingsPreview.Render(headerState);
        settingsPreview.SavePreview(Path.Combine(folder, "header-live.png"));
        settingsPreview.Render(headerState with { Mode = TeleportMode.Normal, Turn = new TurnControls(true, 1m) });
        settingsPreview.SavePreview(Path.Combine(folder, "header-turn.png"));
        using var guide = new Bitmap(CircleGuide.Size, CircleGuide.Size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        byte[] pixels = CircleGuide.MakeTexture(CircleControls.Default.Points);
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        var bounds = new Rectangle(Point.Empty, guide.Size);
        var data = guide.LockBits(bounds, System.Drawing.Imaging.ImageLockMode.WriteOnly, guide.PixelFormat);
        try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
        finally { guide.UnlockBits(data); }
        guide.Save(Path.Combine(folder, "circle-guide.png"));
        // Wrist menus: Space Drag active in the default grid, a few modes only, saved patterns among the modes, and a wide grid with toggles.
        void SaveWrist(byte[] wristPixels, WristLayout wristGrid, string file)
        {
            using var wrist = new Bitmap(wristGrid.TextureWidth, wristGrid.TextureHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            for (int i = 0; i < wristPixels.Length; i += 4) (wristPixels[i], wristPixels[i + 2]) = (wristPixels[i + 2], wristPixels[i]);
            var wristData = wrist.LockBits(new Rectangle(Point.Empty, wrist.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, wrist.PixelFormat);
            try { Marshal.Copy(wristPixels, 0, wristData.Scan0, wristPixels.Length); }
            finally { wrist.UnlockBits(wristData); }
            wrist.Save(Path.Combine(folder, file));
        }
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, WristLayout.All), WristLayout.All, "wrist-menu.png");
        var subsetGrid = WristLayout.Create(["SpaceDrag", "Fly", "Normal", "Circle"], 2, 2);
        SaveWrist(WristMenu.Render(TeleportMode.Fly, subsetGrid), subsetGrid, "wrist-menu-subset.png");
        var previewPatterns = new[] { ("Pattern 1.json", "Pattern 1"), ("Corkscrew dive.json", "Corkscrew dive"), ("Very long recorded pattern name.json", "Very long recorded pattern name") };
        var patternGrid = WristLayout.Create(["pattern:Pattern 1.json", null, "pattern:Corkscrew dive.json", "pattern:Very long recorded pattern name.json"], 2, 2, previewPatterns);
        SaveWrist(WristMenu.Render(TeleportMode.Custom, patternGrid, "Corkscrew dive.json"), patternGrid, "wrist-menu-patterns.png");
        string?[] wideSlots = ["SpaceDrag", "ControllerTurn", "Fly", "toggle:IdleBobbing", "toggle:FloorBounce", "toggle:CeilingBounce",
            "Normal", "Circle", "Sweep", null, "toggle:Walls", "toggle:Boundaries", null, null, null, null, null, null];
        var wideGrid = WristLayout.Create(wideSlots, 6, 3);
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, wideGrid, null, true, new WristToggleState(0, "Place walls")), wideGrid, "wrist-menu-wide-off.png");
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, wideGrid, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.IdleBobbing) | WristToggleState.Bit(WristToggle.CeilingBounce) | WristToggleState.Bit(WristToggle.Boundaries), "Place walls")), wideGrid, "wrist-menu-wide-on.png");
        SaveWrist(WristMenu.Render(TeleportMode.Fly, wideGrid, null, true, new WristToggleState(WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.FloorBounce), "Cancel")), wideGrid, "wrist-menu-wide-placing.png");
        var tallGrid = WristLayout.Create(["SpaceDrag", null, "Fly", null, null, null, null, "Normal"], 2, 4);
        SaveWrist(WristMenu.Render(TeleportMode.Normal, tallGrid), tallGrid, "wrist-menu-tall.png");
        var spanGrid = WristLayout.Create(["SpaceDrag", span, "Fly", "Normal", null, span, "Circle", "Sweep"], 4, 2);
        SaveWrist(WristMenu.Render(TeleportMode.Custom, spanGrid), spanGrid, "wrist-menu-wide-card.png");
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Left, WristMenuPointedVisibility = 0, WristMenuTransparency = 40 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-pointed-off.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Left, WristMenuPointedVisibility = 85, WristMenuTransparency = 40 });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-pointed-85.png"));
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristLayoutOpen = true, WristScroll = 110, WristPatterns = Enumerable.Range(1, 12).Select(i => ($"Pattern {i}.json", i == 4 ? "Very long recorded pattern name" : $"Pattern {i}")).ToArray() });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-layout-scrolled.png"));
        using var wristSettingsPreview = new DashboardPanel();
        wristSettingsPreview.Render(new PanelState(true, TeleportMode.Normal, CircleControls.Default, "", true, SettingsOpen: true,
            DriverRegistered: true, WristMenu: WristMenuHand.Left, WristMenuSizePercent: 120, WristSettingsOpen: true,
            WristMenuTransparency: 40, WristMenuHideAngle: 45, WristSlots: ["SpaceDrag", "Fly", "Normal", "Circle", "toggle:Walls", null, null, null]));
        wristSettingsPreview.SavePreview(Path.Combine(folder, "settings-wrist.png"));
        // VR pointer hovering "Uninstall driver" (red button, white text).
        var uninstallState = new PanelState(true, TeleportMode.Normal, CircleControls.Default, "", true, SettingsOpen: true, DriverRegistered: true);
        wristSettingsPreview.Render(uninstallState);
        var uninstallTarget = DashboardPanel.HitTarget(new PointF(600, 177), uninstallState).Bounds;
        byte[] hoverPixels = wristSettingsPreview.CopyBgra(new DashboardPointerFrame(new Point(660, 190), uninstallTarget, 220));
        using (var hoverImage = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            var hoverData = hoverImage.LockBits(new Rectangle(Point.Empty, hoverImage.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, hoverImage.PixelFormat);
            try { Marshal.Copy(hoverPixels, 0, hoverData.Scan0, hoverPixels.Length); }
            finally { hoverImage.UnlockBits(hoverData); }
            hoverImage.Save(Path.Combine(folder, "settings-uninstall-hover.png"));
        }
        // Button background off: the settings page toggle, and the VR wrist menu drawn with only its buttons.
        settingsPreview.Render(pickerBase with { WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuBackground = false });
        settingsPreview.SavePreview(Path.Combine(folder, "wrist-settings-background-off.png"));
        SaveWrist(WristMenu.Render(TeleportMode.SpaceDrag, WristLayout.All, drawBackground: false), WristLayout.All, "wrist-menu-no-background.png");
        // VR pointer hovering the red Delete button on a saved pattern: the trash icon and label stay on top of the red fill.
        void SaveHover(DashboardPanel hoverPanel, PanelState hoverState, Point at, string file)
        {
            hoverPanel.Render(hoverState);
            var target = DashboardPanel.HitTarget(at, hoverState).Bounds;
            byte[] pixels = hoverPanel.CopyBgra(new DashboardPointerFrame(at, target, 220));
            using var image = new Bitmap(DashboardPanel.Width, DashboardPanel.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size), System.Drawing.Imaging.ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
            finally { image.UnlockBits(data); }
            image.Save(Path.Combine(folder, file));
        }
        var deletePage = new PanelState(true, TeleportMode.Custom, CircleControls.Default, "", true,
            Custom: new CustomEditorState(false, true, false, 24, 500, Names: ["Preview pattern"], Selected: 0, Pattern: tablePattern));
        SaveHover(wristSettingsPreview, deletePage, new Point(860, 300), "custom-delete-hover.png");
        SaveHover(wristSettingsPreview, deletePage with { Custom = deletePage.Custom with { ConfirmDelete = true } }, new Point(390, 420), "custom-confirm-delete-hover.png");
        SaveHover(wristSettingsPreview, pickerBase with { WristSettingsOpen = true, WristResetConfirm = true, WristMenu = WristMenuHand.Right }, new Point(600, 177), "wrist-reset-confirm-hover.png");
        return 0;
    }
}
