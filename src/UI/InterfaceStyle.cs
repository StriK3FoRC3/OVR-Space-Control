// Shared UI colors and fonts plus the tray menu renderer.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

internal static class InterfaceStyle
{
    public static readonly Color Background = Color.FromArgb(17, 17, 17);
    public static readonly Color Card = Color.FromArgb(28, 28, 28);
    public static readonly Color Button = Color.FromArgb(43, 43, 43);
    public static readonly Color Text = Color.FromArgb(255, 255, 255);
    public static readonly Color Muted = Color.FromArgb(163, 163, 163);
    /// <summary>The original purple: default accent for new installs, and the fixed colour of the custom pattern editor.</summary>
    public static readonly Color Purple = Color.FromArgb(114, 0, 211);
    public const int DefaultAccentRgb = 0x6E00FF;
    /// <summary>The user's accent colour (settings "Accent color"): outlines, selected buttons, pointer rings. Never carries transparency.</summary>
    public static Color Accent { get; private set; } = Purple;
    /// <summary>Lighter accent for the pointer ring.</summary>
    public static Color PointerAccent { get; private set; } = Blend(Purple, Color.White, .5f);
    /// <summary>Subtle accent tint over the dark surface (menu hover).</summary>
    public static Color AccentDim { get; private set; } = Blend(Card, Purple, .3f);
    /// <summary>Black or white, whichever reads better on a surface filled with the accent.</summary>
    public static Color AccentText { get; private set; } = Color.White;
    /// <summary>Raised on every accent change; cached textures compare it to know when to re-render.</summary>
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

    public static float Luminance(Color color) => (.299f * color.R + .587f * color.G + .114f * color.B) / 255f;

    /// <summary>
    /// Applies the chosen accent (RGB). Near-black picks are lifted until they show on the dark UI.
    /// Returns true when the accent changed.
    /// </summary>
    public static bool SetAccent(int rgb)
    {
        var chosen = Color.FromArgb(0xff, (rgb >> 16) & 0xff, (rgb >> 8) & 0xff, rgb & 0xff);
        var accent = chosen;
        for (int step = 1; step <= 10 && Luminance(accent) < .16f; step++) accent = Blend(chosen, Color.White, step * .05f);
        if (accent == Accent) return false;
        Accent = accent;
        PointerAccent = Blend(accent, Color.White, .5f);
        AccentDim = Blend(Card, accent, .3f);
        AccentText = Luminance(accent) > .55f ? Color.Black : Color.White;
        AccentVersion++;
        return true;
    }

    public static void FillRounded(Graphics graphics, RectangleF bounds, float radius, Color color)
    {
        using var path = Rounded(bounds, radius);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, path);
    }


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
