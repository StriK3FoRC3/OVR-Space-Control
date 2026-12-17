// Dashboard panel page frame (all pages): backdrop glow, header with bindings, the five tabs, and the footer.
using System.Drawing.Drawing2D;
using System.Numerics;

internal sealed partial class DashboardPanel
{
    private static readonly GlassIcon[] TabIcons = [GlassIcon.Move, GlassIcon.Cube, GlassIcon.Plane, GlassIcon.Target, GlassIcon.Star];

    /// <summary>The page colour with two soft glows: Color 1 at the top right, Color 2 mirrored at the bottom left.</summary>
    private static void DrawBackdrop(Graphics g)
    {
        g.Clear(InterfaceStyle.Background);
        BackdropGlow(g, Width - BackdropGlowInsetX, BackdropGlowInsetY, InterfaceStyle.Accent);
        BackdropGlow(g, BackdropGlowInsetX, Height - BackdropGlowInsetY, InterfaceStyle.Accent2);
    }

    /// <summary>Distance of a backdrop glow centre from its panel corner.</summary>
    private const int BackdropGlowInsetX = 82, BackdropGlowInsetY = 62;

    /// <summary>One soft backdrop glow: an ellipse of 1040 x 600 around the centre, fading out to nothing.</summary>
    private static void BackdropGlow(Graphics g, int centerX, int centerY, Color color)
    {
        using var path = new GraphicsPath();
        path.AddEllipse(centerX - 520, centerY - 300, 1040, 600);
        using var brush = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(centerX, centerY),
            CenterColor = Color.FromArgb(41, color),
            SurroundColors = [Color.FromArgb(0, color)]
        };
        g.FillPath(brush, path);
    }

    private static void DrawHeader(Graphics g, PanelState state, Bitmap logo)
    {
        g.DrawImage(logo, Logo);
        Hoverable(Logo, 12);
        if (state.InfoOpen) RingRounded(g, Rectangle.Inflate(Logo, 3, 3), 12, InterfaceStyle.Accent);
        string? gimmick = state.AustralianMode ? "Australian mode active" : state.SpidermanMode ? "Spiderman mode active" : null;
        int titleCenter = gimmick is null ? 34 : 24;
        const string title = "OVR Space Control";
        Text(g, title, new(74, titleCenter - 20, 300, 40), 26, InterfaceStyle.Heading, bold: true, middle: true, minSize: 26);
        if (gimmick is not null) Text(g, gimmick, new(76, 40, 300, 22), 18, InterfaceStyle.AccentSoft, minSize: 18);
        float versionLeft = 74 + TextWidth(g, title, 26, true) + 8;
        Text(g, AppVersion.Display, new((int)versionLeft, titleCenter - 12, HeaderVersion.Width, 24), 16, InterfaceStyle.Muted, middle: true, minSize: 16);
        float right = versionLeft + TextWidth(g, AppVersion.Display, 16);
        if (state.ShowCoordinates) right = DrawCoordinates(g, state, right + 14);
        DrawBindingLabels(g, state, (int)MathF.Ceiling(right) + 14);
    }

    /// <summary>The coordinate lines of the header pill and of the wrist menu's info bar: position and rotation, or the one "X —  Y —  Z —" line while there is no head rotation.</summary>
    internal static string[] CoordinateLines(Vector3 offset, Vector3? headRotation) => headRotation is Vector3 angles
        ? [$"X {offset.X:0.00}  Y {offset.Y:0.00}  Z {offset.Z:0.00} m", $"Yaw {angles.Y:0.0}°  Pitch {angles.X:0.0}°  Roll {angles.Z:0.0}°"]
        : ["X —  Y —  Z —"];

    /// <summary>The coordinates pill; returns its right edge.</summary>
    private static float DrawCoordinates(Graphics g, PanelState state, float left)
    {
        var lines = CoordinateLines(state.Offset, state.HeadRotation);
        if (lines.Length == 1)
        {
            string none = lines[0];
            float width = TextWidth(g, none, 18) + 28;
            var flat = new Rectangle((int)left, 18, (int)MathF.Ceiling(width), 32);
            FillSurface(g, flat, 16, InterfaceStyle.Card, .08f);
            Text(g, none, new(flat.X + 14, flat.Y, flat.Width - 8, flat.Height), 18, InterfaceStyle.Secondary, middle: true, minSize: 18);
            return flat.Right;
        }
        string position = lines[0], rotation = lines[1];
        // One shared size for both lines: 18 px, shrinking toward 15 until the longer line is at most 270 px.
        int size = 18;
        while (size > 15 && Math.Max(TextWidth(g, position, size), TextWidth(g, rotation, size)) > 270) size--;
        float textWidth = Math.Max(TextWidth(g, position, size), TextWidth(g, rotation, size));
        var pill = new Rectangle((int)left, 8, (int)MathF.Ceiling(textWidth) + 28, 52);
        FillSurface(g, pill, 14, InterfaceStyle.Card, .08f);
        Text(g, position, new(pill.X + 14, pill.Y + 2, pill.Width - 8, 24), size, InterfaceStyle.Secondary, middle: true, minSize: size);
        Text(g, rotation, new(pill.X + 14, pill.Y + 26, pill.Width - 8, 24), size, InterfaceStyle.Secondary, middle: true, minSize: size);
        return pill.Right;
    }

    /// <summary>The header's binding lines: Action and Reset, and Boost in Flight mode and while walls are placed or edited (Boost undoes / removes a wall then).</summary>
    internal static List<string> BindingLines(PanelState state)
    {
        var labels = state.BindingLabels;
        const string unavailable = "Binding unavailable";
        var lines = new List<string> { $"Action: {labels.Action ?? unavailable}", $"Reset: {labels.Reset ?? unavailable}" };
        bool flight = !state.SettingsOpen && !state.GimmicksOpen && state.Mode == TeleportMode.Flight;
        if (flight || WallsPlacingShared(state) && !state.SettingsOpen) lines.Add($"Boost: {labels.Boost ?? unavailable}");
        return lines;
    }

    /// <summary>The Action / Reset (/ Boost) binding names, right aligned at the page edge; they take the space right of the pill (<paramref name="left"/>).</summary>
    private static void DrawBindingLabels(Graphics g, PanelState state, int left)
    {
        var lines = BindingLines(state);
        // 2 lines: 22 px step centred on y 34; 3 lines: 20 px step from y 3. One size for all lines (the largest at which the longest fits, 18 down to 15).
        int step = lines.Count > 2 ? 20 : 22;
        float first = lines.Count > 2 ? 3 + step / 2f : 34 - step / 2f;
        Rectangle Row(int i) => new(left, (int)(first + i * step) - 14, ContentRight - left, 28);
        int size = lines.Min(line => Text(g, line, Row(0), 18, InterfaceStyle.Secondary, minSize: 15, right: true, middle: true, measureOnly: true));
        for (int i = 0; i < lines.Count; i++)
            Text(g, lines[i], Row(i), size, InterfaceStyle.Secondary, minSize: 15, right: true, middle: true);
    }

    /// <summary>The five tab pills; <paramref name="activeIndex"/> is lit (-1: none).</summary>
    private static void DrawTabs(Graphics g, int activeIndex)
    {
        for (int i = 0; i < Modes.Length; i++)
            TabPill(g, Mode(i), Modes[i].Label, TabIcons[i], i == activeIndex);
    }

    private static void DrawFooter(Graphics g, PanelState state)
    {
        ButtonTile(g, Bindings, "Controller bindings", GlassIcon.Controller, available: state.Connected, radius: 16);
        ButtonTile(g, Preferences, "Settings", GlassIcon.Gear, selected: state.SettingsOpen, radius: 16);
        int centerY = FooterTop + FooterHeight / 2;
        int pillRight = StatusPill(g, 264, centerY, state.Connected);
        string? detail = state.DesktopBindingsNotice ? "Controller bindings open on the desktop."
            : !state.Connected ? state.ConnectionStatus
            : string.IsNullOrWhiteSpace(state.Status) ? null : state.Status;
        if (detail is null) return;
        int left = pillRight + 14, right = Preferences.Left - 12;
        Text(g, detail, new(left, FooterTop, right - left, FooterHeight), 18, state.DesktopBindingsNotice ? Color.Gold : InterfaceStyle.Secondary, wrap: true, middle: true, minSize: 18);
    }
}
