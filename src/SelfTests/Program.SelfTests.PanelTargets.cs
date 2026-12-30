// Program: self-test helpers that look up the dashboard's hit targets (PanelTargets with its cache and stale check, TargetOf, HasTarget, ClickCentreGives, RowValuePoint), the shared state list (cached) and the target geometry check.
using System.Numerics;
internal static partial class Program
{
    /// <summary>One sweep of the panel: the targets in first-seen order and, per target, the first probed point that hit it.</summary>
    private sealed record TargetSweep(List<(DashboardAction Action, Rectangle Bounds)> Targets, List<Point> FirstHits);

    // A full sweep is 220,740 HitTarget calls and the tests ask for the same states hundreds of times, so each state is swept once.
    // Key: the PanelState value (arrays inside compare by reference; AllPanelStates hands out the same states every time).
    private static readonly Dictionary<PanelState, TargetSweep> PanelTargetsCache = [];
    private static int panelTargetSweeps, panelTargetCacheHits, panelTargetStale;
    // OVR_SELFTEST_VERIFY_TARGETS=1: every cache hit is also swept again in full and compared (slow; proves the cache changes no result).
    private static readonly bool VerifyPanelTargets = Environment.GetEnvironmentVariable("OVR_SELFTEST_VERIFY_TARGETS") == "1";
    private const int PanelTargetStep = 2, PanelTargetSpotStep = 32;

    private static string PanelTargetStats => $"PanelTargets: {panelTargetSweeps} sweeps, {panelTargetCacheHits} cache hits, {panelTargetStale} stale refreshes";

    private static TargetSweep SweepPanelTargets(PanelState state, int step)
    {
        var found = new HashSet<(DashboardAction, Rectangle)>();
        var sweep = new TargetSweep([], []);
        for (int y = 0; y < DashboardPanel.Height; y += step)
            for (int x = 0; x < DashboardPanel.Width; x += step)
            {
                var (action, bounds) = DashboardPanel.HitTarget(new PointF(x, y), state);
                if (action == DashboardAction.None || !found.Add((action, bounds))) continue;
                sweep.Targets.Add((action, bounds));
                sweep.FirstHits.Add(new Point(x, y));
            }
        return sweep;
    }

    /// <summary>
    /// The stale check of a cached sweep (hit testing may also read state outside <paramref name="state"/>): every cached target still answers at its first point,
    /// and a coarse sweep (every 32nd pixel, a subset of the full one) finds nothing the cache does not know.
    /// </summary>
    private static bool PanelTargetsStillTrue(PanelState state, TargetSweep cached)
    {
        for (int i = 0; i < cached.Targets.Count; i++)
            if (DashboardPanel.HitTarget(cached.FirstHits[i], state) != cached.Targets[i]) return false;
        return SweepPanelTargets(state, PanelTargetSpotStep).Targets.All(cached.Targets.Contains);
    }

    /// <summary>Every distinct (action, bounds) pair the panel answers to in <paramref name="state"/>, found by probing every 2nd pixel (once per state; later calls get a copy after the stale check).</summary>
    private static List<(DashboardAction Action, Rectangle Bounds)> PanelTargets(PanelState state)
    {
        if (!sweepsPreloaded) PreloadSweeps();
        if (PanelTargetsCache.TryGetValue(state, out var cached))
        {
            if (PanelTargetsStillTrue(state, cached))
            {
                if (VerifyPanelTargets && !SweepPanelTargets(state, PanelTargetStep).Targets.SequenceEqual(cached.Targets))
                    throw new InvalidOperationException("PanelTargets cache: a cached sweep differs from a fresh one although the stale check passed.");
                panelTargetCacheHits++;
                return [.. cached.Targets];
            }
            panelTargetStale++;
        }
        panelTargetSweeps++;
        return [.. (PanelTargetsCache[state] = SweepPanelTargets(state, PanelTargetStep)).Targets];
    }

    /// <summary>The first bounds the panel answers to for <paramref name="action"/>; fails the check when there is none.</summary>
    private static Rectangle TargetOf(PanelState state, DashboardAction action)
    {
        var hit = PanelTargets(state).Where(t => t.Action == action).Select(t => (Rectangle?)t.Bounds).FirstOrDefault();
        Check(hit is not null, $"{action} has a target in this state");
        return hit ?? Rectangle.Empty;
    }

