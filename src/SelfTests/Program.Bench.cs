// Program: --bench-ui, an offline timing of the lit pattern step paths (dashboard, wrist menu, info bar): draw, copy, compare, texture upload. Never connects to SteamVR and never reads or writes the real settings file.
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;

internal static partial class Program
{
    private const int BenchWarmup = 20;
    private const long BenchStepTime = 99; // pattern time per 66 ms step at 100% (1.5 x real time)

    private static int BenchUi(string output) => RunDiagnostic(output, BenchUiText);

    [System.Runtime.InteropServices.DllImport("winmm.dll", ExactSpelling = true, EntryPoint = "timeBeginPeriod")]
    private static extern uint BenchTimeBeginPeriod(uint milliseconds);

    private static string BenchUiText()
    {
        ApplicationConfiguration.Initialize();
        // The running app always has a 1 ms timer period (the frame pump sets it): without it every Thread.Sleep(1) in the texture upload's GPU wait takes a whole 15.6 ms timer tick.
        BenchTimeBeginPeriod(1);
        TimerResolution.Apply();
        var text = new StringBuilder();
        var results = new Dictionary<string, double>();
        var culture = CultureInfo.InvariantCulture;
        string cpu = "unknown";
        try { cpu = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? cpu; }
        catch { }

        var defaultWrist = WristLayout.All;
        string?[] bigSlots = new string?[100];
        Array.Copy(new string?[] { "SpaceDrag", "Flight", "Teleport", "Circle", "toggle:Walls", "toggle:Boundaries", "toggle:IdleBobbing", "toggle:FloorBounce" }, bigSlots, 8);
        var bigWrist = WristLayout.Create(bigSlots, 10, 10, null);
        int litMask = WristToggleState.Bit(WristToggle.Walls) | WristToggleState.Bit(WristToggle.Boundaries) | WristToggleState.Bit(WristToggle.IdleBobbing) | WristToggleState.Bit(WristToggle.FloorBounce);
        var toggles = new WristToggleState(litMask, null);

        text.AppendLine("OVR Space Control --bench-ui");
        text.AppendLine($"date/time: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        text.AppendLine($"cpu: {cpu}");
        text.AppendLine($"logical cores: {Environment.ProcessorCount}");
        text.AppendLine($".NET: {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription})");
        text.AppendLine($"dashboard panel: {DashboardPanel.Width} x {DashboardPanel.Height} px ({DashboardPanel.Width * DashboardPanel.Height * 4} bytes)");
        text.AppendLine($"wrist panel default: texture {defaultWrist.TextureWidth} x {defaultWrist.TextureHeight}, upload {defaultWrist.UploadSize.Width} x {defaultWrist.UploadSize.Height} px");
        text.AppendLine($"wrist panel 10 x 10: texture {bigWrist.TextureWidth} x {bigWrist.TextureHeight}, upload {bigWrist.UploadSize.Width} x {bigWrist.UploadSize.Height} px");
        text.AppendLine("columns: name | runs | avg ms | min ms | max ms | bytes allocated per run | ms per second at 15 steps/s | note");
        text.AppendLine($"each case: {BenchWarmup} warm-up runs, then the runs shown");
        text.AppendLine("timer period: 1 ms, as in the running app");
        text.AppendLine();

        void Skip(string name, string reason) => text.AppendLine($"{name} | skipped: {reason}");

        // Runs body(i) BenchWarmup times, then runs times with a timer each; one result line.
        double Case(string name, int runs, Action<int> body, string note = "")
        {
            int index = 0;
            for (int i = 0; i < BenchWarmup; i++) body(index++);
            double sum = 0, min = double.MaxValue, max = 0;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < runs; i++)
            {
                long start = Stopwatch.GetTimestamp();
                body(index++);
                double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                sum += ms;
                min = Math.Min(min, ms);
                max = Math.Max(max, ms);
            }
            long allocated = (GC.GetAllocatedBytesForCurrentThread() - allocBefore) / runs;
            double avg = sum / runs;
            text.AppendLine(FormattableString.Invariant($"{name} | {runs} | {avg:0.000} | {min:0.000} | {max:0.000} | {allocated} | {avg * 15.15:0.00} | {note}").TrimEnd(' ', '|'));
            results[name] = avg;
            return avg;
        }

        double Get(string name) => results.TryGetValue(name, out var value) ? value : double.NaN;

        int failedUploads = 0, sink = 0;
        var pointerless = new DashboardPointerFrame(null, Rectangle.Empty, 0);
        try
        {
            InterfaceStyle.SetAccent(InterfaceStyle.DefaultAccentRgb);
            using var ui = new MainWindow(connectOnShow: false);
            var panel = ui.PanelForTest;
            var baseState = ui.PanelStateNow;

            // ---- Dashboard ----
            var dragState = baseState with
            {
                Enabled = true, Mode = TeleportMode.SpaceDrag, SettingsOpen = false, GimmicksOpen = false, InfoOpen = false, CenterColorPickerOpen = false,
                KeepDragActive = true, HeightLocked = true, DragRotate = true, Bounce = true, Ceiling = true, ShowDragGrids = true, AnimatePatterns = true
            };
            LitPattern.Time = 0;
            panel.Render(dragState);
            int dragTiles = panel.LitTileCount;
            Case("dash.lit-step", 200, i => { LitPattern.Time = (i + 1) * BenchStepTime; panel.AnimateLit(); }, $"Space Drag page, {dragTiles} lit tiles redrawn per step");

            // The page with the most lit tiles among the pages we can reach with everything on.
            var gimmickBase = baseState with
            {
                Enabled = true, GimmicksOpen = true, SettingsOpen = false, InfoOpen = false, CenterColorPickerOpen = false, AnimatePatterns = true,
                AustralianMode = true, SpidermanMode = true, DirectWalkMode = true, IdleHoverBobbing = true, Bounce = true, Ceiling = true, ShowDragGrids = true,
                SpidermanLockSticks = true, SpidermanWallWalk = true, DirectWalkLockSticks = true, AustralianInvertLeftRight = true
            };
            var candidates = new List<(string Name, PanelState State)>();
            for (int g = 0; g <= Gimmicks.BobbingPage; g++) candidates.Add(($"Gimmicks tab, gimmick page {g}", gimmickBase with { Gimmick = g }));
            candidates.Add(("Flight page", dragState with { Mode = TeleportMode.Flight, DirectFlight = true, Flight3D = true }));
            candidates.Add(("Settings page", baseState with { SettingsOpen = true, CloseToTray = true, MinimizeToTray = true, StartMinimized = true, ShowCoordinates = true, ShowPlaySpaceCenter = true, AnimatePatterns = true }));
            var best = candidates[0];
            int bestTiles = -1;
            foreach (var candidate in candidates)
            {
                LitPattern.Time = 0;
                panel.Render(candidate.State);
                if (panel.LitTileCount > bestTiles) (best, bestTiles) = (candidate, panel.LitTileCount);
            }
            LitPattern.Time = 0;
            panel.Render(best.State);
            Case("dash.lit-step.gimmicks", 200, i => { LitPattern.Time = (i + 1) * BenchStepTime; panel.AnimateLit(); }, $"{best.Name}, {panel.LitTileCount} lit tiles redrawn per step");

            // Back to the typical state for the copy, compare and upload cases.
            LitPattern.Time = 0;
            panel.Render(dragState);
            long pictureTime = BenchStepTime;
            LitPattern.Time = pictureTime;
            panel.AnimateLit();
            var pictureA = (byte[])panel.CopyBgra(pointerless).Clone();
            LitPattern.Time = pictureTime + BenchStepTime;
            panel.AnimateLit();
            var pictureB = (byte[])panel.CopyBgra(pointerless).Clone();
            int differing = 0;
            for (int i = 0; i < pictureA.Length; i += 4) if (pictureA[i] != pictureB[i] || pictureA[i + 1] != pictureB[i + 1] || pictureA[i + 2] != pictureB[i + 2]) differing++;

            Case("dash.copy-bgra", 200, _ => panel.CopyBgra(pointerless), "panel.CopyBgra, no pointer, no hover");

            var bobTile = DashboardPanel.SpaceDragRows(dragState).First(r => r.Action == DashboardAction.Bounce).Tile;
            var bobFrame = new DashboardPointerFrame(Centre(bobTile), bobTile, 200, new PanelBob(bobTile, 1f));
            Case("dash.copy-bgra.press-bob", 200, _ => panel.CopyBgra(bobFrame), "panel.CopyBgra with a pointer, hover and a moving press bob (Position 1) on a wide row");

            var previous = new byte[pictureA.Length];
            pictureB.CopyTo(previous, 0);
                Case("dash.equal-and-copy", 200, i =>
            {
                var current = (i & 1) == 0 ? pictureA : pictureB;
                if (current.AsSpan().SequenceEqual(previous)) sink++;
                current.CopyTo(previous, 0);
            }, $"SequenceEqual + copy of {pictureA.Length} bytes, {differing} px differ between steps");

            using (var dashTexture = DashboardTexture.TryCreate(-1, DashboardPanel.Width, DashboardPanel.Height))
            {
                if (dashTexture is null) Skip("dash.texture-upload", "no D3D11 device");
                else
                {
                    
                    Case("dash.texture-upload", 200, i => { if (dashTexture.Upload((i & 1) == 0 ? pictureA : pictureB) == 0) failedUploads++; }, $"UpdateSubresource + flush + GPU wait, whole panel");
                    using var tiny = DashboardTexture.TryCreate(-1, 16, 16);
                    var tinyPixels = new byte[16 * 16 * 4];
                    if (tiny is null) Skip("dash.texture-upload.wait", "no D3D11 device");
                    else Case("dash.texture-upload.wait", 200, _ => tiny.Upload(tinyPixels, 16, 16), "estimate only: a 16 x 16 upload, so the copy is ~0 and what is left is flush + fence latency; the wait cannot be split out of the real upload without changing DashboardTexture");
                }
            }

            LitPattern.Time = pictureTime;
            Case("dash.full-render", 50, _ => panel.Render(dragState), "Space Drag page, same state as dash.lit-step");

            var stateKeep = ui.PanelStateNow;
            Case("dash.state-build", 500, _ =>
            {
                var next = ui.PanelStateNow;
                if (next == stateKeep) sink++;
                stateKeep = next;
            }, "MainWindow.State + record compare with the previous one");

            // ---- Wrist menu ----
            LitPattern.Time = 0;
            byte[] defaultPixels = [], bigPixels = [];
            foreach (var (label, layout, runs) in new[] { ("wrist.lit-step", defaultWrist, 200), ("wrist.lit-step.10x10", bigWrist, 50) })
            {
                using var cache = new WristPanelCache();
                LitPattern.Time = 0;
                var pixels = WristMenu.Render(TeleportMode.Flight, layout, null, true, toggles, cache: cache);
                if (layout == defaultWrist) defaultPixels = pixels; else bigPixels = pixels;
                if (!cache.CanStep) { Skip(label, "nothing lit in this layout"); continue; }
                var size = layout.UploadSize;
                Case(label, runs, i => { LitPattern.Time = (i + 1) * BenchStepTime; WristMenu.RenderLitStep(cache); }, $"panel {size.Width} x {size.Height} px, {cache.LitCount} lit buttons");
            }

            foreach (var (label, pixels, layout) in new[] { ("default", defaultPixels, defaultWrist), ("10x10", bigPixels, bigWrist) })
            {
                var target = new byte[pixels.Length];
                Case(label == "default" ? "wrist.rgba-to-bgra" : "wrist.rgba-to-bgra.10x10", label == "default" ? 200 : 50, _ =>
                {
                    DashboardPanel.RgbaToBgra(pixels, target);
                }, $"one pass into a reusable buffer, {pixels.Length} bytes ({layout.UploadSize.Width} x {layout.UploadSize.Height} px); before the change: two in-place swap passes");
            }

            foreach (var (label, pixels, layout) in new[] { ("wrist.texture-upload", defaultPixels, defaultWrist), ("wrist.texture-upload.10x10", bigPixels, bigWrist) })
            {
                using var texture = DashboardTexture.TryCreate(-1, layout.UploadSize.Width, layout.UploadSize.Height);
                if (texture is null) { Skip(label, "no D3D11 device"); continue; }
                
                Case(label, label.EndsWith("10x10") ? 50 : 200, _ => { if (texture.Upload(pixels, layout.UploadSize.Width, layout.UploadSize.Height) == 0) failedUploads++; }, $"panel {layout.UploadSize.Width} x {layout.UploadSize.Height} px");
            }

            LitPattern.Time = pictureTime;
            Case("wrist.full-render", 100, _ => WristMenu.Render(TeleportMode.Flight, defaultWrist, null, true, toggles), $"default panel {defaultWrist.UploadSize.Width} x {defaultWrist.UploadSize.Height} px");
            Case("wrist.full-render.10x10", 20, _ => WristMenu.Render(TeleportMode.Flight, bigWrist, null, true, toggles), $"10 x 10 panel {bigWrist.UploadSize.Width} x {bigWrist.UploadSize.Height} px");

            // ---- Info bar (time + coordinates, default grid width) ----
            var texts = WristInfoBar.Texts(true, true, new DateTime(2026, 12, 7, 14, 35, 0), new Vector3(1.25f, 0f, -3.4f), new Vector3(-12.3f, 123.4f, 4.5f));
            var barLayout = WristInfoBar.Layout(texts, defaultWrist.TextureWidth);
            var barUpload = WristInfoBar.UploadSizeFor(barLayout, defaultWrist);
            Case("infobar.layout", 500, _ => WristInfoBar.Layout(texts, defaultWrist.TextureWidth), "after the first call this is the layout cache hit, as in the app (texts the same width)");
            byte[] barPixels = [];
            Case("infobar.render", 200, i => { LitPattern.Time = (i + 1) * BenchStepTime; barPixels = WristInfoBar.Render(barLayout, barUpload, barPixels.Length == 0 ? null : barPixels); }, $"bar {barUpload.Width} x {barUpload.Height} px");
            using (var barTexture = DashboardTexture.TryCreate(-1, barUpload.Width, barUpload.Height))
            {
                if (barTexture is null) Skip("infobar.texture-upload", "no D3D11 device");
                else
                {
                    
                    var barBgra = new byte[barPixels.Length];
                    Case("infobar.texture-upload", 200, _ =>
                    {
                        DashboardPanel.RgbaToBgra(barPixels, barBgra);
                        if (barTexture.Upload(barBgra, barUpload.Width, barUpload.Height) == 0) failedUploads++;
                    }, $"one pass convert + upload, bar {barUpload.Width} x {barUpload.Height} px");
                }
            }

            // ---- Wrist layout editor page, at rest and with the menu picture in mid-glide (median and worst of 40 full renders) ----
            LitPattern.Time = 0;
            foreach (var action in new[] { DashboardAction.Settings, DashboardAction.WristSettings, DashboardAction.WristLayoutEdit }) ui.Act(action);
            foreach (var (columns, rows) in new[] { (4, 6), (10, 10) })
            {
                var rest = ui.PanelStateNow with
                {
                    WristColumns = columns, WristRows = rows,
                    WristSlots = WristLayout.Resize(WristLayout.DefaultSlots(), WristLayout.DefaultColumns, WristLayout.DefaultRows, columns, rows)
                };
                RectangleF target = DashboardPanel.WristPicture(columns, rows);
                // Halfway from a size whose picture rests in the other place, so it is a glide the app really shows.
                var from = target.Top < DashboardPanel.WristPictureTop ? DashboardPanel.WristPicture(4, 3) : DashboardPanel.WristPicture(4, 4);
                foreach (var (what, state) in new[] { ("rest", rest), ("mid-glide", rest with { WristPictureShown = WristPictureGlide.At(from, target, WristPictureGlide.GlideMs / 2) }) })
                {
                    for (int i = 0; i < BenchWarmup; i++) panel.Render(state);
                    var times = new double[40];
                    for (int i = 0; i < times.Length; i++)
                    {
                        long start = Stopwatch.GetTimestamp();
                        panel.Render(state);
                        times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    }
                    Array.Sort(times);
                    text.AppendLine(FormattableString.Invariant($"dash.wrist-editor.{columns}x{rows}.{what} | {times.Length} renders | median {(times[19] + times[20]) / 2:0.000} ms | worst {times[^1]:0.000} ms"));
                }
            }
        }
        finally { LitPattern.Time = 0; }

        text.AppendLine();
        text.AppendLine($"texture uploads that returned 0 (failed): {failedUploads}");
        text.AppendLine("per second at 15 steps/s (ms of work per second, sum of the average ms x 15.15):");
        void Sum(string label, params string[] names)
        {
            double total = names.Sum(Get);
            text.AppendLine(double.IsNaN(total)
                ? $"{label} = n/a (a case was skipped: {string.Join(" + ", names)})"
                : FormattableString.Invariant($"{label} = {total * 15.15:0.0} ms/s  ({string.Join(" + ", names)}; {total:0.000} ms per step)"));
        }
        Sum("dashboard path", "dash.lit-step", "dash.copy-bgra", "dash.equal-and-copy", "dash.texture-upload");
        Sum("wrist path default", "wrist.lit-step", "wrist.rgba-to-bgra", "wrist.texture-upload");
        Sum("wrist path 10x10", "wrist.lit-step.10x10", "wrist.rgba-to-bgra.10x10", "wrist.texture-upload.10x10");
        Sum("info bar", "infobar.layout", "infobar.render", "infobar.texture-upload");
        return text.ToString();
    }
}
