// Program: self-test app version text (format, shape) and its place in the panel header.
using System.Text.RegularExpressions;

internal static partial class Program
{
    private static void TestAppVersion(SelfTestContext ctx)
    {
        Check(AppVersion.Format("V1.3.1", "V1") == "V1.3.1-dev V1" && AppVersion.Format("V1.3.1", "") == "V1.3.1"
            && AppVersion.Format("V1.4.0", "  ") == "V1.4.0" && AppVersion.Display == AppVersion.Format(AppVersion.Main, AppVersion.Dev),
            "The version text is main alone for a release and main-dev dev otherwise");
        Check(Regex.IsMatch(AppVersion.Main, @"^V\d+\.\d+\.\d+$") && (AppVersion.Dev == "" || Regex.IsMatch(AppVersion.Dev, @"^V\d+$")),
            "The main version looks like V1.2.3 and the dev version is empty or looks like V1 (a whole number)");

        // Ink = pixels clearly different from the background; returns left, right, top, bottom or null.
        static (int L, int R, int T, int B)? Ink(Bitmap frame, Rectangle area)
        {
            int l = int.MaxValue, r = -1, t = int.MaxValue, b = -1;
            for (int y = area.Top; y < area.Bottom; y++)
                for (int x = area.Left; x < area.Right; x++)
                {
                    var c = frame.GetPixel(x, y);
                    if (Math.Abs(c.R - InterfaceStyle.Background.R) + Math.Abs(c.G - InterfaceStyle.Background.G) + Math.Abs(c.B - InterfaceStyle.Background.B) < 60) continue;
                    l = Math.Min(l, x); r = Math.Max(r, x); t = Math.Min(t, y); b = Math.Max(b, y);
                }
            return r < 0 ? null : (l, r, t, b);
        }
        var states = new (string Name, PanelState State)[]
        {
            ("normal", ctx.Panel), ("Info page", ctx.Panel with { InfoOpen = true }), ("Australian mode", ctx.Panel with { AustralianMode = true })
        };
        using var measure = Graphics.FromImage(new Bitmap(10, 10));
        float titleWidth = DashboardPanel.TextWidth(measure, "OVR Space Control", 26, true), versionWidth = DashboardPanel.TextWidth(measure, AppVersion.Display, 16);
        int versionLeft = (int)(74 + titleWidth + 8);
        foreach (var (name, state) in states)
        {
            DashboardPanel.TextOverflows.Clear();
            using var panel = new DashboardPanel();
            panel.Render(state);
            // Title line rows only: the "... mode active" line under a centred-up title starts at row 40 and must not count as title ink.
            int bandTop = state.AustralianMode ? 4 : 8, bandHeight = state.AustralianMode ? 38 : 52;
            var title = Ink(panel.Frame, new Rectangle(70, bandTop, versionLeft - 4 - 70, bandHeight));
            var version = Ink(panel.Frame, new Rectangle(versionLeft - 4, bandTop, (int)versionWidth + 8, bandHeight));
            bool inkOk = version is not null && title is not null && version.Value.L - title.Value.R is >= 4 and <= 18
                && Math.Abs((version.Value.T + version.Value.B) / 2.0 - (title.Value.T + title.Value.B) / 2.0) <= 6;
            Check(inkOk, $"The version sits right of the title ink on the title's line ({name}): version {version}, title {title}");
            if (name == "normal")
                Check(inkOk && DashboardPanel.TextOverflows.Count == 0,
                    "The version is not cut off: " + string.Join("; ", DashboardPanel.TextOverflows.Distinct().Take(4)));
        }

        using var bitmap = new Bitmap(10, 10);
        using var g = Graphics.FromImage(bitmap);
        using var font = new Font("Segoe UI", 16, FontStyle.Regular, GraphicsUnit.Pixel);
        float longWidth = g.MeasureString(AppVersion.Format("V10.10.10", "V1000"), font, 10000, StringFormat.GenericTypographic).Width;
        Check(longWidth < DashboardPanel.HeaderVersion.Width, $"A long version still fits the header rectangle ({longWidth:0} px of {DashboardPanel.HeaderVersion.Width})");
    }
}