    private static bool HasTarget(PanelState state, DashboardAction action) => PanelTargets(state).Any(t => t.Action == action);

    private static Point Centre(Rectangle r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);

    /// <summary>True when <paramref name="action"/> has a target and a click on that target's centre gives the same action.</summary>
    private static bool ClickCentreGives(PanelState state, DashboardAction action)
    {
        var bounds = PanelTargets(state).Where(t => t.Action == action).Select(t => (Rectangle?)t.Bounds).FirstOrDefault();
        return bounds is Rectangle r && DashboardPanel.HitTest(Centre(r), state) == action;
    }

    /// <summary>The middle of the value box of the stepper whose "-" is <paramref name="down"/> on the mode page of <paramref name="state"/>; found in the row list, so a stepper that does not answer is found too.</summary>
    private static Point RowValuePoint(PanelState state, DashboardAction down) =>
        Centre(DashboardPanel.ModeRows(state).First(row => row.Kind == RowKind.Stepper && row.Action == down).ValueBox);

    /// <summary>The middle of the value box of the stepper whose "-" is <paramref name="down"/> on the Gimmicks page of <paramref name="state"/> (found in the page's row list).</summary>
    private static Point GimmickValuePoint(PanelState state, DashboardAction down) =>
        Centre(DashboardPanel.GimmickRows(state).First(row => row.Kind == RowKind.Stepper && row.Action == down).ValueBox);

    // Built once per base panel (and topic / gimmick page count), so every topic gets the same states and the PanelTargets cache hits.
    private static readonly Dictionary<(PanelState Panel, int Topics, int GimmickPages), List<PanelState>> AllPanelStatesCache = [];

    /// <summary>Every page and the longest label variants (shared by the text-fit check and the target geometry check).</summary>
    private static List<PanelState> AllPanelStates(PanelState panel)
    {
        var key = (panel, InfoPages.Topics.Count, Gimmicks.Pages.Length);
        if (!AllPanelStatesCache.TryGetValue(key, out var states)) AllPanelStatesCache[key] = states = BuildAllPanelStates(panel);
        return [.. states];
    }

