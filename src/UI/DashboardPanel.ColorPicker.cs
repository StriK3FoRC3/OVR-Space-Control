// Dashboard panel Accent color page (soft glass): row list (buttons, the Color 1 / Color 2 chooser (two chips) and the switch), the two typable hex chips, slider rows, drawing and hit testing.
using System.Drawing.Drawing2D;

internal sealed partial class DashboardPanel
{
    private static readonly Rectangle CancelColorPicker = new(ContentRight - 148 - 140, 126, 140, 46), CloseColorPicker = new(ContentRight - 140, 126, 140, 46);
    private static readonly Rectangle ColorCard = new(ContentLeft, CardTop, WideCardWidth, CardHeightFor(6)), MarkerCard = new(RightCardLeft, CardTop, WideCardWidth, CardHeightFor(6));
    internal static readonly Rectangle MarkerCardBounds = MarkerCard;
    private static readonly Rectangle DiscardQuestion = new(CancelColorPicker.X - 8 - 272, 126, 272, 46);
    internal static readonly Rectangle MarkerNote = new(RightCardLeft + 30, RowTop(CardTop, 3) - 6, WideCardWidth - 60, 100);
    /// <summary>Room for a slider row's label (left of the track) and its value (right of it), at the control text size.</summary>
    private const int SliderRadius = 17, SliderThumb = 26, SliderLabelWidth = 136, SliderValueWidth = 60;

    /// <summary>The row (58 high) of a slider: the three colour sliders in the Color card (under the Edit chooser), Transparency and Size in the Center marker card.</summary>
    private static Rectangle ColorChannelRow(int channel) => channel < TransparencyChannel
        ? CardRow(ColorCard, channel + 1)
        : CardRow(MarkerCard, channel - TransparencyChannel);

    /// <summary>The slider track of a channel (34 high); a point on it sets the value from its x over the track width.</summary>
    private static Rectangle ColorChannel(int channel)
    {
        var row = ColorChannelRow(channel);
        int left = row.X + 16 + SliderLabelWidth + 4;
        return new(left, row.Y + 12, row.Right - 14 - SliderValueWidth - 22 - left, 34);
    }

    // The preview row (swatch, hex chip, "->", hex chip) is filled with even gaps: 16 px padding on both sides and 16 px between the parts.
    private const int HexSwatchWidth = 110, HexSwatchHeight = 40, HexArrowWidth = 32, HexPartGap = 16;
    internal static Rectangle PreviewRow =>CardRow(ColorCard, 4);
    private static int HexChipWidth => (PreviewRow.Width - 2 * HexPartGap - HexSwatchWidth - HexArrowWidth - 3 * HexPartGap) / 2;

    /// <summary>The colour swatch at the left of the preview row.</summary>
    internal static Rectangle HexSwatch => new(PreviewRow.X + HexPartGap, PreviewRow.Y + (PreviewRow.Height - HexSwatchHeight) / 2, HexSwatchWidth, HexSwatchHeight);

    /// <summary>The "->" between the two hex chips.</summary>
    internal static Rectangle HexArrow => new(HexChip(0).Right + HexPartGap, PreviewRow.Y, HexArrowWidth, PreviewRow.Height);

    /// <summary>The input chip of Color 1 (<paramref name="index"/> 0) or Color 2 (1): same size, vertically centred in the preview row; drawn and hit-tested alike.</summary>
    internal static Rectangle HexChip(int index) =>
        new(PreviewRow.X + HexPartGap + HexSwatchWidth + HexPartGap + index * (HexChipWidth + HexPartGap + HexArrowWidth + HexPartGap), PreviewRow.Y + (PreviewRow.Height - InputChipHeight) / 2, HexChipWidth, InputChipHeight);

