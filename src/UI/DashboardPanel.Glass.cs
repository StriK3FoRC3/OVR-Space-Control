// Dashboard panel soft glass drawing kit: highlight, glow, card, tiles, input chip chrome, stepper pill, switches, button tile, tab and status pills.
using System.Drawing.Drawing2D;

internal sealed partial class DashboardPanel
{
    // Hover shapes: a drawn control registers its bounds with the corner radius (and inset) its hover ring should follow. Cleared on every Render.
    private static readonly Dictionary<Rectangle, (int Radius, int Inset)> hoverShapes = [];
    private static void Hoverable(Rectangle bounds, int radius, int inset = 0) => hoverShapes[bounds] = (radius, inset);
    private const int DefaultHoverRadius = 12;
    private const float GlowFalloff = 1.7f;

    /// <summary>The lit gradient over <paramref name="area"/>, the one fill of every solid accent surface (switch track, active tab, selected round button): diagonal, Color 1 (lit start) at the top-left to Color 2 (lit end) at the bottom-right. The brush rectangle is one pixel bigger on every side (GDI+ otherwise paints a wrong first and last row).</summary>
    private static LinearGradientBrush LitBrush(RectangleF area) =>
        new(new RectangleF(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2), InterfaceStyle.LitStart, InterfaceStyle.LitEnd, LinearGradientMode.ForwardDiagonal) { WrapMode = WrapMode.TileFlipXY };