    private static List<PanelState> BuildAllPanelStates(PanelState panel)
    {
        var pattern = new SavedPattern([new Vector3(-12.345f, -1.234f, -12.345f), new Vector3(-1, 0, 3)], 99999, "Test pattern", [-3.14157f, 3.14157f]);
        var custom = new CustomEditorState(false, true, false, 0, 1000, Names: ["Test pattern", "Second pattern"], Selected: -1);
        var states = new List<PanelState>();
        foreach (var m in Enum.GetValues<TeleportMode>())
            foreach (bool on in new[] { false, true })
                states.Add(panel with
                {
                    Mode = m, Enabled = on, Custom = custom,
                    Settings = CircleControls.Default with { Random = on, SmoothTransition = on },
                    Sweep = SweepControls.Default with { Stacked = on, Vertical = !on, Random = on, SmoothTransition = on },
                    Turn = new TurnControls(on, 1.25m, on, 750), KeepDragActive = on, Bounce = on, Ceiling = on,
                    HeightLocked = on, DragRotate = on, DirectFlight = on, IdleHoverBobbing = on, ShowDragGrids = on,
                    CeilingCm = on ? int.MaxValue : 300, BoostSpeed = on ? 100m : 0m, HoverBobbingIntensity = on ? 20 : 4,
                    PlacingWalls = on, FlyDirection = on ? DragPivot.RightController : DragPivot.LeftController
                });
        states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Recording = true, PointCount = 12, Drag3D = true } });
        states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, PointCount = 2 } });
        states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, Naming = true } });
        states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, ConfirmDelete = true } });
        states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = pattern, EditScroll = 0 } });
        var bigTable = new SavedPattern(Enumerable.Range(0, 30).Select(i => new Vector3(-12.345f - i, -1.234f, -12.345f)).ToArray(), 99999, "Test pattern", Enumerable.Repeat(-3.14157f, 30).ToArray());
        foreach (int tableScroll in new[] { 0, 301, 99999 })
            states.Add(panel with { Mode = TeleportMode.Custom, Custom = custom with { Selected = 0, Pattern = bigTable, EditScroll = tableScroll } });
        foreach (var pivot in new[] { DragPivot.LeftController, DragPivot.RightController, DragPivot.FirstTracker + 3 })
            foreach (bool registered in new[] { false, true })
                states.Add(panel with { SettingsOpen = true, RotationPivot = pivot, DriverRegistered = registered, AutoLaunch = registered, CloseToTray = registered });
        foreach (var hand in Enum.GetValues<WristMenuHand>())
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = hand, WristMenuSizePercent = WristMenu.MaxSizePercent,
                WristMenuTransparency = WristMenu.MaxTransparency, WristMenuHideAngle = WristMenu.MaxHideAngle, WristSlots = ["Flight", null, "toggle:Walls", null, null, null, null, null] });
        states.Add(panel with { SettingsOpen = true, CenterColorPickerOpen = true, AnimatePatterns = true, PlaySpaceCenterTransparency = 100, PlaySpaceCenterSize = DashboardPanel.MaxCenterSize });
        states.Add(panel with { SettingsOpen = true, CenterColorPickerOpen = true, AccentColorPick2 = true, AccentColor2 = 0xFF4689, HexInput = "FF46" });
        states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 1, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)", "Vive Tracker Pro MV (LHR-12345678)"] });
        states.Add(panel with { SettingsOpen = true, RotationPivot = DragPivot.FirstTracker + 7, TrackerNames = ["Vive Tracker 3.0 (LHR-ABCDEF12)"] });
        states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristSlots = ["Flight", null, null, null, null, null, null, null] });
        states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true });
        var longPatterns = Enumerable.Range(0, 9).Select(i => ($"p{i}.json", i == 0 ? "A very long recorded pattern name 32ch" : $"Pattern {i}")).ToArray();
        string?[] editorFull = Enumerable.Range(0, 24).Select(i => i % 3 == 2 ? null : i % 3 == 1 ? "toggle:Walls" : "pattern:p0.json").ToArray();
        foreach (int editorScroll in new[] { 0, 37, 5000 })
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristScroll = editorScroll, WristPatterns = longPatterns,
                WristColumns = 6, WristRows = 4, WristSlots = editorFull,
                WristDrag = new WristDragState("pattern:p0.json", -1, new Point(700, 420), true) });
        states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 1, WristRows = 1, WristSlots = [null] });
        states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristLayoutOpen = true, WristColumns = 6, WristRows = 4, WristPatterns = longPatterns,
            WristSlots = ["pattern:p0.json", WristLayout.SpanMarker, "toggle:Walls", null, "Flight", "Teleport", null, null, null, null, "Circle", WristLayout.SpanMarker, null, null, null, null, null, null, null, null, null, null, null, null],
            WristDrag = new WristDragState("toggle:Boundaries", -1, new Point(DashboardPanel.WristPictureCell(2, 6, 4).Right + 4, DashboardPanel.WristPictureCell(2, 6, 4).Top + 20), true) });
        foreach (int pointed in new[] { 0, 5, 50 })
            states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristMenu = WristMenuHand.Right, WristMenuPointedTransparency = pointed });
        states.Add(panel with { SettingsOpen = true, WristSettingsOpen = true, WristPatterns = longPatterns });
        // The Gimmicks pages (every page, both switch states, the longest values and walls texts) and every Info topic.
        for (int page = 0; page < Gimmicks.Pages.Length; page++)
            foreach (bool on in new[] { false, true })
                states.Add(panel with
                {
                    GimmicksOpen = true, Gimmick = page, IdleHoverBobbing = on, AustralianInvertLeftRight = on, StickAxes = on ? 4 : 0, AustralianCeilingCm = on ? int.MaxValue : 300, AustralianFlipMs = on ? 3000 : 0,
                    SpidermanFlipMs = on ? 3000 : 0, SpidermanGravityDelayMs = on ? 5000 : 500, SpidermanCeilingCm = on ? 99999999 : 0, SpidermanWallCount = on ? 4 : 0, PlacingSpidermanWalls = !on,
                    DirectWalkSpeed = on ? 99999.9f : .1f, SpidermanWalkSpeed = on ? 12345.6f : .1f, DirectWalkTurnMultiplier = on ? 10m : .25m,
                    SnapRollAbsolute = on, SnapRollInstant = on, SnapRollMs = on ? 600000 : 50, SnapRollDelayMs = on ? 600000 : 0, SnapRollDirection = on ? SnapRollDirection.Sideways : SnapRollDirection.ForwardBack,
                    SnapRollOffsetCm = on ? 300 : AppSettings.SnapRollOffsetFloor, SwingFromCenter = on
                });
        // Snap Roll with Absolute on, a smooth roll and an offset (the number near its largest, Floor) next to an enabled Roll time stepper; a controller as Rotation point: the dimmed Offset down row.
        foreach (int cm in new[] { 299, AppSettings.SnapRollOffsetFloor })
            states.Add(panel with { GimmicksOpen = true, Gimmick = Gimmicks.SnapRollPage, SnapRollAbsolute = true, SnapRollInstant = false, SnapRollOffsetCm = cm });
        states.Add(panel with { GimmicksOpen = true, Gimmick = Gimmicks.SnapRollPage, SnapRollPivot = DragPivot.RightController, SnapRollOffsetCm = 120 });
        // Every Spiderman wall count in both placing states: nothing may pass the content bottom (checked in TestUniformSizes).
        int spiderPage = Array.FindIndex(Gimmicks.Pages, g => g.Name.Contains("Spider", StringComparison.OrdinalIgnoreCase));
        if (spiderPage >= 0)
            for (int walls = 0; walls <= 4; walls++)
                foreach (bool placing in new[] { false, true })
                    states.Add(panel with { GimmicksOpen = true, Gimmick = spiderPage, SpidermanWallCount = walls, PlacingSpidermanWalls = placing });
        for (int topic = 0; topic < InfoPages.Topics.Count; topic++)
            states.Add(panel with { InfoOpen = true, InfoTopic = topic });
        states.Add(panel with { Connected = false });
        states.Add(panel with { SettingsOpen = true, DebugPageOpen = true });
        states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugLogging = true, DebugExporting = true,
            DebugStatus = "Logs saved to Desktop: OVR Space Control logs 2026-11-28 235959.zip" });
        states.Add(panel with { SettingsOpen = true, DebugPageOpen = true, DebugStatus = "Could not export logs. " + new string('x', 73) });
        // Status line: the longest real messages must fit in two lines at the shared size.
        foreach (string message in new[]
        {
            "Turn control active. Action aims again. Reset restores your play space.",
            "Space Drag stopped. The movement exceeded tracking coordinate precision.",
            "Fly controller tip pose unavailable. Check tracking and the Aim binding."
        })
            states.Add(panel with { Status = message });
        states.Add(panel with { Connected = false, ConnectionStatus = "SteamVR is taking longer than expected to respond." });
        states.Add(panel with { DesktopBindingsNotice = true });
        return states;
    }

    /// <summary>On every page: targets lie inside the panel, each centre answers with the same bounds, and different targets never overlap.</summary>
    private static void TestPanelTargetGeometry(SelfTestContext ctx)
    {
        var panelRect = new Rectangle(0, 0, DashboardPanel.Width, DashboardPanel.Height);
        var problems = new List<string>();
        int index = 0;
        foreach (var state in AllPanelStates(ctx.Panel))
        {
            var targets = PanelTargets(state);
            var bounds = targets.Select(t => t.Bounds).Distinct().ToList();
            foreach (var t in targets)
            {
                if (!panelRect.Contains(t.Bounds)) problems.Add($"state {index}: {t.Action} {t.Bounds} outside the panel");
                else if (DashboardPanel.HitTarget(Centre(t.Bounds), state).Bounds != t.Bounds) problems.Add($"state {index}: centre of {t.Action} {t.Bounds} hits another target");
            }
            for (int i = 0; i < bounds.Count; i++)
                for (int j = i + 1; j < bounds.Count; j++)
                    if (bounds[i].IntersectsWith(bounds[j]))
                        problems.Add($"state {index}: {bounds[i]} overlaps {bounds[j]} ({string.Join("/", targets.Where(t => t.Bounds == bounds[i]).Select(t => t.Action))} vs {string.Join("/", targets.Where(t => t.Bounds == bounds[j]).Select(t => t.Action))})");
            index++;
        }
        Check(problems.Count == 0, "Every target lies inside the panel, answers at its centre and overlaps no other target: " + string.Join("; ", problems.Distinct().Take(12)));
    }

}