    /// <summary>The page's buttons, the Edit chooser (Color 1 or Color 2) and the Scale with distance switch (drawn the same while "Discard changes?" is asked, but they do not answer then).</summary>
    internal static List<PanelRow> ColorPickerRows(PanelState state) =>
    [
        new(RowKind.Segment, CardRow(ColorCard, 0), "Edit", "Color 1|Color 2", DashboardAction.AccentColorPick, On: state.AccentColorPick2),
        new(RowKind.Button, CancelColorPicker, state.DiscardPrompt ? "Discard" : "Cancel", "", state.DiscardPrompt ? DashboardAction.DiscardChanges : DashboardAction.CancelColorPicker),
        new(RowKind.Button, CloseColorPicker, state.DiscardPrompt ? "Keep editing" : "Save", "", state.DiscardPrompt ? DashboardAction.KeepEditing : DashboardAction.PickCenterColor),
        new(RowKind.Switch, CardRow(MarkerCard, 2), "Scale with distance", "", DashboardAction.ScaleCenterWithDistance, On: state.ScalePlaySpaceCenterWithDistance),
        new(RowKind.Switch, CardHalf(ColorCard, 5, false), "Animated", "", DashboardAction.AnimatePatterns, On: state.AnimatePatterns),
        new(RowKind.Choice, CardHalf(ColorCard, 5, true), "Speed", $"{state.PatternSpeedPercent}%", DashboardAction.PatternSpeed, Enabled: state.AnimatePatterns)
    ];

    /// <summary>What a point of the Accent color page hits: its buttons, the switch, or a slider track (not while "Discard changes?" is asked).</summary>
    private static (DashboardAction Action, Rectangle Bounds) HitColorPicker(Point p, PanelState state)
    {
        var hit = HitRows(state.DiscardPrompt ? ColorPickerRows(state).FindAll(row => row.Kind == RowKind.Button) : ColorPickerRows(state), p);
        if (hit.Action != DashboardAction.None || state.DiscardPrompt) return hit;
        for (int index = 0; index < 2; index++)
            if (HexChip(index).Contains(p)) return (index == 0 ? DashboardAction.HexField1 : DashboardAction.HexField2, HexChip(index));
        for (int channel = 0; channel < ColorChannelCount; channel++)
        {
            var bounds = ColorChannel(channel);
            if (bounds.Contains(p)) return (CenterChannelAction(channel, p.X), bounds);
        }
        return default;
    }

    private static void DrawColorPickerPage(Graphics g, PanelState state)
    {
        int rgb = state.PlaySpaceCenterColor, rgb2 = state.AccentColor2 ?? InterfaceStyle.AutoAccent2(rgb), picked = state.AccentColorPick2 ? rgb2 : rgb;
        var rows = ColorPickerRows(state);
        DrawTopBlock(g, "Accent color", ContentLeft, 424, FullTopWidth, TopBlockKind.UnderButtons, []);
        if (state.DiscardPrompt) Text(g, "Discard changes?", DiscardQuestion, 20, InterfaceStyle.Text, right: true, middle: true, minSize: 20);
        GlassCard(g, ColorCard, "Color", GlassIcon.Palette);
        GlassCard(g, MarkerCard, "Center marker", GlassIcon.Target);

        string[] labels = ["Red", "Green", "Blue"];
        for (int channel = 0; channel < labels.Length; channel++)
        {
            int shift = (2 - channel) * 8, mask = 255 << shift, value = (picked & mask) >> shift, baseRgb = picked & ~mask;
            DrawSliderRow(g, channel, labels[channel], value.ToString(), value / 255f, (track, path) =>
            {
                using var gradient = new LinearGradientBrush(RectangleF.Inflate(track, 1, 0), OpaqueRgb(baseRgb), OpaqueRgb(baseRgb | mask), 0f);
                g.FillPath(gradient, path);
            });
        }
        // Preview: Color 1 to Color 2 (left to right) at the chosen transparency over a checker board, and both hex codes (the picked one bold and light).
        var previewRow = CardRow(ColorCard, 4);
        RowTile(g, previewRow);
        var swatch = HexSwatch;
        int alpha = (100 - state.PlaySpaceCenterTransparency) * 255 / 100;
        using (var path = InterfaceStyle.Rounded(swatch, 10))
        using (var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(115, 115, 115), Color.FromArgb(65, 65, 65)))
        using (var color = new LinearGradientBrush(RectangleF.Inflate(swatch, 1, 0), Color.FromArgb(alpha, OpaqueRgb(rgb)), Color.FromArgb(alpha, OpaqueRgb(rgb2)), 0f))
        {
            g.FillPath(checker, path);
            g.FillPath(color, path);
        }
        // The two hex codes are input chips: the picked one is bold and light; while typing it has the accent ring and shows the typed digits (or the current code as a placeholder).
        for (int index = 0; index < 2; index++)
        {
            var chip = HexChip(index);
            bool edited = (index == 1) == state.AccentColorPick2, typing = edited && state.HexInput is not null, placeholder = typing && state.HexInput!.Length == 0;
            InputChip(g, chip, typing);
            string shown = typing && !placeholder ? "#" + state.HexInput : HexColor.Format(index == 0 ? rgb : rgb2);
            var color = placeholder ? InterfaceStyle.Secondary : edited ? InterfaceStyle.AccentSoft : InterfaceStyle.Muted;
            Text(g, shown, new(chip.X + 6, chip.Y, chip.Width - 12, chip.Height), ControlTextSize, color, centered: true, bold: edited, middle: true, minSize: ControlTextSize);
            Hoverable(chip, 12);
        }
        Text(g, "->", HexArrow, ControlTextSize, InterfaceStyle.Muted, centered: true, middle: true, minSize: ControlTextSize);

