// Shared UI colors and fonts plus the tray menu renderer.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal static class InterfaceStyle
{
    // Soft glass palette (dashboard); the wrist menu has its own colours.
    public static readonly Color Background = Color.FromArgb(0x10, 0x11, 0x16);
    public static readonly Color Card = Color.FromArgb(0x1A, 0x1C, 0x24);
    /// <summary>Control tile: row tiles and buttons.</summary>
    public static readonly Color Button = Color.FromArgb(0x25, 0x28, 0x33);
    public static readonly Color Pill = Color.FromArgb(0x32, 0x36, 0x48);
    public static readonly Color Knob = Color.FromArgb(0x45, 0x4B, 0x63);
    public static readonly Color KnobUnavailable = Color.FromArgb(0x34, 0x38, 0x48);
    public static readonly Color SwitchOff = Color.FromArgb(0x46, 0x4B, 0x62);
    public static readonly Color SwitchKnobOff = Color.FromArgb(0xCF, 0xD2, 0xDF);
    public static readonly Color Heading = Color.FromArgb(0xF4, 0xF5, 0xFA);
    public static readonly Color Text = Color.FromArgb(0xE8, 0xEA, 0xF2);
    public static readonly Color Secondary = Color.FromArgb(0xB9, 0xBD, 0xCE);
    public static readonly Color Muted = Color.FromArgb(0xA6, 0xAB, 0xBE);
    public static readonly Color Faint = Color.FromArgb(0x7D, 0x82, 0x96);
    public static readonly Color DashedEdge = Color.FromArgb(0x3A, 0x3E, 0x50);
    public static readonly Color Ok = Color.FromArgb(0x3D, 0xD6, 0x8C);
    public static readonly Color OkText = Color.FromArgb(0x74, 0xE8, 0xAC);
    /// <summary>Gold of the motion sickness badge text and icon.</summary>
    public static readonly Color Warning = Color.FromArgb(0xFF, 0xD4, 0x5E);
    /// <summary>The plain orange of a switch track that waits (wall placing: tap again to cancel); fixed, not accent-derived.</summary>
    public static readonly Color Pending = Color.FromArgb(0xFF, 0x8A, 0x1E);
    public static readonly Color Offline =Color.FromArgb(0x8B, 0x90, 0xA3);
    /// <summary>The original purple: the fixed colour of the custom pattern editor and the first accent before the settings are applied.</summary>
    public static readonly Color Purple = Color.FromArgb(114, 0, 211);
    /// <summary>The default Color 1 and Color 2 (RGB) of a fresh install.</summary>
    public const int DefaultAccentRgb = 0x6000FF, DefaultAccent2Rgb = 0xCC00FF;
    /// <summary>The light and the dark label on a lit (selected) face.</summary>
    internal static readonly Color LabelLight = Color.FromArgb(0xF4, 0xF5, 0xFA), LabelDark = Color.FromArgb(0x10, 0x11, 0x16);
    /// <summary>The user's accent colour (settings "Accent color"): outlines, selected buttons, pointer rings. Never carries transparency.</summary>
    public static Color Accent { get; private set; } = Purple;
    /// <summary>Lighter accent for the pointer ring and the hover ring (the accent blended to white about .35).</summary>
    public static Color AccentBright { get; private set; } = Blend(Purple, Color.White, .35f);
    /// <summary>Accent blended to white about .62 (lifted until it reads on <see cref="Pill"/>): stepper values and icons.</summary>
    public static Color AccentSoft { get; private set; } = SoftOf(Purple);
    /// <summary>Background of a tile that is on: Button blended to the accent about .22.</summary>
    public static Color AccentTile { get; private set; } = Blend(Button, Purple, .22f);
    /// <summary>Subtle accent tint over the dark surface (menu hover).</summary>
    public static Color AccentDim { get; private set; } = Blend(Card, Purple, .3f);
    /// <summary>The second accent colour ("Color 2"): the end of the gradient on selected buttons. Always a real colour; when <see cref="Accent2IsAuto"/> it is the accent with its hue turned <see cref="AutoHueShift"/> degrees.</summary>
    public static Color Accent2 { get; private set; } = RotateHue(Purple, AutoHueShift);
    /// <summary>True while Color 2 follows Color 1 (no explicit second colour was given).</summary>
    public static bool Accent2IsAuto { get; private set; } = true;
    /// <summary>The lit fill of a selected thing (diagonal, top-left to bottom-right), computed from the raw colours when the accent is applied; <see cref="LitText"/> is the label and icon colour on it.</summary>
    public static Color LitStart { get; private set; } = LitColors(Purple, RotateHue(Purple, AutoHueShift), true).Start;
    public static Color LitEnd { get; private set; } = LitColors(Purple, RotateHue(Purple, AutoHueShift), true).End;
    public static Color LitText { get; private set; } = LitColors(Purple, RotateHue(Purple, AutoHueShift), true).Label;
    /// <summary>Raised on every accent change (either colour, or auto and explicit); cached textures compare it to know when to re-render.</summary>
    public static int AccentVersion { get; private set; }
    public static readonly Color PointerRed = Color.FromArgb(255, 65, 76);
    public static readonly string LogoPath = Path.Combine(AppContext.BaseDirectory, "SteamVR", "dashboard-icon.png");

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    public static void MatchTitleBar(nint window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10)) return;
        const int useImmersiveDarkMode = 20;
        DwmSetWindowAttribute(window, useImmersiveDarkMode, 1, sizeof(int));
    }

    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float diameter = radius * 2;
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color from, Color to, float amount) => Color.FromArgb(
        (int)MathF.Round(from.R + (to.R - from.R) * amount), (int)MathF.Round(from.G + (to.G - from.G) * amount),
        (int)MathF.Round(from.B + (to.B - from.B) * amount));

    /// <summary>Accent blended to white .62, lifted further until its contrast on the stepper pill is at least 4.5:1.</summary>
    private static Color SoftOf(Color accent)
    {
        var soft = Blend(accent, Color.White, .62f);
        for (float amount = .64f; amount <= 1f && Contrast(soft, Pill) < 4.5f; amount += .02f) soft = Blend(accent, Color.White, amount);
        return soft;
    }

    private static float Contrast(Color a, Color b)
    {
        static float Channel(int value) { float c = value / 255f; return c <= .03928f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f); }
        static float Relative(Color c) => .2126f * Channel(c.R) + .7152f * Channel(c.G) + .0722f * Channel(c.B);
        float la = Relative(a), lb = Relative(b);
        return (Math.Max(la, lb) + .05f) / (Math.Min(la, lb) + .05f);
    }

    // ---- The lit look (selected buttons): one diagonal gradient from Color 1 to Color 2 with a label that stays readable. Shared by the wrist menu and the dashboard. ----

    /// <summary>The auto Color 2 is the accent with its hue turned this many degrees on (purple goes toward pink).</summary>
    internal const float AutoHueShift = 20;
    private const float LitStartWhite = .10f, LitEndBlack = .10f, LitFillStep = .02f;
    private const int LitMaxSteps = 50;
    /// <summary>The label contrast is checked at this many equal steps along the gradient (both ends included, so one more point than steps).</summary>
    internal const int LitContrastSteps = 8;
    /// <summary>The accent (and an explicit Color 2) must give the light label at least this contrast to keep it on the lit face; the face is then darkened or lightened until the label reaches <see cref="LabelContrastMin"/>.</summary>
    private const double LitLabelKeepContrast = 3.0;
    /// <summary>The WCAG contrast the labels must reach on every face they sit on.</summary>
    internal const double LabelContrastMin = 4.5;

    private static double Linear(int value) { double s = value / 255.0; return s <= .03928 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); }
    private static double RelativeLuminance(Color c) => .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
    /// <summary>WCAG contrast ratio of two opaque colours.</summary>
    internal static double ContrastRatio(Color a, Color b)
    {
        double l1 = RelativeLuminance(a), l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + .05) / (Math.Min(l1, l2) + .05);
    }

    /// <summary>The colour turned <paramref name="degrees"/> round the hue circle (positive: red toward yellow, blue toward magenta); saturation and lightness (HSL) stay.</summary>
    internal static Color RotateHue(Color color, float degrees)
    {
        float hue = ((color.GetHue() + degrees) % 360 + 360) % 360 / 360, saturation = color.GetSaturation(), lightness = color.GetBrightness();
        float q = lightness < .5f ? lightness * (1 + saturation) : lightness + saturation - lightness * saturation, p = 2 * lightness - q;
        int Channel(float t)
        {
            t = (t % 1 + 1) % 1;
            float value = t < 1f / 6 ? p + (q - p) * 6 * t : t < .5f ? q : t < 2f / 3 ? p + (q - p) * (2f / 3 - t) * 6 : p;
            return Math.Clamp((int)MathF.Round(value * 255), 0, 255);
        }
        return Color.FromArgb(color.A, Channel(hue + 1f / 3), Channel(hue), Channel(hue - 1f / 3));
    }

    /// <summary>The automatic Color 2 (RGB) for a Color 1: its hue turned <see cref="AutoHueShift"/> degrees.</summary>
    internal static int AutoAccent2(int rgb)
    {
        var turned = RotateHue(Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff), AutoHueShift);
        return turned.ToArgb() & 0xffffff;
    }

    /// <summary>
    /// The lit face colours (gradient start top-left, end bottom-right) and its label. The label is the light one unless a colour is too light for it (then the dark one);
    /// the fill is darkened (light label) or lightened (dark label) from the colours until the label reaches <see cref="LabelContrastMin"/> along the whole gradient (<see cref="LitContrastSteps"/> + 1 points).
    /// Auto: the end is the darkened fill with its hue turned <see cref="AutoHueShift"/> degrees; explicit: the end is Color 2 changed by the same step. A little white at the start and black at the end.
    /// </summary>
    internal static (Color Start, Color End, Color Label) LitColors(Color accent, Color accent2, bool auto)
    {
        bool light = ContrastRatio(LabelLight, accent) >= LitLabelKeepContrast && (auto || ContrastRatio(LabelLight, accent2) >= LitLabelKeepContrast);
        var label = light ? LabelLight : LabelDark;
        var toward = light ? Color.Black : Color.White;
        Color start = default, end = default;
        for (int step = 0; step <= LitMaxSteps; step++)
        {
            float amount = Math.Min(1, step * LitFillStep);
            var fill = Blend(accent, toward, amount);
            start = Blend(fill, Color.White, LitStartWhite);
            end = Blend(auto ? RotateHue(fill, AutoHueShift) : Blend(accent2, toward, amount), Color.Black, LitEndBlack);
            double worst = double.MaxValue;
            for (int point = 0; point <= LitContrastSteps; point++)
                worst = Math.Min(worst, ContrastRatio(label, Blend(start, end, point / (float)LitContrastSteps)));
            if (worst >= LabelContrastMin) break;
        }
        return (start, end, label);
    }

    public static float Luminance(Color color) => (.299f * color.R + .587f * color.G + .114f * color.B) / 255f;

    /// <summary>
    /// Applies the chosen accent (RGB) and Color 2 (<paramref name="rgb2"/>; null = auto, the accent with its hue turned 20 degrees). Near-black picks are lifted until they show on the dark UI.
    /// Returns true when anything changed (either colour, or auto and explicit).
    /// </summary>
    public static bool SetAccent(int rgb, int? rgb2 = null)
    {
        if (!ApplyAccent(rgb, rgb2)) return false;
        AccentVersion++;
        return true;
    }

    /// <summary>Changes the accent for the drawing that follows without raising <see cref="AccentVersion"/> (the custom pattern editor draws in the fixed purple, then puts the user's colours back).</summary>
    internal static void ApplyAccentQuietly(int rgb, int? rgb2 = null) => ApplyAccent(rgb, rgb2);

    private static Color Lifted(int rgb)
    {
        var chosen = Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
        var lifted = chosen;
        for (int step = 1; step <= 10 && Luminance(lifted) < .16f; step++) lifted = Blend(chosen, Color.White, step * .05f);
        return lifted;
    }

    private static bool ApplyAccent(int rgb, int? rgb2)
    {
        var accent = Lifted(rgb);
        bool auto = rgb2 is null;
        var accent2 = rgb2 is int explicitRgb ? Lifted(explicitRgb) : RotateHue(accent, AutoHueShift);
        if (accent == Accent && accent2 == Accent2 && auto == Accent2IsAuto) return false;
        Accent = accent;
        Accent2 = accent2;
        Accent2IsAuto = auto;
        AccentBright = Blend(accent, Color.White, .35f);
        AccentSoft = SoftOf(accent);
        AccentTile = Blend(Button, accent, .22f);
        AccentDim = Blend(Card, accent, .3f);
        (LitStart, LitEnd, LitText) = LitColors(accent, accent2, auto);
        return true;
    }

    public static void FillRounded(Graphics graphics, RectangleF bounds, float radius, Color color)
    {
        using var path = Rounded(bounds, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }

    // Fonts: resolved once from the installed families (GDI+ silently substitutes a missing one).
    private static readonly HashSet<string> installedFamilies = new(new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
    /// <summary>"Segoe UI Variable Text", else "Segoe UI".</summary>
    public static readonly string FontFamily = installedFamilies.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
    /// <summary>"Segoe UI Variable Text Semibold", else "Segoe UI Semibold", else "Segoe UI" bold.</summary>
    public static readonly string SemiboldFamily = installedFamilies.Contains("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold"
        : installedFamilies.Contains("Segoe UI Semibold") ? "Segoe UI Semibold" : "Segoe UI";
    private static readonly bool semiboldIsBold = SemiboldFamily == "Segoe UI";

    /// <summary>A font in pixels; <paramref name="semibold"/> picks the semibold family (the dashboard's "bold").</summary>
    public static Font CreateFont(float pixels, bool semibold = false) => semibold
        ? new Font(SemiboldFamily, pixels, semiboldIsBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel)
        : new Font(FontFamily, pixels, FontStyle.Regular, GraphicsUnit.Pixel);
}

internal sealed class TrayMenuRenderer() : ToolStripProfessionalRenderer(new TrayMenuColors())
{
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        InterfaceStyle.FillRounded(e.Graphics, new RectangleF(0, 0, e.Item.Width - 1, e.Item.Height - 1), 5,
            InterfaceStyle.AccentDim);
    }

    private sealed class TrayMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => InterfaceStyle.Card;
        public override Color MenuBorder => Color.FromArgb(66, 61, 72);
        public override Color SeparatorDark => Color.FromArgb(66, 61, 72);
        public override Color SeparatorLight => InterfaceStyle.Card;
    }
}
