// Program self-tests: the Debug page's Clear play space button (page, hit target, action) and the debug height trace lines of PlaySpace (Start check, Reset landing).

using System.Numerics;

internal static partial class Program
{
    private static void TestDebugClear(SelfTestContext ctx)
    {
        var start = RecenterCalibration(0, 0, 0, 1.5f);
        var lowered = start with { Origin = start.Origin.Translate(new Vector3(0, -0.35f, 0)) };
        var debugPage = ctx.Panel with { SettingsOpen = true, DebugPageOpen = true };

        // 1. The page: the button sits under Export logs in the Logging card, answers with its own action, is not red on hover and does not cover the status text.
        var exportTile = TargetOf(debugPage, DashboardAction.DebugExport);
        var clearTile = TargetOf(debugPage, DashboardAction.DebugClearPlaySpace);
        Check(ClickCentreGives(debugPage, DashboardAction.DebugClearPlaySpace) && clearTile.Y > exportTile.Bottom && clearTile.Height == exportTile.Height && clearTile.Width == exportTile.Width &&
            !DashboardPanel.IsDestructive(DashboardAction.DebugClearPlaySpace) && ClickCentreGives(debugPage with { DebugExporting = true }, DashboardAction.DebugClearPlaySpace) &&
            DashboardPanel.DebugRows(debugPage).Count(row => row.Action == DashboardAction.DebugClearPlaySpace && row.Label == "Clear play space") == 1,
            "Debug page: Clear play space is a button under Export logs and hits where it is drawn");
        Check(!HasTarget(ctx.Panel, DashboardAction.DebugClearPlaySpace) && !HasTarget(ctx.Panel with { SettingsOpen = true }, DashboardAction.DebugClearPlaySpace),
            "Clear play space is only on the Debug page");
        using (var preview = new DashboardPanel()) preview.Render(debugPage with { DebugStatus = "Logs saved to Desktop: OVR Space Control logs 2026-11-28 235959.zip" });

        // 2. The action: preview ended (hidden once), start forgotten, the status text, and the next action starts from SteamVR's live calibration.
        var source = start;
        var shown = new List<CalibrationSnapshot>();
        int hidden = 0;
        var space = new PlaySpace(() => source, shown.Add, () => hidden++);
        using (var window = new MainWindow(connectOnShow: false))
        {
            window.UseSpaceForTest(space);
            space.Jump(new Vector3(1, 0, 0));
            Check(space.StartingCalibration is not null && space.Offset != Vector3.Zero, "Clear play space: a preview is held before the button");
            window.Act(DashboardAction.DebugClearPlaySpace);
            Check(hidden == 1 && space.StartingCalibration is null && space.ShownPreview is null && window.ReadyTextsForTest() == ("Play space cleared. SteamVR's own play space is back.", "Play space cleared. SteamVR's own play space is back."),
                "Clear play space: the preview is hidden, the start is forgotten, the status says so");
            source = lowered; // SteamVR's calibration is now a different one: nothing remembered may pull back to the old start
            Check(space.Reset() is null && RecenterSame(space.CurrentCalibration(), lowered), "Clear play space: a Reset right after has no start to go to, the live calibration is SteamVR's");
            space.Jump(new Vector3(0, 0, 1));
            space.Reset();
            Check(RecenterSame(shown[^1], lowered) && RecenterSame(space.StartingCalibration!, lowered), "Clear play space: the next preview starts from SteamVR's live calibration, a Reset lands there");
            window.Act(DashboardAction.DebugClearPlaySpace);
            Check(hidden == 2 && space.StartingCalibration is null, "Clear play space: pressing it again after another preview clears again");
            window.Act(DashboardAction.DebugClearPlaySpace);
            Check(hidden == 2, "Clear play space: with nothing previewed it hides nothing");
            window.UseSpaceForTest(null!);
        }

        // 3. The trace lines (no behaviour change): a Reset right after an own move with a differing read takes the start, and says so with the three heights and the caller.
        source = start;
        shown.Clear();
        var lines = new List<string>();
        space = new PlaySpace(() => source, shown.Add, () => { });
        space.CacheClock = () => 1000;
        space.Trace = message => lines.Add(message());
        space.Jump(new Vector3(1, 0, 0));
        space.Reset(ResetPose.None, "Reset pressed");
        Check(lines.Count == 2 && lines[0].StartsWith("Start check (Reset pressed): start Y 0.000, shown Y 0.000, live Y 0.000") && lines[0].EndsWith("start kept") &&
            lines[1].StartsWith("Reset landing (Reset pressed): start Y 0.000, shown Y before 0.000, target Y 0.000") && lines[1].EndsWith("start check changed the start False"),
            $"Trace: an unchanged Reset logs the start check (start kept) and the landing ({string.Join(" | ", lines)})");
        lines.Clear();
        source = lowered;
        space.Reset(ResetPose.None, "Smooth Reset landing");
        Check(lines.Count == 2 && lines[0].Contains("live Y -0.350") && lines[0].Contains("own move recent True") && lines[0].Contains("chaperone event noted False") && lines[0].Contains("start taken from a read right after the app's own move (new start Y -0.350") &&
            lines[0].StartsWith("Start check (Smooth Reset landing)") && lines[1].EndsWith("start check changed the start True") && RecenterSame(shown[^1], lowered),
            $"Trace: a differing read right after an own move is logged as taken (behaviour unchanged) ({string.Join(" | ", lines)})");
        lines.Clear();
        space.Trace = null;
        source = start;
        space.Reset(ResetPose.None);
        Check(lines.Count == 0, "Trace: no callback, no lines");

        // A recenter that kept the dragged height: the line says what the start's height was made from and where the read is.
        long clock = 1000;
        source = RecenterCalibration(-1.013f, 0.436f, 0, 1.5f);
        space = new PlaySpace(() => source, shown.Add, () => { });
        space.CacheClock = () => clock;
        space.Trace = message => lines.Add(message());
        RecenterDragUp(space, 0.092f);
        clock += 600;
        source = RecenterAt(-1.249f, 0.092f, 0.538f, 20);
        space.NoteChaperoneChanged();
        space.SyncStart();
        Check(lines.Count == 1 && lines[0].Contains("start height corrected from 0.092 to 0.000") && lines[0].Contains("live (-1.249, 0.092, 0.538)"),
            $"Trace: a corrected start height is logged with the read's place ({string.Join(" | ", lines)})");
    }
}