        Text(g, "Transparency applies to the center marker and flight line.\nSize applies only to the center marker.\nColor 2 is the end of the gradient on selected buttons.", MarkerNote, 18, InterfaceStyle.Muted, minSize: 18);
        DrawSliderRow(g, TransparencyChannel, "Transparency", $"{state.PlaySpaceCenterTransparency}%", state.PlaySpaceCenterTransparency / 100f, (track, path) =>
        {
            using var checker = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.FromArgb(115, 115, 115), Color.FromArgb(65, 65, 65));
            using var alpha = new LinearGradientBrush(RectangleF.Inflate(track, 1, 0), OpaqueRgb(rgb), Color.FromArgb(0, OpaqueRgb(rgb)), 0f);
            g.FillPath(checker, path);
            g.FillPath(alpha, path);
        });
        DrawSliderRow(g, SizeChannel, "Size", $"{state.PlaySpaceCenterSize}%", (state.PlaySpaceCenterSize - MinCenterSize) / (float)(MaxCenterSize - MinCenterSize), null, InterfaceStyle.Pill);
        foreach (var row in rows) DrawRow(g, row);
    }

    /// <summary>One slider row: tile, label left, the track (filled by <paramref name="fill"/>, or one colour), its thumb, and the value right.</summary>
    private static void DrawSliderRow(Graphics g, int channel, string label, string value, float fraction, Action<RectangleF, GraphicsPath>? fill, Color? trackColor = null)
    {
        var row = ColorChannelRow(channel);
        var track = ColorChannel(channel);
        RowTile(g, row);
        Text(g, label, new(row.X + 16, row.Y, SliderLabelWidth, row.Height), ControlTextSize, InterfaceStyle.Text, bold: true, middle: true, minSize: ControlTextSize);
        using (var path = InterfaceStyle.Rounded(track, SliderRadius))
        {
            if (fill is null) InterfaceStyle.FillRounded(g, track, SliderRadius, trackColor ?? InterfaceStyle.Pill);
            else fill(track, path);
        }
        TopHighlight(g, track, SliderRadius, .15f);
        DrawColorSliderThumb(g, track, fraction);
        Text(g, value, new(row.Right - 14 - SliderValueWidth, row.Y, SliderValueWidth, row.Height), ControlTextSize, InterfaceStyle.Text, right: true, bold: true, middle: true, minSize: ControlTextSize);
        Hoverable(track, SliderRadius);
    }

    /// <summary>The thumb: a white 26 px circle with a dark 2 px ring and a small shadow, centred on the track at the value's x.</summary>
    private static void DrawColorSliderThumb(Graphics g, Rectangle track, float fraction)
    {
        float x = track.Left + fraction * (track.Width - 1), y = track.Y + track.Height / 2f, r = SliderThumb / 2f;
        using (var shadow = new SolidBrush(Color.FromArgb(90, Color.Black)))
            g.FillEllipse(shadow, x - r, y - r + 1.5f, SliderThumb, SliderThumb);
        g.FillEllipse(Brushes.White, x - r, y - r, SliderThumb, SliderThumb);
        using var ring = new Pen(InterfaceStyle.Background, 2);
        g.DrawEllipse(ring, x - r + 1, y - r + 1, SliderThumb - 2, SliderThumb - 2);
    }
}
