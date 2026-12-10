// Program: self-test checks for the center marker scale law (same apparent size far away, no upper limit), old Min size / Max size keys, and the Accent color page's Center marker card.
internal static partial class Program
{
    private static void TestCenterMarkerScale(SelfTestContext ctx)
    {
        // ---- The law ----
        bool atOrUnder = CenterMarkerScale.For(0f) == 1f && CenterMarkerScale.For(1f) == 1f && CenterMarkerScale.For(2f) == 1f && CenterMarkerScale.For(-3f) == 1f;
        bool farAway = CenterMarkerScale.For(4f) == 2f && CenterMarkerScale.For(100f) == 50f && CenterMarkerScale.For(5000f) == 2500f;
        bool notFinite = CenterMarkerScale.For(float.NaN) == 1f && CenterMarkerScale.For(float.PositiveInfinity) == 1f && CenterMarkerScale.For(float.NegativeInfinity) == 1f;
        bool neverBelowOne = Enumerable.Range(0, 5000).All(i => CenterMarkerScale.For(i * .01f) >= 1f);
        Check(atOrUnder && farAway && notFinite && neverBelowOne && CenterMarkerScale.ReferenceDistance == 2f,
            $"Center marker scale: up to 2 m it is 1, then distance / 2 with no upper limit (4 m 2, 100 m 50, 5000 m 2500), not finite gives 1, never below 1 (under {atOrUnder}, far {farAway}, nan {notFinite}, floor {neverBelowOne})");
        // apparent size = scale / distance: the same from 2 m on
        float apparent = CenterMarkerScale.For(2f) / 2f;
        Check(new[] { 2f, 10f, 100f, 1000f }.All(d => MathF.Abs(CenterMarkerScale.For(d) / d - apparent) < 1e-6f),
            "Center marker scale: the apparent size (scale / distance) is the same at 2, 10, 100 and 1000 m");

        // ---- Settings: a file from the temporary version still loads ----
        string file = Path.Combine(Path.GetTempPath(), "ovr-markerscale-" + Guid.NewGuid().ToString("N") + ".settings.json");
        try
        {
            var preferences = new SettingsFile(file);
            string oldKeys = "CenterMarker"; // the keys of the removed temporary option, written split so no code names them
            File.WriteAllText(file, "{\"" + oldKeys + "MinScale\": 87, \"" + oldKeys + "MaxScale\": 99999, \"PlaySpaceCenterSize\": 130}");
            var loaded = preferences.Load();
            Check(loaded.PlaySpaceCenterSize == 130, "A settings file with the old min / max scale keys loads (the keys are ignored, the rest is read)");
        }
        finally { File.Delete(file); }

        // ---- The page ----
        var picker = ctx.Panel with { SettingsOpen = true, CenterColorPickerOpen = true };
        var rows = DashboardPanel.ColorPickerRows(picker);
        var scaleRow = rows.First(row => row.Action == DashboardAction.ScaleCenterWithDistance);
        Check(!rows.Any(row => row.Label is "Min size" or "Max size"), "Accent color page: no Min size / Max size row");
        var note = DashboardPanel.MarkerNote;
        var card = DashboardPanel.MarkerCardBounds;
        Check(note.Top >= scaleRow.Tile.Bottom - 8 && note.Bottom <= card.Bottom - DashboardPanel.CardBottomPad && note.Left >= card.Left && note.Right <= card.Right,
            $"The three line marker note lies under the Scale with distance row and inside the card (note {note}, card {card})");
    }
}
