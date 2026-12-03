// Dashboard panel pages: pixel copy, tabs, wrist settings, info, gimmick, debug pages and the wrist layout editor.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;

internal sealed partial class DashboardPanel
{
    public byte[] CopyBgra(DashboardPointerFrame pointer)
    {
        if (pointer.Position is not Point position)
        {
            CopyBgra(Frame, pixels);
            return pixels;
        }

        using (var g = Graphics.FromImage(vrFrame))
        {
            g.DrawImageUnscaled(Frame, 0, 0);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawHover(g, pointer.HoverBounds, pointer.HoverOpacity);
            using var halo = new Pen(Color.FromArgb(185, InterfaceStyle.Background), 3);
            using var ring = new Pen(InterfaceStyle.PointerAccent, 2);
            var cursor = new Rectangle(position.X - 7, position.Y - 7, 14, 14);
            g.DrawEllipse(halo, cursor);
            g.DrawEllipse(ring, cursor);
            g.FillEllipse(Brushes.White, position.X - 2, position.Y - 2, 4, 4);
        }
        CopyBgra(vrFrame, pixels);
        return pixels;
    }

    internal static void DrawHover(Graphics g, Rectangle target, byte opacity)
    {
        if (target.IsEmpty || opacity == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit; // same hint as Render, so the redrawn label matches the one it covers
        var bounds = Rectangle.Inflate(target, -1, -1);
        bool isTab = Enumerable.Range(0, Modes.Length).Any(i => target == Mode(i));
        using var outline = isTab ? TabOutline(target) : InterfaceStyle.Rounded(bounds, 10);
        bool destructive = destructiveTargets.Contains(target);
        Color color = destructive ? Color.FromArgb(210, 36, 48) : Color.White;
        using var fill = new SolidBrush(Color.FromArgb(opacity * (destructive ? 210 : 24) / 220, color));
        if (!isTab) g.FillPath(fill, outline);
        using var highlight = new Pen(Color.FromArgb(opacity * (destructive ? 220 : 85) / 220, color), 1);
        g.DrawPath(highlight, outline);
        // The red fill covers the content; redraw the icon and label on top so only the button background turns red.
        if (destructive && destructiveContent.TryGetValue(target, out var redraw)) redraw(g);
    }

    public static void CopyRgba(Bitmap bitmap, byte[] pixels)
    {
        CopyBgra(bitmap, pixels);
        SwapRedBlue(pixels);
    }

    private static void CopyBgra(Bitmap bitmap, byte[] pixels)
    {
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); }
        finally { bitmap.UnlockBits(data); }
    }

    internal static void SwapRedBlue(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
    }

    private static void NavigationItem(Graphics g, Rectangle bounds, string label, bool selected)
    {
        DrawButtonFace(g, bounds, Color.FromArgb(38, 38, 38), selected);
        Text(g, label, Rectangle.Inflate(bounds, -3, 0), ControlTextSize,
            InterfaceStyle.Text, centered: true, minSize: HintTextSize - 1);
    }


    private static GraphicsPath TabOutline(Rectangle bounds)
    {
        var face = Rectangle.Inflate(bounds, -1, -1);
        const int corner = 16;
        var tab = new GraphicsPath();
        tab.AddLine(face.Left, face.Bottom, face.Left, face.Top + corner / 2);
        tab.AddArc(face.Left, face.Top, corner, corner, 180, 90);
        tab.AddArc(face.Right - corner, face.Top, corner, corner, 270, 90);
        tab.AddLine(face.Right, face.Top + corner / 2, face.Right, face.Bottom);
        return tab;
    }

    private static void DrawActivePanel(Graphics g, Rectangle panel, Rectangle activeTab)
    {
        var edge = Rectangle.Inflate(panel, -1, -1);
        var tab = Rectangle.Inflate(activeTab, -1, -1);
        const int corner = 26;
        using var path = TabOutline(activeTab);
        path.AddLine(tab.Right, tab.Bottom, edge.Right, tab.Bottom);
        path.AddArc(edge.Right - corner, edge.Bottom - corner, corner, corner, 0, 90);
        path.AddArc(edge.Left, edge.Bottom - corner, corner, corner, 90, 90);
        path.AddLine(edge.Left, edge.Bottom - corner / 2, edge.Left, tab.Bottom);
        path.AddLine(edge.Left, tab.Bottom, tab.Left, tab.Bottom);
        path.CloseFigure();
        using var surface = new SolidBrush(InterfaceStyle.Card);
        g.FillPath(surface, path);
        using var pen = new Pen(InterfaceStyle.Accent, 2) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
    }

    private static void ModeTab(Graphics g, Rectangle bounds, string label, bool selected)
    {
        if (!selected)
        {
            using var tab = TabOutline(bounds);
            using var border = new Pen(InterfaceStyle.Button);
            g.DrawPath(border, tab);
        }
        Text(g, label, Rectangle.Inflate(bounds, -9, 0), ControlTextSize,
            selected ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, bold: selected, minSize: ControlTextSize);
    }

    private static Color OpaqueRgb(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);

    /// <summary>Wrist menu settings page. New wrist options go into the next free slot of the 4-column grid.</summary>
    private static void DrawWristSettings(Graphics g, PanelState state)
    {
        Text(g, "Wrist menu settings", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        if (state.WristResetConfirm)
        {
            // Same confirmation as deleting a pattern: the page is replaced by the question and its two buttons.
            Button(g, WristReset, "Confirm reset");
            Button(g, WristDone, "Cancel");
            Text(g, "Reset all wrist menu settings to their defaults?\nWhich controller wears the menu stays as chosen.",
                new(54, 205, 674, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
            using var confirmDivider = new Pen(InterfaceStyle.Button, 2);
            g.DrawLine(confirmDivider, 54, 282, 960, 282);
            return;
        }
        Button(g, WristDone, "Done");
        Button(g, WristReset, "Reset settings");
        Text(g, "Point at the wrist menu with your other hand and pull the trigger to switch modes.\nTo move it, open the SteamVR dashboard, point the laser at it and hold the trigger.\nTo resize it there, point at it and push the joystick right (bigger) or left (smaller).",
            new(54, 205, 674, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 54, 282, 960, 282);

        bool on = state.WristMenu != WristMenuHand.Off;
        Text(g, "Wrist menu", WristMenuToggle with { Y = WristSizeLabel.Y, Height = WristSizeLabel.Height }, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, WristMenuToggle, state.WristMenu switch
        {
            WristMenuHand.Left => "Left controller",
            WristMenuHand.Right => "Right controller",
            _ => "Off"
        }, on);
        // Same stepper as the mode tabs: label above, "-" value "+".
        Text(g, "Size", WristSizeLabel, ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, WristSizeMinus, MinusGlyph, available: on);
        Button(g, WristSizePlus, "+", available: on);
        Text(g, $"{state.WristMenuSizePercent}%", Rectangle.FromLTRB(WristSizeMinus.Right, WristSizeMinus.Top, WristSizePlus.Left, WristSizePlus.Bottom),
            ControlTextSize, on ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
        WristStepper(g, WristTransparencyX, "Transparency", $"{state.WristMenuTransparency}%", on);
        WristStepper(g, WristHideAngleX, "Hide at angle", state.WristMenuHideAngle > 0 ? $"{state.WristMenuHideAngle}°" : "Off", on);

        // Second row: a stepper and a toggle; their labels are left-aligned over the control (the first is too long to centre over 206 px).
        WristStepper(g, WristPointedX, "Visibility when pointed at", state.WristMenuPointedVisibility > 0 ? $"{state.WristMenuPointedVisibility}%" : "Off", on, WristSecondRowTop, centered: false);
        Text(g, "Outline always visible", new(WristOutlineToggle.X, 387, 440, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristOutlineToggle, state.WristMenuOutlineAlways ? "On" : "Off", state.WristMenuOutlineAlways && on, on);
        Text(g, "Button background", new(WristBackgroundToggle.X, 387, 206, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristBackgroundToggle, state.WristMenuBackground ? "On" : "Off", state.WristMenuBackground && on, on);

        Text(g, "Items on the wrist menu", new(54, 489, 674, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, WristEditLayout, "Edit layout");
        Text(g, $"{WristSlots(state).Count(key => key is not null)} items on a {WristColumnsOf(state)} x {WristRowsOf(state)} grid", new(WristEditLayout.Right + 20, WristEditLayout.Y, 400, WristEditLayout.Height),
            ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
    }

    /// <summary>The Info page: the picked topic's heading and its paragraphs (control text size, a long topic scrolls).</summary>
    private static void DrawInfoPage(Graphics g, PanelState state)
    {
        int count = InfoPages.Topics.Count;
        var topic = InfoPages.Topics[Math.Clamp(state.InfoTopic, 0, count - 1)];
        Text(g, topic.Heading, InfoHeading, 32, InterfaceStyle.Text, bold: true);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 286, 192, 960, 192);
        // A long topic scrolls: its text gets narrower so it never runs under the scroll bar.
        int max = InfoScrollMax(g, topic);
        int width = max > 0 ? InfoScrollTextWidth : InfoTextWidth;
        int scroll = Math.Clamp(state.InfoScroll, 0, max);
        var heights = new List<int>();
        InfoContentHeight(g, topic, width, heights);
        using var outerClip = g.Clip;
        g.SetClip(InfoBody);
        int y = InfoBodyTop - scroll;
        for (int i = 0; i < topic.Paragraphs.Length; i++)
        {
            if (y < InfoBodyBottom && y + heights[i] > InfoBodyTop)
                Text(g, topic.Paragraphs[i], new(286, y, width, heights[i]), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
            y += heights[i] + InfoParagraphGap;
        }
        g.Clip = outerClip;
        if (max > 0)
        {
            InterfaceStyle.FillRounded(g, InfoScrollTrack, 6, Color.FromArgb(42, 42, 42));
            InterfaceStyle.FillRounded(g, InfoScrollThumb(scroll, state.InfoTopic), 5, Color.FromArgb(110, 110, 110));
        }
    }

    /// <summary>The Gimmicks page: the picked gimmick's heading, what it does, where to turn it on (the wrist menu) and its settings.</summary>
    private static void DrawGimmickPage(Graphics g, PanelState state)
    {
        if ((uint)state.Gimmick >= (uint)Gimmicks.Pages.Length) return;
        var gimmick = Gimmicks.Pages[state.Gimmick];
        Text(g, gimmick.Name, new(286, 141, 674, 44), 32, InterfaceStyle.Text, bold: true);
        // A description of three lines takes the space of the hint's second line (hints stay one line then).
        using var descriptionFont = new Font("Segoe UI", HintTextSize, FontStyle.Regular, GraphicsUnit.Pixel);
        bool threeLines = g.MeasureString(gimmick.Description, descriptionFont, new SizeF(674, 10000)).Height > 60;
        Text(g, gimmick.Description, new(286, 185, 674, threeLines ? 70 : 46), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        Text(g, gimmick.WristHint, threeLines ? new(286, 257, 674, 24) : new(286, 233, 674, 46), HintTextSize, InterfaceStyle.Muted, minSize: HintTextSize, wrap: true);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 286, 282, 960, 282);
        gimmick.Draw(g, state);
    }

    /// <summary>A gimmick page stepper: its label above, "-" value "+", and a hint under.</summary>
    private static void DrawGimmickStepper(Graphics g, int x, int y, string label, string value, string hint, bool enabled = true)
    {
        var minus = GimmickMinus(x, y);
        var plus = GimmickPlus(x, y);
        Text(g, label, new(x, y - 32, 206, 32), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, minus, MinusGlyph, false, enabled);
        Button(g, plus, "+", false, enabled);
        Text(g, value, Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Text(g, hint, new(x, minus.Bottom + 6, 206, 72), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
    }

    /// <summary>Spiderman Mode's settings: the Place walls button (with how many walls are placed), the flip time and gravity delay steppers, and how to switch walls.</summary>
    internal static void DrawSpidermanPage(Graphics g, PanelState state)
    {
        Text(g, "Walls", new(SpidermanWallsButton.X, SpidermanWallsButton.Y - 32, 206, 32), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
        Button(g, SpidermanWallsButton, WallButtonText(state.PlacingSpidermanWalls, state.SpidermanWallCount), WallButtonActive(state.PlacingSpidermanWalls, state.SpidermanWallCount));
        Text(g, "Aim at the floor, press Action. Up to 4 walls.", new(SpidermanWallsButton.X, SpidermanWallsButton.Bottom + 6, 206, 48), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        Text(g, state.SpidermanWallCount == 0 ? "None placed yet." : $"{state.SpidermanWallCount} of 4 placed.", new(SpidermanWallsButton.X, SpidermanWallsButton.Bottom + 54, 206, 28), HintTextSize,
            InterfaceStyle.Muted, minSize: HintTextSize);
        string[] values = [state.SpidermanFlipMs == 0 ? "Instant" : $"{state.SpidermanFlipMs}", $"{state.SpidermanGravityDelayMs}", state.SpidermanWalkSpeed.ToString("0.0", CultureInfo.InvariantCulture),
            state.SpidermanCeilingCm <= 0 ? "Off" : $"{state.SpidermanCeilingCm}"];
        for (int i = 0; i < SpidermanSteppers.Length; i++)
        {
            var (x, y, label, hint, _, _) = SpidermanSteppers[i];
            DrawGimmickStepper(g, x, y, label, values[i], hint);
        }
        Button(g, SpidermanWalkToggle, "Wall walk", state.SpidermanWallWalk);
        Text(g, "Left stick walks you, right stick turns you.", new(SpidermanWalkToggle.X, SpidermanWalkToggle.Bottom + 6, 206, 72), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        Button(g, SpidermanLockToggle, "Lock sticks", state.SpidermanLockSticks);
        Text(g, "The game doesn't get the sticks while the mode is on.", new(SpidermanLockToggle.X, SpidermanLockToggle.Bottom + 6, 206, 72), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        Text(g, "Switch walls with the wrist Next wall button, or by touching a wall. Touch the floor or ceiling to stand on it.", SpidermanSwitchLine, HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
    }

    /// <summary>Direct Walk's settings: the walk speed and turn speed steppers and the lock sticks toggle.</summary>
    internal static void DrawDirectWalkPage(Graphics g, PanelState state)
    {
        string[] values = [state.DirectWalkSpeed.ToString("0.0", CultureInfo.InvariantCulture), $"{state.DirectWalkTurnMultiplier:0.##}×"];
        for (int i = 0; i < DirectWalkSteppers.Length; i++)
        {
            var (x, y, label, hint, _, _) = DirectWalkSteppers[i];
            DrawGimmickStepper(g, x, y, label, values[i], hint);
        }
        Button(g, DirectWalkLockToggle, "Lock sticks", state.DirectWalkLockSticks);
        Text(g, "The game doesn't get the sticks while Direct Walk is on.", new(DirectWalkLockToggle.X, DirectWalkLockToggle.Bottom + 6, 206, 72), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
    }

    /// <summary>Idle Bobbing's settings: its on/off button (the one gimmick-list page that has one) and the intensity and time steppers, grey while it is off.</summary>
    internal static void DrawBobbingPage(Graphics g, PanelState state)
    {
        Button(g, BobbingToggle, "Idle bobbing", state.IdleHoverBobbing);
        string[] values = [$"{state.HoverBobbingIntensity} cm", $"{state.BobbingTimeTenths / 10}.{state.BobbingTimeTenths % 10} s"];
        for (int i = 0; i < BobbingSteppers.Length; i++)
        {
            var (x, y, label, hint, _, _) = BobbingSteppers[i];
            DrawGimmickStepper(g, x, y, label, values[i], hint, state.IdleHoverBobbing);
        }
    }

    /// <summary>Australian Mode's settings: four steppers and the invert toggle.</summary>
    internal static void DrawAustralianPage(Graphics g, PanelState state)
    {
        string[] values =
        [
            state.AustralianCeilingCm < 100_000_000 ? $"{state.AustralianCeilingCm}" : $"{state.AustralianCeilingCm / 100000}km",
            state.AustralianGravity == 0 ? "Off" : $"{state.AustralianGravity}%",
            state.AustralianFlipMs == 0 ? "Instant" : $"{state.AustralianFlipMs}",
            $"{state.AustralianGravityDelayMs}"
        ];
        for (int i = 0; i < AustralianSteppers.Length; i++)
        {
            var (x, y, label, hint, _, _) = AustralianSteppers[i];
            DrawGimmickStepper(g, x, y, label, values[i], hint);
        }
        Button(g, AustralianInvertToggle, "Invert left/right", state.AustralianInvertLeftRight);
        // The hint, then the driver's stick-axes status under it: shown whenever the toggle is on, with or without Australian mode.
        Text(g, "Swaps left and right on the thumbsticks (moving and turning) in Australian mode.",
            new(AustralianInvertToggle.X, AustralianInvertToggle.Bottom + 6, 440, 48), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize, wrap: true);
        if (state.AustralianInvertLeftRight)
            Text(g, state.StickAxes > 0 ? $"Stick axes found by the driver: {state.StickAxes}" : "No thumbsticks found by the driver yet.",
                new(AustralianInvertToggle.X, AustralianInvertToggle.Bottom + 58, 440, 24), HintTextSize, InterfaceStyle.Muted, minSize: HintTextSize);
    }

    /// <summary>Debug page: logging on/off, log export, and what to do with the zip.</summary>
    private static void DrawDebugPage(Graphics g, PanelState state)
    {
        Text(g, "Debug", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        Button(g, DebugDone, "Done");
        using (var divider = new Pen(InterfaceStyle.Button, 2))
        {
            g.DrawLine(divider, 54, 236, 960, 236);
            g.DrawLine(divider, 54, 392, 960, 392);
        }
        Text(g, "Debug logging", new(DebugToggle.X, 250, 440, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        Button(g, DebugToggle, state.DebugLogging ? "On" : "Off", state.DebugLogging);
        Button(g, DebugExport, state.DebugExporting ? "Exporting..." : "Export logs", available: !state.DebugExporting);
        if (!string.IsNullOrEmpty(state.DebugStatus))
            Text(g, state.DebugStatus, new(54, 346, 906, 30), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        Text(g, "Having problems? Turn on debug logging, then do the thing that causes the problem again. After that, click Export logs and send the zip file from your Desktop to the developer.\n\nThe zip includes this app's logs, settings, connected device names and SteamVR's logs. Personal info like your Windows user name, PC name, Steam account and IP addresses is removed.",
            new(54, 410, 906, 240), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize, wrap: true);
    }

    /// <summary>
    /// Wrist menu layout page: Columns and Rows steppers, a to-scale picture of the menu grid (empty cells dashed) and the items that
    /// are not on the menu as cards. Items are dragged between the two; the item being dragged follows the pointer. Dropping on the line
    /// between two cells makes a wide button.
    /// </summary>
    private static void DrawWristLayoutEditor(Graphics g, PanelState state)
    {
        Text(g, "Wrist menu layout", new(54, 141, 440, 48), 32, InterfaceStyle.Text, bold: true);
        Button(g, WristLayoutCancel, "Cancel");
        Button(g, WristLayoutSave, "Save");
        Text(g, "Drag items from the list onto the grid. Drag a button to move it (or swap it with another one),\nor drag it back to the list to take it off the menu. Tap a listed item to put it in the first free cell.\nDrop on the line between two cells to make a wide button.",
            new(54, 205, 906, 74), HintTextSize, InterfaceStyle.Text, minSize: HintTextSize);
        using (var divider = new Pen(InterfaceStyle.Button, 2))
            g.DrawLine(divider, 54, 282, 960, 282);

        int columns = WristColumnsOf(state), rows = WristRowsOf(state);
        var slots = WristSlots(state);
        var palette = WristLayout.Palette(slots, state.WristPatterns);
        var labels = WristLayout.Catalog(state.WristPatterns).ToDictionary(entry => entry.Key, entry => entry.Label, StringComparer.OrdinalIgnoreCase);
        WristDragState? drag = state.WristDrag is { Active: true } ? state.WristDrag : null;

        Text(g, "Columns", new(54, 306, 100, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        WristGridStepper(g, WristColumnsMinus, WristColumnsPlus, columns, WristLayout.MinColumns, WristLayout.MaxColumns);
        Text(g, "Rows", new(392, 306, 70, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        WristGridStepper(g, WristRowsMinus, WristRowsPlus, rows, WristLayout.MinRows, WristLayout.MaxRows);

        // The menu as it will look: every cell of the grid, empty ones dashed. The cell (or two cells) under a dragged item is outlined.
        float scale = WristPictureScale(columns, rows);
        int buttonRadius = Math.Max(3, (int)(Math.Min(18, WristLayout.CellHeight / 3) * scale));
        var picture = WristPicture(columns, rows);
        // Same panel and button look as the wrist menu itself, scaled.
        int panelRadius = Math.Max(4, (int)(26 * scale));
        InterfaceStyle.FillRounded(g, picture, panelRadius, InterfaceStyle.Background);
        using (var frame = InterfaceStyle.Rounded(Rectangle.Inflate(picture, -1, -1), panelRadius))
        using (var frameOutline = new Pen(InterfaceStyle.Button, Math.Max(1.5f, 3 * scale)))
            g.DrawPath(frameOutline, frame);
        var target = drag is { } dragged ? WristDropAt(dragged.Pointer, state) : new WristDropTarget(-1, false);
        using var labelBrush = new SolidBrush(InterfaceStyle.Text);
        using var dashed = new Pen(InterfaceStyle.Muted, 1.5f) { DashStyle = DashStyle.Dash };
        for (int cell = 0; cell < slots.Length; cell++)
        {
            if (WristLayout.IsSpanMarker(slots[cell])) continue; // drawn with the wide button to its left
            int span = WristSpanAt(slots, cell, columns);
            var bounds = WristPictureCell(cell, columns, rows, span);
            bool lifted = drag is { } source && source.From == cell;
            if (slots[cell] is { } key && !lifted)
            {
                InterfaceStyle.FillRounded(g, bounds, buttonRadius, InterfaceStyle.Button);
                WristMenu.DrawLabel(g, labels.GetValueOrDefault(key, key), bounds, labelBrush, scale, WristCardMinTextPixels);
                continue;
            }
            for (int part = 0; part < span; part++)
            {
                using var slot = InterfaceStyle.Rounded(Rectangle.Inflate(WristPictureCell(cell + part, columns, rows), -1, -1), buttonRadius);
                g.DrawPath(dashed, slot);
            }
        }
        if (target.Cell >= 0)
        {
            using var drop = InterfaceStyle.Rounded(Rectangle.Inflate(WristPictureCell(target.Cell, columns, rows, target.Wide ? 2 : 1), -1, -1), buttonRadius);
            if (target.Wide)
            {
                using var dropFill = new SolidBrush(Color.FromArgb(70, InterfaceStyle.Accent));
                g.FillPath(dropFill, drop);
            }
            using var dropOutline = new Pen(InterfaceStyle.Accent, 3);
            g.DrawPath(dropOutline, drop);
        }
        int used = slots.Count(key => key is not null && !WristLayout.IsSpanMarker(key));
        Text(g, used == 0 ? "The menu is empty, so the wrist menu stays hidden."
                : $"{used} of {slots.Length} cells used. Buttons keep their size: more columns or rows make the menu bigger.",
            new(54, Math.Min(picture.Bottom + 12, WristNoteTop), 626, 52), HintTextSize, used == 0 ? Color.Gold : InterfaceStyle.Text, minSize: HintTextSize, wrap: true);

        // Everything that is not on the menu yet, scrolling when it is long (many saved patterns).
        Text(g, "Not on the menu", new(WristListArea.X, 306, WristListArea.Width, 30), ControlTextSize, InterfaceStyle.Text, minSize: ControlTextSize);
        int count = Math.Min(palette.Count, WristMaxItems), scroll = WristScrollFor(state, count);
        using var savedClip = g.Clip;
        g.SetClip(WristListArea);
        float cardScale = WristCardWidth / (float)WristLayout.CellWidth;
        using var mutedBrush = new SolidBrush(InterfaceStyle.Muted);
        for (int at = 0; at < count; at++)
        {
            var card = WristCard(at, scroll);
            if (card.Bottom < WristListArea.Top || card.Top > WristListArea.Bottom) continue;
            bool lifted = drag is { } source && source.From < 0 && string.Equals(source.Key, palette[at].Key, StringComparison.OrdinalIgnoreCase);
            // Like a button on the wrist menu; pattern names are user text, so they shrink to fit (down to a readable size, then are cut off).
            InterfaceStyle.FillRounded(g, card, Math.Max(3, (int)(18 * cardScale)), lifted ? InterfaceStyle.Card : InterfaceStyle.Button);
            WristMenu.DrawLabel(g, palette[at].Label, card, lifted ? mutedBrush : labelBrush, cardScale, WristCardMinTextPixels);
        }
        g.Clip = savedClip;
        if (count == 0)
            Text(g, "Every item is on the menu.", new(WristListArea.X + 4, WristListArea.Y + 8, WristListArea.Width - 8, 26), HintTextSize, InterfaceStyle.Muted, minSize: HintTextSize);
        if (WristScrollMax(count) > 0)
        {
            InterfaceStyle.FillRounded(g, WristScrollTrack, 7, Color.FromArgb(42, 42, 42));
            InterfaceStyle.FillRounded(g, WristScrollThumb(scroll, count), 5, Color.FromArgb(110, 110, 110));
        }

        // The dragged item, following the pointer.
        if (drag is { } carried)
        {
            var ghost = new Rectangle(carried.Pointer.X - 48, carried.Pointer.Y - 28, 96, 56);
            InterfaceStyle.FillRounded(g, ghost, 8, Color.FromArgb(215, InterfaceStyle.Button));
            using var ghostPath = InterfaceStyle.Rounded(Rectangle.Inflate(ghost, -1, -1), 8);
            using var ghostOutline = new Pen(InterfaceStyle.Accent, 2.5f);
            g.DrawPath(ghostOutline, ghostPath);
            Text(g, labels.GetValueOrDefault(carried.Key, carried.Key), Rectangle.Inflate(ghost, -4, 0), 15, InterfaceStyle.Text, centered: true, bold: true, minSize: 8);
        }
    }

    private static void WristGridStepper(Graphics g, Rectangle minus, Rectangle plus, int value, int min, int max)
    {
        Button(g, minus, MinusGlyph, available: value > min);
        Button(g, plus, "+", available: value < max);
        Text(g, $"{value}", Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom), ControlTextSize, InterfaceStyle.Text, centered: true, minSize: ControlTextSize);
    }

    /// <summary>Standard stepper on the wrist page: label above, "−" value "+".</summary>
    private static void WristStepper(Graphics g, int x, string label, string value, bool enabled, int top = WristFirstRowTop, bool centered = true)
    {
        Text(g, label, centered ? WristStepperLabel(x, top) : new(x, top - 34, 440, 30), ControlTextSize, InterfaceStyle.Text, centered: centered, minSize: ControlTextSize);
        var minus = WristStepperMinus(x, top);
        var plus = WristStepperPlus(x, top);
        Button(g, minus, MinusGlyph, available: enabled);
        Button(g, plus, "+", available: enabled);
        Text(g, value, Rectangle.FromLTRB(minus.Right, minus.Top, plus.Left, plus.Bottom),
            ControlTextSize, enabled ? InterfaceStyle.Text : InterfaceStyle.Muted, centered: true, minSize: ControlTextSize);
    }

}