    /// <summary>The faint lighter top edge of a surface: a 1 px white line along the top that follows the rounded corners and fades out down them.</summary>
    private static void TopHighlight(Graphics g, RectangleF bounds, float radius, float alpha)
    {
        var state = g.Save();
        try
        {
            var band = new RectangleF(bounds.X - 1, bounds.Y - 1, bounds.Width + 2, radius + 2);
            g.IntersectClip(band);
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -.5f, -.5f), Math.Max(1, radius - .5f));
            using var brush = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Y - 1, bounds.Width, radius + 1), Color.FromArgb((int)(alpha * 255), Color.White), Color.FromArgb(0, Color.White), LinearGradientMode.Vertical);
            using var pen = new Pen(brush, 1);
            g.DrawPath(pen, path);
        }
        finally { g.Restore(state); }
    }

    /// <summary>A 1 px darker line along the bottom edge (black, fading up the corners), like <see cref="TopHighlight"/> mirrored.</summary>
    private static void BottomEdge(Graphics g, RectangleF bounds, float radius, float alpha)
    {
        var state = g.Save();
        try
        {
            g.IntersectClip(new RectangleF(bounds.X - 1, bounds.Bottom - radius - 1, bounds.Width + 2, radius + 2));
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -.5f, -.5f), Math.Max(1, radius - .5f));
            using var brush = new LinearGradientBrush(new RectangleF(bounds.X, bounds.Bottom - radius, bounds.Width, radius + 1), Color.FromArgb(0, Color.Black), Color.FromArgb((int)(alpha * 255), Color.Black), LinearGradientMode.Vertical);
            using var pen = new Pen(brush, 1);
            g.DrawPath(pen, path);
        }
        finally { g.Restore(state); }
    }

    /// <summary>A soft glow around a rounded rectangle: stacked strokes that fall off from <paramref name="peak"/> (alpha 0..1) at the edge to nothing at <paramref name="reach"/>. Draw it before the surface.</summary>
    private static void SoftGlow(Graphics g, RectangleF bounds, float radius, Color color, float reach, float peak, float offsetY = 0, int steps = 8)
    {
        var state = g.Save();
        try
        {
            g.TranslateTransform(0, offsetY);
            using var path = InterfaceStyle.Rounded(bounds, radius);
            float Total(int band) => band >= steps ? 0 : peak * MathF.Pow(1 - (band + .5f) / steps, GlowFalloff) / MathF.Pow(1 - .5f / steps, GlowFalloff);
            for (int band = steps - 1; band >= 0; band--)
            {
                float alpha = 1 - (1 - Total(band)) / (1 - Total(band + 1));
                using var pen = new Pen(Color.FromArgb(Math.Clamp((int)MathF.Round(alpha * 255), 1, 255), color), 2 * reach * (band + 1) / steps) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, path);
            }
        }
        finally { g.Restore(state); }
    }

    private static void FillSurface(Graphics g, RectangleF bounds, float radius, Color color, float highlight)
    {
        InterfaceStyle.FillRounded(g, bounds, radius, color);
        if (highlight > 0) TopHighlight(g, bounds, radius, highlight);
    }

    private static void RingRounded(Graphics g, RectangleF bounds, float radius, Color color, float width = 2)
    {
        using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -width / 2, -width / 2), Math.Max(1, radius - width / 2));
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    private static void DashedOutline(Graphics g, RectangleF bounds, float radius)
    {
        using var path = InterfaceStyle.Rounded(RectangleF.Inflate(bounds, -1, -1), Math.Max(1, radius - 1));
        using var pen = new Pen(InterfaceStyle.DashedEdge, 2) { DashPattern = [3f, 3f] };
        g.DrawPath(pen, path);
    }

    /// <summary>A card: surface, then the header line (icon chip and title) at the top. The one card chrome of every page: 14 px padding and a 40 px header line.</summary>
    private static void GlassCard(Graphics g, Rectangle bounds, string title, GlassIcon icon)
    {
        FillSurface(g, bounds, CardRadius, InterfaceStyle.Card, .08f);
        const int padding = 14, header = 40;
        var chip = new Rectangle(bounds.X + 14, bounds.Y + padding + (header - 34) / 2, 34, 34);
        FillSurface(g, chip, 10, InterfaceStyle.Blend(InterfaceStyle.Card, InterfaceStyle.Accent, .25f), 0);
        GlassIcons.Draw(g, icon, new RectangleF(chip.X + 7, chip.Y + 7, 20, 20), InterfaceStyle.AccentSoft);
        Text(g, title, new(chip.Right + 10, bounds.Y + padding, bounds.Width - 80, header), 23, InterfaceStyle.Heading, bold: true, middle: true);
    }

    /// <summary>The tile behind a row: Button fill (accent tile when on), faint top edge.</summary>
    private static void RowTile(Graphics g, Rectangle bounds, bool on = false) =>
        FillSurface(g, bounds, 14, on ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);

    /// <summary>A stepper pill with its two round buttons and the value between them (22 px; a value wider than the value box minus 8 px shrinks to fit, not under 16 px, then it is recorded as an overflow).</summary>
    private static void StepperPill(Graphics g, Rectangle pill, string value, bool enabled = true, bool minusEnabled = true, bool plusEnabled = true)
    {
        FillSurface(g, pill, 25, InterfaceStyle.Pill, .12f);
        BottomEdge(g, pill, 25, .18f);
        RoundButton(g, new Rectangle(pill.X, pill.Y, 50, 50), false, enabled && minusEnabled);
        RoundButton(g, new Rectangle(pill.Right - 50, pill.Y, 50, 50), true, enabled && plusEnabled);
        var box = new Rectangle(pill.X + 50, pill.Y, pill.Width - 100, pill.Height);
        // The size is found with the same measuring as the drawing, so a long value (a big walk speed) is never cut off.
        int size = Text(g, value, box, 22, Color.White, centered: true, bold: true, minSize: 16, measureOnly: true);
        Text(g, value, box, size, enabled ? InterfaceStyle.AccentSoft : InterfaceStyle.Faint, centered: true, bold: true, minSize: size);
    }

    private static void RoundButton(Graphics g, Rectangle hit, bool plus, bool enabled)
    {
        var circle = new RectangleF(hit.X + 3, hit.Y + 3, 44, 44);
        using (var shadow = new SolidBrush(Color.FromArgb(40, Color.Black)))
            g.FillEllipse(shadow, circle.X - 1, circle.Y + 1, circle.Width + 2, circle.Height + 2);
        using (var shadow = new SolidBrush(Color.FromArgb(70, Color.Black)))
            g.FillEllipse(shadow, circle.X, circle.Y + 1.5f, circle.Width, circle.Height);
        using (var fill = new SolidBrush(enabled ? InterfaceStyle.Knob : InterfaceStyle.KnobUnavailable))
            g.FillEllipse(fill, circle);
        if (enabled) TopHighlight(g, circle, 22, .20f);
        using var pen = new Pen(enabled ? Color.White : InterfaceStyle.Faint, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float cx = circle.X + 22, cy = circle.Y + 22;
        g.DrawLine(pen, cx - 6, cy, cx + 6, cy);
        if (plus) g.DrawLine(pen, cx, cy - 6, cx, cy + 6);
        Hoverable(hit, 22, 3);
    }

    /// <summary>The on switch track on a lit tile: one plain dark colour (the middle of the lit colours darkened by 60 %), so it shows on every part of the pattern, with the white knob and check mark on it.</summary>
    internal static Color LitTrack => InterfaceStyle.Blend(InterfaceStyle.Blend(InterfaceStyle.LitStart, InterfaceStyle.LitEnd, .5f), Color.Black, .6f);

    /// <summary>A lit tile: the pattern of the button <paramref name="seedText"/> (at its current variant, see <see cref="LitPattern.Reroll"/>) in the lit colours over the rounded tile, with the faint top edge.</summary>
    private static void LitTile(Graphics g, Rectangle bounds, float radius, string seedText, float highlight)
    {
        using (var path = InterfaceStyle.Rounded(bounds, radius))
            LitPattern.Fill(g, path, bounds, LitPattern.Seed(LitPattern.DashboardScope, seedText), InterfaceStyle.LitStart, InterfaceStyle.LitEnd);
        if (highlight > 0) TopHighlight(g, bounds, radius, highlight);
    }

    /// <summary>The on/off track with its knob (and a check mark when on). Small: 48 x 28; big: 76 x 42. An on track is one plain colour, never a gradient. <paramref name="pending"/>: a plain orange track, the knob in the middle, no check mark.</summary>
    internal static void GlassSwitch(Graphics g, Rectangle track, bool on, bool enabled = true, bool big = false, bool onLitTile = false, bool pending = false)
    {
        int knob = big ? 34 : 22, inset = big ? 4 : 3;
        float radius = track.Height / 2f;
        on |= pending;
        if (pending) InterfaceStyle.FillRounded(g, track, radius, InterfaceStyle.Pending);
        else if (on)
        {
            // One plain colour, no gradient: a dark solid track on a lit tile, plain accent on a tile that is not lit.
            if (big && !onLitTile) SoftGlow(g, track, radius, InterfaceStyle.Accent, 8, .45f);
            InterfaceStyle.FillRounded(g, track, radius, onLitTile ? LitTrack : InterfaceStyle.Accent);
            TopHighlight(g, track, radius, .20f);
        }
        else InterfaceStyle.FillRounded(g, track, radius, enabled ? InterfaceStyle.SwitchOff : InterfaceStyle.KnobUnavailable);
        var knobRect = new RectangleF(pending ? track.X + (track.Width - knob) / 2f : on ? track.Right - inset - knob : track.X + inset, track.Y + (track.Height - knob) / 2f, knob, knob);
        using (var shadow = new SolidBrush(Color.FromArgb(60, Color.Black)))
            g.FillEllipse(shadow, knobRect.X, knobRect.Y + 1, knob, knob);
        using (var fill = new SolidBrush(on ? Color.White : enabled ? InterfaceStyle.SwitchKnobOff : InterfaceStyle.Faint))
            g.FillEllipse(fill, knobRect);
        if (on && !pending)
        {
            float check = big ? 18 : 14;
            float freeLeft = track.X + inset, freeRight = knobRect.X;
            var box = new RectangleF(freeLeft + (freeRight - freeLeft - check) / 2f, track.Y + (track.Height - check) / 2f, check, check);
            GlassIcons.Draw(g, GlassIcon.Check, box, onLitTile ? Color.White : InterfaceStyle.LitText, 3f * 24f / check);
        }
    }

    /// <summary>A switch row: label left, the word On or Off (<paramref name="pendingWord"/> when <paramref name="pending"/>) and the small switch right. The whole tile is the hit target.</summary>
    internal static void SwitchTile(Graphics g, Rectangle tile, string label, bool on, bool enabled = true, int labelSize = ControlTextSize, string? unavailableWord = null, bool pending = false, string pendingWord = "Cancel", string? patternKey = null)
    {
        bool lit = on && enabled;
        // A lit tile is drawn by one routine that the animation can run again (see LitLayer).
        void Draw(Graphics g)
        {
            if (lit) LitTile(g, tile, 14, patternKey ?? label, .07f);
            else RowTile(g, tile);
            var track = new Rectangle(tile.Right - 12 - 48, tile.Y + (tile.Height - 28) / 2, 48, 28);
            string off = !enabled && !string.IsNullOrEmpty(unavailableWord) ? unavailableWord : "Off";
            int wordWidth = (int)MathF.Ceiling(TextWidth(g, pending ? pendingWord : on ? "On" : off, ControlTextSize, true)) + 14;
            var word = new Rectangle(track.X - 8 - wordWidth, tile.Y, wordWidth, tile.Height);
            var labelBox = new Rectangle(tile.X + 16, tile.Y, word.X - tile.X - 6, tile.Height);
            // A label too long for one line (a half tile) takes two.
            Text(g, label, labelBox, labelSize, lit ? InterfaceStyle.LitText : enabled ? InterfaceStyle.Text : !string.IsNullOrEmpty(unavailableWord) ? InterfaceStyle.Muted : InterfaceStyle.Faint, bold: true, middle: true, wrap: TextWidth(g, label, labelSize, true) + LabelWrapPad > labelBox.Width, minSize: labelSize);
            if (on) Text(g, pending ? pendingWord : "On", word, ControlTextSize, lit ? InterfaceStyle.LitText : InterfaceStyle.Blend(InterfaceStyle.Accent, Color.White, .8f), right: true, bold: true, middle: true, minSize: ControlTextSize);
            else Text(g, off, word, ControlTextSize, enabled || !string.IsNullOrEmpty(unavailableWord) ? InterfaceStyle.Muted : InterfaceStyle.Faint, right: true, bold: true, middle: true, minSize: ControlTextSize);
            GlassSwitch(g, track, on, enabled, onLitTile: lit, pending: pending);
        }
        if (lit) LitLayer(g, tile, Draw);
        else Draw(g);
        Hoverable(tile, 14);
    }

    /// <summary>The main switch card of a mode page: label, the word On or Off and the big switch; when on, the lit cloud pattern of the page (<see cref="LitPattern"/>) and a glow.</summary>
    internal static void MainSwitchCard(Graphics g, Rectangle bounds, string label, bool on, string? patternKey = null)
    {
        if (on)
        {
            var state = g.Save();
            g.IntersectClip(new Rectangle(0, 118, Width, Height - 118));
            SoftGlow(g, bounds, CardRadius, InterfaceStyle.Accent, 30, .38f);
            g.Restore(state);
        }
        else FillSurface(g, bounds, CardRadius, InterfaceStyle.Card, .08f);
        void Draw(Graphics g)
        {
            if (on) LitTile(g, bounds, CardRadius, patternKey ?? label, .16f);
            var track = new Rectangle(bounds.Right - 20 - 76, bounds.Y + (bounds.Height - 42) / 2, 76, 42);
            int wordWidth = (int)MathF.Ceiling(TextWidth(g, on ? "On" : "Off", ControlTextSize + 2, true)) + 14;
            var word = new Rectangle(track.X - 10 - wordWidth, bounds.Y, wordWidth, bounds.Height);
            Text(g, label, new(bounds.X + 22, bounds.Y, word.X - bounds.X - 26, bounds.Height), 23, on ? InterfaceStyle.LitText : InterfaceStyle.Text, bold: true, middle: true, minSize: ControlTextSize + 2);
            Text(g, on ? "On" : "Off", word, ControlTextSize + 2, on ? InterfaceStyle.LitText : InterfaceStyle.Muted, right: true, bold: true, middle: true, minSize: ControlTextSize + 2);
            GlassSwitch(g, track, on, big: true, onLitTile: on);
        }
        if (on) LitLayer(g, bounds, Draw);
        else Draw(g);
        Hoverable(bounds, CardRadius);
    }

    /// <summary>A button tile (an action, not a setting): optional icon left of the centred label. Selected = accent ring on an accent tile; unavailable = dashed outline.</summary>
    private static void ButtonTile(Graphics g, Rectangle bounds, string label, GlassIcon? icon = null, bool selected = false, bool available = true, int radius = 12, int textSize = ControlTextSize, Color? iconColor = null)
    {
        if (available)
        {
            FillSurface(g, bounds, radius, selected ? InterfaceStyle.AccentTile : InterfaceStyle.Button, .07f);
            if (selected) RingRounded(g, bounds, radius, fixedPurple ? InterfaceStyle.Purple : InterfaceStyle.Accent);
        }
        else DashedOutline(g, bounds, radius);
        void Content(Graphics target)
        {
            var color = available ? InterfaceStyle.Text : InterfaceStyle.Faint;
            if (icon is GlassIcon glyph)
            {
                float labelWidth = Math.Min(TextWidth(target, label, textSize, true) + 10, bounds.Width - 50);
                float left = bounds.X + (bounds.Width - (20 + 10 + labelWidth)) / 2f;
                GlassIcons.Draw(target, glyph, new RectangleF(left, bounds.Y + (bounds.Height - 20) / 2f, 20, 20), available ? iconColor ?? InterfaceStyle.AccentSoft : InterfaceStyle.Faint);
                Text(target, label, new((int)MathF.Round(left) + 30, bounds.Y, (int)(labelWidth + 8), bounds.Height), textSize, color, bold: true, middle: true, minSize: textSize);
            }
            else Text(target, label, Rectangle.Inflate(bounds, -4, 0), textSize, color, centered: true, bold: true, minSize: textSize);
        }
        Content(g);
        // A destructive tile turns red on hover: the icon and label are redrawn on top of the red fill.
        if (destructiveTargets.Contains(bounds)) destructiveContent[bounds] = Content;
        Hoverable(bounds, radius);
    }

    /// <summary>A choice row: label left, and on the right a chip (stepper pill look) with the current option and a chevron. The whole tile is the hit target. A link (opens another page) has a Knob chip and may show a colour swatch left of it.</summary>
    private static void ChoiceTile(Graphics g, Rectangle tile, string label, string option, bool enabled = true, int labelSize = ControlTextSize, bool link = false, int swatch = -1, string? fitWith = null)
    {
        RowTile(g, tile);
        var chip = PanelRow.ChipOf(tile);
        FillSurface(g, chip, 25, link ? InterfaceStyle.Knob : InterfaceStyle.Pill, .12f);
        BottomEdge(g, chip, 25, .18f);
        int swatchSpace = swatch >= 0 ? 34 : 0;
        if (swatch >= 0) InterfaceStyle.FillRounded(g, new Rectangle(chip.X - 34, tile.Y + (tile.Height - 24) / 2, 24, 24), 6, Color.FromArgb(unchecked((int)0xff000000) | swatch));
        // A label too long for one line (a narrow card) takes two.
        var labelBox = new Rectangle(tile.X + 16, tile.Y, chip.X - tile.X - 20 - swatchSpace, tile.Height);
        Text(g, label, labelBox, labelSize, enabled ? InterfaceStyle.Text : InterfaceStyle.Faint, bold: true, middle: true, wrap: TextWidth(g, label, labelSize, true) + LabelWrapPad > labelBox.Width, minSize: labelSize);
        var text = new Rectangle(chip.X + 8, chip.Y, chip.Width - 8 - 30, chip.Height);
        // Chip text: 21 px semibold, or 20 px if that makes it fit on one line; else two lines at 20 px (split at the space nearest the middle, line step 22,
        // centred in the chip); one single word that is too long shrinks to fit, never under 18 px.
        // With fitWith (the two controller options): one line at the largest size, 21 px down to ChipFitFloor, at which fitWith fits; if even that does not fit, the rule above.
        var textColor = enabled ? InterfaceStyle.Text : InterfaceStyle.Faint;
        int fitSize = 0;
        if (fitWith is not null)
            for (int size = ControlTextSize + 1; size >= ChipFitFloor && fitSize == 0; size--)
                if (TextWidth(g, fitWith, size, true) + 10 <= text.Width) fitSize = size;
        for (int size = ControlTextSize + 1; size >= ControlTextSize && fitSize == 0; size--)
            if (TextWidth(g, option, size, true) + 10 <= text.Width) fitSize = size;
        int space = option.IndexOf(' ') < 0 ? -1 : NearestSpace(option);
        if (fitSize > 0) Text(g, option, text, fitSize, textColor, centered: true, bold: true, minSize: fitSize);
        else if (space > 0)
        {
            int middle = chip.Y + chip.Height / 2, step = ControlTextSize + 2;
            Text(g, option[..space], new(text.X, middle - step / 2 - 15, text.Width, 30), ControlTextSize, textColor, centered: true, bold: true, minSize: ControlTextSize, middle: true);
            Text(g, option[(space + 1)..], new(text.X, middle + step / 2 - 15, text.Width, 30), ControlTextSize, textColor, centered: true, bold: true, minSize: ControlTextSize, middle: true);
        }
        else Text(g, option, text, ControlTextSize, textColor, centered: true, bold: true, minSize: ControlTextSize - 2, middle: true);
        GlassIcons.Draw(g, GlassIcon.ChevronRight, new RectangleF(chip.Right - 9 - 16, chip.Y + (chip.Height - 16) / 2f, 16, 16), enabled ? InterfaceStyle.Muted : InterfaceStyle.Faint);
        Hoverable(tile, 14);
    }

    /// <summary>A chooser row: label left, and on the right two chips side by side (the left one is "first", the right one "second" in <paramref name="value"/> as "first|second"); the picked one (<paramref name="second"/> says which) is lit. Only the chip not picked answers.
    /// With more chips (<paramref name="chips"/>, "1|2|3|4") <paramref name="pickedChip"/> is the lit one.</summary>
    private static void SegmentTile(Graphics g, Rectangle tile, string label, string value, bool second, int labelSize = ControlTextSize, int chips = 2, int pickedChip = -1)
    {
        RowTile(g, tile);
        var row = new PanelRow(RowKind.Segment, tile, label, value, DashboardAction.None, On: second, Chips: chips, Picked: pickedChip);
        Text(g, label, new(tile.X + 16, tile.Y, row.Pill.X - tile.X - 20, tile.Height), labelSize, InterfaceStyle.Text, bold: true, middle: true, minSize: labelSize);
        string[] names = value.Split('|');
        for (int i = 0; i < chips; i++)
        {
            var chip = row.Chip(i);
            int radius = Math.Min(25, chip.Width / 2); // narrow chips (four in a row) stay round at the ends, not pointed
            bool picked = i == row.PickedChip;
            if (picked)
            {
                using var path = InterfaceStyle.Rounded(chip, radius);
                using var brush = LitBrush(chip);
                g.FillPath(brush, path);
                TopHighlight(g, chip, radius, .28f);
            }
            else
            {
                FillSurface(g, chip, radius, InterfaceStyle.Pill, .12f);
                BottomEdge(g, chip, radius, .18f);
            }
            Text(g, names[i], chip, ControlTextSize, picked ? InterfaceStyle.LitText : InterfaceStyle.Secondary, centered: true, bold: true, middle: true, minSize: ControlTextSize - 2);
            PressShape(new Rectangle(chip.X, tile.Y, chip.Width, tile.Height), chip, radius);
        }
    }

    /// <summary>Index of the space nearest the middle of <paramref name="text"/> (the text must contain one).</summary>
    private static int NearestSpace(string text)
    {
        int best = text.IndexOf(' '), middle = text.Length / 2;
        for (int i = best; i >= 0; i = text.IndexOf(' ', i + 1))
            if (Math.Abs(i - middle) < Math.Abs(best - middle)) best = i;
        return best;
    }

    /// <summary>Height of an input chip (text field).</summary>
    internal const int InputChipHeight = 42;

    /// <summary>The chrome of every input chip (text field): Background fill, radius 12, 1 px outline, or the accent ring while typing.</summary>
    private static void InputChip(Graphics g, Rectangle chip, bool typing)
    {
        InterfaceStyle.FillRounded(g, chip, 12, InterfaceStyle.Background);
        if (typing) RingRounded(g, chip, 12, InterfaceStyle.Accent);
        else using (var pen = new Pen(InterfaceStyle.DashedEdge, 1))
        {
            using var path = InterfaceStyle.Rounded(RectangleF.Inflate(chip, -.5f, -.5f), 11.5f);
            g.DrawPath(pen, path);
        }
    }

    /// <summary>A text field row: label left, and on the right an input chip (Background fill, 1 px outline, accent ring while typing) with the text or its placeholder. The whole tile is the hit target.</summary>
    private static void FieldTile(Graphics g, Rectangle tile, string label, string value, string placeholder, bool typing, int labelSize = ControlTextSize)
    {
        RowTile(g, tile);
        int labelWidth = (int)MathF.Ceiling(TextWidth(g, label, labelSize, true)) + 12;
        Text(g, label, new(tile.X + 16, tile.Y, labelWidth, tile.Height), labelSize, InterfaceStyle.Text, bold: true, middle: true, minSize: labelSize);
        int left = tile.X + 16 + labelWidth + 4;
        var chip = new Rectangle(left, tile.Y + (tile.Height - InputChipHeight) / 2, tile.Right - PanelRow.PillInset - left, InputChipHeight);
        InputChip(g, chip, typing);
        bool empty = string.IsNullOrEmpty(value);
        // A typed name may shrink a little (then ends with an ellipsis); the placeholder must fit at the full size.
        Text(g, empty ? placeholder : value, new(chip.X + 6, chip.Y, chip.Width - 12, chip.Height), labelSize, empty ? InterfaceStyle.Secondary : InterfaceStyle.Text, middle: true, minSize: empty ? labelSize : ControlTextSize - 2);
        Hoverable(tile, 14);
    }

    /// <summary>A round icon button inside a row (<paramref name="hit"/> is 50 x 50, the circle 44): lit gradient with the icon in LitText when <paramref name="on"/>, else Knob.</summary>
    private static void IconRoundButton(Graphics g, Rectangle hit, GlassIcon icon, bool on, bool enabled = true)
    {
        var circle = new RectangleF(hit.X + 3, hit.Y + 3, 44, 44);
        using (var shadow = new SolidBrush(Color.FromArgb(40, Color.Black)))
            g.FillEllipse(shadow, circle.X - 1, circle.Y + 1, circle.Width + 2, circle.Height + 2);
        using (var shadow = new SolidBrush(Color.FromArgb(70, Color.Black)))
            g.FillEllipse(shadow, circle.X, circle.Y + 1.5f, circle.Width, circle.Height);
        if (enabled && on)
        {
            using var lit = LitBrush(circle);
            g.FillEllipse(lit, circle);
        }
        else using (var fill = new SolidBrush(!enabled ? InterfaceStyle.KnobUnavailable : InterfaceStyle.Knob))
            g.FillEllipse(fill, circle);
        if (enabled) TopHighlight(g, circle, 22, .20f);
        GlassIcons.Draw(g, icon, new RectangleF(circle.X + 12, circle.Y + 12, 20, 20), !enabled ? InterfaceStyle.Faint : on ? InterfaceStyle.LitText : Color.White);
        Hoverable(hit, 22, 3);
    }

    /// <summary>The motion sickness badge: gold text (one line, <see cref="MotionBadgeTextSize"/>) and warning icon on a faint gold tile, both centred vertically (not clickable).</summary>
    private static void WarningBadge(Graphics g, Rectangle tile, string text)
    {
        InterfaceStyle.FillRounded(g, tile, 14, Color.FromArgb(31, InterfaceStyle.Warning));
        GlassIcons.Draw(g, GlassIcon.Warning, new RectangleF(tile.X + 12, tile.Y + (tile.Height - 20) / 2f, 20, 20), InterfaceStyle.Warning);
        Text(g, text, new(tile.X + 37, tile.Y - 4, tile.Width - 37, tile.Height + 8), MotionBadgeTextSize, InterfaceStyle.Warning, bold: true, middle: true, minSize: MotionBadgeTextSize);
    }

    /// <summary>A top tab: pill with icon and label; the active one has the accent gradient and a soft glow under it.</summary>
    private static void TabPill(Graphics g, Rectangle bounds, string label, GlassIcon icon, bool active)
    {
        if (active)
        {
            SoftGlow(g, bounds, 24, InterfaceStyle.Accent, 16, .38f, offsetY: 4);
            using var path = InterfaceStyle.Rounded(bounds, 24);
            using var brush = LitBrush(bounds);
            g.FillPath(brush, path);
            TopHighlight(g, bounds, 24, .28f);
        }
        else FillSurface(g, bounds, 24, InterfaceStyle.Card, .08f);
        var color = active ? InterfaceStyle.LitText : InterfaceStyle.Secondary;
        float labelWidth = Math.Min(TextWidth(g, label, ControlTextSize + 1, true) + 10, bounds.Width - 50);
        float left = bounds.X + (bounds.Width - (20 + 10 + labelWidth)) / 2f;
        GlassIcons.Draw(g, icon, new RectangleF(left, bounds.Y + (bounds.Height - 20) / 2f, 20, 20), color);
        Text(g, label, new((int)MathF.Round(left) + 30, bounds.Y, (int)(labelWidth + 8), bounds.Height), ControlTextSize + 1, color, bold: true, middle: true, minSize: ControlTextSize + 1);
        Hoverable(bounds, 24);
    }

    /// <summary>The connection pill in the footer (dot and word); returns its right edge.</summary>
    private static int StatusPill(Graphics g, int left, int centerY, bool connected)
    {
        string text = connected ? "SteamVR connected" : "SteamVR offline";
        int width = 12 + 12 + 8 + (int)MathF.Ceiling(TextWidth(g, text, ControlTextSize, connected)) + 16 + 8;
        var pill = new Rectangle(left, centerY - 17, width, 34);
        InterfaceStyle.FillRounded(g, pill, 17, connected ? Color.FromArgb(36, InterfaceStyle.Ok) : Color.FromArgb(20, Color.White));
        var dot = new RectangleF(pill.X + 12, centerY - 6, 12, 12);
        if (connected)
        {
            using var halo = new SolidBrush(Color.FromArgb(40, InterfaceStyle.Ok));
            g.FillEllipse(halo, dot.X - 4, dot.Y - 4, 20, 20);
        }
        using (var brush = new SolidBrush(connected ? InterfaceStyle.Ok : InterfaceStyle.Offline)) g.FillEllipse(brush, dot);
        Text(g, text, new(pill.X + 12 + 12 + 8, pill.Y, pill.Width - 44, pill.Height), ControlTextSize, connected ? InterfaceStyle.OkText : InterfaceStyle.Text, bold: connected, middle: true, minSize: ControlTextSize);
        return pill.Right;
    }
}
